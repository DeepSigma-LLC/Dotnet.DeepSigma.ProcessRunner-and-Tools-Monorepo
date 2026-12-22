using DeepSigma.Core.Monads;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace DeepSigma.ProcessRunner.Execution;

/// <summary>
/// A running command whose output you read as it arrives with <c>await foreach</c>, and whose
/// complete result you await at the end. Start one with <see cref="Terminal.Stream"/> or
/// <see cref="ProcessRunnerExtensions.Stream"/>.
/// </summary>
/// <remarks>
/// <para>The command starts immediately. Every line is kept until read, so <see cref="Lines"/> always
/// starts from the first line, even if you begin reading after the command has finished.</para>
/// <para>Stopping the <c>await foreach</c> early only stops reading; the command keeps running.
/// Dispose the stream (<c>await using</c>) to stop the command if it is still running.</para>
/// </remarks>
public sealed class ProcessStream : IAsyncDisposable
{
    private readonly Channel<OutputLine> _lines = Channel.CreateUnbounded<OutputLine>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource _stop;
    private int _enumerated;

    internal ProcessStream(IProcessRunner runner, TerminalCommand command, CancellationToken ct)
    {
        Command = command;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Result = RunAsync(runner, command, _stop.Token);
    }

    /// <summary>The command being run.</summary>
    public TerminalCommand Command { get; }

    /// <summary>
    /// The complete result once the command ends: the same as <see cref="IProcessRunner.RunAsync"/> returns,
    /// including the full output. Throws <see cref="OperationCanceledException"/> if the run was cancelled.
    /// </summary>
    public Task<ResultMonad<ProcessResult>> Result { get; }

    /// <summary>
    /// Each line of stdout and stderr, in the order it arrived, ending when the command ends.
    /// Can be enumerated once. A failure (bad exit code, timeout) does not throw here; check <see cref="Result"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Enumerated a second time.</exception>
    public IAsyncEnumerable<OutputLine> Lines =>
        Interlocked.Exchange(ref _enumerated, 1) == 0
            ? ReadLines()
            : throw new InvalidOperationException("ProcessStream.Lines can only be enumerated once.");

    private async IAsyncEnumerable<OutputLine> ReadLines([EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var line in _lines.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            yield return line;
    }

    private async Task<ResultMonad<ProcessResult>> RunAsync(IProcessRunner runner, TerminalCommand command, CancellationToken ct)
    {
        try
        {
            await Task.Yield(); // return to the caller before the process starts doing work
            return await runner.RunAsync(command, line => _lines.Writer.TryWrite(line), ct).ConfigureAwait(false);
        }
        finally
        {
            _lines.Writer.TryComplete();
        }
    }

    /// <summary>
    /// Stops the command if it is still running (killing its process tree) and waits for it to end.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (!Result.IsCompleted)
            await _stop.CancelAsync().ConfigureAwait(false);
        try { await Result.ConfigureAwait(false); }
        catch (OperationCanceledException) { /* we stopped it, or the caller cancelled */ }
        _stop.Dispose();
    }
}
