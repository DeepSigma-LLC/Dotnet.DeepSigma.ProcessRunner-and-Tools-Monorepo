namespace DeepSigma.ProcessRunner.TerminalFactory;


/// <summary>
/// Provides methods to run commands in a shell environment, such as cmd.exe on Windows or /bin/sh on Unix-like systems.
/// This class is useful for executing shell built-in commands, handling pipes, and performing redirection.
/// </summary>
public static class Shell
{
    /// <summary>
    /// Runs a command line through the system shell. Use for builtins (echo, dir), pipes, redirection.
    /// </summary>
    /// <param name="commandLine"></param>
    /// <returns></returns>
    public static TerminalCommand Run(string commandLine) => System.OperatingSystem.IsWindows()
        // /d skips AutoRun registry hooks, /s normalizes quote handling, /c runs and exits.
        ? new TerminalCommand { FileName = "cmd.exe", Arguments = ["/d", "/s", "/c", commandLine] }
        : new TerminalCommand { FileName = "/bin/sh", Arguments = ["-c", commandLine] };
}