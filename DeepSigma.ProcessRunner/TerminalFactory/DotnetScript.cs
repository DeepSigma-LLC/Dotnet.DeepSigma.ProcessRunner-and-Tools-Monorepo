using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.TerminalFactory;


/// <summary>
/// .NET 10 file-based apps ("dotnet run app.cs"). Single .cs file, no .csproj,
/// NuGet via #:package directives.
/// </summary>
public static class DotnetScript
{
    private static readonly ImmutableDictionary<string, string?> RequiredEnv =
        ImmutableDictionary<string, string?>.Empty
            .Add("DOTNET_NOLOGO", "1")
            .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1");

    // First run = NuGet restore + compile. Can easily take 10-30s; longer with packages.
    private static readonly TimeSpan ColdStartTimeout = TimeSpan.FromMinutes(5);

    private static TerminalCommand Dotnet(IEnumerable<string> args, TimeSpan? timeout = null) => new()
    {
        FileName = "dotnet",
        Arguments = [.. args],
        Environment = RequiredEnv,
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
    /// Useful for executing generated code. The source is the process's stdin,
    /// so the script itself cannot read from stdin.
    /// </summary>
    /// <param name="sourceCode">The C# source code to be executed.</param>
    /// <returns>A TerminalCommand configured to run the specified source code.</returns>   
    public static TerminalCommand RunSource(string sourceCode) =>
        Dotnet(["run", "-"]) with { StandardInput = sourceCode };

    /// <summary>
    /// Compiles a file-based app without running it. 'dotnet build' has no '--file' option;
    /// a path ending in .cs is what makes it build the file instead of a project.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be built.</param>
    /// <returns>A TerminalCommand configured to build the specified script.</returns>
    public static TerminalCommand Build(string scriptPath) =>
        Dotnet(["build", scriptPath]);

    /// <summary>
    /// Converts a file-based script into a .NET project. This is useful for scenarios where you want to transition from a single-file script to a more structured project format, allowing for better organization and management of dependencies.
    /// </summary>
    /// <param name="scriptPath">The path to the script file to be converted.</param>
    /// <returns>A TerminalCommand configured to convert the specified script into a .NET project.</returns>
    public static TerminalCommand ConvertToProject(string scriptPath) =>
        Dotnet(["project", "convert", scriptPath]);

    /// <summary>
    /// Removes the cached build output that file-based apps leave in the temp directory
    /// ('dotnet clean file-based-apps'). Without the 'file-based-apps' subcommand, 'dotnet clean'
    /// would clean whatever project is in the working directory instead.
    /// </summary>
    /// <param name="unusedForDays">Only remove artifact folders unused for at least this many days.</param>
    /// <param name="dryRun">Report what would be removed without deleting anything.</param>
    /// <returns>A TerminalCommand configured to clean up file-based app artifacts.</returns>
    public static TerminalCommand CleanArtifacts(int unusedForDays = 30, bool dryRun = false)
    {
        List<string> args = ["clean", "file-based-apps", "--days", unusedForDays.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        if (dryRun) args.Add("--dry-run");
        return Dotnet(args);
    }

}
