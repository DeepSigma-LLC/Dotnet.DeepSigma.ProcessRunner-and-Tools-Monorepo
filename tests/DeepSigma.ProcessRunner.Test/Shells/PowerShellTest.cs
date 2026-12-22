using DeepSigma.ProcessRunner.Shells;
using Xunit;

namespace DeepSigma.ProcessRunner.Test.Shells;

/// <summary>
/// Pure tests of the commands PowerShell builds. Nothing is spawned.
/// </summary>
public class PowerShellTest
{
    [Fact]
    public void PowerShell_Run_IsNonInteractiveWithoutProfile()
    {
        var command = PowerShell.Run("Get-Date");

        Assert.Contains(command.FileName, new[] { "pwsh", "powershell" });
        Assert.Equal(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", "Get-Date"], command.Arguments);
    }
}
