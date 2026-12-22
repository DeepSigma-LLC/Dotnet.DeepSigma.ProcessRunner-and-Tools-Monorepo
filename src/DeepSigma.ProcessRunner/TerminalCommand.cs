using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;

namespace DeepSigma.ProcessRunner;

/// <summary>
/// Represents a command to be executed in a terminal, including the executable file name, arguments, environment variables, working directory, standard input, and timeout.
/// </summary>
public sealed record TerminalCommand
{
    /// <summary>
    /// The name of the executable file to run. This is a required property and must be set when creating an instance of TerminalCommand.
    /// </summary>
    public required string FileName { get; init; }

    /// <summary>
    /// Argument LIST, not a string. Each element is passed verbatim — no quoting bugs.
    /// </summary>
    public ImmutableArray<string> Arguments { get; init; } = [];

    /// <summary>
    /// Environment variables to set for the child process, on top of the parent's environment.
    /// A null value removes that variable from the child's environment.
    /// </summary>
    public ImmutableDictionary<string, string?> Environment { get; init; } = ImmutableDictionary<string, string?>.Empty;

    /// <summary>
    /// The working directory for the child process. If not set, the current working directory of the parent process will be used. This property is optional and can be null.
    /// </summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// Text written to the child's stdin before the pipe is closed. Null means "write nothing",
    /// which is the safe default. The pipe is ALWAYS closed either way — the EOF is what stops
    /// a child from blocking forever waiting on input it will never get.
    /// </summary>
    public string? StandardInput { get; init; }

    /// <summary>The timeout every command starts with: 5 minutes.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The default timeout for operations that routinely take longer than <see cref="DefaultTimeout"/>:
    /// 30 minutes. Factories use it for builds, test runs, package installs and clones.
    /// </summary>
    public static readonly TimeSpan LongRunningTimeout = TimeSpan.FromMinutes(30);

    /// <summary>
    /// The maximum time to wait before killing the process tree. Defaults to <see cref="DefaultTimeout"/>
    /// (factories use <see cref="LongRunningTimeout"/> for slow operations).
    /// Use <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no limit.
    /// </summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>
    /// Exit codes that count as success. Defaults to just 0. Success is decided by exit code alone;
    /// text on stderr is never treated as failure, because tools like git, npm and pip write progress there.
    /// </summary>
    public ImmutableArray<int> SuccessExitCodes { get; init; } = [0];

