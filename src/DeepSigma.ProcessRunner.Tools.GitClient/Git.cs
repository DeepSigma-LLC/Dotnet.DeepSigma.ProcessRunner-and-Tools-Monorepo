using DeepSigma.ProcessRunner;
using System.Collections.Immutable;
using System.Globalization;

namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// Git commands. Git is not a shell, so you can run it directly without going through cmd.exe or sh.
/// For typed, parsed results use <see cref="GitRepository"/>; use this class to build a command yourself.
/// Run the command in the repository with <see cref="TerminalCommand.In"/>.
/// </summary>
public static class Git
{
    /// <summary>The git executable, with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new("Git", "git")
    {
        WindowsInstall = "winget install --id Git.Git -e",
        MacOSInstall = "brew install git",
        LinuxInstall = "sudo apt install git (or your distribution's package manager)",
        Website = "https://git-scm.com/downloads",
    };

    private static readonly ImmutableDictionary<string, string?> RequiredEnvironment =
        ImmutableDictionary<string, string?>.Empty
            // Fail instead of prompting for credentials: nobody can answer a prompt on a redirected pipe.
            .Add("GIT_TERMINAL_PROMPT", "0")
            // Don't take optional locks (e.g. 'status' refreshing the index), so reading never
            // collides with the user's own git commands with "index.lock exists".
            .Add("GIT_OPTIONAL_LOCKS", "0");

    /// <summary>
    /// The --format used by <see cref="Log"/>: fields separated by the unit separator (0x1F),
    /// commits separated by NUL ('-z'), so subjects and bodies can contain anything.
    /// </summary>
    internal const string LogFormat = "%H%x1f%h%x1f%an%x1f%ae%x1f%aI%x1f%s%x1f%b";

    /// <summary>
    /// Runs a Git command with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to git, e.g. "status", "--short".</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs git with paging and credential prompts disabled.</returns>
    public static TerminalCommand Run(params string[] args) => new()
    {
        FileName = Tool.Executable,
        // --no-pager: git will otherwise try to page and hang against a pipe.
        Arguments = ["--no-pager", .. args],
        Environment = RequiredEnvironment,
        Tool = Tool,
        // Note: 'git clone' writes progress to stderr on SUCCESS; success is judged by exit code only.
    };

    /// <summary>
    /// Machine-readable status of the working tree and branch ('git status --porcelain=v2 --branch -z'),
    /// which <see cref="GitRepository.StatusAsync"/> parses. The format is stable across git versions and
    /// languages, and NUL-separated so any file name is safe.
    /// </summary>
    /// <returns>A <see cref="TerminalCommand"/> that reports the status.</returns>
    public static TerminalCommand Status() => Run("status", "--porcelain=v2", "--branch", "-z");

    /// <summary>
    /// The most recent commits on the current branch in a machine-readable format, which
    /// <see cref="GitRepository.LogAsync"/> parses.
    /// </summary>
    /// <param name="maxCount">How many commits to return at most.</param>
    /// <returns>A <see cref="TerminalCommand"/> that lists the commits.</returns>
    public static TerminalCommand Log(int maxCount) =>
        Run("log", "-z", $"--max-count={maxCount.ToString(CultureInfo.InvariantCulture)}", $"--format={LogFormat}");

    /// <summary>How long <see cref="Clone"/> may run by default. Clones are far slower than most commands.</summary>
    public static readonly TimeSpan CloneTimeout = TerminalCommand.LongRunningTimeout;

    /// <summary>
    /// Clones a repository ('git clone'). Progress is reported on stderr even though the output is not a
    /// terminal ('--progress'), so an output callback can show it. Times out after <see cref="CloneTimeout"/>;
    /// change it with <see cref="TerminalCommand.WithTimeout"/>. Private repositories need stored credentials
    /// (e.g. Git Credential Manager or an SSH key): git will not prompt for a password.
    /// </summary>
    /// <param name="repository">The repository to clone: a URL or a local path.</param>
    /// <param name="directory">Where to clone to. Null lets git name it after the repository, in the working directory.</param>
    /// <param name="branch">The branch (or tag) to check out instead of the remote's default branch.</param>
    /// <param name="depth">Only fetch this many recent commits (a shallow clone). Null fetches the full history.</param>
    /// <returns>A <see cref="TerminalCommand"/> that clones the repository.</returns>
    public static TerminalCommand Clone(string repository, string? directory = null, string? branch = null, int? depth = null)
    {
        List<string> args = ["clone", "--progress"];
        if (branch is not null)
            args.AddRange(["--branch", branch]);
        if (depth is { } d)
            args.Add($"--depth={d.ToString(CultureInfo.InvariantCulture)}");

        // '--' ends the options, so a repository value starting with '-' (e.g. "--upload-pack=...")
        // is treated as a repository, never as an option git would act on.
        args.AddRange(["--", repository]);
        if (directory is not null)
            args.Add(directory);

        return Run([.. args]).WithTimeout(CloneTimeout);
    }

    /// <summary>
    /// Checks whether HEAD points at a commit ('git rev-parse --verify --quiet HEAD'): exit code 0 if it does,
    /// 1 in a repository with no commits yet.
    /// </summary>
    /// <returns>A <see cref="TerminalCommand"/> that checks for a commit.</returns>
    public static TerminalCommand HasCommits() =>
        Run("rev-parse", "--verify", "--quiet", "HEAD").WithSuccessExitCodes(0, 1);

