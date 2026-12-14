// @implements discover-shortcuts, report-control, keep-feedback, try-local-release
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Shared.Platform;

namespace Xcmd.Desktop.Workspace.Frame;

internal sealed class CommanderFrame
{
    private readonly Button feedback = FooterButton("Feedback", "StartFeedback", "feedback.start");
    private readonly Button notes = FooterButton("Notes (0)", "ShowNotes", "feedback.show-notes");
    public Grid TitleBar { get; } = new Grid() { Name = "MainTitleBar", Height = UiPalette.TitleHeight, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), Background = UiPalette.Canvas }.WithFeedbackId("CommanderFrame.TitleBar");
    public Grid StatusBar { get; } = new Grid() { Name = "MainStatusBar", ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") }.WithFeedbackId("CommanderFrame.StatusBar");

    public CommanderFrame(Window window, Menu menu, TextBlock status, TextBlock update, Func<string> releaseCaption, Func<string> uptimeText)
    {
        window.Icon = ApplicationIcon.Load();
        window.Width = 1280;
        window.Height = 760;
        window.MinWidth = 840;
        window.MinHeight = 400;
        window.Background = UiPalette.Canvas;
        WindowHeader.Configure(window);
        WindowDecorationProperties.SetElementRole(TitleBar, WindowDecorationsElementRole.TitleBar);
        WindowDecorationProperties.SetElementRole(menu, WindowDecorationsElementRole.User);
        TitleBar.Children.Add(menu);
        var title = new TextBlock
        {
            Text = releaseCaption(),
            FontSize = UiPalette.MetaSize,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(12, 0, 4, 0)
        }.WithFeedbackId("CommanderFrame.title");
        var uptime = new TextBlock
        {
            Text = uptimeText(),
            FontSize = UiPalette.MetaSize,
            Foreground = UiPalette.Secondary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0)
        }.WithFeedbackId("CommanderFrame.uptime");
        ToolTip.SetTip(uptime, "Time since this application started");
        ToolTip.SetTip(title, window.Title);
        window.PropertyChanged += (_, e) => { if (e.Property == Window.TitleProperty) { title.Text = releaseCaption(); uptime.Text = uptimeText(); ToolTip.SetTip(title, window.Title); } };
        Grid.SetColumn(title, 1);
        TitleBar.Children.Add(title);
        Grid.SetColumn(uptime, 2);
        TitleBar.Children.Add(uptime);
        update.VerticalAlignment = VerticalAlignment.Center;
        update.MaxWidth = 280;
        update.TextWrapping = TextWrapping.NoWrap;
        update.TextTrimming = TextTrimming.CharacterEllipsis;
        update.Margin = new Thickness(8, 0);
        update.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(update, update.Text); };
        Grid.SetColumn(update, 3);
        TitleBar.Children.Add(update);
        var caption = WindowHeader.CaptionButtons(window, "Main");
        Grid.SetColumn(caption, 4);
        TitleBar.Children.Add(caption);
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(status, status.Text); };
        StatusBar.Children.Add(status);
        Grid.SetColumn(feedback, 1);
        StatusBar.Children.Add(feedback);
        Grid.SetColumn(notes, 2);
        StatusBar.Children.Add(notes);
    }

    internal Grid BuildLayout(Control left, Control right, Control operations, Control commandLine, Control quickView, Control help, Control skillsFilter)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto,20"), Margin = new Thickness(12, 0, 12, 6) }.WithFeedbackId("CommanderWindow.layout");
        var panels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") }.WithFeedbackId("CommanderWindow.panels");
        panels.Children.Add(left);
        Grid.SetColumn(right, 2);
        panels.Children.Add(right);
        panels.Children.Add(quickView);
        panels.Children.Add(help);
        panels.Children.Add(skillsFilter);
        layout.Children.Add(panels);
        Grid.SetRow(operations, 1);
        layout.Children.Add(operations);
        Grid.SetRow(commandLine, 2);
        layout.Children.Add(commandLine);
        Grid.SetRow(StatusBar, 3);
        layout.Children.Add(StatusBar);
        var applicationLayout = new Grid { RowDefinitions = new RowDefinitions("32,*") }.WithFeedbackId("CommanderWindow.applicationLayout");
        applicationLayout.Children.Add(TitleBar);
        Grid.SetRow(layout, 1);
        applicationLayout.Children.Add(layout);
        return applicationLayout;
    }

    public void AttachFeedback(FeedbackController controller)
    {
        if (controller.Connected)
        {
            feedback.IsVisible = notes.IsVisible = false;
            return;
        }
        feedback.Click += (_, _) => controller.Begin();
        notes.Click += (_, _) => controller.ShowNotes();
        controller.Notes.CollectionChanged += (_, _) => notes.Content = $"Notes ({controller.Notes.Count(note => note.Status != Xcmd.Core.Feedback.FeedbackIssue.Closed)})";
    }

    private static Button FooterButton(string label, string name, string id)
    {
        var button = new Button
        {
            Content = label,
            Name = name,
            Height = 20,
            MinHeight = 0,
            Padding = new Thickness(6, 0),
            FontSize = UiPalette.MetaSize,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(6, 0, 0, 0)
        }.WithFeedbackId("CommanderFrame.button");
        AutomationProperties.SetAutomationId(button, id);
        return button;
    }
}
