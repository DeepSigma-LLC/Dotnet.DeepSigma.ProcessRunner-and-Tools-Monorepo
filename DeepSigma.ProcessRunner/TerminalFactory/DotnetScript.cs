using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.TerminalFactory;


// ---------------------------------------------------------------------------
// DESCRIPTOR CHANGE
// Add this to TerminalCommand. 'dotnet run -' needs source piped to stdin,
// but the runner currently closes stdin immediately to prevent hangs.
// Making it an explicit, opt-in property keeps the safe default intact.
// ---------------------------------------------------------------------------
//
//     public string? StandardInput { get; init; }
//
// And in Terminal.RunAsync, replace  process.StandardInput.Close();  with:
//
//     if (command.StandardInput is { } stdin)
//         await process.StandardInput.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
//     process.StandardInput.Close();   // ALWAYS close — EOF is what unblocks the child.
//
// ---------------------------------------------------------------------------

/// <summary>
/// .NET 10 file-based apps ("dotnet run app.cs"). Single .cs file, no .csproj,
/// NuGet via #:package directives.
/// </summary>
public static class DotnetScript
{
    private static readonly ImmutableDictionary<string, string> RequiredEnv =
        ImmutableDictionary<string, string>.Empty
            .Add("DOTNET_NOLOGO", "1")
            .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1");

    // First run = NuGet restore + compile. Can easily take 10-30s; longer with packages.
    private static readonly TimeSpan ColdStartTimeout = TimeSpan.FromMinutes(5);

    private static TerminalCommand Dotnet(IEnumerable<string> args, TimeSpan? timeout = null) => new()
    {
        FileName = "dotnet",
        Arguments = [.. args],
        Environment = RequiredEnv,
        StandardErrorIsInformational = true, // restore/build progress goes to stderr on SUCCESS
        Timeout = timeout ?? ColdStartTimeout,
    };

    /// <summary>
    /// Runs a .cs file as a file-based app.
    ///
    /// The '--file' flag is NOT optional and NOT cosmetic. Without it, if the working
    /// directory contains a .csproj, dotnet silently runs THAT PROJECT instead and passes
    /// your script path to it as argv[0]. It exits 0. You get the wrong program's output
    /// and no indication anything went wrong. This is the single most important reason
    /// callers must never assemble this invocation themselves.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be executed.</param>
    /// <param name="scriptArgs">The arguments to be passed to the script.</param>
    /// <returns>A TerminalCommand configured to run the specified script.</returns>
    public static TerminalCommand Run(string scriptPath, params string[] scriptArgs)
    {
        List<string> args = ["run", "--file", scriptPath];

        // '--' separates dotnet's own args from the script's args. Forget it and
        // 'dotnet run --file s.cs --verbose' means dotnet is verbose, not your script.
        if (scriptArgs.Length > 0)
        {
            args.Add("--");
            args.AddRange(scriptArgs);
        }

        return Dotnet(args);
    }

    /// <summary>
    /// Same as Run, but skips the implicit NuGet restore. Only safe when the script's
    /// #:package directives haven't changed since the last successful run.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be executed.</param>
    /// <param name="scriptArgs">The arguments to be passed to the script.</param>
    /// <returns>A TerminalCommand configured to run the specified script with caching enabled.</returns>
    public static TerminalCommand RunCached(string scriptPath, params string[] scriptArgs)
    {
        var command = Run(scriptPath, scriptArgs);
        return command with
        {
            Arguments = command.Arguments.Insert(1, "--no-restore"),
            Timeout = TimeSpan.FromMinutes(1),
        };
    }

    /// <summary>
    /// Compiles and runs C# source piped straight to stdin — nothing touches disk.
    /// Useful for executing generated code. Note this REQUIRES StandardInput support
    /// in the runner; the source is the process's stdin, so the script itself cannot
    /// read from stdin.
    /// </summary>
    /// <param name="sourceCode">The C# source code to be executed.</param>
    /// <returns>A TerminalCommand configured to run the specified source code.</returns>   
    public static TerminalCommand RunSource(string sourceCode) =>
        Dotnet(["run", "-"]) with { StandardInput = sourceCode };

    /// <summary>
    /// Builds a .NET project from a specified script file. This is useful for scenarios where you want to compile the script into an executable or library without running it immediately.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be built.</param>
    /// <returns>A TerminalCommand configured to build the specified script.</returns>
    public static TerminalCommand Build(string scriptPath) =>
        Dotnet(["build", "--file", scriptPath]);

    /// <summary>
    /// Converts a file-based script into a .NET project. This is useful for scenarios where you want to transition from a single-file script to a more structured project format, allowing for better organization and management of dependencies.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be converted.</param>
    /// <returns>A TerminalCommand configured to convert the specified script into a .NET project.</returns>
    public static TerminalCommand ConvertToProject(string scriptPath) =>
        Dotnet(["project", "convert", scriptPath]);

    /// <summary>
    /// Cleans up the local NuGet cache of artifacts that haven't been used for a specified number of days. This helps free up disk space by removing old and unused packages.
    /// </summary>
    /// <param name="unusedForDays">The number of days an artifact must be unused to be considered for cleanup.</param>
    /// <returns>A TerminalCommand configured to clean up the specified artifacts.</returns>
    public static TerminalCommand CleanArtifacts(int unusedForDays = 30) =>
        Dotnet(["clean", "--days", unusedForDays.ToString()]);

}
