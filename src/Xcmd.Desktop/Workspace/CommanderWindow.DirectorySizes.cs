// @implements measure-folders, register-shortcuts
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private readonly DirectorySizeMeasurement directorySizes;
    public bool IsCalculatingDirectorySizes => directorySizes.IsRunning;

    private void RegisterSizeCommands()
    {
        commands.Bind(PanelShortcuts.MeasureAll, ShortcutCategory.Selection, "Measure all folders in the panel", () => Execute(() => directorySizes.ToggleAllAsync(ActivePanel)),
            new()
            {
                Menu = new("View", 3, "Calculate folder sizes")
            });
        commands.Bind(PanelShortcuts.MeasureFolder, ShortcutCategory.Selection, "Measure the selected folder", () =>
        {
            var panel = ActivePanel;
            if (!directorySizes.IsRunning && panel.Current is { } row)
                Execute(() => directorySizes.MeasureAsync(panel, [row.Entry]));
        }, new()
        {
            Once = true,
            When = () => ActivePanel.Current is { Entry: { IsDirectory: true, IsParent: false } }
        });
    }
}
