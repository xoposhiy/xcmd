// @implements navigate-panels, queue-operations, run-command, open-external-tool, try-local-release, register-shortcuts
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Core.Commands;
using Xcmd.Core.Sessions;
using Xcmd.Core.Skills;
using Xcmd.Core.Transfers;
using Xcmd.Desktop.Features.CommandLine;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.FileOperations;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.FileOperations.Shell;
using Xcmd.Desktop.Features.Git;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Search;
using Xcmd.Desktop.Features.Viewer.Hosting;
using Xcmd.Desktop.Features.Viewer.Reading;
using Xcmd.Desktop.Shared.Platform;
using Xcmd.Desktop.Workspace.Help;
using Xcmd.Infrastructure.Archives;
using Xcmd.Infrastructure.ExternalTools;
using Xcmd.Infrastructure.LocalFiles;
using Xcmd.Desktop.Workspace.Git;
using Xcmd.Desktop.Workspace.Sources;

namespace Xcmd.Desktop.Workspace;

using Xcmd.Desktop.Workspace.Frame;

public sealed record ExternalToolPaths(string? Editor, string? Claude, string? Comparison);

public sealed class CommanderWindowOptions
{
    public IFileSystem? FileSystem
    {
        get; init;
    }
    public IExternalLauncher? ExternalLauncher
    {
        get; init;
    }
    public ExternalToolPaths? ExternalTools
    {
        get; init;
    }
    public string? ArchiveCacheRoot
    {
        get; init;
    }
    public IArchiveContents? ArchiveContents
    {
        get; init;
    }
    public ShellInteractionController? ShellInteraction
    {
        get; init;
    }
    public IAgentSessions? AgentSessions
    {
        get; init;
    }
    public IAgentSkills? AgentSkills
    {
        get; init;
    }
}

public sealed partial class CommanderWindow
{
    public CommanderWindow(IFileSystem? fileSystem = null, IExternalLauncher? externalLauncher = null)
        : this(new CommanderWindowOptions { FileSystem = fileSystem, ExternalLauncher = externalLauncher }) { }

    public CommanderWindow(CommanderWindowOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var application = CreateApplicationServices(options);
        (shell, archives, commandLineController, externalLauncher, viewing) =
            (application.Shell, application.Archives, application.CommandLineController, application.ExternalLauncher, application.Viewing);
        Feedback = application.Feedback;
        GitHistory = application.GitHistory;
        FileSearch = application.FileSearch;
        Title = "Xcmd";
        var fileOperations = CreateFileOperationServices(application);
        (operationStore, decisions) = (fileOperations.OperationStore, fileOperations.Decisions);
        Operations = fileOperations.Operations;
        OperationsView = fileOperations.OperationsView;
        AttachOperationEvents();
        var panels = CreatePanelServices(application, fileOperations, options);
        Left = panels.Left;
        Right = panels.Right;
        ActivePanel = Left;
        (nameSearch, panelSources, panelClipboard, directorySizes) =
            (panels.NameSearch, panels.Sources, panels.Clipboard, panels.DirectorySizes);
        AttachPanelEvents();
        var content = CreateWindowContent(application, fileOperations, panels);
        (mainMenu, frame, keyboardHelp) = (content.Menu, content.Frame, content.KeyboardHelp);
        Content = content.Root;
        AttachWindowServices(application, fileOperations, panels);
        Left.SetActive(true);
        RefreshUptime();
    }
    private ApplicationServices CreateApplicationServices(CommanderWindowOptions options)
    {
        var ui = new UiActions(Execute, SetStatusMessage, SetError, Trace.Add);
        var shell = options.ShellInteraction ?? new ShellInteractionController();
        var archives = new ArchiveController(options.ArchiveCacheRoot, options.ArchiveContents, ui, LaunchExternalAsync,
            panel => ActivePanel == panel && !CommandLine.HasKeyboardFocus && !HasOpenDialog);
        var commandLineController = CreateCommandLineController(archives, ui);
        var externalLauncher = options.ExternalLauncher ?? new WindowsExternalLauncher();
        var fileSystem = archives.Wrap(options.FileSystem ?? new LocalFileSystem());
        var viewer = CreateViewerServices(archives, ui, options);
        var gitHistory = new GitHistoryController(new GitHistoryHost(this, ui, () => LastError != null, CancelPanelLoads),
            new GitPanels(GetActivePanel, () => OppositePanel, Activate), viewer.Viewing.ViewDocument);
        var fileSearch = new FileSearchController(this, viewer.Feedback, Trace.Add, options.ArchiveCacheRoot);
        fileSearch.OpenRequested += ShowFileSearch;
        return new ApplicationServices
        {
            Ui = ui,
            Shell = shell,
            Archives = archives,
            CommandLineController = commandLineController,
            ExternalLauncher = externalLauncher,
            FileSystem = fileSystem,
            Tools = viewer.Tools,
            Root = viewer.Root,
            Feedback = viewer.Feedback,
            Viewing = viewer.Viewing,
            GitHistory = gitHistory,
            FileSearch = fileSearch
        };
    }

