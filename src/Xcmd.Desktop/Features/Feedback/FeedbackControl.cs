// @implements report-control, feedback-identity
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Xcmd.Core.Browsing;

namespace Xcmd.Desktop.Features.Feedback;

internal static class FeedbackControl
{
    public static Control? FindTarget(Control? source)
    {
        var ancestors = source?.GetSelfAndVisualAncestors().OfType<Control>().ToArray() ?? [];
        var inPopup = ancestors.Any(control => control is OverlayPopupHost);
        return ancestors.FirstOrDefault(control => control is MenuItem or Button or TextBox or ComboBox || inPopup && control is ListBoxItem) ??
            ancestors.FirstOrDefault(control => control.GetValue(FeedbackTarget.IdProperty) != null || control is TableViewRow or TableViewColumnHeader) ??
            ancestors.FirstOrDefault(control => control is TextBlock { Text.Length: > 0 } || !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(control))) ?? source;
    }

    public static FeedbackInteraction Describe(Control control)
    {
        var id = FeedbackTarget.Id(control);
        var name = control switch
        {
            MenuItem menu => menu.Header?.ToString()?.Replace("_", "", StringComparison.Ordinal) ?? id,
            ListBoxItem { Content: string text } => text,
            Button { Content: AccessText text } => text.Text?.Replace("_", "", StringComparison.Ordinal) ?? id,
            Button { Content: Control } button => AutomationProperties.GetName(button) ?? id,
            Button button => button.Content?.ToString() ?? id,
            TextBlock text => text.Text ?? id,
            TableViewRow { DataContext: IFeedbackRow row } => "File row: " + row.Name,
            TableViewRow { DataContext: FileSearchResult result } => "Search result: " + result.RelativePath,
            TableViewRow { DataContext: DeferredSearchLocation location } => location.Reason + ": " + ArchivePath.Display(location.Path),
            TableViewRow { DataContext: SearchFailure failure } => failure.Reason + ": " + ArchivePath.Display(failure.Path),
            _ => AutomationProperties.GetName(control) ?? id
        };
        return new(id, name);
    }
}

internal sealed record FeedbackInteraction(string ElementId, string ElementName);
