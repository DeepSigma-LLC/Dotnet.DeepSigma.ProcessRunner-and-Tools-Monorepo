namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// How <see cref="Git.Pull"/> integrates the remote branch's new commits.
/// </summary>
public enum GitPullMode
{
    /// <summary>
    /// Only move the branch forward ('--ff-only'). Fails when the local branch has commits the remote
    /// doesn't, so it never creates a merge commit or a conflict. The safe choice for automation.
    /// </summary>
    FastForwardOnly,

    /// <summary>Merge the remote branch in ('--no-rebase'), creating a merge commit if the branches diverged.</summary>
    Merge,

    /// <summary>Replay local commits on top of the remote branch ('--rebase').</summary>
    Rebase,
}
