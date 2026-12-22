using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.FileSearch.Test;

/// <summary>
/// Replays canned stdout lines instead of running ripgrep, and records what it was asked to run.
/// </summary>
internal sealed class FakeRunner(IEnumerable<string> stdout, Exception? error = null, bool waitForCancellation = false) : IProcessRunner
{
    public List<TerminalCommand> Commands { get; } = [];
    public bool WasCancelled { get; private set; }

    public async Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command, Action<OutputLine>? onOutput = null, CancellationToken ct = default)
    {
        Commands.Add(command);
        List<string> lines = [.. stdout];
        foreach (var line in lines)
            onOutput?.Invoke(new OutputLine(OutputStream.StandardOutput, line));

        if (waitForCancellation)
        {
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { WasCancelled = true; throw; }
        }

        if (error is not null)
            return new ErrorResult(error);
        return new SuccessResult<ProcessResult>(
            new ProcessResult(command.ToString(), 0, true, string.Join('\n', lines), "", TimeSpan.Zero));
    }
}