    private CommandLineController CreateCommandLineController(ArchiveController archives, UiActions ui) =>
        new(CommandLine, archives.Files, ui, GetActivePanel, FocusAfterCommandEditor,
            panel => ActivePanel == panel && !HasOpenDialog && !IsMenuOpen, ResetQuickJump, LaunchExternalAsync,
            () => launchKeysHeld.Add(Key.Enter), EscapeCommandLine);

    private (Grid Root, FeedbackController Feedback, FileViewingController Viewing, ExternalToolPaths Tools)
        CreateViewerServices(ArchiveController archives, UiActions ui, CommanderWindowOptions options)
    {
        var root = new Grid().WithFeedbackId("CommanderWindow.root");
        var feedback = new FeedbackController(this, root, new FeedbackActions(Execute, SetUpdateMessage, ResetQuickJump,
            RecordActivity, RestoreFeedbackFocus, Trace.Add));
        var tools = options.ExternalTools ?? new ExternalToolPaths(null, null, null);
        var viewing = new FileViewingController(this, new ViewerServices(new ArchiveViewerFiles(archives.Files), feedback), ui,
            new ViewerExternalPrograms(tools.Editor, tools.Comparison, LaunchExternalAsync, OpenFileExternallyAsync));
        viewing.ViewerClosed += OnViewerClosed;
        viewing.ThemeChanged += () => Execute(NotifyViewerThemeChangedAsync);
        viewing.MissingAfterRestore += SetUpdateMessage;
        return (root, feedback, viewing, tools);
    }

    private FileOperationServices CreateFileOperationServices(ApplicationServices application)
    {
        var operationStore = application.FileSystem as IFileOperationStore ?? new LocalFileOperations(application.FileSystem);
        var fileSystem = application.GitHistory.Wrap(application.FileSystem);
        var dialogs = new OperationDialogHost(this, application.Feedback, TrackOperationDialog, RecordActivity);
        var decisions = new FileOperationDecisions(dialogs, operationStore, application.Ui, CanShowOperationDecision, FocusAfterOperationDialog);
        var operations = new FileOperationQueue(new FileOperationRunner(operationStore, decisions.ResolveConflictAsync, decisions.ResolveErrorAsync));
        decisions.Confirmed += request => Operations.Enqueue(request);
        return new FileOperationServices
        {
            FileSystem = fileSystem,
            OperationStore = operationStore,
            Dialogs = dialogs,
            Decisions = decisions,
            Operations = operations,
            OperationsView = new FileOperationsView(operations).WithFeedbackId("CommanderWindow.content")
        };
    }

    private PanelServices CreatePanelServices(ApplicationServices application, FileOperationServices fileOperations, CommanderWindowOptions options)
    {
        var fileTypes = FileTypeSettings.Bundled();
        var left = new PanelView("left", fileOperations.FileSystem, fileTypes).WithFeedbackId("CommanderWindow.content.2");
        var right = new PanelView("right", fileOperations.FileSystem, fileTypes).WithFeedbackId("CommanderWindow.content.3");
        var panels = new WorkspacePanels(left, right, GetActivePanel, Activate);
        var nameSearch = new PanelNameSearch(panels, SetStatusMessage, () => LastError, RememberDirectory);
        var host = new WorkspaceHost(this, application.Feedback, panels, application.Ui, () => HasOpenDialog, RecordActivity, nameSearch);
        var sourceActions = new PanelSourceActions(PreparePanelSource, BeginLaunchKey, RouteLocationKey,
            ViewCurrent, ViewLocalFile, LaunchExternalAsync, HideKeyboardHelp);
        var sources = new PanelSourceController(host, sourceActions, options.AgentSessions, options.AgentSkills);
        var shellContext = new ShellInteractionContext(this, [left, right], Activate, application.Ui, RecordActivity);
        return new PanelServices
        {
            Left = left,
            Right = right,
            Panels = panels,
            NameSearch = nameSearch,
            Host = host,
            Sources = sources,
            ShellContext = shellContext,
            Clipboard = new PanelClipboardController(shellContext, fileOperations.OperationStore, fileOperations.Operations),
            DirectorySizes = new DirectorySizeMeasurement(SetStatusMessage)
        };
    }

