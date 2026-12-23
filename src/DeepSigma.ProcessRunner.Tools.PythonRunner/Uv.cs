using DeepSigma.ProcessRunner;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// The uv Python package and project manager. uv is a standalone executable: it does not
/// need a Python interpreter on PATH and can install Python versions itself, so it is run
/// directly rather than through <see cref="Python"/>. To target a specific virtual environment,
/// use <see cref="PythonEnvironment.Uv"/>.
/// </summary>
public static class Uv
{
    /// <summary>The uv executable, with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new("uv", "uv")
    {
        WindowsInstall = "winget install --id astral-sh.uv -e",
        MacOSInstall = "brew install uv",
        LinuxInstall = "curl -LsSf https://astral.sh/uv/install.sh | sh",
        Website = "https://docs.astral.sh/uv/getting-started/installation/",
    };

    /// <summary>
    /// Runs uv with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to uv.</param>
    public static TerminalCommand Run(params string[] args) => new()
    {
        FileName = Tool.Executable,
        Tool = Tool,
        Arguments = [.. args],
        // 'uv run' starts Python, which needs these on a pipe just like Python's own factory.
        Environment = Python.RequiredEnvironment,
    };

    /// <summary>
    /// Runs a Python script with uv ('uv run'), which resolves the project's or the script's
    /// inline dependencies first. Arguments after the script are passed to the script.
    /// </summary>
    /// <param name="scriptPath">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    public static TerminalCommand RunScript(string scriptPath, params string[] args) => Run(["run", scriptPath, .. args]);

    /// <summary>
    /// Brings the project's environment in line with its lockfile ('uv sync').
    /// </summary>
    /// <param name="args">Extra options, such as "--frozen" or "--no-dev".</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Sync(params string[] args) =>
        Run(["sync", .. args]).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Installs packages with uv's pip interface ('uv pip install').
    /// </summary>
    /// <param name="packages">Package specifiers, e.g. "requests" or "numpy>=2".</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand PipInstall(params string[] packages) =>
        Run(["pip", "install", .. packages]).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Runs a command-line tool from a package in a temporary environment ('uv tool run', also known as uvx).
    /// </summary>
    /// <param name="tool">The tool to run, e.g. "ruff".</param>
    /// <param name="args">Arguments to pass to the tool.</param>
    public static TerminalCommand RunTool(string tool, params string[] args) => Run(["tool", "run", tool, .. args]);
}
