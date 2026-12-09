// @tests agent-session-file-actions
using Xcmd.Core.SessionFileActions;

namespace Xcmd.Probe.Infrastructure;

internal static class FileActionFixture
{
    internal const string Root = "C:/repo";
    internal static FileActionCall Shell(int line, string command, string output = "", bool ok = true) =>
        new(line, line, line, "Bash", Root) { Command = command, Output = output, Succeeded = ok };
    internal static FileActionCall Change(int line, string kind, string path, string destination = "") =>
        new(line, line, line, "FileChange", Root) { Changes = [new(path, kind, destination)] };
    internal static FileActionBlock[] Analyze(params FileActionCall[] calls) => new FileActionSession(Root).Analyze(calls).ToArray();
}
