using DeepSigma.ProcessRunner.Exceptions;

namespace DeepSigma.ProcessRunner.Execution;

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
