using Xunit;

namespace DeepSigma.ProcessRunner.Test;

/// <summary>
/// Pure tests of TerminalCommand validation. Nothing is spawned.
/// </summary>
public class TerminalCommandTest
{
    [Theory]
    [InlineData("bash", new[] { "script.sh" })]
    [InlineData("sh", new[] { "-c", "echo hi" })]
    [InlineData("pwsh", new[] { "-NoProfile", "-File", "x.ps1" })]
    [InlineData("powershell", new[] { "-command", "Get-Date" })]
    [InlineData("cmd", new[] { "/C", "dir" })]
    public void Raw_AllowsShellsThatAreGivenSomethingToRun(string shell, string[] args)
    {
        Assert.Equal(shell, TerminalCommand.Raw(shell, args).FileName);
    }

    [Theory]
    [InlineData("bash", new string[0])]
    [InlineData("pwsh", new[] { "-NoProfile" })]
    [InlineData("cmd.exe", new[] { "/d" })]
    public void Raw_RejectsShellsWithNothingToRun(string shell, string[] args)
    {
        Assert.Throws<ArgumentException>(() => TerminalCommand.Raw(shell, args));
    }

    [Theory]
    [InlineData("npm.cmd")]
    [InlineData("build.BAT")]
    public void Raw_RejectsBatchFilesOnWindows(string file)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Batch files are a Windows concern.");
        Assert.Throws<ArgumentException>(() => TerminalCommand.Raw(file));
    }

    [Fact]
    public void Timeouts_DefaultToFiveMinutesWithThirtyForLongRunningOperations()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), TerminalCommand.DefaultTimeout);
        Assert.Equal(TimeSpan.FromMinutes(30), TerminalCommand.LongRunningTimeout);
        Assert.Equal(TerminalCommand.DefaultTimeout, TerminalCommand.Raw("git", "status").Timeout);
    }
}
