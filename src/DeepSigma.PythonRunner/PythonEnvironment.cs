using DeepSigma.ProcessRunner;

namespace DeepSigma.PythonRunner;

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
    /// The venv's interpreter, with instructions for creating the venv when it does not exist.
    /// </summary>
    public ToolInfo Tool => new("Python virtual environment", Interpreter)
    {
        Install = $"python -m venv \"{Path}\"",
    };

    /// <summary>
    /// Run a Python script within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="path">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    public TerminalCommand Script(string path, params string[] args) => Python.Command(Tool, [path, .. args]);

    /// <summary>
    /// Run inline Python code within the virtual environment.
    /// </summary>
    /// <param name="code">The Python code to execute.</param>
    public TerminalCommand Inline(string code) => Python.Command(Tool, ["-c", code]);

    /// <summary>
    /// Run a Python module within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="module">The name of the Python module to run.</param>
    /// <param name="args">Arguments to pass to the module.</param>
    public TerminalCommand Module(string module, params string[] args) => Python.Command(Tool, ["-m", module, .. args]);

    /// <summary>
    /// Run the pip package manager within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to pip.</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public TerminalCommand Pip(params string[] args) =>
        Module("pip", args).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Run uv against this virtual environment. uv selects the environment from VIRTUAL_ENV,
    /// so 'uv pip install ...' installs into this venv.
    /// </summary>
    /// <param name="args">Arguments to pass to uv.</param>
    public TerminalCommand Uv(params string[] args) => PythonRunner.Uv.Run(args).WithEnvironment("VIRTUAL_ENV", Path);
}
