using DeepSigma.ProcessRunner.TerminalFactory;
using Xunit;

namespace DeepSigma.ProcessRunner.Test;

/// <summary>
/// Pure tests of the commands each factory builds. Nothing is spawned.
/// </summary>
public class FactoryCommandTest
{
    [Fact]
    public void Dotnet_BuildAndTest_PassProjectAndNoLogo()
    {
        Assert.Equal(["build", "app.csproj", "--nologo"], Dotnet.Build("app.csproj").Arguments);
        Assert.Equal(["test", "app.csproj", "--nologo"], Dotnet.Test("app.csproj").Arguments);
    }

    [Fact]
    public void DotnetScript_Run_UsesFileFlagAndSeparatesScriptArgs()
    {
        Assert.Equal(["run", "--file", "s.cs"], DotnetScript.Run("s.cs").Arguments);
        Assert.Equal(["run", "--file", "s.cs", "--", "--verbose"], DotnetScript.Run("s.cs", "--verbose").Arguments);
        Assert.Equal(["run", "--no-restore", "--file", "s.cs"], DotnetScript.RunCached("s.cs").Arguments);
    }

    [Fact]
    public void Dotnet_AllCommandsShareTheSameEnvironment()
    {
        TerminalCommand[] commands =
        [
            Dotnet.Run("--info"), Dotnet.Build("s.cs"), Dotnet.Test("t.csproj"),
            DotnetScript.Run("s.cs"), DotnetScript.RunCached("s.cs"), DotnetScript.RunSource("1"),
            DotnetScript.ConvertToProject("s.cs"), DotnetScript.CleanArtifacts(),
        ];

        Assert.All(commands, c =>
        {
            Assert.Equal("dotnet", c.FileName);
            Assert.Equal("1", c.Environment["DOTNET_NOLOGO"]);
            Assert.Equal("1", c.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]);
        });
    }

    [Fact]
    public void DotnetScript_CleanArtifacts_UsesFileBasedAppsSubcommand()
    {
        Assert.Equal(["clean", "file-based-apps", "--days", "30"], DotnetScript.CleanArtifacts().Arguments);
        Assert.Equal(["clean", "file-based-apps", "--days", "7", "--dry-run"], DotnetScript.CleanArtifacts(7, dryRun: true).Arguments);
    }

    [Fact]
    public void DotnetScript_RunSource_PipesSourceToStdin()
    {
        var command = DotnetScript.RunSource("Console.WriteLine(1);");

        Assert.Equal(["run", "-"], command.Arguments);
        Assert.Equal("Console.WriteLine(1);", command.StandardInput);
        Assert.Equal("1", command.Environment["DOTNET_NOLOGO"]);
    }

    [Fact]
    public void Git_Run_DisablesPager()
    {
        var command = GitCommand.Run("log", "-1");

        Assert.Equal("git", command.FileName);
        Assert.Equal(["--no-pager", "log", "-1"], command.Arguments);
    }

    [Fact]
    public void PowerShell_Run_IsNonInteractiveWithoutProfile()
    {
        var command = PowerShell.Run("Get-Date");

        Assert.Contains(command.FileName, new[] { "pwsh", "powershell" });
        Assert.Equal(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", "Get-Date"], command.Arguments);
    }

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
        Assert.Equal(["tool", "run", "ruff", "check"], Uv.Tool("ruff", "check").Arguments);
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
    public void Node_Npm_UsesBatchShimOnlyOnWindows()
    {
        var command = Node.Npm("install", "left-pad");

        if (OperatingSystem.IsWindows())
            Assert.Equal("cmd.exe", command.FileName);
        else
            Assert.Equal(("npm", new[] { "install", "left-pad" }), (command.FileName, command.Arguments.ToArray()));
    }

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
}
