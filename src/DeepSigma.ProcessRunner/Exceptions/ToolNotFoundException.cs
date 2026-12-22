namespace DeepSigma.ProcessRunner.Exceptions;

/// <summary>
/// A command needs a tool (such as git, ripgrep or Python) that is not installed or not on PATH.
/// The message says how to install it on the current operating system. Derives from
/// <see cref="ProcessStartException"/>, so code that catches that also catches this.
/// </summary>
public sealed class ToolNotFoundException : ProcessStartException
{
    /// <summary>
    /// Creates the exception for a tool that could not be found.
    /// </summary>
    /// <param name="tool">The missing tool.</param>
    public ToolNotFoundException(ToolInfo tool)
        : base(tool.Executable, BuildMessage(tool), null)
        => Tool = tool;

    /// <summary>The missing tool.</summary>
    public ToolInfo Tool { get; }

    /// <summary>How to install the tool on the current operating system.</summary>
    public string InstallHint => Tool.InstallHint;

    private static string BuildMessage(ToolInfo tool)
    {
        bool isPath = tool.Executable.Contains(Path.DirectorySeparatorChar) ||
                      tool.Executable.Contains(Path.AltDirectorySeparatorChar);
        string where = isPath ? $"'{tool.Executable}' does not exist" : $"'{tool.Executable}' is not on PATH";
        return $"{tool.Name} was not found: {where}. {tool.InstallHint}";
    }
}
