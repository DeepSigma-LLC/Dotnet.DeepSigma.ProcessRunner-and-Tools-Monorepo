using Xunit;

namespace DeepSigma.GitClient.Test;

/// <summary>
/// Pure tests of the commands Git builds. Nothing is spawned.
/// </summary>
public class GitCommandTest
{
    [Fact]
    public void Git_Run_DisablesPager()
    {
        var command = Git.Run("log", "-1");

        Assert.Equal("git", command.FileName);
        Assert.Equal(["--no-pager", "log", "-1"], command.Arguments);
    }

    [Fact]
    public void Git_Run_DeclaresGitTool()
    {
        var command = Git.Run("status");

        Assert.Same(Git.Tool, command.Tool);
        Assert.Equal("git", command.Tool!.Executable);
        Assert.Contains("git-scm.com", Git.Tool.InstallHint);
    }
}
