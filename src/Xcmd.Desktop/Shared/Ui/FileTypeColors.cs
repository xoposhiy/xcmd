// @implements recognize-file-types
using Avalonia.Media;
using Xcmd.Core.Browsing;

namespace Xcmd.Desktop.Shared.Ui;

internal static class FileTypeColors
{
    internal static IBrush For(FileTypes types, string name, bool directory = false) =>
        types.Match(name, directory) is { } rule ? Brush.Parse(rule.Color) : Brushes.White;
}