    private WindowContent CreateWindowContent(ApplicationServices application, FileOperationServices fileOperations, PanelServices panels)
    {
        var menu = BuildMenu();
        var frame = new CommanderFrame(this, new CommanderFrameOptions
        {
            Menu = menu,
            Status = status,
            Update = updateMessage,
            ReleaseCaption = () => ReleaseCaption,
            UptimeText = () => UptimeText
        });
        var keyboardHelp = new KeyboardHelpPane(panels.Panels,
            ShortcutTopics.Create(ShortcutHelp, application.Feedback.Connected)).WithFeedbackId("CommanderFrame.help");
        CommandLine.Focused += () => { Left.SetActive(false); Right.SetActive(false); };
        application.Root.Children.Add(frame.BuildLayout(new WorkspaceLayoutContent
        {
            Left = Left,
            Right = Right,
            Operations = fileOperations.OperationsView,
            CommandLine = CommandLine,
            QuickView = application.Viewing.QuickViewControl,
            Help = keyboardHelp,
            SkillsFilter = panels.Sources.FilterHost
        }));
        return new WindowContent { Menu = menu, Frame = frame, KeyboardHelp = keyboardHelp, Root = application.Root };
    }

    private void AttachWindowServices(ApplicationServices application, FileOperationServices fileOperations, PanelServices panels)
    {
        WorkspaceGitActions.Attach(new WorkspaceGitActionOptions
        {
            Owner = this,
            Left = Left,
            Right = Right,
            ActivePanel = () => ActivePanel,
            Activate = Activate,
            HasOpenDialog = () => HasOpenDialog,
            Execute = action => Execute(action),
            SetError = SetError,
            SetStatus = SetStatusMessage,
            RecordActivity = RecordActivity,
            Ui = application.Ui,
            Dialogs = fileOperations.Dialogs,
            OpenHistory = () => GitHistory.Open(selectedItem: false),
            RestoreFocus = RestoreFocusAfterGitAction,
            Launch = LaunchExternalAsync,
            Claude = application.Tools.Claude
        });
        var packing = new ZipPackingController(fileOperations.Dialogs, fileOperations.OperationStore, Operations, Execute, () => HasOpenDialog);
        shell.Attach(panels.ShellContext, packing, new ShellInputPolicy(() => !Feedback.IsActive && !HasOpenDialog,
            () => !Feedback.IsActive && !HasOpenDialog && !IsMenuOpen, EndPointerDrag));
        AttachWindowEvents();
    }

    private sealed class ApplicationServices
    {
        internal required UiActions Ui
        {
            get; init;
        }
        internal required ShellInteractionController Shell
        {
            get; init;
        }
        internal required ArchiveController Archives
        {
            get; init;
        }
        internal required CommandLineController CommandLineController
        {
            get; init;
        }
        internal required IExternalLauncher ExternalLauncher
        {
            get; init;
        }
        internal required IFileSystem FileSystem
        {
            get; init;
        }
        internal required ExternalToolPaths Tools
        {
            get; init;
        }
        internal required Grid Root
        {
            get; init;
        }
        internal required FeedbackController Feedback
        {
            get; init;
        }
        internal required FileViewingController Viewing
        {
            get; init;
        }
        internal required GitHistoryController GitHistory
        {
            get; init;
        }
        internal required FileSearchController FileSearch
        {
            get; init;
        }
    }

    private sealed class FileOperationServices
    {
        internal required IFileSystem FileSystem
        {
            get; init;
        }
        internal required IFileOperationStore OperationStore
        {
            get; init;
        }
        internal required OperationDialogHost Dialogs
        {
            get; init;
        }
        internal required FileOperationDecisions Decisions
        {
            get; init;
        }
        internal required FileOperationQueue Operations
        {
            get; init;
        }
        internal required FileOperationsView OperationsView
        {
            get; init;
        }
    }

    private sealed class PanelServices
    {
        internal required PanelView Left
        {
            get; init;
        }
        internal required PanelView Right
        {
            get; init;
        }
        internal required WorkspacePanels Panels
        {
            get; init;
        }
        internal required PanelNameSearch NameSearch
        {
            get; init;
        }
        internal required WorkspaceHost Host
        {
            get; init;
        }
        internal required PanelSourceController Sources
        {
            get; init;
        }
        internal required ShellInteractionContext ShellContext
        {
            get; init;
        }
        internal required PanelClipboardController Clipboard
        {
            get; init;
        }
        internal required DirectorySizeMeasurement DirectorySizes
        {
            get; init;
        }
    }

    private sealed class WindowContent
    {
        internal required Menu Menu
        {
            get; init;
        }
        internal required CommanderFrame Frame
        {
            get; init;
        }
        internal required KeyboardHelpPane KeyboardHelp
        {
            get; init;
        }
        internal required Grid Root
        {
            get; init;
        }
    }
}
