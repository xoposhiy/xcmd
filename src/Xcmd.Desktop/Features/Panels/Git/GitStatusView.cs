// @implements see-repository-state, inspect-ci-status, browse-history, delegate-commit, sync-repository
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Repository;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Panels.Git;

public sealed class GitStatusView : Border
{
    private readonly IGitStatusReader reader;
    private readonly GitWorkflowIndicator workflows;
    private readonly List<GitStatus> snapshots = [];
    private readonly TextBlock branch = new TextBlock() { MaxWidth = 150, LineHeight = 18, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontFamily = new FontFamily("Consolas"), FontSize = UiPalette.BodySize, FontWeight = FontWeight.SemiBold, Foreground = UiPalette.Focus, TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("GitStatusView.branch");
    private readonly TextBlock state = new TextBlock() { LineHeight = 18, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontFamily = new FontFamily("Consolas"), FontSize = UiPalette.BodySize, FontWeight = FontWeight.SemiBold, Foreground = UiPalette.Secondary, TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("GitStatusView.state");
    private readonly PathIcon remote = new PathIcon()
    {
        Width = 14,
        Height = 14,
        Margin = new Thickness(0, 0, 6, 0),
        Foreground = UiPalette.Secondary,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        IsVisible = false,
        Data = Geometry.Parse("M 5,15 C 0,15 0,8 4,8 C 4,1 14,0 16,7 C 22,5 25,15 18,15 Z")
    }.WithFeedbackId("GitStatusView.remote");
    private string statusText = "";
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private CancellationTokenSource? request;
    private string directory = "";
    private string actionDirectory = "";
    private string? actionRoot;
    private readonly PathIcon arrow = new PathIcon() { Data = Geometry.Parse("M 0,0 L 8,0 L 4,4 Z"), Width = 8, Height = 4, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), Foreground = UiPalette.Secondary, IsVisible = false }.WithFeedbackId("GitStatusView.arrow");
    public Button ActionsButton
    {
        get;
    } = new Button()
    {
        Height = 24,
        MinHeight = 0,
        MinWidth = 0,
        Padding = new Thickness(6, 0),
        BorderThickness = new Thickness(0),
        Background = UiPalette.Raised,
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        IsEnabled = false,
        IsVisible = false
    }.WithFeedbackId("GitStatusView.ActionsButton");
    public ContextMenu Actions { get; } = new ContextMenu() { Placement = PlacementMode.Bottom }.WithFeedbackId("GitStatusView.Actions");
    public bool IsMenuOpen => Actions.IsOpen;
    internal bool HasActionFocus => ActionsButton.IsKeyboardFocusWithin || workflows.IsKeyboardFocusWithin;
    public MenuItem CommitCommand { get; } = new MenuItem() { Header = "_Commit repository with Claude Code…" }.WithFeedbackId("GitStatusView.CommitCommand");
    public MenuItem LogCommand { get; } = new MenuItem() { Header = "_Log of current folder" }.WithFeedbackId("GitStatusView.LogCommand");
    private readonly MenuItem branches = new MenuItem { Header = "_Other branches…" }.WithFeedbackId("GitStatusView.Branches");
    private readonly MenuItem push = new MenuItem { Header = "P_ush" }.WithFeedbackId("GitStatusView.Push");
    private readonly MenuItem pull = new MenuItem { Header = "_Pull (fast-forward only)" }.WithFeedbackId("GitStatusView.Pull");
    private readonly MenuItem pullRebase = new MenuItem { Header = "Pull with _rebase" }.WithFeedbackId("GitStatusView.PullRebase");
    private readonly MenuItem pullMerge = new MenuItem { Header = "Pull with _merge" }.WithFeedbackId("GitStatusView.PullMerge");
    public event Action? LogRequested;
    public event Action<string>? BranchesRequested;
    public event Action<string, string>? SwitchBranchRequested;
    public event Action<string>? CommitRequested;
    public event Action<string, GitRemoteCommand>? RemoteCommandRequested;
    public event Action<ExternalLaunch>? WorkflowRunRequested;
    public event Action? StatusChanged;
    public Task PendingWork { get; private set; } = Task.CompletedTask;
    public Task DirectoryReady { get; private set; } = Task.CompletedTask;
    public GitStatus? Status
    {
        get; private set;
    }
    public GitStatus[] ChildRepositories { get; private set; } = [];
    public string Summary => branch.Text + statusText;

    public GitStatusView(string id, IGitStatusReader? reader = null, WorkflowStatusCache? workflowCache = null)
    {
        workflows = new GitWorkflowIndicator(workflowCache).WithFeedbackId("GitStatusView.workflows");
        this.reader = reader ?? new GitStatusReader();
        Name = id + "Git";
        SetAutomationIds(id);
        workflows.Click += (_, _) =>
        {
            if (DirectoryReady.IsCompletedSuccessfully && workflows.RunUrl is { } url && Status?.Root is { } root)
                WorkflowRunRequested?.Invoke(LaunchPlans.OpenUrl(url, root));
        };
        ToolTip.SetTip(remote, "Repository has a remote");
        AutomationProperties.SetName(remote, "Repository has a remote");
        Height = 24;
        MaxWidth = 300;
        ClipToBounds = true;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        IsVisible = false;
        ActionsButton.Content = BuildButtonContent();
        Child = BuildIndicators();
        ActionsButton.Name = id + "GitActions";
        CommitCommand.Name = id + "GitCommit";
        ToolTip.SetTip(CommitCommand, "Open Claude Code to commit all changes in this repository.");
        BuildActionsMenu();
        ActionsButton.Click += (_, _) => { if (Status != null) Actions.Open(ActionsButton); };
        timer.Tick += (_, _) => Refresh();
        AttachedToVisualTree += (_, _) => { timer.Start(); Refresh(); };
        DetachedFromVisualTree += (_, _) => { timer.Stop(); request?.Cancel(); };
    }

    private void SetAutomationIds(string id)
    {
        AutomationProperties.SetAutomationId(this, id + ".git");
        AutomationProperties.SetAutomationId(branch, id + ".git.branch");
        AutomationProperties.SetAutomationId(state, id + ".git.status");
        AutomationProperties.SetAutomationId(remote, id + ".git.remote");
        AutomationProperties.SetAutomationId(arrow, id + ".git.arrow");
        AutomationProperties.SetAutomationId(workflows, id + ".git.workflows");
        AutomationProperties.SetAutomationId(ActionsButton, id + ".git.actions");
        AutomationProperties.SetAutomationId(CommitCommand, id + ".git.commit");
    }

    private Grid BuildButtonContent()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }.WithFeedbackId("GitStatusView.grid");
        grid.Children.Add(remote);
        Grid.SetColumn(branch, 1);
        grid.Children.Add(branch);
        Grid.SetColumn(state, 2);
        grid.Children.Add(state);
        Grid.SetColumn(arrow, 3);
        grid.Children.Add(arrow);
        return grid;
    }

    private Grid BuildIndicators()
    {
        var indicators = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left }.WithFeedbackId("GitStatusView.indicators");
        indicators.Children.Add(ActionsButton);
        Grid.SetColumn(workflows, 1);
        indicators.Children.Add(workflows);
        return indicators;
    }

    private void BuildActionsMenu()
    {
        var recent = Enumerable.Range(0, GitBranches.RecentBranchLimit).Select(_ => GitBranchMenu.Create(name =>
        {
            if (actionRoot != null && Status?.Root == actionRoot)
                SwitchBranchRequested?.Invoke(actionRoot, name);
        })).ToArray();
        var separator = new Separator().WithFeedbackId("GitStatusView.branchSeparator");
        Control[] menuItems = [LogCommand, CommitCommand, push, pull, pullRebase, pullMerge, separator, .. recent, branches];
        Actions.ItemsSource = menuItems;
        branches.Click += (_, _) =>
        {
            if (actionRoot != null && Status?.Root == actionRoot)
                BranchesRequested?.Invoke(actionRoot);
        };
        BindRemoteCommands();
        LogCommand.Click += (_, _) => LogRequested?.Invoke();
        Actions.Opened += (_, _) =>
        {
            actionDirectory = directory;
            actionRoot = Status?.Root;
            UpdateRemoteMenu(Status);
            GitBranchMenu.Show(recent, Status);
        };
        CommitCommand.Click += (_, _) => { if (actionDirectory.Length > 0) CommitRequested?.Invoke(actionDirectory); };
    }

    private void BindRemoteCommands()
    {
        foreach (var (item, command) in new[]
        {
            (push, GitRemoteCommand.Push), (pull, GitRemoteCommand.Pull),
            (pullRebase, GitRemoteCommand.PullWithRebase), (pullMerge, GitRemoteCommand.PullWithMerge)
        })
            item.Click += (_, _) =>
            {
                if (actionRoot != null && item.IsVisible && item.IsEnabled)
                    RemoteCommandRequested?.Invoke(actionRoot, command);
            };
        ToolTip.SetTip(push, "Send local commits using the repository's Git push settings.");
        ToolTip.SetTip(pull, "Fetch from the upstream branch and advance the local branch if possible.");
        ToolTip.SetTip(pullRebase, "Fetch from the upstream branch and replay local commits on top of it.");
        ToolTip.SetTip(pullMerge, "Fetch from the upstream branch and merge it into the local branch.");
    }

    private void UpdateRemoteMenu(GitStatus? value)
    {
        var hasUpstream = value?.Upstream != null;
        var diverged = hasUpstream && value is { Ahead: > 0, Behind: > 0 };
        push.IsEnabled = value?.HasRemote == true;
        pull.IsEnabled = pullRebase.IsEnabled = pullMerge.IsEnabled = hasUpstream;
        pull.IsVisible = !diverged;
        pullRebase.IsVisible = pullMerge.IsVisible = diverged;
    }

    public void SetDirectory(string value)
    {
        if (directory == value)
            return;
        Actions.Close();
        directory = value;
        request?.Cancel();
        if (value.Length == 0 || ArchivePath.IsEntry(value))
        {
            Apply(null);
            DirectoryReady = Task.CompletedTask;
            return;
        }
        StartRead(prepareDirectory: true);
    }

    public void Refresh()
    {
        if (PendingWork.IsCompleted)
            StartRead();
    }

    private void StartRead(bool prepareDirectory = false)
    {
        if (directory.Length == 0 || ArchivePath.IsEntry(directory))
            return;
        request = new CancellationTokenSource();
        DirectoryReady = prepareDirectory ? PrepareDirectoryAsync(directory, request) : Task.CompletedTask;
        PendingWork = UpdateAsync(directory, request, DirectoryReady);
    }

    private async Task PrepareDirectoryAsync(string path, CancellationTokenSource owner)
    {
        GitStatus? cached = null;
        try
        {
            if (snapshots.Count > 0)
            {
                var root = await reader.FindRootAsync(path, owner.Token);
                cached = snapshots.FirstOrDefault(status => string.Equals(status.Root, root, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException) { }
        if (!owner.IsCancellationRequested && directory == path)
            Apply(cached);
    }

    private async Task UpdateAsync(string path, CancellationTokenSource owner, Task prepared)
    {
        try
        {
            await prepared;
            if (owner.IsCancellationRequested || directory != path)
                return;
            var result = await reader.ReadAsync(path, owner.Token);
            if (owner.IsCancellationRequested || directory != path)
                return;
            if (result == null && Status?.Root is { } root)
                snapshots.RemoveAll(status => string.Equals(status.Root, root, StringComparison.OrdinalIgnoreCase));
            Apply(result, ChildRepositories);
            var children = await reader.ReadChildRepositoriesAsync(path, owner.Token);
            if (!owner.IsCancellationRequested && directory == path)
                Apply(result, children);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!owner.IsCancellationRequested && directory == path)
                Apply(null);
        }
        finally { owner.Dispose(); if (request == owner) request = null; }
    }

    private void Apply(GitStatus? value, GitStatus[]? children = null)
    {
        foreach (var child in children ?? [])
            Remember(child);
        Remember(value);
        Status = value;
        ChildRepositories = children ?? [];
        StatusChanged?.Invoke();
        IsVisible = value != null;
        _ = workflows.UpdateAsync(value?.WorkflowTarget, IsEffectivelyVisible && TopLevel.GetTopLevel(this) is Window { IsActive: true, WindowState: not WindowState.Minimized });
        ActionsButton.IsVisible = value != null;
        ActionsButton.IsEnabled = value != null;
        ActionsButton.ContextMenu = value == null ? null : Actions;
        ActionsButton.Cursor = value == null ? null : new Cursor(StandardCursorType.Hand);
        arrow.IsVisible = value != null;
        remote.IsVisible = value?.HasRemote == true;
        state.Inlines!.Clear();
        statusText = "";
        if (value == null)
            ShowNoRepository();
        else
            ShowRepository(value);
    }

    private void ShowNoRepository()
    {
        Actions.Close();
        branch.Text = "";
        ToolTip.SetTip(ActionsButton, null);
        AutomationProperties.SetName(this, "");
        AutomationProperties.SetName(ActionsButton, "");
    }

    private void ShowRepository(GitStatus value)
    {
        branch.Text = value.Branch;
        var clean = value.Staged + value.Changed + value.Untracked + value.Deleted + value.Conflicts == 0;
        branch.Foreground = clean ? UiPalette.Success : UiPalette.Focus;
        AddCounts(value);
        var description = $"Git · {value.Branch} · {(clean ? "clean" : "changes")}\nWhole repository: {value.Staged} staged (+), {value.Changed} changed (~), {value.Untracked} untracked (?), {value.Deleted} deleted (−), {value.Conflicts} conflicts (!)\nUpstream: {value.Upstream ?? "not configured"} · {value.Ahead} ahead (↑), {value.Behind} behind (↓) · local status, no fetch";
        ToolTip.SetTip(ActionsButton, description + "\nClick for repository actions.");
        AutomationProperties.SetName(ActionsButton, "Repository actions · " + value.Branch);
        AutomationProperties.SetName(this, description);
    }

    private void Remember(GitStatus? value)
    {
        if (value?.Root == null)
            return;
        snapshots.RemoveAll(status => string.Equals(status.Root, value.Root, StringComparison.OrdinalIgnoreCase));
        snapshots.Insert(0, value);
        if (snapshots.Count > 8)
            snapshots.RemoveAt(snapshots.Count - 1);
    }

    private void AddCounts(GitStatus value)
    {
        foreach (var (count, symbol, brush) in new[]
        {
            (value.Conflicts, "!", UiPalette.Error), (value.Deleted, "−", UiPalette.Error),
            (value.Staged, "+", UiPalette.Success), (value.Changed, "~", UiPalette.Mark),
            (value.Untracked, "?", UiPalette.Success), (value.Ahead, "↑", UiPalette.Secondary), (value.Behind, "↓", UiPalette.Secondary)
        })
            if (count > 0)
                AddStatus(symbol + count, brush);
    }

    private void AddStatus(string text, IBrush foreground)
    {
        var token = (statusText.Length == 0 ? "  " : " ") + text;
        statusText += token;
        state.Inlines!.Add(new Run(token) { Foreground = foreground });
    }
}
