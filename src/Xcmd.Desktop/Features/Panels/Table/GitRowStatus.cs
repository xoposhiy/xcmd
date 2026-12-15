// @implements see-repository-state
using Avalonia.Media;
using Xcmd.Core.Repository;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Panels.Table;

public sealed record GitRowStatus(GitChange Staged, GitChange Unstaged)
{
    public static readonly GitRowStatus Empty = new(GitChange.None, GitChange.None);
    public GitStatus? Repository
    {
        get; init;
    }
    public bool IsCommitSnapshot
    {
        get; init;
    }
    public bool Ignored
    {
        get; init;
    }
    public bool TrackedIgnored
    {
        get; init;
    }
    public static GitRowStatus FromEntry(GitEntryStatus status, bool commit) =>
        new(Change(status.Staged), Change(status.Working))
        {
            IsCommitSnapshot = commit
        };

    private static GitChange Change(char code) => code switch
    {
        'M' => GitChange.Modified,
        'A' => GitChange.Added,
        'D' => GitChange.Deleted,
        'R' => GitChange.Renamed,
        'C' => GitChange.Copied,
        'T' => GitChange.TypeChanged,
        '?' => GitChange.Untracked,
        'U' => GitChange.Conflict,
        _ => GitChange.None
    };
    public bool HasChanges => Staged != GitChange.None || Unstaged != GitChange.None;
    private bool Conflict => (Staged | Unstaged).HasFlag(GitChange.Conflict);
    public string IndexGlyph => Conflict ? "!" : Glyph(Staged, staged: true);
    public string WorkingGlyph => this switch
    {
        { TrackedIgnored: true } => "!",
        { Conflict: true } => "",
        { Ignored: true, HasChanges: false } => "−",
        { Repository: not null, HasChanges: false } => "✓",
        _ => Glyph(Unstaged, staged: false)
    };
    public IBrush IndexBrush => Conflict ? UiPalette.Error : Mixed(Staged) ? UiPalette.Mark : Staged.HasFlag(GitChange.Deleted) ? UiPalette.Error : UiPalette.Success;
    public IBrush WorkingBrush => this switch
    {
        { TrackedIgnored: true } => UiPalette.Error,
        { Ignored: true, HasChanges: false } => UiPalette.GitIgnored,
        { Repository: not null, HasChanges: false } => UiPalette.Success,
        _ when Mixed(Unstaged) => UiPalette.Mark,
        _ when Unstaged.HasFlag(GitChange.Deleted) => UiPalette.Error,
        _ when Unstaged.HasFlag(GitChange.Untracked) => UiPalette.Focus,
        _ => UiPalette.Mark
    };
    public string Description => (TrackedIgnored ? "Warning: tracked files match an ignore rule. Git still includes them in the index or commits.\n" : Ignored ? "Ignored by Git\n" : "") + StatusDescription;
    private string StatusDescription => Repository is { } repository ? $"Git · {repository.Branch} · {(HasChanges ? "changes" : "clean")}\nWhole repository: {repository.Staged} staged, {repository.Changed} changed, {repository.Untracked} untracked, {repository.Deleted} deleted, {repository.Conflicts} conflicts\n{repository.Ahead} ahead, {repository.Behind} behind" : ChangeDescription;
    private string ChangeDescription => !HasChanges ? "No reported changes" : Conflict ? "Unresolved merge conflict" :
        string.Join("\n", new[] { Describe("Staged", Staged), Describe(IsCommitSnapshot ? "Commit" : "Working tree", Unstaged) }.Where(text => text.Length > 0));

    private static string Glyph(GitChange value, bool staged)
    {
        if (value == GitChange.None)
            return "";
        if (Mixed(value))
            return "●";
        if (value.HasFlag(GitChange.Untracked))
            return "?";
        if (value.HasFlag(GitChange.Deleted))
            return "−";
        if (value.HasFlag(GitChange.Added))
            return "+";
        if (value.HasFlag(GitChange.Renamed) || value.HasFlag(GitChange.Copied))
            return "→";
        return staged ? "✓" : "●";
    }

    private static bool Mixed(GitChange value) => !System.Numerics.BitOperations.IsPow2((uint)value) && value != GitChange.None;

    private static string Describe(string prefix, GitChange value) => value == GitChange.None ? "" : prefix + ": " + value.ToString().Replace("TypeChanged", "type changed", StringComparison.Ordinal).ToLowerInvariant();
}
