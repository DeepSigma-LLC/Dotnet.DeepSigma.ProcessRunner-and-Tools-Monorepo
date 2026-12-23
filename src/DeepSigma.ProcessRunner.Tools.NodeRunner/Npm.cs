using DeepSigma.ProcessRunner;

namespace DeepSigma.ProcessRunner.Tools.NodeRunner;

/// <summary>
/// The npm package manager. On Windows npm is a batch-file shim; arguments are escaped
/// so characters like &amp;, | and % reach npm literally.
/// </summary>
public static class Npm
{
    /// <summary>The npm executable (installed with Node.js), with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = Node.Tool with { Name = "npm (part of Node.js)", Executable = "npm" };

    /// <summary>
    /// Runs npm with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to npm.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs npm.</returns>
    public static TerminalCommand Run(params string[] args) => Node.PackageManager(Tool, args);

    /// <summary>
    /// Installs the project's dependencies, or the given packages ('npm install').
    /// </summary>
    /// <param name="packages">Packages to add, e.g. "left-pad@1.3.0". None installs from package.json.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the install.</returns>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Install(params string[] packages) =>
        Run(["install", .. packages]).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Installs exactly what package-lock.json specifies, from a clean node_modules ('npm ci').
    /// The usual choice for CI and reproducible builds.
    /// </summary>
    /// <returns>A <see cref="TerminalCommand"/> that runs the clean install.</returns>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand CleanInstall() =>
        Run("ci").WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Runs a script from package.json ('npm run'). Arguments are passed to the script, after '--'.
    /// </summary>
    /// <param name="script">The script name, e.g. "build".</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the script.</returns>
    public static TerminalCommand RunScript(string script, params string[] args) =>
        args.Length == 0 ? Run("run", script) : Run(["run", script, "--", .. args]);
}
