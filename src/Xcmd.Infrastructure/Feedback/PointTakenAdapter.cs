// @implements report-control, keep-feedback
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace Xcmd.Infrastructure.Feedback;

public sealed record PointTakenPick(long Hwnd, bool Repeat, (int X, int Y)? Point, bool UseControl, bool RightButton, string? AncestorSourceId);
public sealed record PointTakenBounds(int X, int Y, int Width, int Height);
public sealed record PointTakenTarget(string SourceId, PointTakenBounds Bounds);

public sealed record PointTakenAdapterOptions
{
    public required Func<PointTakenPick, Task<ChannelReader<object?>?>> Begin
    {
        get; init;
    }
    public required Func<long, int, int, bool, Task<PointTakenTarget[]>> Preview
    {
        get; init;
    }
    public required Func<Task> Finish
    {
        get; init;
    }
    public required Func<string> Build
    {
        get; init;
    }
    public required Action<string> Trace
    {
        get; init;
    }
}

public sealed class PointTakenAdapter : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<PointTakenPick, Task<ChannelReader<object?>?>> begin;
    private readonly Func<long, int, int, bool, Task<PointTakenTarget[]>> preview;
    private readonly Func<Task> finish;
    private readonly Func<string> build;
    private readonly Action<string> trace;
    private uint tracker;
    public Task Completion
    {
        get;
    }

    public PointTakenAdapter(PointTakenAdapterOptions options)
    {
        begin = options.Begin;
        preview = options.Preview;
        finish = options.Finish;
        build = options.Build;
        trace = options.Trace;
        Completion = Task.WhenAll(ListenAsync(false), ListenAsync(true));
    }

    private static string ConfigFile => Path.Combine(Environment.GetEnvironmentVariable("POINT_TAKEN_DATA_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PointTaken"), "config.json");
    public static bool Installed => File.Exists(ConfigFile);

    public static string Shortcut()
    {
        var file = ConfigFile;
        if (!File.Exists(file))
            return "Ctrl+F12";
        using var config = JsonDocument.Parse(File.ReadAllText(file));
        return config.RootElement.TryGetProperty("shortcut", out var value) ? value.GetString() ?? "Ctrl+F12" : "Ctrl+F12";
    }

    public static async Task ActivateAsync(long hwnd)
    {
        using var process = Process.GetCurrentProcess();
        using var pipe = new NamedPipeClientStream(".", "PointTaken.activate." + process.SessionId, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await pipe.ConnectAsync(800, timeout.Token);
        await Send(pipe, new
        {
            hwnd
        }, timeout.Token);
    }

    public void AllowTrackerFocus()
    {
        if (tracker != 0)
            AllowSetForegroundWindow(tracker);
    }
    private async Task ListenAsync(bool previewOnly)
    {
        while (!lifetime.IsCancellationRequested)
        {
            try
            {
                var name = previewOnly ? "feedback.preview." : "feedback.";
                using var pipe = new NamedPipeServerStream(name + Environment.ProcessId, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(lifetime.Token);
                if (previewOnly)
                    await PreviewAsync(pipe);
                else
                    await ServeAsync(pipe);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                if (lifetime.IsCancellationRequested)
                    return;
                trace(error.Message);
                await Task.Delay(150);
            }
        }
    }

    private async Task PreviewAsync(NamedPipeServerStream pipe)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        var (request, session) = await ReadFirstMessage(pipe, "PreviewTarget", timeout.Token);
        if (request.GetProperty("version").GetInt32() != 1)
            return;
        var point = request.GetProperty("screenPoint");
        var includeAncestors = Flag(request, "includeAncestors");
        var targets = await preview(request.GetProperty("hwnd").GetInt64(), point.GetProperty("x").GetInt32(), point.GetProperty("y").GetInt32(), includeAncestors);
        var target = targets.FirstOrDefault();
        await Send(pipe, new
        {
            type = "TargetBounds",
            sessionId = session,
            bounds = JsonSerializer.SerializeToElement(target?.Bounds, WireJson),
            sourceId = target?.SourceId,
            ancestors = includeAncestors ? targets.Skip(1).ToArray() : null
        }, timeout.Token);
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        handshake.CancelAfter(TimeSpan.FromSeconds(3));
        var (session, repeat) = await HandshakeAsync(pipe, handshake.Token);
        var request = await Read(pipe, handshake.Token);
        Expect(request, "BeginPick", session);
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out tracker))
            throw new IOException("Could not identify Point Taken.");
        try
        {
            var selection = await begin(ReadPick(request, repeat))
                ?? throw new InvalidOperationException("The selected Xcmd window is no longer active.");
            await Send(pipe, new
            {
                type = "Ready",
                sessionId = session
            }, handshake.Token);
            await RelaySelectionAsync(pipe, session, repeat, selection);
        }
        finally { tracker = 0; await finish(); }
    }

    private async Task<(string Session, bool Repeat)> HandshakeAsync(Stream pipe, CancellationToken token)
    {
        var (hello, session) = await ReadFirstMessage(pipe, "Hello", token);
        if (hello.GetProperty("version").GetInt32() != 1)
            throw new InvalidDataException("Unsupported Point Taken version.");
        var repeat = Flag(hello, "repeatTargets");
        await Send(pipe, new
        {
            type = "HelloAck",
            sessionId = session,
            version = 1,
            appId = "xcmd",
            projectId = "xcmd",
            build = build(),
            repeatTargets = repeat,
            pickAtPoint = true,
            pickAncestorAtPoint = true,
            useAtPoint = true,
            useRightButtonAtPoint = true
        }, token);
        return (session, repeat);
    }

    private static PointTakenPick ReadPick(JsonElement request, bool repeat)
    {
        (int X, int Y)? point = request.TryGetProperty("screenPoint", out var p)
            ? (p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32()) : null;
        var ancestor = request.TryGetProperty("ancestorSourceId", out var value) ? value.GetString() : null;
        return new(request.GetProperty("hwnd").GetInt64(), repeat, point, Flag(request, "useControl"), Flag(request, "rightButton"), ancestor);
    }

    // Sends selected targets until the pick ends or Point Taken disconnects, then waits for the finished draft.
    private async Task RelaySelectionAsync(Stream pipe, string session, bool repeat, ChannelReader<object?> selection)
    {
        using var watch = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var disconnected = Read(pipe, watch.Token);
        try
        {
            var hasTarget = false;
            do
            {
                var next = selection.ReadAsync(watch.Token).AsTask();
                if (await Task.WhenAny(next, disconnected) == disconnected)
                    break;
                var snapshot = await next;
                await SendSnapshotAsync(pipe, session, snapshot);
                if (snapshot == null && !hasTarget)
                    return;
                hasTarget |= snapshot != null;
            }
            while (repeat);
            Expect(await disconnected, "DraftFinished", session);
        }
        finally
        {
            await StopWatchingAsync(watch, disconnected);
        }
    }

    private static async Task StopWatchingAsync(CancellationTokenSource watch, Task disconnected)
    {
        await watch.CancelAsync();
        try
        {
            await disconnected;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException) { }
    }

    private Task SendSnapshotAsync(Stream pipe, string session, object? snapshot) => snapshot == null
        ? Send(pipe, new
        {
            type = "PickEnded",
            sessionId = session
        }, lifetime.Token)
        : Send(pipe, new
        {
            type = "TargetSelected",
            sessionId = session,
            snapshot
        }, lifetime.Token);

    private static async Task<(JsonElement Message, string Session)> ReadFirstMessage(Stream pipe, string type, CancellationToken token)
    {
        var message = await Read(pipe, token);
        var session = message.GetProperty("sessionId").GetString() ?? throw new InvalidDataException("Missing session ID.");
        Expect(message, type, session);
        return (message, session);
    }

    private static void Expect(JsonElement message, string type, string session)
    {
        if (message.GetProperty("type").GetString() != type || message.GetProperty("sessionId").GetString() != session)
            throw new InvalidDataException("Unexpected Point Taken message.");
    }
    private static async Task<JsonElement> Read(Stream pipe, CancellationToken token)
    {
        var header = new byte[4];
        await pipe.ReadExactlyAsync(header, token);
        var size = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (size is <= 0 or > 262144)
            throw new InvalidDataException("Invalid Point Taken message size.");
        var bytes = new byte[size];
        await pipe.ReadExactlyAsync(bytes, token);
        return JsonSerializer.Deserialize<JsonElement>(bytes);
    }
    private static async Task Send(Stream pipe, object message, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, WireJson);
        if (bytes.Length > 262144)
            throw new InvalidDataException("The target snapshot is too large.");
        await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length), token);
        await pipe.WriteAsync(bytes, token);
    }
    private static bool Flag(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    private static readonly JsonSerializerOptions WireJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    [DllImport("user32")] private static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("kernel32")] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
    public void Dispose() => lifetime.Cancel();
}
