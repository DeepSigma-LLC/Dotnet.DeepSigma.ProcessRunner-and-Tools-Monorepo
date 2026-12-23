namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// One changed, untracked or conflicted file in <see cref="GitStatus"/>.
/// </summary>
/// <param name="Path">The file's path relative to the repository root, with '/' separators.</param>
/// <param name="Staged">The change between HEAD and the index (what 'git commit' would record).</param>
/// <param name="Unstaged">The change between the index and the working tree (not yet staged).</param>
/// <param name="OriginalPath">The path before a rename or copy; null otherwise.</param>
/// <param name="IsConflicted">True when the file has an unresolved merge conflict.</param>
public sealed record GitFileChange(
    string Path,
    GitChangeKind Staged,
    GitChangeKind Unstaged,
    string? OriginalPath = null,
    bool IsConflicted = false)
{
    /// <summary>True when git does not track the file.</summary>
    public bool IsUntracked => Unstaged == GitChangeKind.Untracked;

    /// <summary>True when the file has changes staged for the next commit.</summary>
    public bool HasStagedChanges => Staged is not GitChangeKind.Unmodified and not GitChangeKind.Untracked;

    /// <summary>True when the file has changes in the working tree that are not staged.</summary>
    public bool HasUnstagedChanges => Unstaged is not GitChangeKind.Unmodified and not GitChangeKind.Untracked;
}
