using DeepSigma.ProcessRunner;

namespace DeepSigma.GitClient;

/// <summary>
/// Git commands. Git is not a shell, so you can run it directly without going through cmd.exe or sh.
/// </summary>
public static class Git
{
    /// <summary>
    /// Runs a Git command with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to git, e.g. "status", "--short".</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs git with paging disabled.</returns>
    public static TerminalCommand Run(params string[] args) => new()
    {
        FileName = "git",
        // --no-pager: git will otherwise try to page and hang against a pipe.
        Arguments = ["--no-pager", .. args],
        // Note: 'git clone' writes progress to stderr on SUCCESS; success is judged by exit code only.
    };
}