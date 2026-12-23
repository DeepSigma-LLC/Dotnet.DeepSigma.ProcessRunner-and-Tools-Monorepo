using DeepSigma.TestSupport;
using static DeepSigma.TestSupport.TestResults;
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner.Test;

/// <summary>
/// PythonEnvironment.CreateAsync with a fake runner: checks which commands run, in what order. Nothing is spawned.
/// </summary>
public class VirtualEnvTest : IDisposable
{
    private readonly TempDirectory _temp = new("ds-venv-plan-");
    private string _dir => _temp.Path;

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Requirements()
    {
        string file = Path.Combine(_dir, "requirements.txt");
        File.WriteAllText(file, "");
        return file;
    }

    [Fact]
    public async Task Pip_CreatesWithVenvModuleThenInstallsRequirementsThenPackages()
    {
        var runner = new FakeProcessRunner();
        string venv = Path.Combine(_dir, ".venv");
        var options = new VirtualEnvOptions { RequirementsFile = Requirements(), Packages = ["requests"], Installer = PythonInstaller.Pip };

        var result = await PythonEnvironment.CreateAsync(venv, options, runner: runner, ct: Ct);

        Assert.Equal(venv, Value(result).Path);
        Assert.Collection(runner.Commands,
            create =>
            {
                Assert.Equal(Python.Interpreter, create.FileName);
                Assert.Equal(["-m", "venv", venv], create.Arguments);
            },
            requirements => Assert.Equal(["-m", "pip", "install", "-r", Path.Combine(_dir, "requirements.txt")], requirements.Arguments),
            packages => Assert.Equal(["-m", "pip", "install", "requests"], packages.Arguments));
        Assert.Equal(new PythonEnvironment(venv).Interpreter, runner.Commands[1].FileName);
    }

    [Fact]
    public async Task Uv_CreatesSeededVenvAndInstallsIntoIt()
    {
        var runner = new FakeProcessRunner();
        string venv = Path.Combine(_dir, ".venv");
        var options = new VirtualEnvOptions { RequirementsFile = Requirements(), Installer = PythonInstaller.Uv };

        await PythonEnvironment.CreateAsync(venv, options, runner: runner, ct: Ct);

        Assert.Collection(runner.Commands,
            create =>
            {
                Assert.Equal(Uv.Tool.Executable, create.FileName);
                Assert.Equal(["venv", "--seed", venv], create.Arguments);
            },
            install =>
            {
                Assert.Equal(["pip", "install", "-r", Path.Combine(_dir, "requirements.txt")], install.Arguments);
                Assert.Equal(venv, install.Environment["VIRTUAL_ENV"]);
            });
    }

    [Fact]
    public async Task ExistingEnvironment_IsReusedButRequirementsAreStillInstalled()
    {
        var runner = new FakeProcessRunner();
        string venv = Path.Combine(_dir, ".venv");
        string interpreter = new PythonEnvironment(venv).Interpreter;
        Directory.CreateDirectory(Path.GetDirectoryName(interpreter)!);
        File.WriteAllText(interpreter, "not empty");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(interpreter, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        await PythonEnvironment.CreateAsync(venv, new VirtualEnvOptions { RequirementsFile = Requirements(), Installer = PythonInstaller.Pip },
            runner: runner, ct: Ct);

        var install = Assert.Single(runner.Commands);
        Assert.Equal(["-m", "pip", "install", "-r", Path.Combine(_dir, "requirements.txt")], install.Arguments);
    }

    [Fact]
    public async Task MissingRequirementsFile_FailsBeforeRunningAnything()
    {
        var runner = new FakeProcessRunner();

        var result = await PythonEnvironment.CreateAsync(Path.Combine(_dir, ".venv"),
            new VirtualEnvOptions { RequirementsFile = Path.Combine(_dir, "missing.txt") }, runner: runner, ct: Ct);

        Assert.IsAssignableFrom<FileNotFoundException>(Error(result));
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task FailedStep_StopsAndReturnsItsError()
    {
        var runner = new FakeProcessRunner { FailAt = 0 };

        var result = await PythonEnvironment.CreateAsync(Path.Combine(_dir, ".venv"),
            new VirtualEnvOptions { RequirementsFile = Requirements(), Installer = PythonInstaller.Pip }, runner: runner, ct: Ct);

        Assert.IsAssignableFrom<ProcessFailedException>(Error(result));
        Assert.Single(runner.Commands);
    }

    [Fact]
    public async Task Timeout_AppliesToEveryStep_OtherwiseEachCommandsDefault()
    {
        var withTimeout = new FakeProcessRunner();
        var withDefaults = new FakeProcessRunner();
        string venv = Path.Combine(_dir, ".venv");

        await PythonEnvironment.CreateAsync(venv, new VirtualEnvOptions { Packages = ["x"], Installer = PythonInstaller.Pip, Timeout = TimeSpan.FromHours(1) },
            runner: withTimeout, ct: Ct);
        await PythonEnvironment.CreateAsync(venv, new VirtualEnvOptions { Packages = ["x"], Installer = PythonInstaller.Pip },
            runner: withDefaults, ct: Ct);

        Assert.All(withTimeout.Commands, c => Assert.Equal(TimeSpan.FromHours(1), c.Timeout));
        Assert.Equal([TerminalCommand.DefaultTimeout, TerminalCommand.LongRunningTimeout], withDefaults.Commands.Select(c => c.Timeout));
    }

    [Fact]
    public async Task UnknownInstaller_IsRejectedBeforeRunningAnything()
    {
        var runner = new FakeProcessRunner();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => PythonEnvironment.CreateAsync(Path.Combine(_dir, ".venv"),
            new VirtualEnvOptions { Installer = (PythonInstaller)99 }, runner: runner, ct: Ct));
        Assert.Empty(runner.Commands);
    }
}
