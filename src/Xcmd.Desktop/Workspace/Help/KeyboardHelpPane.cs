// @implements discover-shortcuts
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Sources;

namespace Xcmd.Desktop.Workspace.Help;

internal sealed class KeyboardHelpPane : Border
{
    private readonly IPanelSourcePanels panels;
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

    public KeyboardHelpPane(IPanelSourcePanels panels, ShortcutTopic[] catalogue)
    {
        this.panels = panels;
        this.catalogue = catalogue;
        Name = "KeyboardHelp";
        IsVisible = false;
        Background = UiPalette.Surface;
        BorderBrush = UiPalette.Divider;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(14, 10);
        Child = BuildLayout();
        search.TextChanged += (_, _) => FilterEntries();
    }

    private Grid BuildLayout()
    {
        var layout = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 8 }.WithFeedbackId("KeyboardHelp.layout");
        layout.Children.Add(BuildHeader());
        AutomationProperties.SetName(search, "Search keyboard shortcuts");
        Grid.SetRow(search, 1);
        layout.Children.Add(search);
        scroll.Content = rows;
        Grid.SetRow(scroll, 2);
        layout.Children.Add(scroll);
        Grid.SetRow(empty, 2);
        layout.Children.Add(empty);
        return layout;
    }

    private Grid BuildHeader()
    {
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
        Grid.SetColumn(dismiss, 1);
        header.Children.Add(dismiss);
        return header;
    }

    internal void Toggle(CommandLineView commandLine, Control quickView, Action stopSearch)
    {
        if (IsVisible)
        {
            Close();
            return;
        }
        stopSearch();
        commandLine.Completions.Close();
        previousFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        Grid.SetColumn(this, Grid.GetColumn(panels.Other(panels.Active)));
        var title = CurrentTopic(commandLine, quickView);
        sections ??= catalogue.Select(topic => new KeyboardHelpSection(topic).WithFeedbackId("KeyboardHelp.section")).ToArray();
        rows.Children.Clear();
        foreach (var section in sections.OrderByDescending(section => section.Title == title))
            rows.Children.Add(section);
        search.Text = "";
        FilterEntries();
        IsVisible = true;
        search.Focus();
    }

    private string CurrentTopic(CommandLineView commandLine, Control quickView)
    {
        var panel = panels.Active;
        if (quickView.IsKeyboardFocusWithin)
            return ShortcutCategory.Reader;
        if (commandLine.HasKeyboardFocus)
            return ShortcutCategory.Command;
        if (panel.ShowsAgentSkills)
            return ShortcutCategory.Skills;
        if (panel.ShowsAgentSessions)
            return ShortcutCategory.Sessions;
        if (panel.HasHistory)
            return ShortcutCategory.Git;
        if (panel.IsSearchResults)
            return ShortcutCategory.Search;
        return ArchivePath.IsEntry(panel.Session.DirectoryPath) ? ShortcutCategory.Archives : ShortcutCategory.Files;
    }

    private void Close()
    {
        var restore = IsKeyboardFocusWithin ? previousFocus : null;
        HideHelp();
        if (restore?.Focus() != true && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() == null)
            panels.Active.FocusCurrent(scrollIntoView: false);
    }

    internal void HideHelp()
    {
        previousFocus = null;
        IsVisible = false;
    }

    internal static readonly Shortcut Dismiss = new("Escape");

    internal bool RouteKey(KeyEventArgs e, Action switchPanel)
    {
        if (IsVisible && Dismiss.Matches(e))
            Close();
        else if (IsKeyboardFocusWithin && PanelShortcuts.SwitchKey.Matches(e))
            switchPanel();
        else if (IsKeyboardFocusWithin)
        {
            e.Handled = Page(e);
            return true;
        }
        else
            return false;
        e.Handled = true;
        return true;
    }

    private bool Page(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.PageUp or Key.PageDown))
            return false;
        if (e.Key == Key.PageUp)
            scroll.PageUp();
        else
            scroll.PageDown();
        return true;
    }

    private void FilterEntries()
    {
        if (sections == null)
            return;
        var words = KeyboardHelpSection.SearchWords(search.Text ?? "");
        foreach (var section in sections)
            section.Filter(words);
        empty.IsVisible = sections.All(section => !section.IsVisible);
        scroll.ScrollToHome();
    }
}
