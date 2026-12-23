namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// The outcome of search-and-replace for one file.
/// </summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Replacements">How many matches were replaced (or would be, in a dry run). 0 when skipped.</param>
/// <param name="SkippedReason">Why the file was left untouched, or null if it was processed.</param>
public sealed record FileReplacement(string Path, int Replacements, string? SkippedReason = null)
{
    /// <summary>True when the file was left untouched; see <see cref="SkippedReason"/>.</summary>
    public bool Skipped => SkippedReason is not null;
}
