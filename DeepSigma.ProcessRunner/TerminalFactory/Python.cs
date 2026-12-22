using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.TerminalFactory;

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

    private static readonly ImmutableDictionary<string, string?> RequiredEnv =
        ImmutableDictionary<string, string?>.Empty
            .Add("PYTHONUNBUFFERED", "1")     // stdout is block-buffered on a pipe; without this you get nothing until exit
            .Add("PYTHONIOENCODING", "utf-8"); // otherwise Windows emits cp1252 and mangles non-ASCII

    private static TerminalCommand Base(string exe, IEnumerable<string> args) =>
        new() { FileName = exe, Arguments = [.. args], Environment = RequiredEnv };

    /// <summary>
    /// Run a Python script with the specified arguments.
    /// </summary>
    /// <param name="path">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the script execution.</returns>
    public static TerminalCommand Script(string path, params string[] args) => Base(Interpreter, [path, .. args]);

    /// <summary>
    /// Run inline Python code.
    /// </summary>
    /// <param name="code">The Python code to execute.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the inline code execution.</returns>
    public static TerminalCommand Inline(string code) => Base(Interpreter, ["-c", code]);

    /// <summary>
    /// Run a Python module with the specified arguments.
    /// </summary>
    /// <param name="module">The name of the Python module to run.</param>
    /// <param name="args">Arguments to pass to the module.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the module execution.</returns>
    public static TerminalCommand Module(string module, params string[] args) => Base(Interpreter, ["-m", module, .. args]);

    /// <summary>
    /// Run the pip package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to pip.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the pip execution.</returns>
    public static TerminalCommand Pip(params string[] args) => Module("pip", args);

    /// <summary>
    /// Run the uv package manager. uv is a standalone executable, not a Python module,
    /// so this runs 'uv' directly rather than 'python -m uv'.
    /// </summary>
    /// <param name="args">Arguments to pass to uv.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the uv execution.</returns>
    public static TerminalCommand UV(params string[] args) => Base("uv", args);

    /// <summary>
    /// Creates a Python virtual environment wrapper.
    /// <remarks>
    /// A venv is NOT activated by inheriting PATH — activation is a shell-session property.
    /// The only reliable way is to invoke the venv's interpreter directly.
    /// </remarks>
    /// </summary>
    public static PythonEnvironment VirtualEnv(string venvPath) => new(venvPath);

    /// <summary>
    /// Represents a Python virtual environment, allowing you to run Python scripts, modules, and pip commands within that environment.
    /// </summary>
    /// <param name="venvPath">The path to the virtual environment.</param>
    public sealed class PythonEnvironment(string venvPath)
    {
        /// <summary>The full path to the virtual environment.</summary>
        public string Path { get; } = System.IO.Path.GetFullPath(venvPath);

        /// <summary>The venv's own interpreter.</summary>
        public string Interpreter => System.IO.Path.Combine(Path,
            OperatingSystem.IsWindows() ? @"Scripts\python.exe" : "bin/python");

        /// <summary>
        /// Run a Python script within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="path">The path to the Python script.</param>
        /// <param name="args">Arguments to pass to the script.</param>
        public TerminalCommand Script(string path, params string[] args) => Base(Interpreter, [path, .. args]);

        /// <summary>
        /// Run inline Python code within the virtual environment.
        /// </summary>
        /// <param name="code">The Python code to execute.</param>
        public TerminalCommand Inline(string code) => Base(Interpreter, ["-c", code]);

        /// <summary>
        /// Run a Python module within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="module">The name of the Python module to run.</param>
        /// <param name="args">Arguments to pass to the module.</param>
        public TerminalCommand Module(string module, params string[] args) => Base(Interpreter, ["-m", module, .. args]);

        /// <summary>
        /// Run the pip package manager within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="args">Arguments to pass to pip.</param>
        public TerminalCommand Pip(params string[] args) => Module("pip", args);

        /// <summary>
        /// Run uv against this virtual environment. uv selects the environment from VIRTUAL_ENV,
        /// so 'uv pip install ...' installs into this venv.
        /// </summary>
        /// <param name="args">Arguments to pass to uv.</param>
        public TerminalCommand UV(params string[] args) => Python.UV(args).WithEnvironment("VIRTUAL_ENV", Path);
    }
}
