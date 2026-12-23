using DeepSigma.ProcessRunner;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.GitClient.Test;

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

    [Fact]
    public void Git_Run_DisablesPromptsAndOptionalLocks()
    {
        var command = Git.Run("fetch");

        Assert.Equal("0", command.Environment["GIT_TERMINAL_PROMPT"]);
        Assert.Equal("0", command.Environment["GIT_OPTIONAL_LOCKS"]);
    }

    [Fact]
    public void Clone_ReportsProgressAndAllowsLongRuns()
    {
        var command = Git.Clone("https://example.invalid/repo.git");

        Assert.Equal(["--no-pager", "clone", "--progress", "--", "https://example.invalid/repo.git"], command.Arguments);
        Assert.Equal(Git.CloneTimeout, command.Timeout);
        Assert.Same(Git.Tool, command.Tool);
    }

    [Fact]
    public void Clone_WithOptions_PassesBranchDepthAndDirectory()
    {
        var command = Git.Clone("https://example.invalid/repo.git", "target dir", branch: "dev", depth: 1);

        Assert.Equal(
            ["--no-pager", "clone", "--progress", "--branch", "dev", "--depth=1", "--", "https://example.invalid/repo.git", "target dir"],
            command.Arguments);
    }

    [Fact]
    public void Clone_TreatsARepositoryStartingWithDashAsARepositoryNotAnOption()
    {
        var args = Git.Clone("--upload-pack=touch /tmp/pwned").Arguments;

        Assert.True(args.IndexOf("--") < args.IndexOf("--upload-pack=touch /tmp/pwned"));
    }

    [Fact]
    public void StatusLogAndHasCommits_BuildMachineReadableCommands()
    {
        Assert.Equal(["--no-pager", "status", "--porcelain=v2", "--branch", "-z"], Git.Status().Arguments);
        Assert.Equal(["--no-pager", "log", "-z", "--max-count=5", $"--format={Git.LogFormat}"], Git.Log(5).Arguments);
        Assert.Equal(["--no-pager", "rev-parse", "--verify", "--quiet", "HEAD"], Git.HasCommits().Arguments);
        Assert.Equal([0, 1], Git.HasCommits().SuccessExitCodes);
    }

    [Fact]
    public void Clone_UsesTheSharedLongRunningTimeout_OtherCommandsUseTheDefault()
    {
        Assert.Equal(TerminalCommand.LongRunningTimeout, Git.CloneTimeout);
        Assert.Equal(TerminalCommand.DefaultTimeout, Git.Status().Timeout);
        Assert.Equal(TerminalCommand.DefaultTimeout, Git.Log(1).Timeout);
    }

    [Fact]
    public void Init_PassesTheBranchAndDirectory()
    {
        Assert.Equal(["--no-pager", "init", "--quiet"], Git.Init().Arguments);
        Assert.Equal(["--no-pager", "init", "--quiet", "--initial-branch=main", "--", "-odd dir"], Git.Init("-odd dir", "main").Arguments);
    }

    [Fact]
    public void Add_TreatsEveryPathAsAPath_AndNeedsAtLeastOne()
    {
        Assert.Equal(["--no-pager", "add", "--", "-file.txt", "dir with spaces"], Git.Add("-file.txt", "dir with spaces").Arguments);
        Assert.Equal(["--no-pager", "add", "--all"], Git.AddAll().Arguments);
        Assert.Throws<ArgumentException>(() => Git.Add());
    }

    [Fact]
    public void Commit_PassesTheMessageAsOneArgument()
    {
        Assert.Equal(["--no-pager", "commit", "--quiet", "--message=subject\n\nbody \"quoted\""], Git.Commit("subject\n\nbody \"quoted\"").Arguments);
        Assert.Equal(["--no-pager", "commit", "--quiet", "--allow-empty", "--message=m"], Git.Commit("m", allowEmpty: true).Arguments);
        Assert.Throws<ArgumentException>(() => Git.Commit(" "));
    }

    [Theory]
    [InlineData(GitPullMode.FastForwardOnly, new[] { "--ff-only" })]
    [InlineData(GitPullMode.Merge, new[] { "--no-rebase", "--no-edit" })]
    [InlineData(GitPullMode.Rebase, new[] { "--rebase" })]
    public void Pull_PassesTheModeAndNeverOpensAnEditor(GitPullMode mode, string[] modeArgs)
    {
        var command = Git.Pull(mode, "origin", "main");

        Assert.Equal(["--no-pager", "pull", "--progress", .. modeArgs, "origin", "main"], command.Arguments);
        Assert.Equal(TerminalCommand.LongRunningTimeout, command.Timeout);
    }

    [Fact]
    public void Push_PassesUpstreamRemoteAndBranch()
    {
        Assert.Equal(["--no-pager", "push", "--progress"], Git.Push().Arguments);
        Assert.Equal(["--no-pager", "push", "--progress", "--set-upstream", "origin", "feature/x"],
            Git.Push("origin", "feature/x", setUpstream: true).Arguments);
        Assert.Equal(TerminalCommand.LongRunningTimeout, Git.Push().Timeout);
    }

    [Fact]
    public void PullAndPush_RefuseValuesGitWouldReadAsOptions_AndABranchWithoutARemote()
    {
        Assert.Throws<ArgumentException>(() => Git.Push("--receive-pack=evil"));
        Assert.Throws<ArgumentException>(() => Git.Pull(remote: "origin", branch: "-x"));
        Assert.Throws<ArgumentException>(() => Git.Push(branch: "main"));
        Assert.Throws<ArgumentException>(() => Git.Init(initialBranch: "--bare"));
    }
}
