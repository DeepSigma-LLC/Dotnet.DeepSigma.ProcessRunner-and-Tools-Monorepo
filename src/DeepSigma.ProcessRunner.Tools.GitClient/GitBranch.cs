namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// The current branch, as reported by <see cref="GitRepository.StatusAsync"/>.
/// </summary>
/// <param name="Name">The branch name, or null when HEAD is detached.</param>
/// <param name="Commit">The commit HEAD points at, or null in a repository with no commits yet.</param>
/// <param name="Upstream">The upstream branch (e.g. "origin/main"), or null if none is set.</param>
/// <param name="Ahead">Commits on this branch that are not on the upstream. 0 without an upstream.</param>
/// <param name="Behind">Commits on the upstream that are not on this branch. 0 without an upstream.</param>
public sealed record GitBranch(string? Name, string? Commit, string? Upstream, int Ahead, int Behind)
{
    /// <summary>True when HEAD points at a commit rather than a branch.</summary>
    public bool IsDetached => Name is null;
}
