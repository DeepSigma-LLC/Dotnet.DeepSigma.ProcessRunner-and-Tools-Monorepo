
namespace DeepSigma.ProcessRunner.Model;

/// <summary>
/// A class to manage processes on the local machine.
/// </summary>
/// <param name="StandardOutput"></param>
/// <param name="StandardError"></param>
/// <param name="ExitCode"></param>
public sealed record CommandResult(string StandardOutput, string StandardError, int ExitCode)
{
    /// <summary>
    /// Indicates whether the command executed successfully based on the exit code.
    /// </summary>
    public bool Succeeded => ExitCode == 0;
}