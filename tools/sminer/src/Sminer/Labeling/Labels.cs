// @implements collect-file-action-dataset
namespace Sminer.Labeling;

public enum FileAction
{
    ReadFull, ReadPart, WriteFull, WritePart
}

public static class FileActionNames
{
    public static string Name(this FileAction action) => action switch
    {
        FileAction.ReadFull => "Read.Full",
        FileAction.ReadPart => "Read.Part",
        FileAction.WriteFull => "Write.Full",
        FileAction.WritePart => "Write.Part",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}

/// <summary>The text of one tool call as the transcript records it.</summary>
/// <param name="Input">Arguments, script, or patch that the agent sent.</param>
/// <param name="Output">Result text that the agent saw.</param>
/// <param name="DeliveredImagePath">The requested file when the tool returned the whole image.</param>
/// <param name="ConfirmedWrite">A file write confirmed by the native tool result.</param>
public sealed record CallText(string Input, string Output, string? DeliveredImagePath = null, ConfirmedWrite? ConfirmedWrite = null);

public sealed record ConfirmedWrite(string Path, FileAction Action);

[Flags]
public enum AccessKind
{
    None = 0,
    Open = 1,
    Read = 2,
    Write = 4,
    Delete = 8,
    Rename = 16,
    Map = 32,

    /// <summary>An open that created the file or cut it to zero length.</summary>
    Replace = 64,

    /// <summary>The file changed during the call, by its last write time. Atomic saves write a temporary file and rename it, so the file itself has no write events.</summary>
    Modified = 128,

    /// <summary>A read before any write of the call to the file.</summary>
    ReadBeforeWrite = 256,
}

/// <summary>A file that can get a label in one call.</summary>
/// <param name="Accesses">How the call window accessed the file. <c>None</c> when only mentioned.</param>
/// <param name="Mentioned">The call input or output names the file.</param>
/// <param name="Content">The file content after the call, or null when the snapshot skipped the file.</param>
public sealed record Candidate(string Path, AccessKind Accesses, bool Mentioned, string? Content)
{
    /// <summary>The call wrote, replaced, or saved the file. An open that replaces the content counts even without writes: a process that the call starts can write the file later.</summary>
    public bool Written => (Accesses & (AccessKind.Write | AccessKind.Replace | AccessKind.Modified)) != 0;
    public bool Read => (Accesses & (AccessKind.Read | AccessKind.Map)) != 0;
}

/// <param name="Matched">Evidence lines of the file that the call text has.</param>
/// <param name="Evidence">Distinct lines of the file that are specific enough to count.</param>
/// <param name="TextLines">Indexes of the call text lines that matched, in order.</param>
public sealed record Coverage(int Matched, int Evidence, IReadOnlyList<string> Samples, IReadOnlyList<int> TextLines)
{
    public static readonly Coverage Empty = new(0, 0, [], []);
    public double Share => Evidence == 0 ? 0 : (double)Matched / Evidence;
}

/// <summary>What gave the label.</summary>
public enum LabelBasis
{
    /// <summary>File lines in the call text.</summary>
    Content,
    /// <summary>The tool returned the requested image or confirmed a file write.</summary>
    ToolResult,

    /// <summary>The file accesses of a written file whose new lines the call text does not show.</summary>
    Accesses,

    /// <summary>Only the mention of the path.</summary>
    Mention,
}

/// <param name="Size">The size of the file snapshot in UTF-8 bytes, or null without a snapshot. Zero marks an empty file: a read of it shows nothing.</param>
public sealed record FileLabel(
    string Path,
    FileAction? Action,
    AccessKind Accesses,
    bool Mentioned,
    Coverage Coverage,
    LabelBasis Basis,
    long? Size);
