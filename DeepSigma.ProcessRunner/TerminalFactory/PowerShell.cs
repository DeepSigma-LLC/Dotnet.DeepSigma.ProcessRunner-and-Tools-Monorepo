namespace DeepSigma.ProcessRunner.TerminalFactory;

/// <summary>
/// Powershell command line execution. Use for builtins (echo, dir), pipes, redirection.
/// </summary>
public static class PowerShell
{
    // pwsh (7+) if present, else Windows PowerShell 5.1.
    private static string Exe => Terminal.Exists("pwsh") ? "pwsh" : "powershell";

    /// <summary>
    /// Runs a command line through PowerShell. Use for builtins (echo, dir), pipes, redirection.
    /// </summary>
    /// <param name="script"></param>
    /// <returns></returns>
    public static TerminalCommand Run(string script) => new()
    {
        FileName = Exe,
        // -NoProfile: don't execute the user's profile (slow, and can print junk into your stdout).
        // -NonInteractive: fail instead of prompting, which would otherwise hang forever.
        // -Command: without it, PowerShell opens a REPL and ignores you.
        Arguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script],
    };

    /// <summary>
    /// Runs a PowerShell script file with the specified arguments. Use for builtins (echo, dir), pipes, redirection.
    /// </summary>
    /// <param name="scriptPath"></param>
    /// <param name="args"></param>
    /// <returns></returns>
    public static TerminalCommand File(string scriptPath, params string[] args) => new()
    {
        FileName = Exe,
        Arguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath, .. args],
    };
}
