// @tests report-control, integration-verification
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Infrastructure;

internal sealed class PointTakenProbe(bool preview = false) : IDisposable
{
    private readonly NamedPipeClientStream pipe = new(".", (preview ? "feedback.preview." : "feedback.") + Environment.ProcessId,
        PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
    private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
    private readonly string sessionId = Guid.NewGuid().ToString("N");

    private static object Center(Control control)
    {
        var point = control.PointToScreen(new(control.Bounds.Width / 2, control.Bounds.Height / 2));
        return new
        {
            x = point.X,
            y = point.Y
        };
    }

    public static void Wheel(Window window, Control control, int direction)
    {
        var point = control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseWheel(point, new Vector(0, direction));
    }

    public static void CheckBounds(Control control, JsonElement entry)
    {
        var start = control.PointToScreen(default);
        var end = control.PointToScreen(new(control.Bounds.Width, control.Bounds.Height));
        var bounds = entry.GetProperty("bounds");
        Equal(new PixelRect(start.X, start.Y, end.X - start.X, end.Y - start.Y),
            new PixelRect(bounds.GetProperty("x").GetInt32(), bounds.GetProperty("y").GetInt32(),
                bounds.GetProperty("width").GetInt32(), bounds.GetProperty("height").GetInt32()), "Preview matches the control in screen pixels");
    }

    public static async Task<JsonElement> PreviewAsync(Window window, Control control, bool includeAncestors = false)
    {
        using var client = new PointTakenProbe(true);
        await client.pipe.ConnectAsync(client.timeout.Token);
        await client.SendAsync(new
        {
            type = "PreviewTarget",
            client.sessionId,
            version = 1,
            hwnd = (long)window.TryGetPlatformHandle()!.Handle,
            screenPoint = Center(control),
            includeAncestors
        });
        return await client.ReadAsync("TargetBounds");
    }

    public async Task BeginAsync(Window window, Control? control = null, string? ancestorId = null, bool useRightButton = false)
    {
        await pipe.ConnectAsync(timeout.Token);
        await SendAsync(new
        {
            type = "Hello",
            sessionId,
            version = 1
        });
        var hello = await ReadAsync("HelloAck");
        Check(hello.GetProperty("pickAncestorAtPoint").GetBoolean() && hello.GetProperty("useRightButtonAtPoint").GetBoolean(),
            "The adapter advertises parent selection and right-click input");
        var request = new Dictionary<string, object> { ["type"] = "BeginPick", ["sessionId"] = sessionId, ["hwnd"] = (long)window.TryGetPlatformHandle()!.Handle };
        if (control != null)
            request["screenPoint"] = Center(control);
        if (ancestorId != null)
            request["ancestorSourceId"] = ancestorId;
        if (useRightButton)
        {
            request["useControl"] = true;
            request["rightButton"] = true;
        }
        await SendAsync(request);
        await ReadAsync("Ready");
    }

    public async Task<JsonElement> FinishAsync()
    {
        var response = await ReadAsync("TargetSelected");
        await SendAsync(new
        {
            type = "DraftFinished",
            sessionId,
            saved = false
        });
        return response.GetProperty("snapshot");
    }

    private async Task SendAsync(object message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        await pipe.WriteAsync(BitConverter.GetBytes(body.Length), timeout.Token);
        await pipe.WriteAsync(body, timeout.Token);
    }

    private async Task<JsonElement> ReadAsync(string type)
    {
        var header = new byte[sizeof(int)];
        await pipe.ReadExactlyAsync(header, timeout.Token);
        var body = new byte[BitConverter.ToInt32(header)];
        await pipe.ReadExactlyAsync(body, timeout.Token);
        using var message = JsonDocument.Parse(body);
        Equal(type, message.RootElement.GetProperty("type").GetString(), "Point Taken response type");
        Equal(sessionId, message.RootElement.GetProperty("sessionId").GetString(), "Point Taken response session");
        return message.RootElement.Clone();
    }

    public void Dispose()
    {
        pipe.Dispose();
        timeout.Dispose();
    }
}
