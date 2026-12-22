using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.ProcessRunner.Exceptions;

/// <summary>
/// The command ran past its <see cref="TerminalCommand.Timeout"/> and its process tree was killed.
/// <see cref="Result"/> holds the output captured until then, so you can see how far it got.
/// Derives from <see cref="TimeoutException"/>, so code that catches that also catches this.
/// </summary>
public sealed class ProcessTimeoutException(ProcessResult result, TimeSpan timeout)
    : TimeoutException($"Timed out after {timeout}: {result.CommandLine}")
{
    /// <summary>
    /// The partial result: everything written to stdout and stderr before the timeout, and how long it ran.
    /// <see cref="ProcessResult.IsSuccess"/> is false, and the exit code is whatever the killed process reported.
    /// </summary>
    public ProcessResult Result { get; } = result;

    /// <summary>The timeout that was exceeded.</summary>
    public TimeSpan Timeout { get; } = timeout;
}