    /// <summary>
    /// Creates a repository ('git init'), or reinitializes an existing one, which is harmless.
    /// </summary>
    /// <param name="directory">Where to create it; created if missing. Null uses the working directory.</param>
    /// <param name="initialBranch">The name of the first branch. Null uses git's configured default.</param>
    /// <returns>A <see cref="TerminalCommand"/> that creates the repository.</returns>
    public static TerminalCommand Init(string? directory = null, string? initialBranch = null)
    {
        List<string> args = ["init", "--quiet"];
        if (initialBranch is not null)
            args.Add($"--initial-branch={NotAnOption(initialBranch, nameof(initialBranch))}");
        if (directory is not null)
            args.AddRange(["--", directory]);
        return Run([.. args]);
    }

    /// <summary>
    /// Stages files ('git add'). Paths are relative to the working directory and may be directories or
    /// git pathspecs (e.g. "*.cs"). A path starting with '-' is treated as a path, never an option.
    /// </summary>
    /// <param name="paths">The files or directories to stage. At least one.</param>
    /// <returns>A <see cref="TerminalCommand"/> that stages the files.</returns>
    public static TerminalCommand Add(params IEnumerable<string> paths)
    {
        string[] list = [.. paths];
        if (list.Length == 0)
            throw new ArgumentException("Specify at least one path to add.", nameof(paths));
        return Run(["add", "--", .. list]);
    }

    /// <summary>
    /// Stages every change in the whole working tree, including new and deleted files ('git add --all'),
    /// whatever the working directory is inside the repository.
    /// </summary>
    /// <returns>A <see cref="TerminalCommand"/> that stages everything.</returns>
    public static TerminalCommand AddAll() => Run("add", "--all");

    /// <summary>
    /// Commits the staged changes ('git commit'). The message is used exactly as given, including
    /// line breaks; git never opens an editor. Fails (exit code 1) when nothing is staged, unless
    /// <paramref name="allowEmpty"/> is true, and (exit code 128) when no user name and email are configured.
    /// </summary>
    /// <param name="message">The commit message: a subject line, optionally followed by a blank line and a body.</param>
    /// <param name="allowEmpty">Commit even when nothing is staged.</param>
    /// <returns>A <see cref="TerminalCommand"/> that creates the commit.</returns>
    public static TerminalCommand Commit(string message, bool allowEmpty = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return allowEmpty
            ? Run("commit", "--quiet", "--allow-empty", $"--message={message}")
            : Run("commit", "--quiet", $"--message={message}");
    }

    /// <summary>
    /// Fetches and integrates the upstream branch ('git pull'). Never opens an editor. Times out after
    /// <see cref="TerminalCommand.LongRunningTimeout"/>; change it with <see cref="TerminalCommand.WithTimeout"/>.
    /// Needs stored credentials for private remotes, like <see cref="Clone"/>.
    /// </summary>
    /// <param name="mode">How to integrate the remote changes. The default only fast-forwards, so it never
    /// creates a merge commit or a conflict; it fails (exit code 128) when the branches have diverged.</param>
    /// <param name="remote">The remote to pull from, e.g. "origin". Null uses the branch's upstream.</param>
    /// <param name="branch">The remote branch to pull. Requires <paramref name="remote"/>.</param>
    /// <returns>A <see cref="TerminalCommand"/> that pulls.</returns>
    public static TerminalCommand Pull(GitPullMode mode = GitPullMode.FastForwardOnly, string? remote = null, string? branch = null)
    {
        List<string> args = ["pull", "--progress"];
        args.AddRange(mode switch
        {
            GitPullMode.FastForwardOnly => ["--ff-only"],
            GitPullMode.Merge => ["--no-rebase", "--no-edit"],
            GitPullMode.Rebase => ["--rebase"],
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        });
        args.AddRange(RemoteAndBranch(remote, branch));
        return Run([.. args]).WithTimeout(TerminalCommand.LongRunningTimeout);
    }

    /// <summary>
    /// Pushes commits to a remote ('git push'). Never force-pushes: a push the remote rejects because it
    /// has commits you don't fails (exit code 1). Times out after <see cref="TerminalCommand.LongRunningTimeout"/>;
    /// change it with <see cref="TerminalCommand.WithTimeout"/>. Needs stored credentials, like <see cref="Clone"/>.
    /// </summary>
    /// <param name="remote">The remote to push to, e.g. "origin". Null uses the branch's upstream.</param>
    /// <param name="branch">The branch to push. Requires <paramref name="remote"/>. Null pushes the current branch.</param>
    /// <param name="setUpstream">Make the pushed branch the current branch's upstream, so later pulls and pushes
    /// need no arguments. Use it for the first push of a new branch.</param>
    /// <returns>A <see cref="TerminalCommand"/> that pushes.</returns>
    public static TerminalCommand Push(string? remote = null, string? branch = null, bool setUpstream = false)
    {
        List<string> args = ["push", "--progress"];
        if (setUpstream)
            args.Add("--set-upstream");
        args.AddRange(RemoteAndBranch(remote, branch));
        return Run([.. args]).WithTimeout(TerminalCommand.LongRunningTimeout);
    }

    // pull and push take remote and branch as positional arguments, where a value starting with '-'
    // would be read as an option. Refuse those rather than rely on every git version honouring '--'.
    private static IEnumerable<string> RemoteAndBranch(string? remote, string? branch)
    {
        if (branch is not null && remote is null)
            throw new ArgumentException("A branch needs a remote too, e.g. remote: \"origin\".", nameof(branch));
        if (remote is not null)
            yield return NotAnOption(remote, nameof(remote));
        if (branch is not null)
            yield return NotAnOption(branch, nameof(branch));
    }

    private static string NotAnOption(string value, string parameter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameter);
        if (value.StartsWith('-'))
            throw new ArgumentException($"'{value}' starts with '-', so git would read it as an option.", parameter);
        return value;
    }
}
