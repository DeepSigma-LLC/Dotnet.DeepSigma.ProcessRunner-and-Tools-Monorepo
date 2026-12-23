namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// What to search for, and where (see <see cref="FileFilter"/>).
/// </summary>
/// <param name="Pattern">
/// A regular expression in ripgrep's (Rust) syntax, or literal text when <see cref="FixedStrings"/> is set.
/// </param>
public sealed record SearchOptions(string Pattern) : FileFilter
{
    /// <summary>How letter case is matched. Defaults to <see cref="CaseSensitivity.Sensitive"/>.</summary>
    public CaseSensitivity Case { get; init; } = CaseSensitivity.Sensitive;

    /// <summary>Treat <see cref="Pattern"/> as literal text rather than a regular expression.</summary>
    public bool FixedStrings { get; init; }

    /// <summary>Only match whole words.</summary>
    public bool WholeWord { get; init; }

    /// <summary>Stop after this many matching lines in each file. Null means no limit. Ignored by replace.</summary>
    public int? MaxCountPerFile { get; init; }
}
