// @tests report-control, feedback-identity, headless-verification
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xcmd.Desktop.Workspace;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Infrastructure;

public static class FeedbackProbe
{
    public static bool ReleaseKeyWhileDialogCloses(ProbeContext context, Window dialog)
    {
        var released = false;
        void Observe(object? sender, KeyEventArgs args) => released |= args.Key == Key.LeftShift;
        context.Window.AddHandler(InputElement.KeyUpEvent, Observe, RoutingStrategies.Tunnel, handledEventsToo: true);
        try
        {
            dialog.KeyPress(Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, null);
            Dispatcher.UIThread.Post(dialog.Close);
            context.ReleaseInput(dialog, window => window.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, null));
            return released;
        }
        finally { context.Window.RemoveHandler(InputElement.KeyUpEvent, Observe); }
    }

    public static T Control<T>(Window window, string id) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.GetValue(Xcmd.Desktop.Shared.Ui.FeedbackTarget.IdProperty) == id);

    public static CommanderWindow OpenConnectedWindow(ProbeContext context)
    {
        var previousDirectory = Environment.GetEnvironmentVariable("POINT_TAKEN_DATA_DIR");
        var directory = Path.Combine(context.FixturePath, "point-taken");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "config.json"), "{}");
        Environment.SetEnvironmentVariable("POINT_TAKEN_DATA_DIR", directory);
        try
        {
            var window = new CommanderWindow(context.FileSystem, context.Launcher);
            window.Show();
            return window;
        }
        finally { Environment.SetEnvironmentVariable("POINT_TAKEN_DATA_DIR", previousDirectory); }
    }

    public static async Task CloseConnectedWindowAsync(CommanderWindow window)
    {
        window.Close();
        await window.Feedback.TrackerStopped.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public static TextBlock Text(Window window, string value) => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == value && !text.GetVisualAncestors().OfType<TextBox>().Any());

    public static async Task DoubleClickAsync(ProbeContext context, Window window, Control control)
    {
        window.UpdateLayout();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        for (var i = 0; i < 2; i++)
        {
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        await context.SettleAsync();
    }

    public static async Task UseControlAsync(ProbeContext context, Window window, Control control,
        RawInputModifiers modifier = RawInputModifiers.Control, MouseButton button = MouseButton.Left)
    {
        window.UpdateLayout();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, button, modifier);
        window.MouseUp(point, button, modifier);
        await context.SettleAsync();
    }
}
