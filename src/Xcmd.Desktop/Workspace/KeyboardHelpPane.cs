// @implements DiscoverShortcuts
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core;

namespace Xcmd.Desktop.Workspace;

internal sealed class KeyboardHelpPane : Border
{
    private readonly CommanderWindow window;
    private readonly Control quickView;
    private readonly ShortcutTopic[] catalogue;
    private Control? previousFocus;
    private readonly TextBox search = new TextBox { Name = "HelpSearch", PlaceholderText = "Search shortcuts, actions or topics" }.WithFeedbackId("KeyboardHelp.search");
    private readonly TextBlock empty = new TextBlock { Text = "No matching shortcuts", IsVisible = false, Foreground = UiPalette.Secondary, Margin = new Thickness(0, 8) }.WithFeedbackId("KeyboardHelp.empty");
    private readonly StackPanel rows = new StackPanel { Name = "HelpEntries" }.WithFeedbackId("KeyboardHelp.entries");
    private KeyboardHelpSection[]? sections;
    private readonly ScrollViewer scroll = new ScrollViewer
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    }.WithFeedbackId("KeyboardHelp.scroll");

    public KeyboardHelpPane(CommanderWindow window, Control quickView)
    {
        this.window = window;
        this.quickView = quickView;
        catalogue = ShortcutTopics.Create(window.Feedback);
        Name = "KeyboardHelp";
        IsVisible = false;
        Background = UiPalette.Surface;
        BorderBrush = UiPalette.Divider;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 10);
        var layout = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 8 }.WithFeedbackId("KeyboardHelp.layout");
        var header = new Grid { ColumnDefinitions = new("*,Auto") }.WithFeedbackId("KeyboardHelp.header");
        header.Children.Add(new TextBlock
        {
            Text = "Keyboard help",
            FontSize = 20,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId("KeyboardHelp.title"));
        var dismiss = new Button { Content = "Close (Esc)" }.WithFeedbackId("KeyboardHelp.close");
        dismiss.Click += (_, _) => Close();
        Grid.SetColumn(dismiss, 1); header.Children.Add(dismiss);
        layout.Children.Add(header);
        AutomationProperties.SetName(search, "Search keyboard shortcuts");
        Grid.SetRow(search, 1); layout.Children.Add(search);
        scroll.Content = rows;
        Grid.SetRow(scroll, 2); layout.Children.Add(scroll);
        Grid.SetRow(empty, 2); layout.Children.Add(empty);
        Child = layout;
        search.TextChanged += (_, _) => FilterEntries();
    }

    internal void Toggle()
    {
        if (IsVisible) { Close(); return; }
        window.StopNameSearch();
        window.CommandLine.Completions.Close();
        previousFocus = window.FocusManager?.GetFocusedElement() as Control;
        Grid.SetColumn(this, Grid.GetColumn(window.OppositePanel));
        var title = CurrentTopic();
        sections ??= catalogue.Select(topic => new KeyboardHelpSection(topic).WithFeedbackId("KeyboardHelp.section")).ToArray();
        rows.Children.Clear();
        foreach (var section in sections.OrderByDescending(section => section.Title == title))
            rows.Children.Add(section);
        search.Text = "";
        FilterEntries();
        IsVisible = true;
        search.Focus();
    }

    private string CurrentTopic()
    {
        var panel = window.ActivePanel;
        if (quickView.IsKeyboardFocusWithin) return ShortcutTopics.Reader;
        if (window.CommandLine.HasKeyboardFocus) return ShortcutTopics.Command;
        if (panel.ShowsAgentSessions) return ShortcutTopics.Sessions;
        if (panel.HasHistory) return ShortcutTopics.Git;
        if (panel.IsSearchResults) return ShortcutTopics.Search;
        return ArchivePath.IsEntry(panel.Session.DirectoryPath) ? ShortcutTopics.Archives : ShortcutTopics.Files;
    }

    private void Close()
    {
        var restore = IsKeyboardFocusWithin ? previousFocus : null;
        HideHelp();
        if (restore?.Focus() != true && window.FocusManager?.GetFocusedElement() == null)
            window.ActivePanel.FocusCurrent(scrollIntoView: false);
    }

    internal void HideHelp()
    {
        previousFocus = null;
        IsVisible = false;
    }

    internal bool RouteKey(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && (e.Key == Key.H || e.PhysicalKey == PhysicalKey.H))
        {
            if (window.BeginLaunchKey(e.Key)) Toggle();
        }
        else if (IsVisible && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) Close();
        else if (IsKeyboardFocusWithin && CommanderWindow.IsPanelSwitch(e)) window.SwitchPanel();
        else if (IsKeyboardFocusWithin)
        {
            e.Handled = Page(e);
            return true;
        }
        else return false;
        e.Handled = true;
        return true;
    }

    private bool Page(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.PageUp or Key.PageDown)) return false;
        if (e.Key == Key.PageUp) scroll.PageUp(); else scroll.PageDown();
        return true;
    }

    private void FilterEntries()
    {
        if (sections == null) return;
        var words = KeyboardHelpSection.SearchWords(search.Text ?? "");
        foreach (var section in sections) section.Filter(words);
        empty.IsVisible = sections.All(section => !section.IsVisible);
        scroll.ScrollToHome();
    }
}
