using Xunit;

namespace DeepSigma.ProcessRunner.Tools.GitClient.Test;

/// <summary>
/// Parsing tests against output captured from git 2.45 (status) or written to git's documented format.
/// </summary>
public class GitParserTest
{
    [Fact]
    public void Status_ParsesBranchAndEveryKindOfChange()
    {
        // Captured from a real repository: deleted (staged), modified (unstaged), renamed to a name with a space,
        // added then modified, untracked.
        string output = string.Join('\0',
            "# branch.oid 5992ed33ab4b08036e01789e3fa8c5079d4bda29",
            "# branch.head main",
            "1 D. N... 100644 000000 000000 f2ad6c76f0115a6ba5b00456a849810e7ec0af20 0000000000000000000000000000000000000000 del.txt",
            "1 .M N... 100644 100644 100644 78981922613b2afb6025042ff6bd878ac1994e85 78981922613b2afb6025042ff6bd878ac1994e85 keep.txt",
            "2 R. N... 100644 100644 100644 61780798228d17af2d34fce4cfbdf35556832472 61780798228d17af2d34fce4cfbdf35556832472 R100 new name.txt",
            "old.txt",
            "1 AM N... 000000 100644 100644 0000000000000000000000000000000000000000 8ba3a16384aacc37d01564b28401755ce8053f51 staged new.txt",
            "? untracked.txt",
            "");

        var status = GitStatusParser.Parse(output);

        Assert.Equal(new GitBranch("main", "5992ed33ab4b08036e01789e3fa8c5079d4bda29", null, 0, 0), status.Branch);
        Assert.Equal(
        [
            new GitFileChange("del.txt", GitChangeKind.Deleted, GitChangeKind.Unmodified),
            new GitFileChange("keep.txt", GitChangeKind.Unmodified, GitChangeKind.Modified),
            new GitFileChange("new name.txt", GitChangeKind.Renamed, GitChangeKind.Unmodified, "old.txt"),
            new GitFileChange("staged new.txt", GitChangeKind.Added, GitChangeKind.Modified),
            new GitFileChange("untracked.txt", GitChangeKind.Unmodified, GitChangeKind.Untracked),
        ], status.Changes);
        Assert.False(status.IsClean);
        Assert.True(status.Changes[3].HasStagedChanges && status.Changes[3].HasUnstagedChanges);
        Assert.True(status.Changes[4].IsUntracked && !status.Changes[4].HasUnstagedChanges);
    }

    [Fact]
    public void Status_ParsesUpstreamAheadBehindAndConflicts()
    {
        string output = string.Join('\0',
            "# branch.oid 1111111111111111111111111111111111111111",
            "# branch.head feature/x",
            "# branch.upstream origin/feature/x",
            "# branch.ab +2 -3",
            "u UU N... 100644 100644 100644 100644 aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb cccccccccccccccccccccccccccccccccccccccc both changed.txt",
            "");

        var status = GitStatusParser.Parse(output);

        Assert.Equal(new GitBranch("feature/x", "1111111111111111111111111111111111111111", "origin/feature/x", 2, 3), status.Branch);
        var conflict = Assert.Single(status.Changes);
        Assert.Equal(new GitFileChange("both changed.txt", GitChangeKind.Unmerged, GitChangeKind.Unmerged, IsConflicted: true), conflict);
        Assert.True(status.HasConflicts);
    }

    [Fact]
    public void Status_ReportsDetachedHeadAndRepositoriesWithoutCommits()
    {
        var detached = GitStatusParser.Parse("# branch.oid 2222222222222222222222222222222222222222\0# branch.head (detached)\0");
        var empty = GitStatusParser.Parse("# branch.oid (initial)\0# branch.head main\0");

        Assert.True(detached.Branch.IsDetached);
        Assert.Null(empty.Branch.Commit);
        Assert.True(empty.IsClean);
    }

    [Fact]
    public void Log_ParsesFieldsAndKeepsSpecialCharactersInMessages()
    {
        const char F = '\u001f';
        string output =
            $"5992ed33ab4b08036e01789e3fa8c5079d4bda29{F}5992ed3{F}Probe{F}probe@example.invalid{F}2026-12-22T12:16:54-08:00{F}first commit{F}body line\n\0" +
            $"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa{F}aaaaaaa{F}Zoë{F}z@example.invalid{F}2026-12-21T08:00:00+01:00{F}subject | with: odd \"chars\"{F}\0";

        var commits = GitLogParser.Parse(output);

        Assert.Equal(2, commits.Count);
        Assert.Equal(new GitCommit("5992ed33ab4b08036e01789e3fa8c5079d4bda29", "5992ed3", "Probe", "probe@example.invalid",
            new DateTimeOffset(2026, 12, 22, 12, 16, 54, TimeSpan.FromHours(-8)), "first commit", "body line"), commits[0]);
        Assert.Equal("Zoë", commits[1].AuthorName);
        Assert.Equal("subject | with: odd \"chars\"", commits[1].Subject);
        Assert.Equal("", commits[1].Body);
    }

    [Fact]
    public void Log_RejectsMalformedRecords()
    {
        Assert.Throws<FormatException>(() => GitLogParser.Parse("not a log record\0"));
    }
}
