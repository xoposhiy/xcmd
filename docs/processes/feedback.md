# Handle feedback batches

Xcmd sends the selected control and its context to Point Taken. Start a report
from the Point Taken tray or use the shortcut configured in Point Taken.

For reports in this checkout, use the installed `point-taken` skill and run
`point-taken list --json`. Close a checked fix with a result note. Archive it
only after user verification and an approved commit.

Search the reported target ID in source to find its `WithFeedbackId` definition.
Repeated controls can share a source ID. Use the target name and source path to
identify the clicked instance. See [delivery](delivery.md) for feedback builds.
