using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Processes;

namespace DeepSigma.ProcessRunner;

/// <summary>
/// Static entry point for running a <see cref="TerminalCommand"/> once.
/// Uses <see cref="SystemProcessRunner.Instance"/>; inject <see cref="IProcessRunner"/> instead when you need to fake it.
/// </summary>
public static class Terminal
{
    /// <summary>
    /// Runs the command to completion and returns the full result, or an error.
    /// See <see cref="IProcessRunner.RunAsync"/> for the error cases.
    /// </summary>
    /// <param name="command">The command to run.</param>
    /// <param name="onOutput">Optional callback for each output line as it arrives.</param>
    /// <param name="ct">Cancels the run and kills the process tree.</param>
    public static Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default)
        => SystemProcessRunner.Instance.RunAsync(command, onOutput, ct);

    /// <summary>
    /// Synchronous <see cref="RunAsync"/>. Blocks the calling thread.
    /// </summary>
    public static ResultMonad<ProcessResult> Run(TerminalCommand command, Action<OutputLine>? onOutput = null)
        => RunAsync(command, onOutput).GetAwaiter().GetResult();

    /// <summary>
    /// Starts the command and streams its output: read lines as they arrive with
    /// <c>await foreach (var line in stream.Lines)</c>, then <c>await stream.Result</c> for the complete result.
    /// Use <see cref="RunAsync"/> with an output callback instead if you prefer a callback.
    /// </summary>
    /// <param name="command">The command to run.</param>
    /// <param name="ct">Cancels the run and kills the process tree.</param>
    /// <returns>The running command. Dispose it (<c>await using</c>) to stop the command early.</returns>
    public static ProcessStream Stream(TerminalCommand command, CancellationToken ct = default)
        => SystemProcessRunner.Instance.Stream(command, ct);

    /// <summary>
    /// Runs the command and returns its trimmed stdout. The shortcut for commands you only want text from.
    /// </summary>
    public static async Task<ResultMonad<string>> GetOutputAsync(TerminalCommand command, CancellationToken ct = default)
    {
        var result = await RunAsync(command, null, ct).ConfigureAwait(false);
        return result switch
        {
            SuccessResult<ProcessResult> { Result: { } process } => new SuccessResult<string>(process.StandardOutput.Trim()),
            ErrorResult error => error,
            _ => new ErrorResult(new InvalidOperationException("Unexpected result type.")),
        };
    }

    /// <summary>
    /// Synchronous <see cref="GetOutputAsync"/>. Blocks the calling thread.
    /// </summary>
    public static ResultMonad<string> GetOutput(TerminalCommand command)
        => GetOutputAsync(command).GetAwaiter().GetResult();

    /// <summary>
    /// Is this executable resolvable on PATH? Checked in-process and cached; see <see cref="ProgramLocator"/>.
    /// </summary>
    public static bool Exists(string program) => ProgramLocator.Exists(program);
}
