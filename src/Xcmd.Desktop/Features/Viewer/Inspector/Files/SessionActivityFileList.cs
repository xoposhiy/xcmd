// @implements agent-session-file-spending, agent-session-orientation, recognize-file-types, file-icons
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xcmd.Core.Browsing;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;
using Xcmd.Desktop.Features.Viewer.Inspector.Summary;
using Xcmd.Infrastructure.SessionInspection;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Files;

internal enum SessionFileCommand
{
    Open, LocateLeft, LocateRight
}

internal sealed class SessionActivityFileList : UserControl
{
    private const int TreeInset = 6;
    private const int Indent = 20;
    private const int IconColumnWidth = 24;
    private static readonly SessionFileKind[] FilterOrder =
        [SessionFileKind.Docs, SessionFileKind.Source, SessionFileKind.Tests, SessionFileKind.Other];
    private static readonly Geometry ExpandedTriangle = Geometry.Parse("M0,1 H8 L4,7 Z");
    private static readonly Geometry CollapsedTriangle = Geometry.Parse("M1,0 L7,4 L1,8 Z");

    private readonly SessionFileServices services;
    private FileTypes fileTypes;
    private readonly ListBox rows = new ListBox { Background = Brushes.Transparent }.WithFeedbackId("SessionActivity.fileRows");
    private readonly TextBlock empty = InspectorStyle.Text("SessionActivity.noFiles", "No recorded file reads or writes", 16, UiPalette.Secondary);
    private readonly Border errorToast = ErrorToast();
    private readonly HashSet<SessionFileKind> kinds = Enum.GetValues<SessionFileKind>().ToHashSet();
    private readonly SessionFileLines lines = new();
    private readonly CheckBox hideIgnored = HideIgnoredOption();
    private IDisposable? errorTimer;
    private (TextBlock Name, string Label)? errorFile;
    private IReadOnlyList<SessionActivityFile> files = [];
    private int numberColumnWidth;
    private bool readOrder;

    internal SessionActivityFileList(SessionFileServices services)
    {
        this.services = services;
        fileTypes = services.Types;
        hideIgnored.IsCheckedChanged += (_, _) => Refresh();
        ConfigureRows();
        var layout = InspectorStyle.Grid("SessionActivity.filesLayout", "*", "Auto,*");
        InspectorStyle.Put(layout, Filters());
        InspectorStyle.Put(layout, rows, 0, 1);
        empty.VerticalAlignment = VerticalAlignment.Top;
        InspectorStyle.Put(layout, empty, 0, 1);
        Content = layout;
    }

    private WrapPanel Filters()
    {
        var filters = new WrapPanel { Orientation = Orientation.Horizontal }.WithFeedbackId("SessionActivity.fileFilters");
        SessionActivityFileFilter.AddStyles(filters);
        foreach (var kind in FilterOrder)
            filters.Children.Add(KindFilter(kind));
        filters.Children.Add(hideIgnored);
        return filters;
    }

    private ToggleButton KindFilter(SessionFileKind kind)
    {
        var button = SessionActivityFileFilter.Create(kind);
        button.IsCheckedChanged += (_, _) =>
        {
            if (button.IsChecked == true)
                kinds.Add(kind);
            else
                kinds.Remove(kind);
            Refresh();
        };
        return button;
    }

    private static CheckBox HideIgnoredOption()
    {
        var option = new CheckBox
        {
            Content = "Hide ignored",
            FontSize = 15,
            Margin = new Thickness(8, 0, 5, 5),
            MinHeight = 28,
            IsVisible = false
        }.WithFeedbackId("SessionActivity.hideIgnored");
        ToolTip.SetTip(option, "Hide files matched by the project's current Git ignore rules");
        return option;
    }

