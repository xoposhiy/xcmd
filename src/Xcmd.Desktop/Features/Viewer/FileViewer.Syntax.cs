// @implements highlight-source, read-working-file-diff
using Avalonia.Controls;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Viewer.Structured;
using Xcmd.Infrastructure.Syntax;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{

    private readonly Dictionary<string, MenuItem> syntaxItems = new(StringComparer.Ordinal);
    public override string SyntaxStatus => TextContent.Syntax?.Notice ?? TextContent.Syntax?.Language?.Name ?? "Plain text";

    private MenuItem BuildSyntaxMenu()
    {
        AddSyntaxChoice("auto", "Automatic");
        AddSyntaxChoice("plain", "Plain text");
        foreach (var language in SyntaxHighlighter.Languages)
            AddSyntaxChoice(language.Id, language.Name);
        return new MenuItem { Header = "Syntax language", ItemsSource = syntaxItems.Values }.WithFeedbackId("FileViewerWindow.Syntax.languages");
    }

    private void AddSyntaxChoice(string id, string name)
    {
        var item = MenuCommand(name, "viewer.syntax." + id, () =>
        {
            syntaxLanguage = id == "auto" ? null : id;
            Run(async token => { await HighlightPageAsync(token); UpdateReadingPosition(); });
            TextContent.Focus();
        });
        item.ToggleType = MenuItemToggleType.Radio;
        item.GroupName = "syntax";
        syntaxItems.Add(id, item);
    }

    private void ConfigureTextContextMenu()
    {
        TextContent.ContextMenu = new ContextMenu
        {
            ItemsSource = new[]
            {
                MenuCommand("Copy selection", "viewer.context-copy", structuredReader.Copy, StructuredJsonReader.CopyKey.Gesture),
                MenuCommand("Select all", "viewer.context-select-all", structuredReader.SelectAll, StructuredJsonReader.SelectAllKey.Gesture),
            }
        }.WithFeedbackId("FileViewerWindow.Syntax.context");
        TextContent.ContextFlyout = null;
    }

    private void UpdateSyntaxControls()
    {
        var enabled = Mode == FileViewMode.Text && slice != null && !IsArchiveReport;
        foreach (var pair in syntaxItems)
        {
            pair.Value.IsEnabled = enabled;
            pair.Value.IsChecked = pair.Key == (syntaxLanguage ?? "auto");
        }
    }

    private protected override async Task HighlightPageAsync(CancellationToken token)
    {
        if (diff is { } display)
        {
            await display.HighlightAsync(highlighter, CurrentPath, syntaxLanguage, token);
            TextContent.SetSyntax(display.SyntaxPage(diffPageStart, diffPageLength));
            return;
        }
        TextContent.SetSyntax(null);
        if (Mode != FileViewMode.Text || slice == null || IsArchiveReport)
            return;
        SyntaxDocument syntax;
        try
        {
            syntax = await highlighter.ReadAsync(new SyntaxReadRequest
            {
                Files = files,
                Path = CurrentPath,
                Page = slice,
                Encoding = CurrentEncoding(),
                LanguageId = syntaxLanguage,
                CancellationToken = token
            });
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            syntax = new(TextContent.Text ?? "", null, [], "Plain text: syntax context could not be read");
        }
        token.ThrowIfCancellationRequested();
        TextContent.SetSyntax(syntax);
    }
}
