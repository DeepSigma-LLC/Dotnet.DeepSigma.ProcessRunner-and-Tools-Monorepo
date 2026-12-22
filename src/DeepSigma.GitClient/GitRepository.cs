using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.GitClient;

/// <summary>
/// A git repository on disk, with typed results for common queries. Commands run with credential
/// prompts and optional locks disabled (see <see cref="Git.Run"/>), so reading never hangs or blocks the
/// user's own git commands. A missing git install fails with <see cref="ToolNotFoundException"/>.
/// </summary>
/// <param name="path">The repository's root, or any directory inside it.</param>
/// <param name="runner">Runs git. Defaults to <see cref="SystemProcessRunner.Instance"/>; pass a fake in tests.</param>
public sealed class GitRepository(string path, IProcessRunner? runner = null)
{
    private readonly IProcessRunner _runner = runner ?? SystemProcessRunner.Instance;

    /// <summary>The full path the repository was opened at.</summary>
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    /// <summary>
    /// Clones a repository and opens the clone. See <see cref="Git.Clone"/> for timeouts and credentials.
    /// </summary>
    /// <param name="repository">The repository to clone: a URL or a local path.</param>
    /// <param name="directory">Where to clone to. Must not exist yet, or be empty.</param>
    /// <param name="branch">The branch (or tag) to check out instead of the remote's default branch.</param>
    /// <param name="depth">Only fetch this many recent commits (a shallow clone). Null fetches the full history.</param>
    /// <param name="timeout">How long the clone may run before git is stopped. Null uses <see cref="Git.CloneTimeout"/>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> means no limit. (It is nullable because C# does not allow a
    /// <see cref="TimeSpan"/> value as a parameter default.)</param>
    /// <param name="onOutput">Optional callback for git's progress lines (written to stderr) as they arrive.</param>
    /// <param name="runner">Runs git. Defaults to <see cref="SystemProcessRunner.Instance"/>.</param>
    /// <param name="ct">Cancels the clone and stops git. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The cloned repository, or an error (e.g. <see cref="ProcessFailedException"/> for a bad URL,
    /// missing credentials or a non-empty directory; <see cref="TimeoutException"/>; or a missing git install).</returns>
    public static async Task<ResultMonad<GitRepository>> CloneAsync(
        string repository,
        string directory,
        string? branch = null,
        int? depth = null,
        TimeSpan? timeout = null,
        Action<OutputLine>? onOutput = null,
        IProcessRunner? runner = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        runner ??= SystemProcessRunner.Instance;
        string fullPath = System.IO.Path.GetFullPath(directory);
        var command = Git.Clone(repository, fullPath, branch, depth).WithTimeout(timeout ?? Git.CloneTimeout);
        var result = await runner.RunAsync(command, onOutput, ct).ConfigureAwait(false);
        return result switch
        {
            SuccessResult<ProcessResult> => new SuccessResult<GitRepository>(new GitRepository(fullPath, runner)),
            ErrorResult error => error,
            _ => Unexpected(),
        };
    }

    /// <summary>
    /// The current branch (name, commit, upstream, ahead/behind) and every changed, untracked or conflicted file.
    /// </summary>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The status, or an error: a missing directory, a directory that is not a repository
    /// (<see cref="ProcessFailedException"/>, exit code 128), or a missing git install.</returns>
    public async Task<ResultMonad<GitStatus>> StatusAsync(CancellationToken ct = default)
    {
        var output = await RunAsync(Git.Status(), ct).ConfigureAwait(false);
        return output switch
        {
            SuccessResult<ProcessResult> { Result: { } result } => Parse(() => GitStatusParser.Parse(result.StandardOutput)),
            ErrorResult error => error,
            _ => Unexpected(),
        };
    }

    /// <summary>
    /// The most recent commits on the current branch, newest first. A repository with no commits yet
    /// returns an empty list rather than an error.
    /// </summary>
    /// <param name="maxCount">How many commits to return at most. Must be at least 1.</param>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The commits, or an error (see <see cref="StatusAsync"/>).</returns>
    public async Task<ResultMonad<IReadOnlyList<GitCommit>>> LogAsync(int maxCount = 20, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCount, 1);

        var output = await RunAsync(Git.Log(maxCount), ct).ConfigureAwait(false);
        switch (output)
        {
            case SuccessResult<ProcessResult> { Result: { } result }:
                return Parse(() => GitLogParser.Parse(result.StandardOutput));

            case ErrorResult { Exception: ProcessFailedException } error:
                // 'git log' fails in a repository with no commits. Ask git directly instead of matching
                // its error message, which is translated into the user's language.
                var check = await RunAsync(Git.HasCommits(), ct).ConfigureAwait(false);
                return check is SuccessResult<ProcessResult> { Result.ExitCode: 1 }
                    ? new SuccessResult<IReadOnlyList<GitCommit>>(Array.Empty<GitCommit>())
                    : error;

            case ErrorResult error:
                return error;

            default:
                return Unexpected();
        }
    }

    private Task<ResultMonad<ProcessResult>> RunAsync(TerminalCommand command, CancellationToken ct)
    {
        // Without this check a missing directory surfaces as "could not start git", which is misleading.
        if (!Directory.Exists(Path))
            return Task.FromResult<ResultMonad<ProcessResult>>(
                new ErrorResult(new DirectoryNotFoundException($"The repository directory '{Path}' does not exist.")));

        return _runner.RunAsync(command.In(Path), null, ct);
    }

    private static ResultMonad<T> Parse<T>(Func<T> parse)
    {
        try
        {
            return new SuccessResult<T>(parse());
        }
        catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException)
        {
            return new ErrorResult(new FormatException($"Could not parse git's output: {ex.Message}", ex));
        }
    }

    private static ErrorResult Unexpected() => new(new InvalidOperationException("Unexpected result."));
}
