using DeepSigma.ProcessRunner;
using System.Collections.Immutable;
using System.Globalization;

namespace DeepSigma.GitClient;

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
}
