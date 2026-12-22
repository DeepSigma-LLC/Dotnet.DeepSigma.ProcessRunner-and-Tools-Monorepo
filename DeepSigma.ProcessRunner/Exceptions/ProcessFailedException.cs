using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.ProcessRunner.Exceptions;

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
