using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// Which files to look at. By default ripgrep searches the working directory recursively,
/// skipping hidden files and anything ignored by .gitignore, .ignore or .rgignore.
/// </summary>
public record FileFilter
{
    /// <summary>
    /// Files or directories to search. Empty searches the working directory (passed to rg as ".", so paths
    /// from a raw <see cref="Ripgrep"/> command start with "./"; <see cref="FileSearcher"/> removes that prefix).
    /// </summary>
    public ImmutableArray<string> Paths { get; init; } = [];

    /// <summary>The directory to search from, and that reported paths are relative to. Null uses the current directory.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// Glob patterns that include (e.g. "*.cs") or, with a leading '!', exclude (e.g. "!bin/**") files.
    /// Later globs take precedence.
    /// </summary>
    public ImmutableArray<string> Globs { get; init; } = [];

    /// <summary>Also search hidden files and directories (names starting with '.').</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Also search files that .gitignore, .ignore or .rgignore would skip.</summary>
    public bool IncludeIgnored { get; init; }

    /// <summary>
    /// How long ripgrep may run before it is stopped. Null uses <see cref="ProcessRunner.TerminalCommand.DefaultTimeout"/>;
    /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> means no limit. Raise it for very large trees or
    /// network drives.
    /// </summary>
    public TimeSpan? Timeout { get; init; }
}
