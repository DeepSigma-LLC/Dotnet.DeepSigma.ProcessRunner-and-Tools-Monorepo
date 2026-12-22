using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;

namespace DeepSigma.ProcessRunner.Execution;

/// <summary>
/// Runs a <see cref="TerminalCommand"/> to completion. Depend on this interface
/// so your own tests can substitute a fake instead of spawning real processes.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs the command to completion.
    /// </summary>
    /// <param name="command">The command to run.</param>
    /// <param name="onOutput">
    /// Optional callback for each line of stdout/stderr as it arrives. Calls are serialized,
    /// but they happen on a thread-pool thread.
    /// </param>
    /// <param name="ct">Cancels the run and kills the process tree. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>
    /// Success with the <see cref="ProcessResult"/> when the exit code is a success code. Otherwise an error holding
    /// <see cref="ProcessFailedException"/> (bad exit code, output attached), <see cref="ProcessTimeoutException"/> (output so far attached),
    /// <see cref="ToolNotFoundException"/> (the command's <see cref="TerminalCommand.Tool"/> is missing; includes install instructions)
    /// or <see cref="ProcessStartException"/>.
    /// </returns>
    Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default);
}
