using DeepSigma.ProcessRunner;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.DotnetRunner.Test;

/// <summary>
/// Pure tests of the commands Dotnet and DotnetScript builds. Nothing is spawned.
/// </summary>
public class DotnetCommandTest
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
    public void Dotnet_AllCommandsDeclareTheDotnetTool()
    {
        TerminalCommand[] commands =
        [
            Dotnet.Run("--info"), Dotnet.Build("s.cs"), DotnetScript.Run("s.cs"),
            DotnetScript.RunSource("1"), DotnetScript.CleanArtifacts(),
        ];

        Assert.All(commands, c => Assert.Same(Dotnet.Tool, c.Tool));
        Assert.True(Dotnet.Tool.IsInstalled);
    }

    [Fact]
    public void BuildAndTest_AllowLongRuns_OtherCommandsUseTheDefault()
    {
        Assert.Equal(TerminalCommand.LongRunningTimeout, Dotnet.Build("app.sln").Timeout);
        Assert.Equal(TerminalCommand.LongRunningTimeout, Dotnet.Test("app.sln").Timeout);
        Assert.Equal(TerminalCommand.DefaultTimeout, Dotnet.Run("--info").Timeout);
    }
}
