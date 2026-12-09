// @implements agent-session-file-actions, agent-session-failures
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

internal static class ToolCallCaption
{
    internal static string For(TraceCall call)
    {
        if (!string.IsNullOrWhiteSpace(call.Command))
        {
            var command = call.Command.Trim().ReplaceLineEndings(" ↵ ");
            return command.Length <= 220 ? command : command[..219] + "…";
        }
        if (call.RecordType == "Command execution") return ShellName(call.Shell);

        var tool = InspectorStyle.ToolCallName(call);
        return string.IsNullOrWhiteSpace(call.Title) || tool.Equals(call.Title, StringComparison.OrdinalIgnoreCase)
            ? tool : $"{tool}  ·  {call.Title}";
    }

    private static string ShellName(string? shell) => Path.GetFileNameWithoutExtension(shell)?.ToLowerInvariant() switch
    {
        "pwsh" or "powershell" => "PowerShell",
        "bash" => "Bash",
        _ => "Shell command"
    };
}
