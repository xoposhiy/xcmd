// @implements workspace-storage, favorite-locations, reader-themes
using Avalonia.Controls;
using Xcmd.Core.Lifecycle;

namespace Xcmd.Desktop.Workspace.Lifecycle;

public sealed partial class WorkspaceLifecycle
{
    public async Task SaveAsync(WorkspaceState? captured = null)
    {
        await saving.WaitAsync();
        try
        {
            var state = captured ?? window.CaptureWorkspace();
            await store.SaveAsync(state);
        }
        finally { saving.Release(); }
    }

    private Task OnFavoritesChanged() => PendingWork = SaveFavoritesAsync();
    private Task OnViewerThemeChanged() => PendingWork = SavePreferenceAsync("Could not save the viewer theme. Keep the application open and try again.");

    private Task SaveFavoritesAsync() => SavePreferenceAsync("Could not save favorites. Keep the application open and try again.");

    private async Task SavePreferenceAsync(string message)
    {
        try
        {
            await SaveAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            window.SetUpdateMessage(message);
            window.Trace.Add(error.ToString());
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (allowClose)
            return;
        e.Cancel = true;
        closeRequested = true;
        window.SetUpdateMessage("Saving session before closing…");
    }

    private async Task SaveAndCloseAsync()
    {
        try
        {
            await SaveAsync();
            allowClose = true;
            window.Close();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            closeRequested = false;
            window.SetUpdateMessage("Could not save the session. The application remains open.");
            window.Trace.Add(error.ToString());
        }
    }
}
