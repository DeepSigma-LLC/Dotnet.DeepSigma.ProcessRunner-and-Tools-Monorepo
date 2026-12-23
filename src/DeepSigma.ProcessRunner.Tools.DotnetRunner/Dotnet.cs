using DeepSigma.ProcessRunner;
using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.Tools.DotnetRunner;

/// <summary>
/// .NET CLI commands. The SDK is not a shell, so it runs directly without cmd.exe or sh.
/// Every 'dotnet' command in this library is built here, so they all share the same environment.
/// For single-file apps ("dotnet run app.cs"), see <see cref="DotnetScript"/>.
/// </summary>
public static class Dotnet
{
    /// <summary>The dotnet CLI (part of the .NET SDK), with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new(".NET SDK", "dotnet")
    {
        MacOSInstall = "brew install --cask dotnet-sdk",
        Website = "https://dotnet.microsoft.com/download",
    };

    private static readonly ImmutableDictionary<string, string?> RequiredEnvironment =
        ImmutableDictionary<string, string?>.Empty
            .Add("DOTNET_NOLOGO", "1")                 // no first-run banner mixed into stdout
            .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1");  // no telemetry notice either

    /// <summary>
    /// Runs the dotnet CLI with the specified arguments. Build and restore progress goes to
    /// stderr even on success; success is judged by exit code alone.
    /// </summary>
    /// <param name="args">Arguments to pass to dotnet.</param>
    public static TerminalCommand Run(params string[] args) => new()
    {
        FileName = Tool.Executable,
        Arguments = [.. args],
        Environment = RequiredEnvironment,
        Tool = Tool,
    };

    /// <summary>
    /// Builds a project, solution, or single-file app ('dotnet build'). A path ending in .cs
    /// builds that file as a file-based app.
    /// </summary>
    /// <param name="path">The project, solution, or .cs file to build.</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Build(string path) =>
        Run("build", path, "--nologo").WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Runs the tests in a project or solution ('dotnet test').
    /// </summary>
    /// <param name="path">The project or solution to test.</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public static TerminalCommand Test(string path) =>
        Run("test", path, "--nologo").WithTimeout(TerminalCommand.LongRunningTimeout);
}
