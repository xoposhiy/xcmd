// @implements shared-controls
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Xcmd.Core.Browsing;

namespace Xcmd.Desktop.Shared.Ui;

internal sealed record SearchTableColumn<T>(string Header, GridLength Width, double MinimumWidth, Func<T?, Control> Cell,
    HorizontalAlignment Alignment = HorizontalAlignment.Left) where T : class;

internal static class SearchTables
{
    public static TableViewColumn Column<T>(SearchTableColumn<T> column) where T : class => new()
    {
        Header = column.Header,
        Width = column.Width,
        MinWidth = column.MinimumWidth,
        HorizontalContentAlignment = column.Alignment,
        CellTemplate = new FuncDataTemplate<T>((item, _) => column.Cell(item))
    };

    public static void Configure(TableView table)
    {
        Avalonia.Automation.AutomationProperties.SetAutomationId(table, "search." + table.Name);
        table.SelectionMode = SelectionMode.Single;
        table.IsTextSearchEnabled = false;
        table.AutoScrollToSelectedItem = false;
        table.Focusable = true;
        UiLayout.Table(table);
    }

    public static TextBlock Text(string? value, string? name = null) => new TextBlock()
    {
        Name = name,
        Text = value,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = Avalonia.Media.TextTrimming.LeadingCharacterEllipsis
    }.WithFeedbackId("SearchTables.Text");

    public static ColumnState[] Capture(TableView table) => table.Columns.Select(column => new ColumnState(column.Width.Value, column.Width.IsStar)).ToArray();

    public static void Restore(TableView table, ColumnState[]? saved)
    {
        if (saved == null || saved.Length != table.Columns.Count)
            return;
        for (var index = 0; index < saved.Length; index++)
            table.Columns[index].Width = new GridLength(saved[index].Width, saved[index].Star ? GridUnitType.Star : GridUnitType.Pixel);
    }
}
