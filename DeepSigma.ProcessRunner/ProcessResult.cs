namespace DeepSigma.ProcessRunner;

/// <summary>
/// The outcome of a process that ran to completion: exit code, captured output and timing.
/// </summary>
/// <param name="CommandLine">The command that was run, for logging and error messages.</param>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="IsSuccess">True when <paramref name="ExitCode"/> is one of the command's success exit codes.</param>
/// <param name="StandardOutput">Everything written to stdout, lines joined by '\n', without a trailing newline.</param>
/// <param name="StandardError">Everything written to stderr, lines joined by '\n', without a trailing newline.</param>
/// <param name="Duration">Wall-clock time from start to exit.</param>
public sealed record ProcessResult(
    string CommandLine,
    int ExitCode,
    bool IsSuccess,
    string StandardOutput,
    string StandardError,
    TimeSpan Duration)
{
    /// <summary>
    /// Returns this result when it succeeded; otherwise throws <see cref="ProcessFailedException"/>.
    /// </summary>
    public ProcessResult EnsureSuccess() => IsSuccess ? this : throw new ProcessFailedException(this);
}

/// <summary>
/// Which stream a line of output came from.
/// </summary>
public enum OutputStream
{
    /// <summary>The process's standard output.</summary>
    StandardOutput,

    /// <summary>The process's standard error.</summary>
    StandardError,
}

/// <summary>
/// One line of output, delivered while the process is still running.
/// </summary>
/// <param name="Stream">The stream the line was written to.</param>
/// <param name="Text">The line, without its newline.</param>
public readonly record struct OutputLine(OutputStream Stream, string Text);

/// <summary>
/// The process ran but exited with a code that is not in its success exit codes.
/// The full <see cref="ProcessResult"/>, including stdout and stderr, is attached.
/// </summary>
public sealed class ProcessFailedException(ProcessResult result)
    : Exception($"Exit code {result.ExitCode} from '{result.CommandLine}': {Describe(result)}")
{
    /// <summary>The completed result, including captured output.</summary>
    public ProcessResult Result { get; } = result;

    /// <summary>The process exit code.</summary>
    public int ExitCode => Result.ExitCode;

    private static string Describe(ProcessResult r) =>
        (r.StandardError.Length > 0 ? r.StandardError : r.StandardOutput).Trim();
}

/// <summary>
/// The process could not be started, usually because the executable is not installed or not on PATH.
/// </summary>
public sealed class ProcessStartException(string fileName, Exception? inner)
    : Exception($"Could not start '{fileName}'. Is it installed and on PATH?", inner)
{
    /// <summary>The executable that could not be started.</summary>
    public string FileName { get; } = fileName;
}
