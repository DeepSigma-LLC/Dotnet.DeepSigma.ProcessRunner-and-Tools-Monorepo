namespace DeepSigma.ProcessRunner.TerminalFactory;

/// <summary>
/// Node.js 'node' and 'npm' commands.
/// </summary>
public static class Node
{
    /// <summary>
    /// Runs a Node.js script with the specified arguments.
    /// </summary>
    /// <param name="file">The path to the Node.js script file.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the script execution.</returns>
    public static TerminalCommand Script(string file, params string[] args) =>
        new() { FileName = "node", Arguments = [file, .. args] };

    /// <summary>
    /// Runs the npm package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to npm.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the npm execution.</returns>
    public static TerminalCommand Npm(params string[] args) => Shim("npm", args);

    /// <summary>
    /// Runs the yarn package manager with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to yarn.</param>
    /// <returns>A <see cref="TerminalCommand"/> representing the yarn execution.</returns>
    public static TerminalCommand Yarn(params string[] args) => Shim("yarn", args);

    // On Windows npm/yarn are .cmd batch shims, which CreateProcess cannot start, so they go
    // through cmd.exe with every argument escaped. Elsewhere they are ordinary executables.
    private static TerminalCommand Shim(string tool, string[] args) => OperatingSystem.IsWindows()
        ? Shell.RunBatch(tool, args)
        : new TerminalCommand { FileName = tool, Arguments = [.. args] };
}
