using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.GitClient.Test;

/// <summary>
/// GitRepository against real git in a temporary repository. Skipped when git is not installed.
/// </summary>
public class GitRepositoryIntegrationTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static T Value<T>(ResultMonad<T> result) => result switch
    {
        SuccessResult<T> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected result."),
    };

    /// <summary>A throwaway repository. Commits set their own identity and skip signing and hooks,
    /// so the developer's global git config cannot affect the tests.</summary>
    private sealed class TempRepo : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("ds-git-").FullName;

        public TempRepo(bool init = true)
        {
            Assert.SkipUnless(Git.Tool.IsInstalled, "git is not installed.");
            if (init) Run("init", "--quiet", "--initial-branch=main");
        }

        /// <summary>A path inside this temporary directory that does not exist yet, e.g. a clone target.</summary>
        public string Child(string name) => System.IO.Path.Combine(Path, name);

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

        public void Run(params string[] args) => Unwrap(Terminal.Run(Git.Run(args).In(Path)));

        public void Commit(string message) => Run(
            "-c", "user.name=Test Author", "-c", "user.email=author@example.invalid", "-c", "commit.gpgsign=false",
            "commit", "--quiet", "--no-verify", "--message", message);

        public void Write(string file, string contents) => File.WriteAllText(System.IO.Path.Combine(Path, file), contents);

        public void Dispose()
        {
            // git marks object files read-only, which Directory.Delete refuses on Windows.
            foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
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
        string dir = Directory.CreateTempSubdirectory("ds-not-a-repo-").FullName;
        try
        {
            var result = await new GitRepository(dir).StatusAsync(Ct);

            Assert.True(result is ErrorResult { Exception: ProcessFailedException { ExitCode: 128 } },
                $"Expected exit code 128 (is the temp directory inside a git repository?): {result}");
        }
        finally
        {
            Directory.Delete(dir);
        }
    }

    [Fact]
    public async Task Status_ForMissingDirectory_SaysTheDirectoryIsMissing()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"ds-missing-repo-{Guid.NewGuid():N}");

        var result = await new GitRepository(missing).StatusAsync(Ct);

        Assert.True(result is ErrorResult { Exception: DirectoryNotFoundException });
    }
}
