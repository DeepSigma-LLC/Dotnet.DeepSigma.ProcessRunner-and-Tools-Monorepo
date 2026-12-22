using System.Text;
using System.Text.RegularExpressions;

namespace DeepSigma.ProcessRunner.TerminalFactory;

/// <summary>
/// Provides methods to run commands in a shell environment, such as cmd.exe on Windows or /bin/sh on Unix-like systems.
/// This class is useful for executing shell built-in commands, handling pipes, and performing redirection.
/// </summary>
public static partial class Shell
{
    /// <summary>
    /// Runs a command line through the system shell. Use for builtins (echo, dir), pipes, redirection.
    /// The command line is interpreted by the shell exactly as written: never build it from untrusted input.
    /// </summary>
    /// <param name="commandLine">The command line, in cmd.exe syntax on Windows and sh syntax elsewhere.</param>
    public static TerminalCommand Run(string commandLine) => OperatingSystem.IsWindows()
        ? Cmd(commandLine)
        : new TerminalCommand { FileName = "/bin/sh", Arguments = ["-c", commandLine] };

    /// <summary>
    /// Runs a Windows batch file (.cmd/.bat), such as the npm or yarn shims, with each argument
    /// passed through literally. Characters like &amp;, |, %, ^ and quotes are escaped so cmd.exe
    /// cannot interpret them. CreateProcess cannot run batch files directly, so this goes through cmd.exe.
    /// </summary>
    /// <param name="batchFile">The batch file name or path, e.g. "npm" (resolved through PATHEXT) or "build.cmd".</param>
    /// <param name="args">Arguments, each delivered to the batch file's %* as one argument.</param>
    public static TerminalCommand RunBatch(string batchFile, params string[] args)
    {
        // The line is parsed by cmd twice: once for 'cmd /c', and again when the batch file expands %*.
        // So every metacharacter is caret-escaped twice (the approach used by Node's cross-spawn).
        var line = new StringBuilder(EscapeMeta(batchFile));
        foreach (var arg in args)
            line.Append(' ').Append(EscapeMeta(EscapeMeta(QuoteForCRuntime(arg))));

        return Cmd(line.ToString());
    }

    // /d skips AutoRun registry hooks, /s strips exactly the outer quotes, /c runs and exits.
    private static TerminalCommand Cmd(string commandLine) => new()
    {
        FileName = "cmd.exe",
        Arguments = ["/d", "/s", "/c", commandLine],
        VerbatimArguments = $"/d /s /c \"{commandLine}\"",
    };

    // Quote an argument so the C runtime (which node.exe and most programs use) parses it back exactly.
    private static string QuoteForCRuntime(string arg)
    {
        arg = BackslashesBeforeQuote().Replace(arg, m => m.Groups[1].Value + m.Groups[1].Value + "\\\"");
        arg = TrailingBackslashes().Replace(arg, m => m.Groups[1].Value + m.Groups[1].Value);
        return $"\"{arg}\"";
    }

    private static string EscapeMeta(string s) => CmdMetaCharacter().Replace(s, "^$1");

    [GeneratedRegex(@"(\\*)""")]
    private static partial Regex BackslashesBeforeQuote();

    [GeneratedRegex(@"(\\*)\z")]
    private static partial Regex TrailingBackslashes();

    [GeneratedRegex(@"([()\][%!^""`<>&|;, *?])")]
    private static partial Regex CmdMetaCharacter();
}
