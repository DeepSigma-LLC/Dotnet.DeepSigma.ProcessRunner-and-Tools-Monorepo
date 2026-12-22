using DeepSigma.ProcessRunner.Processes;

namespace DeepSigma.ProcessRunner;

/// <summary>
/// Describes an external tool a command needs, and how to install it. Attach it to a
/// <see cref="TerminalCommand"/> (tool packages do this for you) and running the command
/// fails with <see cref="Exceptions.ToolNotFoundException"/>, including install instructions
/// for the current operating system, when the tool is missing.
/// </summary>
/// <param name="Name">A display name, e.g. "Git" or "ripgrep".</param>
/// <param name="Executable">The program to look for: a name resolved on PATH (e.g. "rg"), or a full path.</param>
public sealed record ToolInfo(string Name, string Executable)
{
    /// <summary>Install instructions used on every operating system that has no specific instruction below.</summary>
    public string? Install { get; init; }

    /// <summary>Install instructions for Windows, e.g. a winget command.</summary>
    public string? WindowsInstall { get; init; }

    /// <summary>Install instructions for macOS, e.g. a Homebrew command.</summary>
    public string? MacOSInstall { get; init; }

    /// <summary>Install instructions for Linux, e.g. an apt command.</summary>
    public string? LinuxInstall { get; init; }

    /// <summary>Where to find installation instructions, used when there is no instruction for this OS.</summary>
    public string? Website { get; init; }

    /// <summary>
    /// True when <see cref="Executable"/> can be found. Uses <see cref="ProgramLocator"/>, so it
    /// is cheap to call repeatedly.
    /// </summary>
    public bool IsInstalled => ProgramLocator.Exists(Executable);

    /// <summary>
    /// How to install the tool on the current operating system: the OS-specific instruction,
    /// then <see cref="Install"/>, then <see cref="Website"/>.
    /// </summary>
    public string InstallHint
    {
        get
        {
            string? instruction =
                (OperatingSystem.IsWindows() ? WindowsInstall
                    : OperatingSystem.IsMacOS() ? MacOSInstall
                    : OperatingSystem.IsLinux() ? LinuxInstall
                    : null)
                ?? Install;

            return (instruction, Website) switch
            {
                ({ } i, { } w) => $"Install it with: {i} (more options: {w})",
                ({ } i, null) => $"Install it with: {i}",
                (null, { } w) => $"See {w} for installation instructions.",
                _ => $"Install {Name} and make sure '{Executable}' is on PATH.",
            };
        }
    }
}