    private void ConfigureRows()
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        rows.ItemTemplate = new FuncDataTemplate<SessionFileLine>((line, _) => line == null ? null : MakeRow(line));
        rows.SelectionChanged += (_, _) => DismissFileError();
        rows.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) == null &&
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Content is SessionFileLine { Folder: true } folder)
            {
                Toggle(folder);
                e.Handled = true;
            }
        };
        rows.AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
    }

    private static Border ErrorToast()
    {
        var error = InspectorStyle.Text("SessionActivity.fileError", "Unavailable", 13, UiPalette.Error);
        var toast = InspectorStyle.Box("SessionActivity.fileErrorToast", error, InspectorStyle.FailedCallSurface, new Thickness(6, 1));
        toast.BorderBrush = UiPalette.Error;
        toast.VerticalAlignment = VerticalAlignment.Top;
        toast.Loaded += (_, _) => toast.BringIntoView();
        return toast;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DismissFileError();
        base.OnDetachedFromVisualTree(e);
    }

    internal void SetFiles(IReadOnlyList<SessionActivityFile> value, decimal context, bool scopeChanged)
    {
        files = value;
        lines.ScopeContext = context;
        if (scopeChanged)
            lines.ForgetFolderStates();
    }

    internal void SetFileTypes(FileTypes value)
    {
        fileTypes = value;
        Refresh((rows.SelectedItem as SessionFileLine)?.Path);
    }

    internal void SetIgnored(IReadOnlySet<string> paths)
    {
        var refresh = lines.Ignored.Count > 0 || paths.Count > 0;
        lines.Ignored = paths;
        hideIgnored.IsVisible = paths.Count > 0;
        if (refresh)
            Refresh((rows.SelectedItem as SessionFileLine)?.Path);
    }

    internal void UseReadOrder(bool enabled)
    {
        readOrder = enabled;
        Refresh();
    }

    private void Refresh(string? focus = null)
    {
        DismissFileError();
        var shown = files.Where(file => kinds.Contains(file.Kind) &&
            (hideIgnored.IsChecked != true || !lines.IsIgnored(file))).ToArray();
        var visible = readOrder ? lines.ReadOrder(shown) : lines.Tree(shown).ToArray();
        if (readOrder)
            numberColumnWidth = 20 + 8 * visible.Select(line => line.Number!.Length).DefaultIfEmpty().Max();
        rows.ItemsSource = visible;
        if (focus != null && visible.FirstOrDefault(line => line.Path == focus) is { } line)
        {
            rows.SelectedItem = line;
            rows.ScrollIntoView(line);
        }
        rows.IsVisible = visible.Length > 0;
        empty.IsVisible = visible.Length == 0;
    }

    private Control MakeRow(SessionFileLine line)
    {
        if (line.Depth < 0)
            return InspectorStyle.Text("SessionActivity.fileRoot", line.Label, UiPalette.BodySize).Strong();

        var row = InspectorStyle.Grid("SessionActivity.fileRow", readOrder
            ? $"{SessionFileContextGlyph.GraphWidth},{numberColumnWidth},*" : $"{SessionFileContextGlyph.GraphWidth},*");
        var glyph = new SessionFileContextGlyph(line.Context) { Opacity = line.Open ? 0.45 : 1 }
            .WithFeedbackId("SessionActivity.fileGlyph");
        InspectorStyle.Put(row, glyph);
        var name = EntryName(line);
        if (line.Folder)
        {
            InspectorStyle.Put(row, FolderButton(line, name), 1);
            return row;
        }
        if (readOrder)
            PutReadOrderNumber(row, line);
        InspectorStyle.Put(row, FileEntry(line, name), readOrder ? 2 : 1);
        row.ContextMenu = FileMenu(line);
        return row;
    }

    private TextBlock EntryName(SessionFileLine line)
    {
        var color = line.Ignored ? UiPalette.GitIgnored : FileTypeColors.For(fileTypes, Path.GetFileName(line.Path), line.Folder);
        var name = InspectorStyle.Text("SessionActivity.fileName", line.Label, UiPalette.BodySize, color).Strong(line.Folder);
        name.TextWrapping = TextWrapping.Wrap;
        name.TextTrimming = TextTrimming.None;
        var status = line.Ignored ? "Ignored by Git" : line.Kind.ToString();
        ToolTip.SetTip(name, line.Folder ? line.Path : line.Path + "\n" + status);
        if (!line.Folder)
            AutomationProperties.SetItemStatus(name, status);
        return name;
    }

    private Grid FileEntry(SessionFileLine line, TextBlock name)
    {
        var file = InspectorStyle.Grid("SessionActivity.fileEntry", $"{IconColumnWidth},*");
        if (!readOrder)
            file.Margin = new Thickness(TreeInset + (line.Depth + 1) * Indent, 0, 0, 0);
        InspectorStyle.Put(file, EntryIcon("SessionActivity.fileIcon", line));
        var label = new WrapPanel
        {
            ItemSpacing = 8,
            Children = { name }
        }.WithFeedbackId("SessionActivity.fileLabel");
        InspectorStyle.Put(file, label, 1);
        return file;
    }

    private static void PutReadOrderNumber(Grid row, SessionFileLine line)
    {
        var number = InspectorStyle.Text("SessionActivity.fileBatchNumber", line.Number!, UiPalette.BodySize, UiPalette.Secondary);
        number.Margin = new Thickness(10, 0, 10, 0);
        number.VerticalAlignment = VerticalAlignment.Top;
        var description = line.Number!.EndsWith('?') ? "The log does not identify this API response."
            : "Files with this number were requested in the same API response.";
        ToolTip.SetTip(number, description);
        InspectorStyle.Put(row, number, 1);
    }

    private Button FolderButton(SessionFileLine line, TextBlock name)
    {
        var disclosure = new PathIcon
        {
            Data = line.Open ? ExpandedTriangle : CollapsedTriangle,
            Width = 8,
            Height = 8,
            Foreground = UiPalette.Text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        }.WithFeedbackId("SessionActivity.folderTriangle");
        var label = InspectorStyle.Grid("SessionActivity.folderLabel", $"{Indent},{IconColumnWidth},*");
        InspectorStyle.Put(label, disclosure);
        InspectorStyle.Put(label, EntryIcon("SessionActivity.folderIcon", line), 1);
        InspectorStyle.Put(label, name, 2);
        var button = InspectorStyle.Action("SessionActivity.expandFolder", line.Label, () => Toggle(line), line.Path);
        button.Classes.Add("quiet");
        button.Content = label;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.MinHeight = 28;
        button.Padding = default;
        button.Margin = new Thickness(TreeInset + line.Depth * Indent, 0, 0, 0);
        AutomationProperties.SetName(button, (line.Open ? "Collapse " : "Expand ") + line.Label);
        return button;
    }

    private Image EntryIcon([FeedbackId] string id, SessionFileLine line)
    {
        var icon = new Image
        {
            Width = 16,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            DataContext = line
        }.WithFeedbackId(id);
        AutomationProperties.SetName(icon, line.Label);
        services.Icons.BindType(icon, line.Folder ? "folder" : Path.GetFileName(line.Path), line.Folder);
        return icon;
    }

    private bool ToggleSelected()
    {
        if (rows.SelectedItem is not SessionFileLine { Folder: true } line)
            return false;
        Toggle(line);
        return true;
    }

    private void Toggle(SessionFileLine line)
    {
        lines.Toggle(line);
        Refresh(line.Path);
        rows.Focus();
    }

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is not Button)
            e.Handled = ToggleSelected();
        if (rows.SelectedItem is not SessionFileLine { Depth: >= 0, Folder: false } line)
            return;
        if (e.Key == Key.F3 && e.KeyModifiers == KeyModifiers.None)
            UseFile(line, SessionFileCommand.Open);
        else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Control)
            UseFile(line, SessionFileCommand.LocateLeft);
        else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.Control)
            UseFile(line, SessionFileCommand.LocateRight);
        else
            return;
        e.Handled = true;
    }

    private ContextMenu FileMenu(SessionFileLine line)
    {
        var menu = new ContextMenu().WithFeedbackId("SessionActivity.fileMenu");
        menu.Items.Add(FileMenuItem("SessionActivity.openFile", "Open", "F3", () => UseFile(line, SessionFileCommand.Open)));
        menu.Items.Add(FileMenuItem("SessionActivity.locateLeft", "Locate in left panel", "Ctrl+Left", () => UseFile(line, SessionFileCommand.LocateLeft)));
        menu.Items.Add(FileMenuItem("SessionActivity.locateRight", "Locate in right panel", "Ctrl+Right", () => UseFile(line, SessionFileCommand.LocateRight)));
        return menu;
    }

    private static MenuItem FileMenuItem([FeedbackId] string id, string label, string keys, Action click)
    {
        var item = new MenuItem { Header = label, InputGesture = KeyGesture.Parse(keys) }.WithFeedbackId(id);
        item.Click += (_, _) => click();
        return item;
    }

    private void UseFile(SessionFileLine line, SessionFileCommand command)
    {
        DismissFileError();
        if (SessionActivityLocalFiles.Find(services.Session, line.Path) is { } path)
            services.Use(path, command);
        else
            ShowMissingFile(line);
    }

    private void ShowMissingFile(SessionFileLine line)
    {
        if (rows.ContainerFromItem(line) is not ListBoxItem { Presenter.Child: Grid row } ||
            row.Children.OfType<Grid>().SingleOrDefault()?.Children.OfType<WrapPanel>().SingleOrDefault() is not { } label ||
            label.Children[0] is not TextBlock name)
            return;
        errorFile = (name, line.Label);
        name.Text = line.Path;
        label.Children.Add(errorToast);
        errorTimer = DispatcherTimer.RunOnce(DismissFileError, TimeSpan.FromSeconds(5));
    }

    internal void DismissFileError()
    {
        errorTimer?.Dispose();
        errorTimer = null;
        if (errorFile is not { } file)
            return;
        errorFile = null;
        file.Name.Text = file.Label;
        if (errorToast.Parent is WrapPanel label)
            label.Children.Remove(errorToast);
    }
}
