using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Shells;
using System.Diagnostics;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Test;

public class TerminalTest
{
    [Fact]
    public async Task Terminal_GetOutputAsync_ReturnsTrimmedStdout()
    {
        var result = await Terminal.GetOutputAsync(Shell.Run("echo deepsigma-result"), CancellationToken.None);

        Assert.True(result is SuccessResult<string> { Result: "deepsigma-result" });
    }

    [Fact]
    public async Task Terminal_RunAsync_CapturesExitCodeStdoutAndStderr()
    {
        var result = Value(await Terminal.RunAsync(Shell.Run("echo out&& echo err 1>&2"), ct: TestContext.Current.CancellationToken));

        Assert.Equal(0, result.ExitCode);
        Assert.True(result.IsSuccess);
        Assert.Equal("out", result.StandardOutput.Trim());
        Assert.Equal("err", result.StandardError.Trim());
    }

    [Fact]
    public void Terminal_Run_ReturnsProcessFailedExceptionWithResultOnNonzeroExit()
    {
        var exception = Error(Terminal.Run(Shell.Run("echo boom 1>&2&& exit 17")));

        var failed = Assert.IsType<ProcessFailedException>(exception);
        Assert.Equal(17, failed.ExitCode);
        Assert.Equal("boom", failed.Result.StandardError.Trim());
        Assert.Contains("Exit code 17", failed.Message);
    }

    [Fact]
    public void Terminal_Run_HonorsCustomSuccessExitCodes()
    {
        var result = Value(Terminal.Run(Shell.Run("exit 3").WithSuccessExitCodes(0, 3)));

        Assert.Equal(3, result.ExitCode);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void Terminal_Run_ReturnsStartExceptionWhenExecutableIsMissing()
    {
        var result = Terminal.Run(TerminalCommand.Raw($"deepsigma-missing-{Guid.NewGuid():N}"));

        Assert.IsType<ProcessStartException>(Error(result));
    }

    [Fact]
    public void Terminal_Run_WritesStandardInput()
    {
        var command = OperatingSystem.IsWindows()
            ? Shell.Run("findstr .")
            : Shell.Run("cat");

        var result = Value(Terminal.Run(command.WithStandardInput("piped-in\n")));

        Assert.Equal("piped-in", result.StandardOutput.Trim());
    }

    [Fact]
    public void Terminal_Run_StreamsLinesThroughCallback()
    {
        List<OutputLine> lines = [];

        Value(Terminal.Run(Shell.Run("echo one&& echo two"), lines.Add));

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

        var result = Value(Terminal.Run(command));

        Assert.Equal("yes-%DS_REMOVE%", result.StandardOutput.Trim());
    }

    [Fact]
    public async Task Terminal_RunAsync_TimesOutKillsProcessAndKeepsOutputSoFar()
    {
        var command = (OperatingSystem.IsWindows()
                ? Shell.Run("echo started& ping -n 30 127.0.0.1 > nul")
                : Shell.Run("echo started; sleep 30"))
            .WithTimeout(TimeSpan.FromSeconds(2));

        var clock = Stopwatch.StartNew();
        var result = await Terminal.RunAsync(command, ct: TestContext.Current.CancellationToken);

        var timeout = Assert.IsType<ProcessTimeoutException>(Error(result));
        Assert.IsAssignableFrom<TimeoutException>(timeout);
        Assert.Equal("started", timeout.Result.StandardOutput.Trim());
        Assert.False(timeout.Result.IsSuccess);
        Assert.Equal(TimeSpan.FromSeconds(2), timeout.Timeout);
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
    public void Terminal_Exists_ReportsPresentAndMissingPrograms()
    {
        Assert.True(Terminal.Exists("dotnet"));
        Assert.False(Terminal.Exists($"deepsigma-missing-{Guid.NewGuid():N}"));
    }
}
