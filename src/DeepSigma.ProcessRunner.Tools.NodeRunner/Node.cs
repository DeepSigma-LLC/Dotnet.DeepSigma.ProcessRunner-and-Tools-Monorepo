using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Shells;

namespace DeepSigma.ProcessRunner.Tools.NodeRunner;

/// <summary>
/// Runs the Node.js runtime. For package managers, see <see cref="Npm"/> and <see cref="Yarn"/>.
/// </summary>
public static class Node
{
    /// <summary>The Node.js runtime, with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new("Node.js", "node")
    {
        WindowsInstall = "winget install --id OpenJS.NodeJS.LTS -e",
        MacOSInstall = "brew install node",
        Website = "https://nodejs.org/en/download",
    };

    /// <summary>
    /// Runs node with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to node, e.g. "--version".</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs node.</returns>
    public static TerminalCommand Run(params string[] args) =>
        new() { FileName = Tool.Executable, Arguments = [.. args], Tool = Tool };

    /// <summary>
    /// Runs a Node.js script with the specified arguments.
    /// </summary>
    /// <param name="file">The path to the Node.js script file.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the script.</returns>
    public static TerminalCommand Script(string file, params string[] args) => Run([file, .. args]);

    /// <summary>
    /// Runs inline JavaScript ('node -e').
    /// </summary>
    /// <param name="code">The JavaScript code to execute.</param>
    /// <returns>A <see cref="TerminalCommand"/> that evaluates the code.</returns>
    public static TerminalCommand Inline(string code) => Run("-e", code);

    // On Windows, npm and yarn are .cmd batch shims, which CreateProcess cannot start, so they go
    // through cmd.exe with every argument escaped. Elsewhere they are ordinary executables.
    internal static TerminalCommand PackageManager(ToolInfo tool, IEnumerable<string> args) => (OperatingSystem.IsWindows()
        ? Shell.RunBatch(tool.Executable, [.. args])
        : new TerminalCommand { FileName = tool.Executable, Arguments = [.. args] }) with { Tool = tool };
}
