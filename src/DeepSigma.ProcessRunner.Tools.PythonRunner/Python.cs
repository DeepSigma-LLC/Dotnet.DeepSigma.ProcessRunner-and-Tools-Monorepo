using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Processes;
using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Runs Python scripts, modules and package managers, and works with virtual environments.
/// </summary>
public static class Python
{
    // On Windows 'python'/'python3' are often zero-byte Microsoft Store stubs (ProgramLocator rejects
    // those), and the 'py' launcher is only installed by the python.org installer. On Linux 'python'
    // is often absent. So pick the first that really exists, in the order most likely to be right.
    private static readonly string[] Candidates = OperatingSystem.IsWindows()
        ? ["py", "python", "python3"]
        : ["python3", "python"];

    /// <summary>
    /// The interpreter the factory methods use: the first of py/python/python3 (Windows) or
    /// python3/python (elsewhere) found on PATH. Falls back to the first candidate if none is found,
    /// so the run fails with a clear <see cref="ProcessStartException"/>.
    /// </summary>
    public static string Interpreter => ProgramLocator.FirstAvailable(Candidates) ?? Candidates[0];

    /// <summary>
    /// The Python interpreter (<see cref="Interpreter"/>), with install instructions used when it is missing.
    /// </summary>
    public static ToolInfo Tool => new("Python", Interpreter)
    {
        MacOSInstall = "brew install python",
        LinuxInstall = "sudo apt install python3 (or your distribution's package manager)",
        Website = "https://www.python.org/downloads/",
    };

    // Shared with Uv, since 'uv run' starts Python too.
    internal static readonly ImmutableDictionary<string, string?> RequiredEnvironment =
        ImmutableDictionary<string, string?>.Empty
            .Add("PYTHONUNBUFFERED", "1")     // stdout is block-buffered on a pipe; without this you get nothing until exit
            .Add("PYTHONIOENCODING", "utf-8"); // otherwise Windows emits cp1252 and mangles non-ASCII

    // Shared with PythonEnvironment.
    internal static TerminalCommand Command(ToolInfo interpreter, IEnumerable<string> args) =>
        new() { FileName = interpreter.Executable, Arguments = [.. args], Environment = RequiredEnvironment, Tool = interpreter };

    /// <summary>
    /// Run a Python script with the specified arguments.
    /// </summary>
    /// <param name="path">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the script execution.</returns>
    public static TerminalCommand Script(string path, params string[] args) => Command(Tool, [path, .. args]);

    /// <summary>
    /// Run inline Python code.
    /// </summary>
    /// <param name="code">The Python code to execute.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the inline code execution.</returns>
    public static TerminalCommand Inline(string code) => Command(Tool, ["-c", code]);

    /// <summary>
    /// Run a Python module with the specified arguments.
    /// </summary>
    /// <param name="module">The name of the Python module to run.</param>
    /// <param name="args">Arguments to pass to the module.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the module execution.</returns>
    public static TerminalCommand Module(string module, params string[] args) => Command(Tool, ["-m", module, .. args]);

    /// <summary>
    /// Run the pip package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to pip.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the pip execution.</returns>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Pip(params string[] args) =>
        Module("pip", args).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Wraps an existing Python virtual environment, so commands run with its interpreter.
    /// </summary>
    /// <remarks>
    /// A venv is NOT activated by inheriting PATH — activation is a shell-session property.
    /// The only reliable way is to invoke the venv's interpreter directly.
    /// </remarks>
    /// <param name="venvPath">The path to the virtual environment folder.</param>
    public static PythonEnvironment VirtualEnv(string venvPath) => new(venvPath);

    /// <summary>
    /// Every Python interpreter installed on this machine, with its version and location: the default
    /// (<see cref="Interpreter"/>) first, then newest first. Looks on PATH for python, python3 and python3.N
    /// and, on Windows, asks the py launcher, which also knows installs that are not on PATH. Each candidate
    /// is run once to read its real version and path, so one install reachable under several names is listed once.
    /// </summary>
    /// <remarks>
    /// Virtual environments are not included unless one is on PATH. Interpreters that fail to run are skipped,
    /// so this never returns an error: with no Python installed the list is empty.
    /// </remarks>
    /// <param name="runner">Runs the interpreters. Defaults to <see cref="SystemProcessRunner.Instance"/>.</param>
    /// <param name="ct">Cancels the search. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The installed interpreters; empty if there are none.</returns>
    public static Task<IReadOnlyList<PythonInstallation>> GetInstallationsAsync(IProcessRunner? runner = null, CancellationToken ct = default) =>
        PythonInstallationFinder.FindAsync(runner ?? SystemProcessRunner.Instance, ct);
}
