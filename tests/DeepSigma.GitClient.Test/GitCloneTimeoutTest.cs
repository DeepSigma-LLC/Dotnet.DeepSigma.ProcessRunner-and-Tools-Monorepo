using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Execution;
using Xunit;

namespace DeepSigma.GitClient.Test;

/// <summary>
/// CloneAsync passes its timeout to git. A recording runner captures the command; nothing is cloned.
/// </summary>
public class GitCloneTimeoutTest
{
    private sealed class RecordingRunner : IProcessRunner
    {
        public TerminalCommand? Command { get; private set; }

        public Task<ResultMonad<ProcessResult>> RunAsync(
            TerminalCommand command, Action<OutputLine>? onOutput = null, CancellationToken ct = default)
        {
            Command = command;
            return Task.FromResult<ResultMonad<ProcessResult>>(
                new SuccessResult<ProcessResult>(new ProcessResult(command.ToString(), 0, true, "", "", TimeSpan.Zero)));
        }
    }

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
        var runner = new RecordingRunner();

        await GitRepository.CloneAsync("https://example.invalid/repo.git", "target", timeout: timeout, runner: runner,
            ct: TestContext.Current.CancellationToken);

        Assert.Equal(expected, runner.Command!.Timeout);
    }
}
