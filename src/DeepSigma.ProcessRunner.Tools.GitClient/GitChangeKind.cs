namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// How a file differs, either between HEAD and the index (staged) or between the index and
/// the working tree (unstaged).
/// </summary>
public enum GitChangeKind
{
    /// <summary>No change on this side.</summary>
    Unmodified,

    /// <summary>The contents changed.</summary>
    Modified,

    /// <summary>The file type changed (e.g. a regular file became a symbolic link).</summary>
    TypeChanged,

    /// <summary>The file was added.</summary>
    Added,

    /// <summary>The file was deleted.</summary>
    Deleted,

    /// <summary>The file was renamed; see <see cref="GitFileChange.OriginalPath"/>.</summary>
    Renamed,

    /// <summary>The file was copied; see <see cref="GitFileChange.OriginalPath"/>.</summary>
    Copied,

    /// <summary>The file has an unresolved merge conflict on this side.</summary>
    Unmerged,

    /// <summary>The file is not tracked by git.</summary>
    Untracked,
}
