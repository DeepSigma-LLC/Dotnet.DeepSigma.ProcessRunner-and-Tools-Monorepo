namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// The state of a repository's working tree and current branch.
/// </summary>
/// <param name="Branch">The current branch, its commit and its upstream tracking.</param>
/// <param name="Changes">Every changed, untracked or conflicted file. Empty when the working tree is clean.</param>
public sealed record GitStatus(GitBranch Branch, IReadOnlyList<GitFileChange> Changes)
{
    /// <summary>True when there are no changes, untracked files or conflicts.</summary>
    public bool IsClean => Changes.Count == 0;

    /// <summary>True when any file has an unresolved merge conflict.</summary>
    public bool HasConflicts => Changes.Any(c => c.IsConflicted);
}
