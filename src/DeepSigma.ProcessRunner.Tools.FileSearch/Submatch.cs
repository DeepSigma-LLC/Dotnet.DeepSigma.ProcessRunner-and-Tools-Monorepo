namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// One match within a <see cref="SearchMatch.LineText"/>.
/// </summary>
/// <param name="Text">The matched text.</param>
/// <param name="Start">The 0-based character index where the match starts in the line.</param>
/// <param name="End">The 0-based character index just after the match (exclusive).</param>
public sealed record Submatch(string Text, int Start, int End);
