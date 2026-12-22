using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Shells;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Test;

public class ToolInfoTest
{
    private static readonly ToolInfo Missing = new("Missing Tool", $"deepsigma-missing-{Guid.NewGuid():N}")
    {
        WindowsInstall = "install-on-windows",
        MacOSInstall = "install-on-macos",
        LinuxInstall = "install-on-linux",
        Website = "https://example.invalid/install",
    };

    [Fact]
    public void InstallHint_UsesTheCurrentOperatingSystemsInstruction()
    {
        string expected = OperatingSystem.IsWindows() ? "install-on-windows"
            : OperatingSystem.IsMacOS() ? "install-on-macos"
            : "install-on-linux";

        Assert.Equal($"Install it with: {expected} (more options: https://example.invalid/install)", Missing.InstallHint);
    }

    [Fact]
    public void InstallHint_FallsBackToGeneralInstructionThenWebsiteThenGenericText()
    {
        var general = new ToolInfo("T", "t") { Install = "install-anywhere" };
        var website = new ToolInfo("T", "t") { Website = "https://example.invalid" };
        var nothing = new ToolInfo("T", "t");

        Assert.Equal("Install it with: install-anywhere", general.InstallHint);
        Assert.Equal("See https://example.invalid for installation instructions.", website.InstallHint);
        Assert.Equal("Install T and make sure 't' is on PATH.", nothing.InstallHint);
    }

    [Fact]
    public void IsInstalled_ReportsPresentAndMissingTools()
    {
        Assert.True(new ToolInfo(".NET", "dotnet").IsInstalled);
        Assert.False(Missing.IsInstalled);
    }

    [Fact]
    public void Run_WithMissingTool_ReturnsToolNotFoundWithoutStartingAnything()
    {
        string marker = Path.Combine(Path.GetTempPath(), $"ds-not-started-{Guid.NewGuid():N}");
        var command = Shell.Run($"echo started> \"{marker}\"").WithTool(Missing);

        var exception = ErrorOf(Terminal.Run(command));

        var notFound = Assert.IsType<ToolNotFoundException>(exception);
        Assert.IsAssignableFrom<ProcessStartException>(notFound);
        Assert.Same(Missing, notFound.Tool);
        Assert.Contains("Missing Tool was not found", notFound.Message);
        Assert.Contains(Missing.InstallHint, notFound.Message);
        Assert.False(File.Exists(marker), "The command should not have run.");
    }

    [Fact]
    public void Run_WithInstalledTool_RunsNormally()
    {
        var command = Shell.Run("echo tool-present").WithTool(new ToolInfo("Shell", OperatingSystem.IsWindows() ? "cmd" : "sh"));

        var result = Unwrap(Terminal.Run(command));

        Assert.Equal("tool-present", result.StandardOutput.Trim());
    }

    [Fact]
    public void ToolNotFound_ForAPath_SaysThePathDoesNotExist()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ds-missing-{Guid.NewGuid():N}", "tool.exe");

        var exception = new ToolNotFoundException(new ToolInfo("Thing", path));

        Assert.Contains($"'{path}' does not exist", exception.Message);
    }
}
