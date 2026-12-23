using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Internal;

namespace DeepSigma.ProcessRunner.Tools.GitClient;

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
    /// missing credentials or a non-empty directory; <see cref="ProcessTimeoutException"/>, with the progress so far; or a missing git install).</returns>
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
        return (await runner.RunAsync(command, onOutput, ct).ConfigureAwait(false))
            .Map(_ => new GitRepository(fullPath, runner));
    }

    /// <summary>
    /// Creates a repository and opens it. Running it on an existing repository is harmless.
    /// </summary>
    /// <param name="directory">Where to create the repository; created if missing.</param>
    /// <param name="initialBranch">The name of the first branch, e.g. "main". Null uses git's configured default.</param>
    /// <param name="runner">Runs git. Defaults to <see cref="SystemProcessRunner.Instance"/>.</param>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The repository, or an error (e.g. a missing git install).</returns>
    public static async Task<ResultMonad<GitRepository>> InitAsync(
        string directory,
        string? initialBranch = null,
        IProcessRunner? runner = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        runner ??= SystemProcessRunner.Instance;
        string fullPath = System.IO.Path.GetFullPath(directory);
        return (await runner.RunAsync(Git.Init(fullPath, initialBranch), null, ct).ConfigureAwait(false))
            .Map(_ => new GitRepository(fullPath, runner));
    }

    /// <summary>
    /// Stages a file or directory ('git add'). See <see cref="Git.Add"/>.
    /// </summary>
    /// <param name="path">The file or directory, relative to <see cref="Path"/> or absolute.</param>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>git's output, or an error, e.g. a path that matches no files (<see cref="ProcessFailedException"/>).</returns>
    public Task<ResultMonad<ProcessResult>> AddAsync(string path, CancellationToken ct = default) =>
        AddAsync([path], ct);

    /// <summary>
    /// Stages files or directories ('git add'). See <see cref="Git.Add"/>.
    /// </summary>
    /// <param name="paths">The files or directories, relative to <see cref="Path"/> or absolute. At least one.</param>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>git's output, or an error, e.g. a path that matches no files (<see cref="ProcessFailedException"/>).</returns>
    public Task<ResultMonad<ProcessResult>> AddAsync(IEnumerable<string> paths, CancellationToken ct = default) =>
        RunAsync(Git.Add(paths), ct);

    /// <summary>
    /// Stages every change in the repository, including new and deleted files ('git add --all').
    /// </summary>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>git's output, or an error (see <see cref="StatusAsync"/>).</returns>
    public Task<ResultMonad<ProcessResult>> AddAllAsync(CancellationToken ct = default) =>
        RunAsync(Git.AddAll(), ct);

    /// <summary>
    /// Commits the staged changes and returns the new commit. The message is kept exactly as given,
    /// including line breaks. See <see cref="Git.Commit"/>.
    /// </summary>
    /// <param name="message">The commit message: a subject line, optionally followed by a blank line and a body.</param>
    /// <param name="allowEmpty">Commit even when nothing is staged.</param>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The new commit, or an error: <see cref="ProcessFailedException"/> with exit code 1 when nothing is
    /// staged, or 128 when git has no user name and email configured.</returns>
    public async Task<ResultMonad<GitCommit>> CommitAsync(string message, bool allowEmpty = false, CancellationToken ct = default)
    {
        var commit = Git.Commit(message, allowEmpty); // validates before anything runs
        if (await RunAsync(commit, ct).ConfigureAwait(false) is ErrorResult failed)
            return failed;

        return (await LogAsync(1, ct).ConfigureAwait(false)).Bind<IReadOnlyList<GitCommit>, GitCommit>(commits =>
            commits.Count == 1
                ? new SuccessResult<GitCommit>(commits[0])
                : new ErrorResult(new InvalidOperationException("git reported a commit, but the log is empty.")));
    }

    /// <summary>
    /// Fetches and integrates the upstream branch. See <see cref="Git.Pull"/>.
    /// </summary>
    /// <param name="mode">How to integrate remote changes. The default only fast-forwards: it never creates a
    /// merge commit or a conflict, and fails (<see cref="ProcessFailedException"/>) when the branches have diverged.</param>
    /// <param name="remote">The remote, e.g. "origin". Null uses the current branch's upstream.</param>
    /// <param name="branch">The remote branch. Requires <paramref name="remote"/>.</param>
    /// <param name="timeout">How long the pull may run. Null uses <see cref="TerminalCommand.LongRunningTimeout"/>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> means no limit.</param>
    /// <param name="onOutput">Optional callback for git's progress lines as they arrive.</param>
    /// <param name="ct">Cancels the pull and stops git. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>git's output, or an error (e.g. no upstream, diverged branches, missing credentials).</returns>
    public Task<ResultMonad<ProcessResult>> PullAsync(
        GitPullMode mode = GitPullMode.FastForwardOnly,
        string? remote = null,
        string? branch = null,
        TimeSpan? timeout = null,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default)
    {
        var command = Git.Pull(mode, remote, branch);
        return RunAsync(timeout is { } t ? command.WithTimeout(t) : command, ct, onOutput);
    }

    /// <summary>
    /// Pushes commits to a remote. Never force-pushes. See <see cref="Git.Push"/>.
    /// </summary>
    /// <param name="remote">The remote, e.g. "origin". Null uses the current branch's upstream.</param>
    /// <param name="branch">The branch to push. Requires <paramref name="remote"/>. Null pushes the current branch.</param>
    /// <param name="setUpstream">Make the pushed branch the current branch's upstream. Use it for a new branch's first push.</param>
    /// <param name="timeout">How long the push may run. Null uses <see cref="TerminalCommand.LongRunningTimeout"/>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> means no limit.</param>
    /// <param name="onOutput">Optional callback for git's progress lines as they arrive.</param>
    /// <param name="ct">Cancels the push and stops git. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>git's output, or an error (e.g. no upstream, the remote has commits you don't, missing credentials).</returns>
    public Task<ResultMonad<ProcessResult>> PushAsync(
        string? remote = null,
        string? branch = null,
        bool setUpstream = false,
        TimeSpan? timeout = null,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default)
    {
        var command = Git.Push(remote, branch, setUpstream);
        return RunAsync(timeout is { } t ? command.WithTimeout(t) : command, ct, onOutput);
    }

    /// <summary>
    /// The current branch (name, commit, upstream, ahead/behind) and every changed, untracked or conflicted file.
    /// </summary>
    /// <param name="ct">Cancels the call. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The status, or an error: a missing directory, a directory that is not a repository
    /// (<see cref="ProcessFailedException"/>, exit code 128), or a missing git install.</returns>
    public async Task<ResultMonad<GitStatus>> StatusAsync(CancellationToken ct = default)
    {
        return (await RunAsync(Git.Status(), ct).ConfigureAwait(false))
            .Bind(result => Parse(() => GitStatusParser.Parse(result.StandardOutput)));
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

        // 'git log' fails in a repository with no commits. Ask git directly instead of matching
        // its error message, which is translated into the user's language.
        if (output is ErrorResult { Exception: ProcessFailedException } failed)
        {
            var check = await RunAsync(Git.HasCommits(), ct).ConfigureAwait(false);
            return check is SuccessResult<ProcessResult> { Result.ExitCode: 1 }
                ? new SuccessResult<IReadOnlyList<GitCommit>>(Array.Empty<GitCommit>())
                : failed;
        }

        return output.Bind(result => Parse(() => GitLogParser.Parse(result.StandardOutput)));
    }

    private Task<ResultMonad<ProcessResult>> RunAsync(TerminalCommand command, CancellationToken ct, Action<OutputLine>? onOutput = null)
    {
        // Without this check a missing directory surfaces as "could not start git", which is misleading.
        if (!Directory.Exists(Path))
            return Task.FromResult<ResultMonad<ProcessResult>>(
                new ErrorResult(new DirectoryNotFoundException($"The repository directory '{Path}' does not exist.")));

        return _runner.RunAsync(command.In(Path), onOutput, ct);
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
}
