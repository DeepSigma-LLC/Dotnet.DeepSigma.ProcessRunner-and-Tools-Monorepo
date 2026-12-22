namespace DeepSigma.ProcessRunner.Execution;

/// <summary>
/// One line of output, delivered while the process is still running.
/// </summary>
/// <param name="Stream">The stream the line was written to.</param>
/// <param name="Text">The line, without its newline.</param>
public readonly record struct OutputLine(OutputStream Stream, string Text);
