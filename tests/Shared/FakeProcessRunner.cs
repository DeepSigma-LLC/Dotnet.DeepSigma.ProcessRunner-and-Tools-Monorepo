using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.TestSupport;

/// <summary>
/// An <see cref="IProcessRunner"/> that runs nothing: it records each command, replays the given stdout lines
/// through the output callback, and succeeds, unless told to fail or to wait for cancellation.
/// </summary>
/// <param name="stdout">Lines every call writes to stdout (also returned as the result's output).</param>
internal sealed class FakeProcessRunner(params string[] stdout) : IProcessRunner
{
    /// <summary>Every command run, in order.</summary>
    public List<TerminalCommand> Commands { get; } = [];

    /// <summary>When set, every call returns this as an error (after replaying its lines).</summary>
    public Exception? ReturnsError { get; init; }

    /// <summary>When set, the call with this index (0-based) fails with exit code 1.</summary>
    public int? FailAt { get; init; }

    /// <summary>When true, each call waits until it is cancelled (after replaying its lines).</summary>
    public bool WaitForCancellation { get; init; }

    /// <summary>True once a call was cancelled while waiting.</summary>
    public bool WasCancelled { get; private set; }

    public async Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command, Action<OutputLine>? onOutput = null, CancellationToken ct = default)
    {
        int call = Commands.Count;
        Commands.Add(command);
        foreach (var line in stdout)
            onOutput?.Invoke(new OutputLine(OutputStream.StandardOutput, line));

        if (WaitForCancellation)
        {
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { WasCancelled = true; throw; }
        }

        if (ReturnsError is not null)
            return new ErrorResult(ReturnsError);

        bool fail = call == FailAt;
        var result = new ProcessResult(command.ToString(), fail ? 1 : 0, !fail, string.Join('\n', stdout), fail ? "failed" : "", TimeSpan.Zero);
        return fail ? new ErrorResult(new ProcessFailedException(result)) : new SuccessResult<ProcessResult>(result);
    }
}
