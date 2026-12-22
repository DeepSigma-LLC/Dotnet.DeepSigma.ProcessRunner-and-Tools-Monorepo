namespace DeepSigma.ProcessRunner.Shells;

/// <summary>
/// PowerShell commands and script files. Uses pwsh (PowerShell 7+) when it is on PATH, otherwise Windows PowerShell 5.1.
/// </summary>
public static class PowerShell
{
    /// <summary>
    /// The PowerShell executable this class uses (pwsh if present, else powershell), with install
    /// instructions used when neither is installed, which is common on Linux and macOS.
    /// </summary>
    public static ToolInfo Tool => new("PowerShell", Terminal.Exists("pwsh") ? "pwsh" : "powershell")
    {
        WindowsInstall = "winget install --id Microsoft.PowerShell -e",
        MacOSInstall = "brew install --cask powershell",
        Website = "https://learn.microsoft.com/powershell/scripting/install/installing-powershell",
    };

    /// <summary>
    /// Runs a command line through PowerShell. Use for builtins (echo, dir), pipes, redirection.
    /// </summary>
    /// <param name="script">The PowerShell script text to run.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the script non-interactively, without the user's profile.</returns>
    public static TerminalCommand Run(string script) => Command(["-Command", script]);

    /// <summary>
    /// Runs a PowerShell script file (.ps1) with the specified arguments. The execution policy is bypassed for this process only.
    /// </summary>
    /// <param name="scriptPath">The path to the .ps1 file.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the script file non-interactively, without the user's profile.</returns>
    public static TerminalCommand File(string scriptPath, params string[] args) => Command(["-File", scriptPath, .. args]);

    // Resolves pwsh-vs-powershell once per command, so FileName and Tool always agree.
    private static TerminalCommand Command(string[] args)
    {
        var tool = Tool;
        return new()
        {
            FileName = tool.Executable,
            Tool = tool,
            // -NoProfile: don't execute the user's profile (slow, and can print junk into your stdout).
            // -NonInteractive: fail instead of prompting, which would otherwise hang forever.
            // -Command / -File: without one, PowerShell opens a REPL and ignores you.
            Arguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", .. args],
        };
    }
}
