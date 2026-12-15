// @implements agent-session-file-actions
using Xcmd.Core.Browsing;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Files;

/// <summary>What the inspector needs to show the files of one session and to open them.</summary>
internal sealed record SessionFileServices(AgentSession Session, Action<string, SessionFileCommand> Use, FileTypes Types, FileIconCache Icons);
