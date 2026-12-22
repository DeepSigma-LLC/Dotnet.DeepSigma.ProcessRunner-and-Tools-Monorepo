namespace DeepSigma.ProcessRunner.Execution;

/// <summary>
/// Extra ways to run commands with any <see cref="IProcessRunner"/>.
/// </summary>
public static class ProcessRunnerExtensions
{
    /// <summary>
    /// Starts the command and returns a <see cref="ProcessStream"/>: read its output as it arrives with
    /// <c>await foreach (var line in stream.Lines)</c>, then <c>await stream.Result</c> for the complete result.
    /// </summary>
    /// <param name="runner">The runner to use.</param>
    /// <param name="command">The command to run.</param>
    /// <param name="ct">Cancels the run and kills the process tree.</param>
    /// <returns>The running command. Dispose it (<c>await using</c>) to stop the command early.</returns>
    public static ProcessStream Stream(this IProcessRunner runner, TerminalCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(command);
        return new ProcessStream(runner, command, ct);
    }
}
