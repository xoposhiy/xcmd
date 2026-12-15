// @implements discover-shortcuts, try-local-release, navigate-panels, queue-operations, run-command, quick-view-file, browse-agentic-skills
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Desktop.Shared.Platform;

namespace Xcmd.Desktop.Workspace.Frame;

internal sealed class CommanderFrameOptions
{
    public required Menu Menu
    {
        get; init;
    }
    public required TextBlock Status
    {
        get; init;
    }
    public required TextBlock Update
    {
        get; init;
    }
    public required Func<string> ReleaseCaption
    {
        get; init;
    }
    public required Func<string> UptimeText
    {
        get; init;
    }
}

internal sealed class WorkspaceLayoutContent
{
    public required Control Left
    {
        get; init;
    }
    public required Control Right
    {
        get; init;
    }
    public required Control Operations
    {
        get; init;
    }
    public required Control CommandLine
    {
        get; init;
    }
    public required Control QuickView
    {
        get; init;
    }
    public required Control Help
    {
        get; init;
    }
    public required Control SkillsFilter
    {
        get; init;
    }
}

internal sealed class CommanderFrame
{
    public Grid TitleBar { get; } = new Grid() { Name = "MainTitleBar", Height = UiPalette.TitleHeight, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), Background = UiPalette.Canvas }.WithFeedbackId("CommanderFrame.TitleBar");
    public Grid StatusBar { get; } = new Grid() { Name = "MainStatusBar" }.WithFeedbackId("CommanderFrame.StatusBar");

    public CommanderFrame(Window window, CommanderFrameOptions options)
    {
        window.Icon = ApplicationIcon.Load();
        window.Width = 1280;
        window.Height = 760;
        window.MinWidth = 840;
        window.MinHeight = 400;
        window.Background = UiPalette.Canvas;
        WindowHeader.Configure(window);
        WindowDecorationProperties.SetElementRole(TitleBar, WindowDecorationsElementRole.TitleBar);
        WindowDecorationProperties.SetElementRole(options.Menu, WindowDecorationsElementRole.User);
        TitleBar.Children.Add(options.Menu);
        AddTitleAndUptime(window, options);
        AddUpdate(options.Update);
        AddStatus(options.Status);
    }

    private void AddTitleAndUptime(Window window, CommanderFrameOptions options)
    {
        var title = new TextBlock
        {
            Text = options.ReleaseCaption(),
            FontSize = UiPalette.MetaSize,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(12, 0, 4, 0)
        }.WithFeedbackId("CommanderFrame.title");
        var uptime = new TextBlock
        {
            Text = options.UptimeText(),
            FontSize = UiPalette.MetaSize,
            Foreground = UiPalette.Secondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0)
        }.WithFeedbackId("CommanderFrame.uptime");
        ToolTip.SetTip(uptime, "Time since this application started");
        ToolTip.SetTip(title, window.Title);
        window.PropertyChanged += (_, e) => { if (e.Property == Window.TitleProperty) { title.Text = options.ReleaseCaption(); uptime.Text = options.UptimeText(); ToolTip.SetTip(title, window.Title); } };
        Grid.SetColumn(title, 1);
        TitleBar.Children.Add(title);
        Grid.SetColumn(uptime, 2);
        TitleBar.Children.Add(uptime);
        var caption = WindowHeader.CaptionButtons(window, "Main");
        Grid.SetColumn(caption, 4);
        TitleBar.Children.Add(caption);
    }

    private void AddUpdate(TextBlock update)
    {
        update.VerticalAlignment = VerticalAlignment.Center;
        update.MaxWidth = 280;
        update.TextWrapping = TextWrapping.NoWrap;
        update.TextTrimming = TextTrimming.CharacterEllipsis;
        update.Margin = new Thickness(8, 0);
        update.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(update, update.Text); };
        Grid.SetColumn(update, 3);
        TitleBar.Children.Add(update);
    }

    private void AddStatus(TextBlock status)
    {
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(status, status.Text); };
        StatusBar.Children.Add(status);
    }

    internal Grid BuildLayout(WorkspaceLayoutContent content)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto,20"), Margin = new Thickness(12, 0, 12, 6) }.WithFeedbackId("CommanderWindow.layout");
        var panels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") }.WithFeedbackId("CommanderWindow.panels");
        panels.Children.Add(content.Left);
        Grid.SetColumn(content.Right, 2);
        panels.Children.Add(content.Right);
        panels.Children.Add(content.QuickView);
        panels.Children.Add(content.Help);
        panels.Children.Add(content.SkillsFilter);
        layout.Children.Add(panels);
        Grid.SetRow(content.Operations, 1);
        layout.Children.Add(content.Operations);
        Grid.SetRow(content.CommandLine, 2);
        layout.Children.Add(content.CommandLine);
        Grid.SetRow(StatusBar, 3);
        layout.Children.Add(StatusBar);
        var applicationLayout = new Grid { RowDefinitions = new RowDefinitions("32,*") }.WithFeedbackId("CommanderWindow.applicationLayout");
        applicationLayout.Children.Add(TitleBar);
        Grid.SetRow(layout, 1);
        applicationLayout.Children.Add(layout);
        return applicationLayout;
    }
}
