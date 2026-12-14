// @implements collect-file-action-dataset
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;

namespace Sminer.Hooks;

/// <summary>One hook event as the hook command sends it to the collector.</summary>
public sealed record HookMessage(Agent Agent, int HookProcessId, JsonObject Payload)
{
    public string? Event => Value("hook_event_name");
    public string? SessionId => Value("session_id");
    public string? CallId => Value("tool_use_id");
    public string? ToolName => Value("tool_name");
    public string? WorkingDirectory => Value("cwd");
    public string? TranscriptPath => Value("transcript_path");

    private string? Value(string name) =>
        Payload[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    public string ToLine() => new JsonObject
    {
        ["agent"] = Agent.ToString(),
        ["hookPid"] = HookProcessId,
        ["payload"] = Payload.DeepClone(),
    }.ToJsonString();

    public static HookMessage Parse(string line)
    {
        var message = JsonNode.Parse(line)!.AsObject();
        return new HookMessage(
            Enum.Parse<Agent>(message["agent"]!.GetValue<string>()),
            message["hookPid"]!.GetValue<int>(),
            message["payload"]!.AsObject());
    }
}

public static class HookPipe
{
    public const string Name = "sminer-file-actions";

    private const int ConnectTimeoutMs = 2000;
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(HookSettings.TimeoutSeconds - 5);

    /// <summary>
    /// The <c>sminer hook</c> command. Sends stdin to the collector and waits for
    /// the reply. Does nothing when the collector does not run. Never fails the
    /// agent tool call.
    /// </summary>
    public static int RunHook(Agent agent)
    {
        try
        {
            using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            if (JsonNode.Parse(stdin.ReadToEnd()) is not JsonObject payload)
                return 0;
            if (!CollectorRuns())
                return 0;

            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut);
            pipe.Connect(ConnectTimeoutMs);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
            writer.WriteLine(new HookMessage(agent, Environment.ProcessId, payload).ToLine());
            reader.ReadLineAsync().Wait(ReplyTimeout);
        }
        catch (Exception)
        {
            // The collector is not running or did not answer. The tool call goes on.
        }
        return 0;
    }

    // A connect attempt waits for the whole timeout when no pipe exists, so the
    // hook checks the pipe list first. The agent runs the hook twice per call.
    private static bool CollectorRuns() =>
        Directory.EnumerateFiles(@"\\.\pipe\", Name).Any();

    /// <summary>Accepts hook connections until cancelled. Each connection carries one message.</summary>
    public static async Task Serve(Func<HookMessage, Task> handle, Action<Exception> report, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var server = CreateServer();
            try
            {
                await server.WaitForConnectionAsync(stop);
            }
            catch (OperationCanceledException)
            {
                await server.DisposeAsync();
                return;
            }
            _ = Task.Run(() => HandleConnection(server, handle, report), CancellationToken.None);
        }
    }

    private static async Task HandleConnection(
        NamedPipeServerStream server, Func<HookMessage, Task> handle, Action<Exception> report)
    {
        await using (server)
        {
            string? line;
            try
            {
                using var reader = new StreamReader(server, new UTF8Encoding(false), leaveOpen: true);
                line = await reader.ReadLineAsync();
                if (line is null)
                    return;
                await handle(HookMessage.Parse(line));
            }
            catch (Exception exception)
            {
                report(exception);
                return;
            }

            // The agent can stop a hook before the reply, for example when a Codex
            // exec cell ends. The call is already recorded, so this is not an error.
            try
            {
                var reply = new UTF8Encoding(false).GetBytes("ok\n");
                await server.WriteAsync(reply);
                await server.FlushAsync();
            }
            catch (IOException) { }
        }
    }

    private static NamedPipeServerStream CreateServer()
    {
        // The collector runs elevated and the hooks do not, so the pipe must let
        // ordinary user processes connect.
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }
}
