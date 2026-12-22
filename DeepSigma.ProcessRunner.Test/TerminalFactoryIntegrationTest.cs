using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.TerminalFactory;
using System.Diagnostics;
using Xunit;

namespace DeepSigma.ProcessRunner.Test;

public class TerminalFactoryIntegrationTest
{
    private static ProcessResult Unwrap(ResultMonad<ProcessResult> result) => result switch
    {
        SuccessResult<ProcessResult> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected terminal result.")
    };

    private static Exception ErrorOf<T>(ResultMonad<T> result) => result switch
    {
        ErrorResult error => error.Exception,
        _ => throw new InvalidOperationException("Expected an error result.")
    };

    [Fact]
    public async Task Terminal_GetOutputAsync_ReturnsTrimmedStdout()
    {
        var result = await Terminal.GetOutputAsync(Shell.Run("echo deepsigma-result"), CancellationToken.None);

        Assert.True(result is SuccessResult<string> { Result: "deepsigma-result" });
    }

    [Fact]
    public async Task Terminal_RunAsync_CapturesExitCodeStdoutAndStderr()
    {
        var result = Unwrap(await Terminal.RunAsync(Shell.Run("echo out&& echo err 1>&2"), ct: TestContext.Current.CancellationToken));

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.IsSuccess);
        Assert.Equal("out", result.StandardOutput.Trim());
        Assert.Equal("err", result.StandardError.Trim());
    }

    [Fact]
    public void Terminal_Run_ReturnsProcessFailedExceptionWithResultOnNonzeroExit()
    {
        var exception = ErrorOf(Terminal.Run(Shell.Run("echo boom 1>&2&& exit 17")));

        var failed = Assert.IsType<ProcessFailedException>(exception);
        Assert.Equal(17, failed.ExitCode);
        Assert.Equal("boom", failed.Result.StandardError.Trim());
        Assert.Contains("Exit code 17", failed.Message);
    }

    [Fact]
    public void Terminal_Run_HonorsCustomSuccessExitCodes()
    {
        var result = Unwrap(Terminal.Run(Shell.Run("exit 3").WithSuccessExitCodes(0, 3)));

        Assert.Equal(3, result.ExitCode);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Terminal_Run_ReturnsStartExceptionWhenExecutableIsMissing()
    {
        var result = Terminal.Run(TerminalCommand.Raw($"deepsigma-missing-{Guid.NewGuid():N}"));

        Assert.IsType<ProcessStartException>(ErrorOf(result));
    }

    [Fact]
    public void Terminal_Run_WritesStandardInput()
    {
        var command = OperatingSystem.IsWindows()
            ? Shell.Run("findstr .")
            : Shell.Run("cat");

        var result = Unwrap(Terminal.Run(command.WithStandardInput("piped-in\n")));

        Assert.Equal("piped-in", result.StandardOutput.Trim());
    }

    [Fact]
    public void Terminal_Run_StreamsLinesThroughCallback()
    {
        List<OutputLine> lines = [];

        Unwrap(Terminal.Run(Shell.Run("echo one&& echo two"), lines.Add));

        Assert.Equal(["one", "two"], lines.Where(l => l.Stream == OutputStream.StandardOutput).Select(l => l.Text.Trim()));
    }

    [Fact]
    public void Terminal_Run_SetsAndRemovesEnvironmentVariables()
    {
        Environment.SetEnvironmentVariable("DS_REMOVE", "inherited");
        var command = (OperatingSystem.IsWindows()
                ? Shell.Run("echo %DS_SET%-%DS_REMOVE%")
                : Shell.Run("echo $DS_SET-${DS_REMOVE:-%DS_REMOVE%}"))
            .WithEnvironment("DS_SET", "yes")
            .WithEnvironment("DS_REMOVE", null);

        var result = Unwrap(Terminal.Run(command));

        Assert.Equal("yes-%DS_REMOVE%", result.StandardOutput.Trim());
    }

    [Fact]
    public async Task Terminal_RunAsync_TimesOutAndKillsProcess()
    {
        var command = (OperatingSystem.IsWindows()
                ? PowerShell.Run("Start-Sleep -Seconds 30")
                : Shell.Run("sleep 30"))
            .WithTimeout(TimeSpan.FromMilliseconds(500));

        var clock = Stopwatch.StartNew();
        var result = await Terminal.RunAsync(command, ct: TestContext.Current.CancellationToken);

        Assert.IsType<TimeoutException>(ErrorOf(result));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}");
    }

    [Fact]
    public async Task Terminal_RunAsync_ThrowsOnCallerCancellation()
    {
        var command = OperatingSystem.IsWindows()
            ? PowerShell.Run("Start-Sleep -Seconds 30")
            : Shell.Run("sleep 30");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Terminal.RunAsync(command, ct: cts.Token));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}");
    }

    [Fact]
    public void Shell_Run_PassesQuotesThroughToTheShell()
    {
        var result = Unwrap(Terminal.Run(Shell.Run("echo \"a  b\"")));

        Assert.Equal("\"a  b\"", result.StandardOutput.Trim());
    }

    public static TheoryData<string> HostileArguments =>
    [
        "plain", "two words", "", "x & echo INJECTED", "a|b", "<in>out", "100%", "%PATH%", "!bang!",
        "^caret", "(paren)", "semi;colon", "comma,", "quote\"inside", "\"wrapped\"", @"back\slash\", @"trail\\",
        "star*?", "tab\there", "naïve ✓",
    ];

    [Theory]
    [MemberData(nameof(HostileArguments))]
    public void Shell_RunBatch_DeliversEachArgumentLiterally(string argument)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Batch files are Windows-only.");
        Assert.SkipUnless(Terminal.Exists("node"), "node prints the argv the batch shim received.");

        string dir = Path.Combine(Path.GetTempPath(), $"ds shim {Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string shim = Path.Combine(dir, "argv.cmd");
            File.WriteAllText(shim,
                "@node -e \"process.stdout.write(JSON.stringify(process.argv.slice(1)))\" %*\r\n");

            var result = Unwrap(Terminal.Run(Shell.RunBatch(shim, "first", argument, "last")));

            string[]? argv = System.Text.Json.JsonSerializer.Deserialize<string[]>(result.StandardOutput);
            Assert.Equal(["first", argument, "last"], argv ?? []);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Node_Npm_RunsThroughShim()
    {
        Assert.SkipUnless(Terminal.Exists("npm"), "npm is not installed.");

        var result = Unwrap(Terminal.Run(Node.Npm("--version")));

        Assert.Matches(@"^\d+\.\d+\.\d+", result.StandardOutput.Trim());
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

    [Fact]
    public void Terminal_Exists_ReportsPresentAndMissingPrograms()
    {
        Assert.True(Terminal.Exists("dotnet"));
        Assert.False(Terminal.Exists($"deepsigma-missing-{Guid.NewGuid():N}"));
    }

    [Fact]
    public void ProgramLocator_ReportsResolvedAndMissingPrograms()
    {
        using var process = Process.GetCurrentProcess();
        string executable = process.MainModule!.FileName;
        string missing = $"deepsigma-missing-{Guid.NewGuid():N}";
        var success = ProgramLocator.Locate(executable);
        var error = ProgramLocator.Locate(missing);

        Assert.True(success is SuccessResult<string> { Result: var path } && path == executable);
        Assert.True(error is ErrorResult { Exception: FileNotFoundException });
        Assert.True(ProgramLocator.Exists(executable));
        Assert.False(ProgramLocator.Exists(missing));
    }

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
}
