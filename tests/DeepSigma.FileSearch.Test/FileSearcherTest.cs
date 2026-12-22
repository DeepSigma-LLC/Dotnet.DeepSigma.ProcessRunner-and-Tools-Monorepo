using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using System.Text;
using Xunit;

namespace DeepSigma.FileSearch.Test;

/// <summary>
/// FileSearcher against canned ripgrep output (captured from rg 14), so these run without ripgrep installed.
/// </summary>
public class FileSearcherTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Real 'rg --json' output for a.txt containing "hello wörld" ('ö' is 2 bytes in UTF-8).
    private static readonly string[] RgJson =
    [
        """{"type":"begin","data":{"path":{"text":"a.txt"}}}""",
        """{"type":"match","data":{"path":{"text":"a.txt"},"lines":{"text":"hello wörld\n"},"line_number":1,"absolute_offset":0,"submatches":[{"match":{"text":"wörld"},"start":6,"end":12}]}}""",
        """{"type":"end","data":{"path":{"text":"a.txt"},"binary_offset":null,"stats":{"matches":1}}}""",
        """{"data":{"stats":{"matches":1}},"type":"summary"}""",
    ];

    private static IReadOnlyList<T> Value<T>(ResultMonad<IReadOnlyList<T>> result) => result switch
    {
        SuccessResult<IReadOnlyList<T>> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected result."),
    };

    [Fact]
    public async Task FindAsync_ParsesMatchesAndConvertsByteOffsetsToCharacters()
    {
        var matches = Value(await new FileSearcher(new FakeRunner(RgJson)).FindAsync(new SearchOptions("w.rld"), Ct));

        var match = Assert.Single(matches);
        Assert.Equal("a.txt", match.Path);
        Assert.Equal(1, match.LineNumber);
        Assert.Equal("hello wörld", match.LineText);
        var submatch = Assert.Single(match.Submatches);
        Assert.Equal(new Submatch("wörld", 6, 11), submatch);
        Assert.Equal("wörld", match.LineText[submatch.Start..submatch.End]);
        Assert.Equal(7, match.Column);
    }

    [Fact]
    public async Task FindAsync_HandlesSeveralSubmatchesAndNonUtf8Paths()
    {
        string pathBytes = Convert.ToBase64String(Encoding.UTF8.GetBytes("odd/name.txt"));
        string[] lines =
        [
            $$$"""{"type":"match","data":{"path":{"bytes":"{{{pathBytes}}}"},"lines":{"text":"a1 b2 a3\r\n"},"line_number":9,"submatches":[{"match":{"text":"a1"},"start":0,"end":2},{"match":{"text":"a3"},"start":6,"end":8}]}}""",
        ];

        var match = Assert.Single(Value(await new FileSearcher(new FakeRunner(lines)).FindAsync(new SearchOptions("a\\d"), Ct)));

        Assert.Equal("odd/name.txt", match.Path);
        Assert.Equal("a1 b2 a3", match.LineText);
        Assert.Equal([new Submatch("a1", 0, 2), new Submatch("a3", 6, 8)], match.Submatches);
    }

    [Fact]
    public async Task FindAsync_ReturnsTheRunnersError()
    {
        var missing = new ToolNotFoundException(Ripgrep.Tool);

        var result = await new FileSearcher(new FakeRunner([], missing)).FindAsync(new SearchOptions("x"), Ct);

        Assert.True(result is ErrorResult { Exception: ToolNotFoundException });
    }

    [Fact]
    public async Task SearchAsync_StoppingEarlyCancelsRipgrep()
    {
        var runner = new FakeRunner(RgJson, waitForCancellation: true);

        await foreach (var _ in new FileSearcher(runner).SearchAsync(new SearchOptions("x"), Ct))
            break;

        Assert.True(runner.WasCancelled);
    }

    [Fact]
    public async Task Paths_DropTheDotPrefixAddedForTheWorkingDirectory()
    {
        var files = Value(await new FileSearcher(new FakeRunner([@".\a.cs", "./src/b.cs"])).ListFilesAsync(new FileFilter(), Ct));
        var explicitPaths = Value(await new FileSearcher(new FakeRunner(["./src/b.cs"])).ListFilesAsync(new FileFilter { Paths = ["./src"] }, Ct));

        Assert.Equal(["a.cs", "src/b.cs"], files);
        Assert.Equal(["./src/b.cs"], explicitPaths); // the caller's own paths are reported as given
    }

    [Fact]
    public async Task ListFilesAsync_ReturnsOnePathPerLine()
    {
        var files = Value(await new FileSearcher(new FakeRunner(["a.cs", "src/b.cs", ""])).ListFilesAsync(new FileFilter(), Ct));

        Assert.Equal(["a.cs", "src/b.cs"], files);
    }

    [Fact]
    public async Task ReplaceAsync_ReplacesAndPreservesEncodingAndLineEndings()
    {
        using var dir = new TempDirectory();
        string withBom = dir.Write("bom.txt", "foo one\r\nfoo two\r\n", new UTF8Encoding(true));
        string noBom = dir.Write("plain.txt", "a foo\n", new UTF8Encoding(false));
        var searcher = new FileSearcher(new FakeRunner(["bom.txt", "plain.txt"]));

        var results = Value(await searcher.ReplaceAsync(new SearchOptions("foo") { WorkingDirectory = dir.Path }, "bar", ct: Ct));

        Assert.Equal([new FileReplacement(withBom, 2), new FileReplacement(noBom, 1)], results);
        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(withBom)[..3]);
        Assert.Equal("bar one\r\nbar two\r\n", File.ReadAllText(withBom));
        Assert.Equal("a bar\n", File.ReadAllText(noBom));
        Assert.NotEqual(0xEF, File.ReadAllBytes(noBom)[0]);
    }

    [Fact]
    public async Task ReplaceAsync_DryRunWritesNothing()
    {
        using var dir = new TempDirectory();
        string file = dir.Write("a.txt", "foo foo", new UTF8Encoding(false));

        var results = Value(await new FileSearcher(new FakeRunner(["a.txt"]))
            .ReplaceAsync(new SearchOptions("foo") { WorkingDirectory = dir.Path }, "bar", dryRun: true, Ct));

        Assert.Equal(2, Assert.Single(results).Replacements);
        Assert.Equal("foo foo", File.ReadAllText(file));
    }

    [Fact]
    public async Task ReplaceAsync_GroupsAndFixedStrings()
    {
        using var dir = new TempDirectory();
        string regexFile = dir.Write("r.txt", "key=value", new UTF8Encoding(false));
        string literalFile = dir.Write("l.txt", "price (a.b)", new UTF8Encoding(false));

        await new FileSearcher(new FakeRunner(["r.txt"]))
            .ReplaceAsync(new SearchOptions(@"(\w+)=(\w+)") { WorkingDirectory = dir.Path }, "$2=$1", ct: Ct);
        await new FileSearcher(new FakeRunner(["l.txt"]))
            .ReplaceAsync(new SearchOptions("(a.b)") { WorkingDirectory = dir.Path, FixedStrings = true }, "$5", ct: Ct);

        Assert.Equal("value=key", File.ReadAllText(regexFile));
        Assert.Equal("price $5", File.ReadAllText(literalFile));
    }

    [Fact]
    public async Task ReplaceAsync_SkipsFilesItCannotSafelyChange()
    {
        using var dir = new TempDirectory();
        string legacy = dir.WriteBytes("legacy.txt", [.. Encoding.ASCII.GetBytes("foo caf"), 0xE9]); // 'é' in Windows-1252
        string noDotnetMatch = dir.Write("other.txt", "nothing here", new UTF8Encoding(false));

        var results = Value(await new FileSearcher(new FakeRunner(["legacy.txt", "other.txt"]))
            .ReplaceAsync(new SearchOptions("foo") { WorkingDirectory = dir.Path }, "bar", ct: Ct));

        Assert.All(results, r => Assert.True(r.Skipped));
        Assert.Contains("Not valid UTF-8", results[0].SkippedReason);
        Assert.Contains(".NET regular expression did not", results[1].SkippedReason);
        Assert.Equal([.. Encoding.ASCII.GetBytes("foo caf"), 0xE9], File.ReadAllBytes(legacy));
        Assert.Equal("nothing here", File.ReadAllText(noDotnetMatch));
    }

    [Fact]
    public async Task ReplaceAsync_RejectsAnInvalidDotnetPatternBeforeRunningRipgrep()
    {
        var runner = new FakeRunner(["a.txt"]);

        var result = await new FileSearcher(runner).ReplaceAsync(new SearchOptions("(unclosed"), "x", ct: Ct);

        Assert.True(result is ErrorResult { Exception: ArgumentException });
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task Timeout_ReachesRipgrepForEveryOperation()
    {
        var hour = TimeSpan.FromHours(1);
        var runner = new FakeRunner([]);
        var searcher = new FileSearcher(runner);

        await searcher.FindAsync(new SearchOptions("x") { Timeout = hour }, Ct);
        await searcher.ListFilesAsync(new FileFilter { Timeout = hour }, Ct);
        await searcher.ReplaceAsync(new SearchOptions("x") { Timeout = hour }, "y", dryRun: true, Ct);

        Assert.Equal(3, runner.Commands.Count);
        Assert.All(runner.Commands, c => Assert.Equal(hour, c.Timeout));
    }
}
