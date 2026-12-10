// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class ShellFileActions(RecordedPaths paths, string? gitRoot)
{
    private readonly EmbeddedScripts scripts = new(paths);
    private readonly ShellOutput outputRules = new(paths, gitRoot);
    internal void InvalidateEditedScripts(FileEvidence evidence) => scripts.Finish(evidence);

    internal void Observe(FileActionCall call, FileEvidence evidence)
    {
        var diagnostic = call.Succeeded ? null : ShellOutput.PowerShellDiagnosticSource(call.Output);
        if (string.Equals(diagnostic, "ParserError", StringComparison.OrdinalIgnoreCase)) return;

        LearnHome(call);
        var commands = ShellSyntax.Parse(call.Command, evidence.Directory, paths);
        if (call.Tool.ToLowerInvariant() is "glob" or "grep")
            commands = [new(call.Tool, [], paths.Absolute(call.Path, evidence.Directory) ?? evidence.Directory, null, "")];
        var variables = new PowerShellPaths();
        foreach (var command in commands)
        {
            variables.Bind(command, call, evidence);
            if (call.Succeeded) scripts.Observe(command, call.Output, evidence);
            new CommandOperands(command, call, commands, evidence, diagnosticOnly: diagnostic != null).Observe(variables);
        }
        variables.ScanScript(call, evidence);
        if (call.Succeeded) scripts.ObserveLoops(call, evidence);
        if (diagnostic == null) outputRules.Observe(commands, call, evidence);
    }

    private void LearnHome(FileActionCall call)
    {
        if (paths.Home != null || !call.Succeeded) return;
        var probe = call.Command.Trim();
        if (probe is "echo ~" or "echo \"$HOME\"" or "Write-Output $HOME" or "Write-Output $env:USERPROFILE")
        {
            var result = call.Output.Trim();
            if (!result.Any(char.IsControl)) paths.SetHome(result);
            return;
        }
        if (!probe.Contains("expanduser", StringComparison.Ordinal)) return;
        // Match an explicit expansion request with its printed absolute result.
        foreach (Match request in Regex.Matches(call.Command, """expanduser\(['"]~(/[\w./-]+)['"]\)"""))
        {
            var suffix = request.Groups[1].Value;
            var result = Regex.Match(call.Output.Replace('\\', '/'), @"(?m)^((?:[A-Za-z]:|)/[^""\r\n]*?)" + Regex.Escape(suffix) + @"(?:\s|$)");
            if (result.Success) { paths.SetHome(result.Groups[1].Value); return; }
        }
    }
}
