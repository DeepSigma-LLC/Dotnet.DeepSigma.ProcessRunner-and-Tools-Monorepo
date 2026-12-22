using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.TerminalFactory;

/// <summary>
/// Python  class to execute Python scripts and manage Python environments.
/// </summary>
public static class Python
{
    // 'python' is a Store stub on Windows and often absent on Linux. 'py' / 'python3' are correct.
    private static string Exe => System.OperatingSystem.IsWindows() ? "py" : "python3";

    private static readonly ImmutableDictionary<string, string> RequiredEnv =
        ImmutableDictionary<string, string>.Empty
            .Add("PYTHONUNBUFFERED", "1")     // stdout is block-buffered on a pipe; without this you get nothing until exit
            .Add("PYTHONIOENCODING", "utf-8"); // otherwise Windows emits cp1252 and mangles non-ASCII

    private static TerminalCommand Base(string exe, IEnumerable<string> args) =>
        new() { FileName = exe, Arguments = [.. args], Environment = RequiredEnv, StandardErrorIsInformational = true };

    /// <summary>
    /// Run a Python script with the specified arguments.
    /// </summary>
    /// <param name="path">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the script execution.</returns>
    public static TerminalCommand Script(string path, params string[] args) => Base(Exe, [path, .. args]);

    /// <summary>
    /// Run inline Python code with the specified arguments.
    /// </summary>
    /// <param name="code">The Python code to execute.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the inline code execution.</returns>
    public static TerminalCommand Inline(string code) => Base(Exe, ["-c", code]);

    /// <summary>
    /// Run a Python module with the specified arguments.
    /// </summary>
    /// <param name="module">The name of the Python module to run.</param>
    /// <param name="args">Arguments to pass to the module.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the module execution.</returns>
    public static TerminalCommand Module(string module, params string[] args) => Base(Exe, ["-m", module, .. args]);

    /// <summary>
    /// Run the pip package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to pip.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the pip execution.</returns>
    public static TerminalCommand Pip(params string[] args) => Module("pip", args);

    /// <summary>
    /// Run the uv package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to uv.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the uv execution.</returns>
    public static TerminalCommand UV(params string[] args) => Module("uv", args);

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
        private string Exe => Path.Combine(venvPath,
            System.OperatingSystem.IsWindows() ? @"Scripts\python.exe" : "bin/python");

        /// <summary>
        /// Run a Python script within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="path"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        public TerminalCommand Script(string path, params string[] args) => Base(Exe, [path, .. args]);

        /// <summary>
        /// Run inline Python code within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="module"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        public TerminalCommand Module(string module, params string[] args) => Base(Exe, ["-m", module, .. args]);

        /// <summary>
        /// Run the pip package manager within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="args"></param>
        /// <returns></returns>
        public TerminalCommand Pip(params string[] args) => Module("pip", args);

        /// <summary>
        /// Run the uv package manager within the virtual environment with the specified arguments.
        /// </summary>
        /// <param name="args"></param>
        /// <returns></returns>
        public TerminalCommand UV(params string[] args) => Module("uv", args);
    }
}