    /// <summary>
    /// Encoding for stdin, stdout and stderr. Defaults to UTF-8 without a byte-order mark.
    /// </summary>
    public Encoding Encoding { get; init; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// The external tool this command needs, if any. When set, the runner checks that
    /// <see cref="ToolInfo.Executable"/> exists before starting anything, and fails with
    /// <see cref="Exceptions.ToolNotFoundException"/> (including install instructions) when it does not.
    /// Tool packages set this for you.
    /// </summary>
    public ToolInfo? Tool { get; init; }

    /// <summary>
    /// Windows only: when set, passed to CreateProcess as the command line verbatim and
    /// <see cref="Arguments"/> is informational only. cmd.exe does not use the C runtime's
    /// quoting rules, so the <c>\"</c> escaping ArgumentList produces would break it.
    /// Set only by factories that build cmd.exe command lines.
    /// </summary>
    internal string? VerbatimArguments { get; init; }

    // -- fluent options; keep tool knowledge separate from call-site preferences --

    /// <summary>
    /// Sets the working directory for the command. This method returns a new instance of TerminalCommand with the specified working directory, allowing for fluent configuration of the command.
    /// </summary>
    /// <param name="workingDirectory">The directory the process starts in.</param>
    /// <returns>A copy of this command with the working directory set.</returns>
    public TerminalCommand In(string workingDirectory) => this with { WorkingDirectory = workingDirectory };

    /// <summary>
    /// Sets the timeout for the command. This method returns a new instance of TerminalCommand with the specified timeout, allowing for fluent configuration of the command.
    /// </summary>
    /// <param name="timeout">How long to wait before killing the process tree, or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no limit.</param>
    /// <returns>A copy of this command with the timeout set.</returns>
    public TerminalCommand WithTimeout(TimeSpan timeout) => this with { Timeout = timeout };

    /// <summary>
    /// Sets an environment variable for the command, or removes it from the child's environment when <paramref name="value"/> is null.
    /// Returns a new instance.
    /// </summary>
    /// <param name="key">The variable name.</param>
    /// <param name="value">The value, or null to remove the variable.</param>
    public TerminalCommand WithEnvironment(string key, string? value) =>
        this with { Environment = Environment.SetItem(key, value) };

    /// <summary>
    /// Sets the standard input for the command. This method returns a new instance of TerminalCommand with the specified standard input, allowing for fluent configuration of the command.
    /// </summary>
    /// <param name="text">Text written to the process's stdin before the pipe is closed.</param>
    /// <returns>A copy of this command with the standard input set.</returns>
    public TerminalCommand WithStandardInput(string text) =>
        this with { StandardInput = text };

    /// <summary>
    /// Sets which exit codes count as success (for example robocopy, where 1 means "files copied"). Returns a new instance.
    /// </summary>
    public TerminalCommand WithSuccessExitCodes(params int[] exitCodes) =>
        this with { SuccessExitCodes = [.. exitCodes] };

    /// <summary>
    /// Sets the external tool this command needs, so a missing tool fails with install instructions. Returns a new instance.
    /// </summary>
    /// <param name="tool">The tool, or null to skip the check.</param>
    public TerminalCommand WithTool(ToolInfo? tool) =>
        this with { Tool = tool };

    /// <summary>
    /// The <see cref="ProcessStartInfo"/> for this command: no shell, no window, all three standard streams
    /// redirected with <see cref="Encoding"/>, and the arguments, environment and working directory applied.
    /// Every runner in this library starts processes from it. If you start one yourself, read stdout and stderr
    /// concurrently and close stdin, or the process can block forever.
    /// </summary>
    public ProcessStartInfo CreateStartInfo()
    {
        var psi = new ProcessStartInfo(FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Encoding,
            StandardOutputEncoding = Encoding,
            StandardErrorEncoding = Encoding,
        };

        if (VerbatimArguments is { } verbatim && OperatingSystem.IsWindows())
            psi.Arguments = verbatim;
        else
            foreach (var arg in Arguments)
                psi.ArgumentList.Add(arg); // no quoting to get wrong

        foreach (var (key, value) in Environment)
        {
            if (value is null) psi.Environment.Remove(key);
            else psi.Environment[key] = value;
        }

        if (!string.IsNullOrEmpty(WorkingDirectory))
            psi.WorkingDirectory = WorkingDirectory;

        return psi;
    }

    /// <summary>
    /// Creates a command for any executable, for tools that have no factory class.
    /// Each argument is passed to the process exactly as given. Throws <see cref="ArgumentException"/>
    /// for a shell given nothing to run, or (on Windows) a .cmd/.bat file, which needs <see cref="Shells.Shell.RunBatch"/>.
    /// </summary>
    /// <remarks>
    /// ESCAPE HATCH. You own every quirk: shims, required flags, env vars, buffering.
    /// Named so it is greppable in review. Prefer a factory; if you find yourself
    /// calling Raw twice for the same tool, write a factory instead.
    /// </remarks>
    /// <param name="fileName">The executable name (resolved on PATH) or path.</param>
    /// <param name="arguments">Arguments, each passed to the process as one argument.</param>
    public static TerminalCommand Raw(string fileName, params string[] arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        // Guard the two mistakes that are guaranteed to happen otherwise.
        if (IsShellWithNothingToRun(fileName, arguments))
        {
            throw new ArgumentException(
                $"'{fileName}' was given nothing to run. Pass /c (cmd), -c or a script file (sh/bash), " +
                $"or -Command/-File (PowerShell), or use Shell.Run(...) / PowerShell.Run(...) instead.",
                nameof(arguments));
        }

        if (System.OperatingSystem.IsWindows() && IsBatchFile(fileName))
        {
            throw new ArgumentException(
                $"'{fileName}' is a batch file; CreateProcess cannot execute it directly. " +
                $"Use Shell.RunBatch(...) instead.",
                nameof(fileName));
        }

        return new TerminalCommand { FileName = fileName, Arguments = [.. arguments] };
    }

    private static bool IsBatchFile(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() is ".cmd" or ".bat";

    private static bool IsShellWithNothingToRun(string fileName, string[] arguments)
    {
        static bool Is(string arg, params string[] names) =>
            names.Any(n => string.Equals(arg, n, StringComparison.OrdinalIgnoreCase));

        return Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant() switch
        {
            // cmd only runs something with /c or /k; anything else opens a prompt.
            "cmd" => !arguments.Any(a => Is(a, "/c", "/k")),
            // sh/bash run a command with -c, or a script file given as a positional argument.
            "sh" or "bash" => !arguments.Any(a => Is(a, "-c") || !a.StartsWith('-')),
            // PowerShell treats a positional argument as -Command (5.1) or -File (7+).
            "powershell" or "pwsh" => !arguments.Any(a =>
                Is(a, "-c", "-Command", "-f", "-File", "-e", "-ec", "-EncodedCommand") || !a.StartsWith('-')),
            _ => false,
        };
    }

    /// <summary>
    /// Loggable, and assertable in a unit test without ever spawning a process.
    /// </summary>
    public override string ToString() => $"{FileName} {string.Join(' ', Arguments)}";
}
