namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// A line that matched, with each match on it.
/// </summary>
/// <param name="Path">The file, as ripgrep reports it: relative to the working directory unless absolute paths were searched.</param>
/// <param name="LineNumber">The 1-based line number.</param>
/// <param name="LineText">The whole line, without its line ending.</param>
/// <param name="Submatches">Each match on the line, in order. Never empty.</param>
public sealed record SearchMatch(string Path, int LineNumber, string LineText, IReadOnlyList<Submatch> Submatches)
{
    /// <summary>The 1-based column (in characters) of the first match on the line.</summary>
    public int Column => Submatches.Count > 0 ? Submatches[0].Start + 1 : 1;
}
