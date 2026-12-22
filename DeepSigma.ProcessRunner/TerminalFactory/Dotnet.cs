
namespace DeepSigma.ProcessRunner.TerminalFactory;

/// <summary>
/// Dotnet CLI commands. The .NET SDK is not a shell, so you can run it directly without going through cmd.exe or sh.
/// </summary>
public static class Dotnet
{
    /// <summary>
    /// Runs a dotnet command with the specified arguments.
    /// </summary>
    /// <param name="args"></param>
    /// <returns></returns>
    public static TerminalCommand Run(params string[] args) =>
        new() { FileName = "dotnet", Arguments = [.. args] }; // build/test progress goes to stderr; success is judged by exit code

    /// <summary>
    /// Builds a .NET project. This is a convenience method that wraps the 'dotnet build' command with the specified project path and the '--nologo' option to suppress the logo output.
    /// </summary>
    /// <param name="project"></param>
    /// <returns></returns>
    public static TerminalCommand Build(string project) => Run("build", project, "--nologo");

    /// <summary>
    /// Tests a .NET project. This is a convenience method that wraps the 'dotnet test' command with the specified project path and the '--nologo' option to suppress the logo output.
    /// </summary>
    /// <param name="project"></param>
    /// <returns></returns>
    public static TerminalCommand Test(string project) => Run("test", project, "--nologo");
}
