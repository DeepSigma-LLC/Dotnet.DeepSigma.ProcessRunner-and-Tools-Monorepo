using DeepSigma.ProcessRunner;
using System.Globalization;

namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// ripgrep ('rg') commands. For typed, parsed results use <see cref="FileSearcher"/>; use this class
/// to build a command yourself. Every command passes '--no-config', so a user's RIPGREP_CONFIG_PATH
/// file cannot change the output format this library parses.
/// </summary>
public static class Ripgrep
{
    /// <summary>The path passed when <see cref="FileFilter.Paths"/> is empty.</summary>
    internal const string CurrentDirectory = ".";

    /// <summary>The rg executable, with install instructions used when it is missing.</summary>
    public static ToolInfo Tool { get; } = new("ripgrep", "rg")
    {
        WindowsInstall = "winget install --id BurntSushi.ripgrep.MSVC -e",
        MacOSInstall = "brew install ripgrep",
        LinuxInstall = "sudo apt install ripgrep (or your distribution's package manager)",
        Website = "https://github.com/BurntSushi/ripgrep#installation",
    };

    /// <summary>
    /// Runs rg with the specified arguments. Exit code 1 ("nothing found") counts as success.
    /// </summary>
    /// <param name="args">Arguments to pass to rg.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs rg.</returns>
    public static TerminalCommand Run(params string[] args) => new TerminalCommand
    {
        FileName = Tool.Executable,
        Arguments = [.. args],
        Tool = Tool,
    }.WithSuccessExitCodes(0, 1); // 0 = found, 1 = nothing found, 2 = error

    /// <summary>
    /// Searches and writes each result as a JSON line ('rg --json'), which <see cref="FileSearcher"/> parses.
    /// </summary>
    /// <param name="options">What to search for, and where.</param>
    /// <returns>A <see cref="TerminalCommand"/> that runs the search.</returns>
    public static TerminalCommand Search(SearchOptions options) =>
        Build(["--json", .. MatchArguments(options)], options);

    /// <summary>
    /// Lists the files that contain a match, one path per line ('rg --files-with-matches').
    /// </summary>
    /// <param name="options">What to search for, and where. <see cref="SearchOptions.MaxCountPerFile"/> is ignored.</param>
    /// <returns>A <see cref="TerminalCommand"/> that lists the matching files.</returns>
    public static TerminalCommand FilesWithMatches(SearchOptions options) =>
        Build(["--files-with-matches", .. MatchArguments(options with { MaxCountPerFile = null })], options);

    /// <summary>
    /// Lists the files ripgrep would search, one path per line ('rg --files'), without searching them.
    /// </summary>
    /// <param name="filter">Which files to list.</param>
    /// <returns>A <see cref="TerminalCommand"/> that lists the files.</returns>
    public static TerminalCommand ListFiles(FileFilter filter) =>
        Build(["--files", .. FilterArguments(filter)], filter);

    private static TerminalCommand Build(List<string> args, FileFilter filter)
    {
        // With no path, rg searches stdin whenever stdin is not a terminal, and the runner always gives it a
        // (closed) pipe, so it would search nothing. Pass "." explicitly; rg then prefixes paths with ".\" or "./",
        // which FileSearcher removes again.
        // '--' ends the options, so a path starting with '-' is not read as a flag.
        string[] paths = filter.Paths.IsEmpty ? [CurrentDirectory] : [.. filter.Paths];
        TerminalCommand command = Run(["--no-config", "--color=never", .. args, "--", .. paths]);
        if (filter.Timeout is { } timeout)
            command = command.WithTimeout(timeout);
        return filter.WorkingDirectory is { } directory ? command.In(directory) : command;
    }

    private static List<string> MatchArguments(SearchOptions options)
    {
        List<string> args = [options.Case switch
        {
            CaseSensitivity.Insensitive => "--ignore-case",
            CaseSensitivity.Smart => "--smart-case",
            CaseSensitivity.Sensitive => "--case-sensitive",
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Case, "Unknown CaseSensitivity value."),
        }];
        if (options.FixedStrings) args.Add("--fixed-strings");
        if (options.WholeWord) args.Add("--word-regexp");
        if (options.MaxCountPerFile is { } max)
            args.AddRange(["--max-count", max.ToString(CultureInfo.InvariantCulture)]);
        args.AddRange(FilterArguments(options));
        // '-e' marks the pattern explicitly, so a pattern starting with '-' is not read as a flag.
        args.AddRange(["--regexp", options.Pattern]);
        return args;
    }

    private static List<string> FilterArguments(FileFilter filter)
    {
        List<string> args = [];
        if (filter.IncludeHidden) args.Add("--hidden");
        if (filter.IncludeIgnored) args.Add("--no-ignore");
        foreach (string glob in filter.Globs)
            args.AddRange(["--glob", glob]);
        return args;
    }
}
