using DeepSigma.TestSupport;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.GitClient.Test;

/// <summary>
/// CloneAsync passes its timeout to git. A fake runner records the command; nothing is cloned.
/// </summary>
public class GitCloneTimeoutTest
{
    public static TheoryData<TimeSpan?, TimeSpan> Timeouts => new()
    {
        { null, Git.CloneTimeout },
        { TimeSpan.FromHours(2), TimeSpan.FromHours(2) },
        { Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan },
    };

    [Theory]
    [MemberData(nameof(Timeouts))]
    public async Task CloneAsync_PassesTheTimeoutToGit(TimeSpan? timeout, TimeSpan expected)
    {
        var runner = new FakeProcessRunner();

        await GitRepository.CloneAsync("https://example.invalid/repo.git", "target", timeout: timeout, runner: runner,
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(expected, Assert.Single(runner.Commands).Timeout);
    }
}
