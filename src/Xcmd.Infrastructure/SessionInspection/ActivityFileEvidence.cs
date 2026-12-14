// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;
using Xcmd.Infrastructure.SessionInspection.Trace;

namespace Xcmd.Infrastructure.SessionInspection;

internal static class ActivityFileEvidence
{
    internal static void Apply(TraceRecords records, CancellationToken token)
    {
        var paths = new RecordedPaths(records.Project);
        Apply(records.Calls);
        Apply(records.PendingCalls);

        void Apply(List<TraceCall> calls)
        {
            for (var index = 0; index < calls.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var call = calls[index];
                var recognized = FileActionRecognizer.Recognize(RecordedToolCall.FromTrace(call, records.Project));
                var files = recognized.Select(file => new TraceFile(paths.MakeRelativeToRoot(file.Path, "") ?? file.Path, Family(file.Action))
                {
                    RecognizedAction = file.Action
                }).ToArray();
                calls[index] = call with
                {
                    Files = files
                };
            }
        }
    }

    private static string Family(FileAction? action) => action switch
    {
        FileAction.ReadFull or FileAction.ReadPart => "Read",
        FileAction.WriteFull or FileAction.WritePart => "Edit",
        _ => ""
    };
}
