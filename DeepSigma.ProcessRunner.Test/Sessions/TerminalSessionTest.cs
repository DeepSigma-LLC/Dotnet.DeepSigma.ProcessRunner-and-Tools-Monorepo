using DeepSigma.ProcessRunner.Sessions;
using Xunit;

namespace DeepSigma.ProcessRunner.Test.Sessions;

public class TerminalSessionTest
{
    [Fact]
    public async Task TerminalSession_ExecuteAsync_ReturnsProcessResult()
    {
        await using var session = TerminalSession.Start();

        var ok = await session.ExecuteAsync("echo session-ok", TestContext.Current.CancellationToken);
        var failed = await session.ExecuteAsync(OperatingSystem.IsWindows() ? "cmd /c exit 5" : "(exit 5)", TestContext.Current.CancellationToken);

        Assert.True(ok.IsSuccess);
        Assert.Equal("session-ok", ok.StandardOutput);
        Assert.Equal(5, failed.ExitCode);
        Assert.False(failed.IsSuccess);
    }

    [Fact]
    public async Task TerminalSession_CancelledCommandOutputDoesNotLeakIntoNextResult()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = TerminalSession.Start();
        string slow = OperatingSystem.IsWindows()
            ? "ping -n 3 127.0.0.1 > nul & echo stale-output"
            : "sleep 2; echo stale-output";

        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ExecuteAsync(slow, cts.Token));

        var next = await session.ExecuteAsync("echo fresh-output", ct);

        Assert.Equal("fresh-output", next.StandardOutput);
        Assert.Equal(0, next.ExitCode);
    }

    [Fact]
    public async Task TerminalSession_WaitForAsync_OnlyMatchesNewOutput()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = TerminalSession.Start();

        await session.SendRawAsync("echo tick-mark", ct: ct);
        await session.WaitForAsync("tick-mark", TimeSpan.FromSeconds(10), ct: ct);

        // The first tick was consumed, so the same wait must not return immediately.
        await Assert.ThrowsAsync<TimeoutException>(
            () => session.WaitForAsync("tick-mark", TimeSpan.FromMilliseconds(300), ct: ct));

        await session.SendRawAsync("echo tick-mark", ct: ct);
        await session.WaitForAsync("tick-mark", TimeSpan.FromSeconds(10), ct: ct);
    }
}
