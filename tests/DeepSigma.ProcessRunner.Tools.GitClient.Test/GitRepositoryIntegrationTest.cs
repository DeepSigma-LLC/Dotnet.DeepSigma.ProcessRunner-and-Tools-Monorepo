using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using Xunit;
using DeepSigma.TestSupport;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Tools.GitClient.Test;

/// <summary>
/// GitRepository against real git in a temporary repository. Skipped when git is not installed.
/// </summary>
public class GitRepositoryIntegrationTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A throwaway repository. Commits set their own identity and skip signing and hooks,
    /// so the developer's global git config cannot affect the tests.</summary>
    private sealed class TempRepo : IDisposable
    {
        private readonly TempDirectory _directory = new("ds-git-");

        public TempRepo(bool init = true)
        {
            Assert.SkipUnless(Git.Tool.IsInstalled, "git is not installed.");
            if (init) Run("init", "--quiet", "--initial-branch=main");
        }

        public string Path => _directory.Path;

        /// <summary>A path inside this temporary directory that does not exist yet, e.g. a clone target.</summary>
        public string Child(string name) => _directory.Child(name);

        public static TempRepo WithCommits(params string[] messages)
        {
            var repo = new TempRepo();
            for (int i = 0; i < messages.Length; i++)
            {
                repo.Write("file.txt", $"{i}\n");
                repo.Run("add", ".");
                repo.Commit(messages[i]);
            }
            return repo;
        }

        public void Run(params string[] args) => Value(Terminal.Run(Git.Run(args).In(Path)));

        public void Commit(string message) => Run(
            "-c", "user.name=Test Author", "-c", "user.email=author@example.invalid", "-c", "commit.gpgsign=false",
            "commit", "--quiet", "--no-verify", "--message", message);

        public void Write(string file, string contents) => _directory.Write(file, contents);

        public void Dispose() => _directory.Dispose(); // also clears git's read-only object files
    }

    [Fact]
    public async Task Status_InNewRepository_HasNoCommitAndIsClean()
    {
        using var repo = new TempRepo();

        var status = Value(await new GitRepository(repo.Path).StatusAsync(Ct));

        Assert.Equal(new GitBranch("main", null, null, 0, 0), status.Branch);
        Assert.True(status.IsClean);
    }

    [Fact]
    public async Task Status_ReportsStagedUnstagedRenamedDeletedAndUntrackedFiles()
    {
        using var repo = new TempRepo();
        repo.Write("keep.txt", "a\n");
        repo.Write("old.txt", "b\n");
        repo.Write("del.txt", "c\n");
        repo.Run("add", ".");
        repo.Commit("first");

        repo.Write("keep.txt", "a changed\n");
        repo.Run("mv", "old.txt", "new name.txt");
        repo.Run("rm", "--quiet", "del.txt");
        repo.Write("staged new.txt", "n\n");
        repo.Run("add", "staged new.txt");
        repo.Write("staged new.txt", "n changed\n");
        repo.Write("untracked file.txt", "u\n");

        var status = Value(await new GitRepository(repo.Path).StatusAsync(Ct));

        Assert.Equal("main", status.Branch.Name);
        Assert.NotNull(status.Branch.Commit);
        Assert.Equal(
        [
            new GitFileChange("del.txt", GitChangeKind.Deleted, GitChangeKind.Unmodified),
            new GitFileChange("keep.txt", GitChangeKind.Unmodified, GitChangeKind.Modified),
            new GitFileChange("new name.txt", GitChangeKind.Renamed, GitChangeKind.Unmodified, "old.txt"),
            new GitFileChange("staged new.txt", GitChangeKind.Added, GitChangeKind.Modified),
            new GitFileChange("untracked file.txt", GitChangeKind.Unmodified, GitChangeKind.Untracked),
        ], status.Changes.OrderBy(c => c.Path, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Status_ReportsDetachedHead()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "a\n");
        repo.Run("add", ".");
        repo.Commit("first");
        repo.Run("checkout", "--quiet", "--detach");

        var status = Value(await new GitRepository(repo.Path).StatusAsync(Ct));

        Assert.True(status.Branch.IsDetached);
        Assert.NotNull(status.Branch.Commit);
    }

    [Fact]
    public async Task Log_ReturnsCommitsNewestFirstWithAuthorAndMessage()
    {
        using var repo = new TempRepo();
        repo.Write("a.txt", "1\n");
        repo.Run("add", ".");
        repo.Commit("first commit");
        repo.Write("a.txt", "2\n");
        repo.Run("add", ".");
        repo.Commit("second: with | odd \"chars\"\n\nA body line.\nAnother line.");

        var commits = Value(await new GitRepository(repo.Path).LogAsync(ct: Ct));
        var latestOnly = Value(await new GitRepository(repo.Path).LogAsync(maxCount: 1, Ct));
        var status = Value(await new GitRepository(repo.Path).StatusAsync(Ct));

        Assert.Equal(["second: with | odd \"chars\"", "first commit"], commits.Select(c => c.Subject));
        Assert.Equal("A body line.\nAnother line.", commits[0].Body);
        Assert.Equal("", commits[1].Body);
        Assert.Equal(("Test Author", "author@example.invalid"), (commits[0].AuthorName, commits[0].AuthorEmail));
        Assert.Equal(status.Branch.Commit, commits[0].Hash);
        Assert.StartsWith(commits[0].ShortHash, commits[0].Hash);
        Assert.True(DateTimeOffset.Now - commits[0].AuthoredAt < TimeSpan.FromMinutes(5));
        Assert.Single(latestOnly);
    }

    [Fact]
    public async Task Log_InRepositoryWithoutCommits_IsEmpty()
    {
        using var repo = new TempRepo();

        var commits = Value(await new GitRepository(repo.Path).LogAsync(ct: Ct));

        Assert.Empty(commits);
    }

    [Fact]
    public async Task Clone_CopiesTheRepositoryAndReportsProgress()
    {
        using var source = TempRepo.WithCommits("first", "second");
        using var target = new TempRepo(init: false);
        List<string> progress = [];

        var clone = Value(await GitRepository.CloneAsync(source.Path, target.Child("copy"), onOutput: line => progress.Add(line.Text), ct: Ct));

        var status = Value(await clone.StatusAsync(Ct));
        var log = Value(await clone.LogAsync(ct: Ct));
        Assert.Equal(target.Child("copy"), clone.Path);
        Assert.Equal(("main", "origin/main", 0, 0), (status.Branch.Name, status.Branch.Upstream, status.Branch.Ahead, status.Branch.Behind));
        Assert.True(status.IsClean);
        Assert.Equal(["second", "first"], log.Select(c => c.Subject));
        Assert.Contains(progress, line => line.StartsWith("Cloning into", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Clone_ChecksOutTheRequestedBranch()
    {
        using var source = TempRepo.WithCommits("first");
        source.Run("branch", "dev");
        using var target = new TempRepo(init: false);

        var clone = Value(await GitRepository.CloneAsync(source.Path, target.Child("copy"), branch: "dev", ct: Ct));

        Assert.Equal("dev", Value(await clone.StatusAsync(Ct)).Branch.Name);
    }

    [Fact]
    public async Task Clone_WithDepth_FetchesOnlyRecentHistory()
    {
        using var source = TempRepo.WithCommits("first", "second", "third");
        using var target = new TempRepo(init: false);
        string fileUrl = new Uri(source.Path).AbsoluteUri; // git ignores --depth for plain local paths

        var clone = Value(await GitRepository.CloneAsync(fileUrl, target.Child("copy"), depth: 1, ct: Ct));

        Assert.Equal(["third"], Value(await clone.LogAsync(ct: Ct)).Select(c => c.Subject));
    }

    [Fact]
    public async Task Clone_OfMissingRepository_IsAnError()
    {
        using var target = new TempRepo(init: false);

        var result = await GitRepository.CloneAsync(target.Child("does-not-exist"), target.Child("copy"), ct: Ct);

        Assert.True(result is ErrorResult { Exception: ProcessFailedException { ExitCode: 128 } }, $"{result}");
    }

    [Fact]
    public async Task Status_OutsideARepository_IsAnError()
    {
        Assert.SkipUnless(Git.Tool.IsInstalled, "git is not installed.");
        using var dir = new TempDirectory("ds-not-a-repo-");

        var result = await new GitRepository(dir.Path).StatusAsync(Ct);

        Assert.True(result is ErrorResult { Exception: ProcessFailedException { ExitCode: 128 } },
            $"Expected exit code 128 (is the temp directory inside a git repository?): {result}");
    }

    /// <summary>Sets a local identity and turns off signing, so commits work whatever the global git config says.</summary>
    private static void UseTestIdentity(GitRepository repo)
    {
        foreach (var (key, value) in new[] { ("user.name", "Test Author"), ("user.email", "author@example.invalid"), ("commit.gpgsign", "false") })
            Value(Terminal.Run(Git.Run("config", key, value).In(repo.Path)));
    }

    /// <summary>A bare repository to push to, and two clones of it with a test identity.</summary>
    private static async Task<(TempRepo Root, GitRepository First, GitRepository Second)> RemoteWithTwoClones()
    {
        var root = TempRepo.WithCommits("initial");
        string remote = root.Child("remote.git");
        root.Run("clone", "--quiet", "--bare", "--", root.Path, remote);

        var first = Value(await GitRepository.CloneAsync(remote, root.Child("first"), ct: Ct));
        var second = Value(await GitRepository.CloneAsync(remote, root.Child("second"), ct: Ct));
        UseTestIdentity(first);
        UseTestIdentity(second);
        return (root, first, second);
    }

    private static async Task<GitCommit> CommitFile(GitRepository repo, string file, string contents, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, file), contents, Ct);
        Value(await repo.AddAsync(file, Ct));
        return Value(await repo.CommitAsync(message, ct: Ct));
    }

    [Fact]
    public async Task Init_CreatesTheDirectoryAndRepositoryWithTheInitialBranch()
    {
        using var dir = new TempRepo(init: false);

        var repo = Value(await GitRepository.InitAsync(dir.Child("new repo"), initialBranch: "trunk", ct: Ct));

        Assert.Equal(dir.Child("new repo"), repo.Path);
        Assert.Equal("trunk", Value(await repo.StatusAsync(Ct)).Branch.Name);
    }

    [Fact]
    public async Task AddAndCommit_ReturnTheNewCommitWithTheMessageKeptExactly()
    {
        using var dir = new TempRepo(init: false);
        var repo = Value(await GitRepository.InitAsync(dir.Child("repo"), "main", ct: Ct));
        UseTestIdentity(repo);
        dir.Write(Path.Combine("repo", "-leading dash.txt"), "a\n");
        dir.Write(Path.Combine("repo", "not staged.txt"), "b\n");

        Value(await repo.AddAsync("-leading dash.txt", Ct));
        var commit = Value(await repo.CommitAsync("Subject \"quoted\"\n\nBody line one.\nBody line two.", ct: Ct));

        var status = Value(await repo.StatusAsync(Ct));
        Assert.Equal("Subject \"quoted\"", commit.Subject);
        Assert.Equal("Body line one.\nBody line two.", commit.Body);
        Assert.Equal(status.Branch.Commit, commit.Hash);
        Assert.Equal([new GitFileChange("not staged.txt", GitChangeKind.Unmodified, GitChangeKind.Untracked)], status.Changes);
    }

    [Fact]
    public async Task AddAll_StagesNewModifiedAndDeletedFiles()
    {
        using var dir = new TempRepo(init: false);
        var repo = Value(await GitRepository.InitAsync(dir.Child("repo"), "main", ct: Ct));
        UseTestIdentity(repo);
        await CommitFile(repo, "keep.txt", "1\n", "first");
        await CommitFile(repo, "delete me.txt", "1\n", "second");
        Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));

        File.WriteAllText(Path.Combine(repo.Path, "keep.txt"), "2\n");
        File.Delete(Path.Combine(repo.Path, "delete me.txt"));
        File.WriteAllText(Path.Combine(repo.Path, "sub", "new.txt"), "n\n");
        Value(await repo.AddAllAsync(Ct));

        Assert.Equal(
        [
            new GitFileChange("delete me.txt", GitChangeKind.Deleted, GitChangeKind.Unmodified),
            new GitFileChange("keep.txt", GitChangeKind.Modified, GitChangeKind.Unmodified),
            new GitFileChange("sub/new.txt", GitChangeKind.Added, GitChangeKind.Unmodified),
        ], Value(await repo.StatusAsync(Ct)).Changes.OrderBy(c => c.Path, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Commit_WithNothingStaged_FailsUnlessEmptyCommitsAreAllowed()
    {
        using var dir = new TempRepo(init: false);
        var repo = Value(await GitRepository.InitAsync(dir.Child("repo"), "main", ct: Ct));
        UseTestIdentity(repo);
        await CommitFile(repo, "a.txt", "a\n", "first");

        var nothing = await repo.CommitAsync("nothing staged", ct: Ct);
        var empty = Value(await repo.CommitAsync("empty on purpose", allowEmpty: true, ct: Ct));

        Assert.True(nothing is ErrorResult { Exception: ProcessFailedException { ExitCode: 1 } }, $"{nothing}");
        Assert.Equal("empty on purpose", empty.Subject);
    }

    [Fact]
    public async Task PushThenPull_MovesCommitsBetweenClones()
    {
        var (root, first, second) = await RemoteWithTwoClones();
        using var cleanup = root;
        List<string> progress = [];

        var pushed = await CommitFile(first, "shared.txt", "from first\n", "from first");
        Value(await first.PushAsync(onOutput: line => progress.Add(line.Text), ct: Ct));
        Value(await second.PullAsync(ct: Ct));

        Assert.Equal(pushed.Hash, Value(await second.LogAsync(1, Ct))[0].Hash);
        Assert.Equal("from first", File.ReadAllText(Path.Combine(second.Path, "shared.txt")).TrimEnd()); // core.autocrlf may add \r
        Assert.NotEmpty(progress);
    }

    [Fact]
    public async Task DivergedBranches_PushIsRejected_FastForwardPullFails_RebasePullSucceeds()
    {
        var (root, first, second) = await RemoteWithTwoClones();
        using var cleanup = root;
        await CommitFile(first, "a.txt", "a\n", "on first");
        Value(await first.PushAsync(ct: Ct));
        var local = await CommitFile(second, "b.txt", "b\n", "on second");

        var rejected = await second.PushAsync(ct: Ct);
        var fastForward = await second.PullAsync(ct: Ct);
        Value(await second.PullAsync(GitPullMode.Rebase, ct: Ct));
        Value(await second.PushAsync(ct: Ct));

        Assert.True(rejected is ErrorResult { Exception: ProcessFailedException }, $"{rejected}");
        Assert.True(fastForward is ErrorResult { Exception: ProcessFailedException }, $"{fastForward}");
        var log = Value(await second.LogAsync(ct: Ct));
        Assert.Equal(["on second", "on first", "initial"], log.Select(c => c.Subject));
        Assert.NotEqual(local.Hash, log[0].Hash); // rebased, so a new commit
    }

    [Fact]
    public async Task PushAsync_ToANewBranchWithSetUpstream_TracksIt()
    {
        var (root, first, _) = await RemoteWithTwoClones();
        using var cleanup = root;
        Value(await Terminal.RunAsync(Git.Run("switch", "--quiet", "-c", "feature/x").In(first.Path), ct: Ct));
        await CommitFile(first, "f.txt", "f\n", "feature");

        Value(await first.PushAsync("origin", "feature/x", setUpstream: true, ct: Ct));

        var branch = Value(await first.StatusAsync(Ct)).Branch;
        Assert.Equal(("origin/feature/x", 0, 0), (branch.Upstream, branch.Ahead, branch.Behind));
    }

    [Fact]
    public async Task Status_ForMissingDirectory_SaysTheDirectoryIsMissing()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"ds-missing-repo-{Guid.NewGuid():N}");

        var result = await new GitRepository(missing).StatusAsync(Ct);

        Assert.True(result is ErrorResult { Exception: DirectoryNotFoundException });
    }
}
