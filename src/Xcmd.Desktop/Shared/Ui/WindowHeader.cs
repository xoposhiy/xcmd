// @implements shared-controls
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xcmd.Desktop.Shared.Ui;

internal static class WindowHeader
{
    private sealed record ButtonCaption(string Symbol, string Label, string Name);
    public static void Configure(Window window)
    {
        window.WindowDecorations = WindowDecorations.BorderOnly;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = 32;
    }

    public static StackPanel CaptionButtons(Window window, string prefix)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }.WithFeedbackId("WindowHeader.buttons");
        buttons.Children.Add(Button("WindowHeader.minimize", new("—", "Minimize", prefix + "Minimize"), WindowDecorationsElementRole.MinimizeButton, () => window.WindowState = WindowState.Minimized));
        buttons.Children.Add(Button("WindowHeader.maximizeRestore", new("□", "Maximize or restore", prefix + "Maximize"), WindowDecorationsElementRole.MaximizeButton,
            () => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
        buttons.Children.Add(Button("WindowHeader.close", new("×", "Close", prefix + "CloseWindow"), WindowDecorationsElementRole.CloseButton, window.Close));
        return buttons;
    }

    private static Button Button([FeedbackId] string id, ButtonCaption caption, WindowDecorationsElementRole role, Action action)
    {
        var button = new Button
        {
            Content = caption.Symbol,
            Name = caption.Name,
            Width = 36,
            Height = 32,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 16,
            Focusable = false
        }.WithFeedbackId(id);
        AutomationProperties.SetAutomationId(button, caption.Name);
        AutomationProperties.SetName(button, caption.Label);
        ToolTip.SetTip(button, caption.Label);
        WindowDecorationProperties.SetElementRole(button, role);
        button.Click += (_, _) => action();
        return button;
    }
}
