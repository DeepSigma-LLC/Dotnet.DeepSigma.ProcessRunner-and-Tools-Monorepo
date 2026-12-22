using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Shells;
using System.Diagnostics;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Test.Execution;

public class ProcessStreamTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TerminalCommand Slow => OperatingSystem.IsWindows()
        ? PowerShell.Run("Start-Sleep -Seconds 30")
        : Shell.Run("sleep 30");

    [Fact]
    public async Task Lines_ArriveInOrder_ThenResultHasTheFullOutput()
    {
        await using var stream = Terminal.Stream(Shell.Run("echo one&& echo two&& echo three"), Ct);

        List<string> lines = [];
        await foreach (var line in stream.Lines.WithCancellation(Ct))
            if (line.Stream == OutputStream.StandardOutput)
                lines.Add(line.Text.Trim());
        var result = Unwrap(await stream.Result);

        Assert.Equal(["one", "two", "three"], lines);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(["one", "two", "three"], result.StandardOutput.Split('\n').Select(l => l.Trim()));
    }

    [Fact]
    public async Task Lines_ArriveWhileTheCommandIsStillRunning()
    {
        var command = OperatingSystem.IsWindows()
            ? PowerShell.Run("Write-Output first; Start-Sleep -Seconds 3; Write-Output second")
            : Shell.Run("echo first; sleep 3; echo second");
        var clock = Stopwatch.StartNew();
        await using var stream = Terminal.Stream(command, Ct);

        TimeSpan? firstAt = null;
        await foreach (var line in stream.Lines.WithCancellation(Ct))
            firstAt ??= clock.Elapsed;
        await stream.Result;

        Assert.True(clock.Elapsed - firstAt > TimeSpan.FromSeconds(2),
            $"The first line arrived at {firstAt}, the command ended at {clock.Elapsed}: lines should arrive before the end.");
    }

    [Fact]
    public async Task Failure_EndsLinesNormally_AndIsReportedByResult()
    {
        await using var stream = Terminal.Stream(Shell.Run("echo before&& exit 3"), Ct);

        var lines = new List<OutputLine>();
        await foreach (var line in stream.Lines.WithCancellation(Ct))
            lines.Add(line);

        Assert.Contains(lines, l => l.Text.Trim() == "before");
        Assert.True(await stream.Result is ErrorResult { Exception: ProcessFailedException { ExitCode: 3 } });
    }

    [Fact]
    public async Task Lines_ReadAfterTheCommandEnded_StillStartFromTheFirstLine()
    {
        await using var stream = Terminal.Stream(Shell.Run("echo early"), Ct);
        await stream.Result;

        var lines = new List<string>();
        await foreach (var line in stream.Lines.WithCancellation(Ct))
            lines.Add(line.Text.Trim());

        Assert.Equal(["early"], lines);
    }

    [Fact]
    public async Task Lines_CanOnlyBeEnumeratedOnce()
    {
        await using var stream = Terminal.Stream(Shell.Run("echo x"), Ct);
        _ = stream.Lines;

        Assert.Throws<InvalidOperationException>(() => stream.Lines);
    }

    [Fact]
    public async Task Dispose_StopsACommandThatIsStillRunning()
    {
        var clock = Stopwatch.StartNew();
        var stream = Terminal.Stream(Slow, Ct);

        await stream.DisposeAsync();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}");
        Assert.True(stream.Result.IsCompleted);
    }

    [Fact]
    public async Task Cancellation_StopsTheCommand_AndResultThrows()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var stream = Terminal.Stream(Slow, cts.Token);

        cts.CancelAfter(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.Result);
    }

    [Fact]
    public async Task Stream_WorksWithAnyRunner()
    {
        var runner = new CannedRunner(["a", "b"]);

        await using var stream = runner.Stream(Shell.Run("ignored"), Ct);
        var lines = new List<string>();
        await foreach (var line in stream.Lines.WithCancellation(Ct))
            lines.Add(line.Text);

        Assert.Equal(["a", "b"], lines);
        Assert.True(await stream.Result is SuccessResult<ProcessResult>);
    }

    private sealed class CannedRunner(string[] lines) : IProcessRunner
    {
        public Task<ResultMonad<ProcessResult>> RunAsync(
            TerminalCommand command, Action<OutputLine>? onOutput = null, CancellationToken ct = default)
        {
            foreach (var line in lines)
                onOutput?.Invoke(new OutputLine(OutputStream.StandardOutput, line));
            return Task.FromResult<ResultMonad<ProcessResult>>(new SuccessResult<ProcessResult>(
                new ProcessResult(command.ToString(), 0, true, string.Join('\n', lines), "", TimeSpan.Zero)));
        }
    }
}
