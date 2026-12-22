using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using Xunit;

namespace DeepSigma.FileSearch.Test;

/// <summary>
/// End-to-end tests against the real ripgrep. Skipped when ripgrep is not installed.
/// </summary>
public class RipgrepIntegrationTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyList<T> Value<T>(ResultMonad<IReadOnlyList<T>> result) => result switch
    {
        SuccessResult<IReadOnlyList<T>> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected result."),
    };

    private static TempDirectory Sample()
    {
        Assert.SkipUnless(Ripgrep.Tool.IsInstalled, "ripgrep is not installed.");
        var dir = new TempDirectory();
        dir.Write("src/app.cs", "// TODO: fix\nclass App { }\n");
        dir.Write("src/notes.md", "todo list\nTODO: write docs\n");
        dir.Write("ignored/skip.cs", "// TODO: hidden by .ignore\n");
        dir.Write(".hidden/secret.cs", "// TODO: hidden dir\n");
        dir.Write(".ignore", "ignored/\n"); // .ignore is honored even outside a git repository
        return dir;
    }

    [Fact]
    public async Task FindAsync_RespectsIgnoreFilesHiddenFilesAndGlobs()
    {
        using var dir = Sample();

        var all = Value(await FileSearcher.Default.FindAsync(new SearchOptions("TODO") { WorkingDirectory = dir.Path }, Ct));
        var csOnly = Value(await FileSearcher.Default.FindAsync(new SearchOptions("TODO") { WorkingDirectory = dir.Path, Globs = ["*.cs"] }, Ct));
        var everything = Value(await FileSearcher.Default.FindAsync(
            new SearchOptions("TODO") { WorkingDirectory = dir.Path, IncludeHidden = true, IncludeIgnored = true }, Ct));

        Assert.Equal(["src/app.cs", "src/notes.md"], all.Select(m => m.Path.Replace('\\', '/')).Order());
        Assert.Equal("src/app.cs", Assert.Single(csOnly).Path.Replace('\\', '/'));
        Assert.Equal(4, everything.Count);
    }

    [Fact]
    public async Task FindAsync_CaseInsensitiveFindsEveryVariant()
    {
        using var dir = Sample();

        var matches = Value(await FileSearcher.Default.FindAsync(
            new SearchOptions("todo") { WorkingDirectory = dir.Path, Case = CaseSensitivity.Insensitive, Paths = ["src/notes.md"] }, Ct));

        Assert.Equal([1, 2], matches.Select(m => m.LineNumber));
        Assert.Equal(1, matches[1].Column); // "TODO: write docs"
    }

    [Fact]
    public async Task FindAsync_NoMatchesIsSuccessNotError()
    {
        using var dir = Sample();

        var matches = Value(await FileSearcher.Default.FindAsync(new SearchOptions("no-such-text") { WorkingDirectory = dir.Path }, Ct));

        Assert.Empty(matches);
    }

    [Fact]
    public async Task FindAsync_InvalidPatternIsAnError()
    {
        using var dir = Sample();

        var result = await FileSearcher.Default.FindAsync(new SearchOptions("(unclosed") { WorkingDirectory = dir.Path }, Ct);

        Assert.True(result is ErrorResult { Exception: ProcessFailedException { ExitCode: 2 } });
    }

    [Fact]
    public async Task ListFilesAsync_ListsSearchableFiles()
    {
        using var dir = Sample();

        var files = Value(await FileSearcher.Default.ListFilesAsync(new FileFilter { WorkingDirectory = dir.Path, Globs = ["*.md"] }, Ct));

        Assert.Equal("src/notes.md", Assert.Single(files).Replace('\\', '/'));
    }

    [Fact]
    public async Task ReplaceAsync_ChangesOnlyTheFilesRipgrepSelects()
    {
        using var dir = Sample();

        var results = Value(await FileSearcher.Default.ReplaceAsync(
            new SearchOptions("TODO") { WorkingDirectory = dir.Path, Globs = ["*.cs"] }, "DONE", ct: Ct));

        Assert.Equal(Path.Combine(dir.Path, "src", "app.cs"), Assert.Single(results).Path);
        Assert.Equal("// DONE: fix\nclass App { }\n", File.ReadAllText(Path.Combine(dir.Path, "src", "app.cs")));
        Assert.Contains("TODO", File.ReadAllText(Path.Combine(dir.Path, "ignored", "skip.cs")));
        Assert.Contains("TODO", File.ReadAllText(Path.Combine(dir.Path, "src", "notes.md")));
    }
}
