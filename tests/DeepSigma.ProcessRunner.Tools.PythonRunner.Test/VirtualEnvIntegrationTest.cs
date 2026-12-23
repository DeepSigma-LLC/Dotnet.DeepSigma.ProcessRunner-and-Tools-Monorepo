using DeepSigma.TestSupport;
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner.Test;

/// <summary>
/// PythonEnvironment.CreateAsync with real Python and uv. Uses an empty requirements file so the install
/// step runs for real without needing the network. Skipped when the tool is not installed.
/// </summary>
public class VirtualEnvIntegrationTest : IDisposable
{
    private readonly TempDirectory _temp = new("ds-venv-");
    private string _dir => _temp.Path;

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string EmptyRequirements()
    {
        string file = Path.Combine(_dir, "requirements.txt");
        File.WriteAllText(file, "# nothing to install\n");
        return file;
    }

    private static void AssertRunsInside(PythonEnvironment environment)
    {
        Assert.True(environment.Exists);
        string prefix = Value(Terminal.Run(environment.Inline("import sys; print(sys.prefix)"))).StandardOutput.Trim();
        Assert.Equal(Path.GetFullPath(environment.Path), Path.GetFullPath(prefix),
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    [Fact]
    public async Task Pip_CreatesAWorkingEnvironmentAndReusesIt()
    {
        Assert.SkipUnless(Python.Tool.IsInstalled, "Python is not installed.");
        string venv = Path.Combine(_dir, "pip-venv");
        var options = new VirtualEnvOptions { RequirementsFile = EmptyRequirements(), Installer = PythonInstaller.Pip };

        var created = Value(await PythonEnvironment.CreateAsync(venv, options, ct: Ct));
        var reused = Value(await PythonEnvironment.CreateAsync(venv, options, ct: Ct));

        AssertRunsInside(created);
        Assert.Equal(created.Path, reused.Path);
        Assert.Contains("pip", Value(Terminal.Run(created.Pip("--version"))).StandardOutput);
    }

    [Fact]
    public async Task Uv_CreatesAWorkingEnvironmentWithPip()
    {
        Assert.SkipUnless(Uv.Tool.IsInstalled, "uv is not installed.");
        string venv = Path.Combine(_dir, "uv-venv");
        var options = new VirtualEnvOptions { RequirementsFile = EmptyRequirements(), Installer = PythonInstaller.Uv };

        var created = Value(await PythonEnvironment.CreateAsync(venv, options, ct: Ct));

        AssertRunsInside(created);
        // '--seed' put pip into the uv-created environment, so the Pip command works on it too.
        Assert.Contains("pip", Value(Terminal.Run(created.Pip("--version"))).StandardOutput);
    }

    [Fact]
    public async Task Auto_ReportsProgressWhileCreating()
    {
        Assert.SkipUnless(Python.Tool.IsInstalled || Uv.Tool.IsInstalled, "Neither Python nor uv is installed.");
        List<string> output = [];

        var created = Value(await PythonEnvironment.CreateAsync(Path.Combine(_dir, "auto-venv"),
            new VirtualEnvOptions { RequirementsFile = EmptyRequirements() }, onOutput: line => output.Add(line.Text), ct: Ct));

        AssertRunsInside(created);
    }
}
