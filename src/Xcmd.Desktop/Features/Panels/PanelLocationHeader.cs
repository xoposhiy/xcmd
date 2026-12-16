// @implements readable-panels, recent-locations, search-result-panel
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels.Git;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Panels;

internal sealed class PanelLocationHeader
{
    private readonly TextBlock path = new TextBlock() { FontSize = UiPalette.BodySize, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.LeadingCharacterEllipsis }.WithFeedbackId("PanelView.path");
    private readonly GitStatusView git;

    public Border Border
    {
        get;
    }
    public event Action? HistoryRequested;

    public PanelLocationHeader(string id, GitStatusView git)
    {
        this.git = git;
        var historyButton = CreateHistoryButton(id);
        var pathHeader = CreatePathHeader(id, historyButton);
        path.VerticalAlignment = VerticalAlignment.Center;
        Border = new Border { Padding = new Thickness(8, 0), Child = pathHeader, VerticalAlignment = VerticalAlignment.Center }.WithFeedbackId("PanelView.pathContainer");
    }

    private Button CreateHistoryButton(string id)
    {
        var button = new Button
        {
            Content = "History",
            Name = id + "History",
            FontSize = UiPalette.MetaSize,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = UiPalette.Secondary,
            Padding = new Thickness(3, 4),
            Margin = new Thickness(8, 0, 0, 0)
        }.WithFeedbackId("PanelView.historyButton");
        button.Classes.Add("quiet");
        AutomationProperties.SetAutomationId(button, id + ".history");
        ToolTip.SetTip(button, $"Directory history ({LocationShortcuts.History.Gesture})");
        button.Click += (_, _) => HistoryRequested?.Invoke();
        return button;
    }

    private Grid CreatePathHeader(string id, Button historyButton)
    {
        var pathHeader = new Grid { Name = id + "LocationHeader", ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 8 }.WithFeedbackId("PanelView.pathHeader");
        pathHeader.Children.Add(path);
        Grid.SetColumn(git, 1);
        pathHeader.Children.Add(git);
        Grid.SetColumn(historyButton, 3);
        pathHeader.Children.Add(historyButton);
        void FitLocationHeader()
        {
            git.MaxWidth = Math.Clamp(pathHeader.Bounds.Width * 0.5, 120, 300);
            path.MaxWidth = Math.Max(60, pathHeader.Bounds.Width - git.DesiredSize.Width - historyButton.DesiredSize.Width - 24);
        }
        pathHeader.SizeChanged += (_, _) => FitLocationHeader();
        git.SizeChanged += (_, _) => FitLocationHeader();
        return pathHeader;
    }

    public static string DisplayPath(PanelSession session) =>
        PathText.Display(session.FileSystem is GitFileSystem git ? git.Display(session.DirectoryPath) : session.DirectoryPath);

    public void ShowDirectory(PanelSession session)
    {
        path.Text = DisplayPath(session);
        path.TextTrimming = TextTrimming.LeadingCharacterEllipsis;
        ToolTip.SetTip(path, path.Text);
    }

    public void ShowSearch(string root)
    {
        path.Text = "Search results · " + PathText.Display(root);
        git.SetDirectory("");
        ToolTip.SetTip(path, path.Text + $"\n{PanelShortcuts.EscapeKey.Keys} returns to the previous folder. {PanelShortcuts.LocateLeft.Keys} / {PanelShortcuts.LocateRight.Keys} locates the current item.");
    }
}
