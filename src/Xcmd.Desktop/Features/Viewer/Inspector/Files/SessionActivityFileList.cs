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
    private static readonly IComparer<string> NameOrder = Comparer<string>.Create(PanelRules.NaturalCompare);
    private static readonly Geometry ExpandedTriangle = Geometry.Parse("M0,1 H8 L4,7 Z");
    private static readonly Geometry CollapsedTriangle = Geometry.Parse("M1,0 L7,4 L1,8 Z");

    private sealed record FileLine(string Path, string Label, string? Number, SessionContextByAction Context,
        int Depth, bool Folder = false, bool Open = false, SessionFileKind Kind = SessionFileKind.Other, bool Ignored = false);
    private readonly AgentSession session;
    private readonly Action<string, SessionFileCommand> useFile;
    private readonly FileIconCache icons;
    private FileTypes fileTypes;
    private readonly ListBox rows = new ListBox { Background = Brushes.Transparent }.WithFeedbackId("SessionActivity.fileRows");
    private readonly TextBlock empty = InspectorStyle.Text("SessionActivity.noFiles", "No recorded file reads or writes", 16, UiPalette.Secondary);
    private readonly Border errorToast;
    private readonly HashSet<SessionFileKind> kinds = Enum.GetValues<SessionFileKind>().ToHashSet();
    private readonly Dictionary<string, bool> folderStates = [];
    private readonly CheckBox hideIgnored;
    private IDisposable? errorTimer;
    private (TextBlock Name, string Label)? errorFile;
    private IReadOnlySet<string> ignored = new HashSet<string>();
    private IReadOnlyList<SessionActivityFile> files = [];
    private decimal scopeContext;
    private int numberColumnWidth;
    private bool readOrder;

    internal SessionActivityFileList(AgentSession session, Action<string, SessionFileCommand> useFile, FileTypes fileTypes, FileIconCache icons)
    {
        this.session = session;
        this.useFile = useFile;
        this.fileTypes = fileTypes;
        this.icons = icons;
        var layout = InspectorStyle.Grid("SessionActivity.filesLayout", "*", "Auto,*");
        var filters = new WrapPanel { Orientation = Orientation.Horizontal }.WithFeedbackId("SessionActivity.fileFilters");
        SessionActivityFileFilter.AddStyles(filters);
        foreach (var kind in FilterOrder)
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
            filters.Children.Add(button);
        }
        hideIgnored = new CheckBox
        {
            Content = "Hide ignored",
            FontSize = 15,
            Margin = new Thickness(8, 0, 5, 5),
            MinHeight = 28,
            IsVisible = false
        }.WithFeedbackId("SessionActivity.hideIgnored");
        ToolTip.SetTip(hideIgnored, "Hide files matched by the project's current Git ignore rules");
        hideIgnored.IsCheckedChanged += (_, _) => Refresh();
        filters.Children.Add(hideIgnored);
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        rows.ItemTemplate = new FuncDataTemplate<FileLine>((line, _) => line == null ? null : MakeRow(line));
        rows.SelectionChanged += (_, _) => DismissFileError();
        rows.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) == null &&
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Content is FileLine { Folder: true } folder)
            {
                Toggle(folder);
                e.Handled = true;
            }
        };
        rows.AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        InspectorStyle.Put(layout, filters);
        InspectorStyle.Put(layout, rows, 0, 1);
        empty.VerticalAlignment = VerticalAlignment.Top;
        InspectorStyle.Put(layout, empty, 0, 1);
        var error = InspectorStyle.Text("SessionActivity.fileError", "Unavailable", 13, UiPalette.Error);
        errorToast = InspectorStyle.Box("SessionActivity.fileErrorToast", error, InspectorStyle.FailedCallSurface, new Thickness(6, 1));
        errorToast.BorderBrush = UiPalette.Error;
        errorToast.VerticalAlignment = VerticalAlignment.Top;
        errorToast.Loaded += (_, _) => errorToast.BringIntoView();
        Content = layout;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DismissFileError();
        base.OnDetachedFromVisualTree(e);
    }

    internal void SetFiles(IReadOnlyList<SessionActivityFile> value, decimal context, bool scopeChanged)
    {
        files = value;
        scopeContext = context;
        if (scopeChanged)
            folderStates.Clear();
    }

    internal void SetFileTypes(FileTypes value)
    {
        fileTypes = value;
        Refresh((rows.SelectedItem as FileLine)?.Path);
    }

    internal void SetIgnored(IReadOnlySet<string> paths)
    {
        var refresh = ignored.Count > 0 || paths.Count > 0;
        ignored = paths;
        hideIgnored.IsVisible = paths.Count > 0;
        if (refresh)
            Refresh((rows.SelectedItem as FileLine)?.Path);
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
            (hideIgnored.IsChecked != true || !IsIgnored(file))).ToArray();
        var visible = readOrder ? ReadOrder(shown) : Tree(shown).ToArray();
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

    private FileLine[] ReadOrder(IEnumerable<SessionActivityFile> shown) => shown
        .OrderByDescending(file => file.WasRead).ThenBy(file => file.ActivityOrder).Select(file => File(file, file.Path, 0)).ToArray();

    private IEnumerable<FileLine> Tree(IEnumerable<SessionActivityFile> shown)
    {
        foreach (var group in shown.GroupBy(file => file.External).OrderBy(group => group.Key))
        {
            var root = group.Key ? "external" : "repo";
            var members = group.ToArray();
            var read = members.Count(file => file.WasRead);
            var written = members.Count(file => file.Writes > 0);
            yield return new(root, $"{root}  ·  {FileCount(read)} read · {FileCount(written)} written", null, default, -1);
            foreach (var row in Children(root, members, 0, 0))
                yield return row;
        }
    }

    private IEnumerable<FileLine> Children(string root, IReadOnlyList<SessionActivityFile> filesAtLevel, int offset, int depth)
    {
        var groups = filesAtLevel.GroupBy(file => Segment(file.Path, offset))
            .OrderByDescending(group => group.Key.EndsWith('/'))
            .ThenBy(group => group.Key.TrimEnd('/'), NameOrder);
        foreach (var group in groups)
        {
            var label = group.Key;
            var children = group.ToArray();
            var next = offset + label.Length;
            if (children.Length == 1 && next == children[0].Path.Length)
            {
                yield return File(children[0], label, depth);
                continue;
            }

            while (children.All(file => file.Path.Length > next) &&
                SameFolder(children, next) is { } segment)
            {
                label += segment;
                next += segment.Length;
            }

            var path = root + "/" + children[0].Path[..next];
            var context = Sum(children);
            var open = folderStates.GetValueOrDefault(path, SessionActivityFiles.OpenFolderByDefault(context.Read, scopeContext));
            var name = label == "/" ? label : label.TrimEnd('/');
            yield return new(path, name, null, context, depth, Folder: true, Open: open);
            if (open)
                foreach (var row in Children(root, children, next, depth + 1))
                    yield return row;
        }
    }

    private static string? SameFolder(IEnumerable<SessionActivityFile> children, int offset)
    {
        var shared = children.Select(file => Segment(file.Path, offset)).Distinct().Take(2).ToArray();
        return shared.Length == 1 && shared[0].EndsWith('/') ? shared[0] : null;
    }

    private static string Segment(string path, int offset)
    {
        var slash = path.IndexOf('/', offset);
        return slash < 0 ? path[offset..] : path[offset..(slash + 1)];
    }

    private static SessionContextByAction Sum(IEnumerable<SessionActivityFile> set) =>
        set.Aggregate(default(SessionContextByAction), (sum, file) => sum + file.Context);

    private bool IsIgnored(SessionActivityFile file) => !file.External && ignored.Contains(file.Path);

    private FileLine File(SessionActivityFile file, string label, int depth) =>
        new(file.Path, label, file.ToolBatchNumber, file.Context, depth,
            Kind: file.Kind, Ignored: IsIgnored(file));

    private Control MakeRow(FileLine line)
    {
        if (line.Depth < 0)
            return InspectorStyle.Text("SessionActivity.fileRoot", line.Label, UiPalette.BodySize, strong: true);

        var row = InspectorStyle.Grid("SessionActivity.fileRow", readOrder
            ? $"{SessionFileContextGlyph.GraphWidth},{numberColumnWidth},*" : $"{SessionFileContextGlyph.GraphWidth},*");
        var glyph = new SessionFileContextGlyph(line.Context) { Opacity = line.Open ? 0.45 : 1 }
            .WithFeedbackId("SessionActivity.fileGlyph");
        InspectorStyle.Put(row, glyph);
        var color = line.Ignored ? UiPalette.GitIgnored : FileTypeColors.For(fileTypes, Path.GetFileName(line.Path), line.Folder);
        var name = InspectorStyle.Text("SessionActivity.fileName", line.Label, UiPalette.BodySize, color, strong: line.Folder);
        name.TextWrapping = TextWrapping.Wrap;
        name.TextTrimming = TextTrimming.None;
        var status = line.Ignored ? "Ignored by Git" : line.Kind.ToString();
        ToolTip.SetTip(name, line.Folder ? line.Path : line.Path + "\n" + status);
        if (!line.Folder)
            AutomationProperties.SetItemStatus(name, status);
        if (line.Folder)
            InspectorStyle.Put(row, FolderButton(line, name), 1);
        else
        {
            if (readOrder)
                PutReadOrderNumber(row, line);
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
            InspectorStyle.Put(row, file, readOrder ? 2 : 1);
            row.ContextMenu = FileMenu(line);
        }
        return row;
    }

    private static string FileCount(int count) => $"{count:N0} {(count == 1 ? "file" : "files")}";

    private static void PutReadOrderNumber(Grid row, FileLine line)
    {
        var number = InspectorStyle.Text("SessionActivity.fileBatchNumber", line.Number!, UiPalette.BodySize, UiPalette.Secondary);
        number.Margin = new Thickness(10, 0, 10, 0);
        number.VerticalAlignment = VerticalAlignment.Top;
        var description = line.Number!.EndsWith('?') ? "The log does not identify this API response."
            : "Files with this number were requested in the same API response.";
        ToolTip.SetTip(number, description);
        InspectorStyle.Put(row, number, 1);
    }

    private Button FolderButton(FileLine line, TextBlock name)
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

    private Image EntryIcon([FeedbackId] string id, FileLine line)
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
        icons.BindType(icon, line.Folder ? "folder" : Path.GetFileName(line.Path), line.Folder);
        return icon;
    }

    private bool ToggleSelected()
    {
        if (rows.SelectedItem is not FileLine { Folder: true } line)
            return false;
        Toggle(line);
        return true;
    }

    private void Toggle(FileLine line)
    {
        folderStates[line.Path] = !line.Open;
        Refresh(line.Path);
        rows.Focus();
    }

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is not Button)
            e.Handled = ToggleSelected();
        if (rows.SelectedItem is not FileLine { Depth: >= 0, Folder: false } line)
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

    private ContextMenu FileMenu(FileLine line)
    {
        var menu = new ContextMenu().WithFeedbackId("SessionActivity.fileMenu");
        menu.Items.Add(FileMenuItem("SessionActivity.openFile", "Open", "F3", line, SessionFileCommand.Open));
        menu.Items.Add(FileMenuItem("SessionActivity.locateLeft", "Locate in left panel", "Ctrl+Left", line, SessionFileCommand.LocateLeft));
        menu.Items.Add(FileMenuItem("SessionActivity.locateRight", "Locate in right panel", "Ctrl+Right", line, SessionFileCommand.LocateRight));
        return menu;
    }

    private MenuItem FileMenuItem([FeedbackId] string id, string label, string keys, FileLine line, SessionFileCommand command)
    {
        var item = new MenuItem { Header = label, InputGesture = KeyGesture.Parse(keys) }.WithFeedbackId(id);
        item.Click += (_, _) => UseFile(line, command);
        return item;
    }

    private void UseFile(FileLine line, SessionFileCommand command)
    {
        DismissFileError();
        var path = SessionActivityLocalFiles.Find(session, line.Path);
        if (path == null)
        {
            if (rows.ContainerFromItem(line) is ListBoxItem { Presenter.Child: Grid row } &&
                row.Children.OfType<Grid>().SingleOrDefault()?.Children.OfType<WrapPanel>().SingleOrDefault() is { } label &&
                label.Children[0] is TextBlock name)
            {
                errorFile = (name, line.Label);
                name.Text = line.Path;
                label.Children.Add(errorToast);
                errorTimer = DispatcherTimer.RunOnce(DismissFileError, TimeSpan.FromSeconds(5));
            }
            return;
        }

        useFile(path, command);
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
