// @implements restore-workspace, release-handoff, recognize-file-types, recent-locations, favorite-locations, reader-themes
using System.Text.Json;
using Xcmd.Core.Lifecycle;
using Xcmd.Infrastructure.Lifecycle;
using Xcmd.Infrastructure.Reader;

namespace Xcmd.Desktop.Workspace.Lifecycle;

public sealed partial class WorkspaceLifecycle
{
    public async Task InitializeAsync(string[] directories, bool requireSavedSession = false, string? handoffPath = null)
    {
        window.FileTypeSettingsPath = Path.Combine(Path.GetDirectoryName(store.Path)!, "file-types.json");
        await window.ReloadFileTypesAsync();
        var state = await ReadStateAsync(requireSavedSession);
        if (state == null && requireSavedSession)
            throw new InvalidDataException("The restart session is missing.");
        await RestoreWorkspaceAsync(state, directories);
        window.Closing += OnClosing;
        window.Closed += OnClosed;
        await SaveAsync();
        if (handoffPath != null)
            await RestoreHandoffAsync(handoffPath);
        if (requireSavedSession && window.UpdateMessage.Length == 0)
            window.ShowUpdatedMessage();
        if (!requireSavedSession)
            StartMonitoring();
        Initialized?.Invoke();
    }

    private async Task<WorkspaceState?> ReadStateAsync(bool requireSavedSession)
    {
        try
        {
            return await store.ReadAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            if (requireSavedSession)
                throw;
            window.SetUpdateMessage("The saved session could not be restored. Starting a new session.");
            window.Trace.Add(error.ToString());
            return null;
        }
    }

    private async Task RestoreWorkspaceAsync(WorkspaceState? state, string[] directories)
    {
        if (state != null && directories.Length == 0)
            await window.RestoreWorkspaceAsync(state);
        else
        {
            var left = directories.ElementAtOrDefault(0) ?? Environment.CurrentDirectory;
            await window.InitializeAsync(left, directories.ElementAtOrDefault(1) ?? left);
            if (state != null)
            {
                window.Favorites.Restore(state.Favorites ?? []);
                window.CommandLine.Restore(state.CommandLine);
                window.RestoreViewerTheme(state.ViewerThemeId);
                window.FileSearch.Restore(state.FileSearch);
            }
        }
    }

    private async Task RestoreHandoffAsync(string handoffPath)
    {
        if (ViewerHandoffStore.ForRestart(handoffPath, store.Path) is { } snapshot)
        {
            await window.PrepareViewersAsync(await snapshot.ReadAsync());
            restoredInspectors = await snapshot.ReadInspectorsAsync();
        }
    }

    internal void CompleteRestart(string handoffPath)
    {
        restoredViewers = ViewerHandoffStore.ForRestart(handoffPath, store.Path);
        window.ShowRestoredViewers();
        window.RestoreInspectors(restoredInspectors);
        restoredInspectors = [];
        StartMonitoring();
    }
}
