using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using static DeepSigma.TestSupport.TestResults;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner.Test;

/// <summary>
/// Pure tests of the commands Python, PythonEnvironment and Uv builds. Nothing is spawned.
/// </summary>
public class PythonCommandTest
{
    [Fact]
    public void Python_SetsUnbufferedUtf8Environment()
    {
        var command = Python.Module("http.server", "8000");

        Assert.Equal(Python.Interpreter, command.FileName);
        Assert.Equal(["-m", "http.server", "8000"], command.Arguments);
        Assert.Equal("1", command.Environment["PYTHONUNBUFFERED"]);
        Assert.Equal("utf-8", command.Environment["PYTHONIOENCODING"]);
    }

    [Fact]
    public void Uv_RunsUvExecutableDirectlyWithPythonEnvironment()
    {
        var command = Uv.Run("pip", "list");

        Assert.Equal("uv", command.FileName);
        Assert.Equal(["pip", "list"], command.Arguments);
        Assert.Equal("1", command.Environment["PYTHONUNBUFFERED"]);
        Assert.Equal(["run", "s.py", "--flag"], Uv.RunScript("s.py", "--flag").Arguments);
        Assert.Equal(["sync", "--frozen"], Uv.Sync("--frozen").Arguments);
        Assert.Equal(["pip", "install", "requests"], Uv.PipInstall("requests").Arguments);
        Assert.Equal(["tool", "run", "ruff", "check"], Uv.RunTool("ruff", "check").Arguments);
    }

    [Fact]
    public void PythonEnvironment_UsesVenvInterpreterAndTargetsUvAtVenv()
    {
        var venv = Python.VirtualEnv(".venv");
        string expected = Path.Combine(Path.GetFullPath(".venv"),
            OperatingSystem.IsWindows() ? @"Scripts\python.exe" : "bin/python");

        Assert.Equal(expected, venv.Inline("print(1)").FileName);
        Assert.Equal(["-c", "print(1)"], venv.Inline("print(1)").Arguments);
        Assert.Equal(["-m", "pip", "install", "x"], venv.Pip("install", "x").Arguments);
        Assert.Equal(Path.GetFullPath(".venv"), venv.Uv("pip", "list").Environment["VIRTUAL_ENV"]);
    }

    [Fact]
    public void Commands_DeclareTheToolTheyRun()
    {
        Assert.Equal(Python.Interpreter, Python.Inline("1").Tool!.Executable);
        Assert.Same(Uv.Tool, Uv.Sync().Tool);

        var venv = Python.VirtualEnv(".venv");
        Assert.Equal(venv.Interpreter, venv.Script("s.py").Tool!.Executable);
        Assert.Same(Uv.Tool, venv.Uv("pip", "list").Tool);
    }

    [Fact]
    public void Run_InMissingVirtualEnv_ExplainsHowToCreateIt()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ds-missing-venv-{Guid.NewGuid():N}");

        var exception = Error(Terminal.Run(Python.VirtualEnv(path).Inline("print(1)")));

        var notFound = Assert.IsType<ToolNotFoundException>(exception);
        Assert.Contains($"python -m venv \"{path}\"", notFound.Message);
    }

    [Fact]
    public void PackageInstalls_AllowLongRuns_OtherCommandsUseTheDefault()
    {
        var venv = Python.VirtualEnv(".venv");

        Assert.All([Python.Pip("install", "x"), venv.Pip("install", "x"), Uv.Sync(), Uv.PipInstall("x")],
            c => Assert.Equal(TerminalCommand.LongRunningTimeout, c.Timeout));
        Assert.All([Python.Inline("1"), venv.Inline("1"), Uv.Run("--version"), Uv.RunScript("s.py")],
            c => Assert.Equal(TerminalCommand.DefaultTimeout, c.Timeout));
    }
}
