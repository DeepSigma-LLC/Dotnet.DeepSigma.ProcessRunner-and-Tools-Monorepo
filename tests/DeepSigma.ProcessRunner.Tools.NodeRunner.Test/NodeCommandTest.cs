using DeepSigma.ProcessRunner;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.NodeRunner.Test;

/// <summary>
/// Pure tests of the commands Node, Npm and Yarn build. Nothing is spawned.
/// </summary>
public class NodeCommandTest
{
    [Fact]
    public void Node_BuildsScriptAndInlineCommands()
    {
        var script = Node.Script("app.js", "--port", "80");

        Assert.Equal("node", script.FileName);
        Assert.Equal(["app.js", "--port", "80"], script.Arguments);
        Assert.Equal(["-e", "console.log(1)"], Node.Inline("console.log(1)").Arguments);
    }

    [Fact]
    public void PackageManagers_UseBatchShimOnlyOnWindows()
    {
        var npm = Npm.Install("left-pad");
        var yarn = Yarn.Add("left-pad");

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("cmd.exe", npm.FileName);
            Assert.Equal("cmd.exe", yarn.FileName);
        }
        else
        {
            Assert.Equal("npm", npm.FileName);
            Assert.Equal(["install", "left-pad"], npm.Arguments);
            Assert.Equal("yarn", yarn.FileName);
            Assert.Equal(["add", "left-pad"], yarn.Arguments);
        }
    }

    [Fact]
    public void Npm_RunScript_SeparatesScriptArgumentsWithDoubleDash()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows the arguments are folded into a cmd.exe command line.");

        Assert.Equal(["run", "build"], Npm.RunScript("build").Arguments);
        Assert.Equal(["run", "test", "--", "--watch"], Npm.RunScript("test", "--watch").Arguments);
        Assert.Equal(["ci"], Npm.CleanInstall().Arguments);
    }

    [Fact]
    public void Yarn_RunScript_PassesArgumentsDirectly()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows the arguments are folded into a cmd.exe command line.");

        Assert.Equal(["run", "test", "--watch"], Yarn.RunScript("test", "--watch").Arguments);
        Assert.Equal(["install"], Yarn.Install().Arguments);
    }

    [Fact]
    public void PackageManagers_OnWindows_PutEachArgumentInTheCommandLine()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows uses the batch shim.");

        string line = Npm.RunScript("test", "--watch").Arguments[^1];

        Assert.StartsWith("npm ", line);
        Assert.Contains("run", line);
        Assert.Contains("--watch", line);
    }

    [Fact]
    public void Commands_DeclareTheToolTheyRun()
    {
        Assert.Same(Node.Tool, Node.Inline("1").Tool);
        Assert.Same(Npm.Tool, Npm.Install().Tool);
        Assert.Same(Yarn.Tool, Yarn.Install().Tool);
        Assert.Equal("npm", Npm.Tool.Executable);
        Assert.Contains("npm install --global yarn", Yarn.Tool.InstallHint);
    }

    [Fact]
    public void Installs_AllowLongRuns_OtherCommandsUseTheDefault()
    {
        Assert.All([Npm.Install(), Npm.CleanInstall(), Yarn.Install(), Yarn.Add("left-pad")],
            c => Assert.Equal(TerminalCommand.LongRunningTimeout, c.Timeout));
        Assert.All([Npm.Run("--version"), Npm.RunScript("build"), Yarn.Run("--version"), Node.Inline("1")],
            c => Assert.Equal(TerminalCommand.DefaultTimeout, c.Timeout));
    }
}
