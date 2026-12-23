using DeepSigma.ProcessRunner;

namespace DeepSigma.ProcessRunner.Tools.NodeRunner;

/// <summary>
/// The yarn package manager. On Windows yarn is a batch-file shim; arguments are escaped
/// so characters like &amp;, | and % reach yarn literally.
/// </summary>
public static class Yarn
{
    /// <summary>The yarn executable, with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new("Yarn", "yarn")
    {
        Install = "npm install --global yarn",
        Website = "https://yarnpkg.com/getting-started/install",
    };

    /// <summary>
    /// Runs yarn with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to yarn.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs yarn.</returns>
    public static TerminalCommand Run(params string[] args) => Node.PackageManager(Tool, args);

    /// <summary>
    /// Installs the project's dependencies ('yarn install').
    /// </summary>
    /// <returns>A <see cref="TerminalCommand"/> that runs the install.</returns>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Install() =>
        Run("install").WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Adds packages to the project ('yarn add').
    /// </summary>
    /// <param name="packages">Packages to add, e.g. "left-pad@1.3.0".</param>
    /// <returns>A <see cref="TerminalCommand"/> that adds the packages.</returns>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Add(params string[] packages) =>
        Run(["add", .. packages]).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Runs a script from package.json ('yarn run'). Arguments are passed to the script.
    /// </summary>
    /// <param name="script">The script name, e.g. "build".</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the script.</returns>
    public static TerminalCommand RunScript(string script, params string[] args) => Run(["run", script, .. args]);
}
