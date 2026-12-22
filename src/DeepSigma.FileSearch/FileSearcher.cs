using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Execution;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace DeepSigma.FileSearch;

/// <summary>
/// Searches files with ripgrep and returns typed results. Searches respect .gitignore and skip
/// hidden and binary files by default (see <see cref="FileFilter"/>). A missing ripgrep install
/// fails with <see cref="ProcessRunner.Exceptions.ToolNotFoundException"/>, including install instructions.
/// </summary>
/// <param name="runner">Runs ripgrep. Defaults to <see cref="SystemProcessRunner.Instance"/>; pass a fake in tests.</param>
public sealed class FileSearcher(IProcessRunner? runner = null)
{
    /// <summary>Longest a single .NET regex match may take during replace before the file is skipped.</summary>
    public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner = runner ?? SystemProcessRunner.Instance;

    /// <summary>A shared instance that runs the real ripgrep.</summary>
    public static FileSearcher Default { get; } = new();

    /// <summary>
    /// Streams each matching line as ripgrep finds it. Stop enumerating at any time; ripgrep is stopped too.
    /// </summary>
    /// <param name="options">What to search for, and where.</param>
    /// <param name="ct">Cancels the search and stops ripgrep.</param>
    /// <returns>The matching lines, in the order ripgrep reports them (grouped by file).</returns>
    /// <exception cref="ProcessRunner.Exceptions.ToolNotFoundException">ripgrep is not installed.</exception>
    /// <exception cref="ProcessRunner.Exceptions.ProcessFailedException">
    /// ripgrep reported an error (exit code 2), such as an invalid pattern or an unreadable path. Matches found
    /// before the error have already been yielded.
    /// </exception>
    public async IAsyncEnumerable<SearchMatch> SearchAsync(
        SearchOptions options,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        // The runner reports lines through a callback; a channel turns that into a stream we can yield from.
        var matches = Channel.CreateUnbounded<SearchMatch>(new() { SingleReader = true, SingleWriter = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Exception? failure = null;

        Task run = Task.Run(async () =>
        {
            try
            {
                var result = await _runner.RunAsync(Ripgrep.Search(options), line =>
                {
                    if (line.Stream == OutputStream.StandardOutput && RipgrepJson.TryParseMatch(line.Text, out var match))
                        matches.Writer.TryWrite(match with { Path = Relative(match.Path, options) });
                }, stop.Token).ConfigureAwait(false);

                if (result is ErrorResult error)
                    failure = error.Exception;
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                matches.Writer.TryComplete();
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var match in matches.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                yield return match;

            await run.ConfigureAwait(false);
            if (failure is not null)
                ExceptionDispatchInfo.Throw(failure);
        }
        finally
        {
            // Runs when the caller stops early too: stop ripgrep and wait for it to exit.
            await stop.CancelAsync().ConfigureAwait(false);
            try { await run.ConfigureAwait(false); } catch { /* already reported, or we stopped it */ }
        }
    }

    /// <summary>
    /// Runs the search to completion and returns every matching line.
    /// </summary>
    /// <param name="options">What to search for, and where.</param>
    /// <param name="ct">Cancels the search. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>All matching lines (possibly none), or an error such as a missing ripgrep install or an invalid pattern.</returns>
    public async Task<ResultMonad<IReadOnlyList<SearchMatch>>> FindAsync(SearchOptions options, CancellationToken ct = default)
    {
        List<SearchMatch> all = [];
        try
        {
            await foreach (var match in SearchAsync(options, ct).ConfigureAwait(false))
                all.Add(match);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ErrorResult(ex);
        }
        return new SuccessResult<IReadOnlyList<SearchMatch>>(all);
    }

    /// <summary>
    /// Lists the files ripgrep would search, without searching them.
    /// </summary>
    /// <param name="filter">Which files to list.</param>
    /// <param name="ct">Cancels the listing.</param>
    /// <returns>The file paths (relative to the working directory unless absolute paths were given), or an error.</returns>
    public async Task<ResultMonad<IReadOnlyList<string>>> ListFilesAsync(FileFilter filter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Lines(await _runner.RunAsync(Ripgrep.ListFiles(filter), null, ct).ConfigureAwait(false), filter);
    }

    /// <summary>
    /// Replaces every match of <paramref name="options"/>'s pattern in the files ripgrep finds. ripgrep picks the
    /// files (so .gitignore, globs and hidden-file rules apply); the replacement itself is done in .NET, so only
    /// ripgrep needs to be installed.
    /// </summary>
    /// <remarks>
    /// <para>The pattern is run by both engines: ripgrep's (Rust) regex finds the files, .NET's regex replaces.
    /// Common syntax behaves the same; a file ripgrep matched but .NET does not is reported as skipped, not changed.</para>
    /// <para>The replacement uses .NET syntax: $1 or ${name} for groups, $$ for a literal '$'. With
    /// <see cref="SearchOptions.FixedStrings"/>, both the pattern and the replacement are literal text.</para>
    /// <para>Files keep their encoding (UTF-8 with or without a BOM, UTF-16) and line endings. Files that are not
    /// valid UTF-8 and have no BOM (e.g. legacy code pages) are skipped rather than risk corrupting them.</para>
    /// </remarks>
    /// <param name="options">What to replace, and where. <see cref="SearchOptions.MaxCountPerFile"/> is ignored.</param>
    /// <param name="replacement">The replacement text.</param>
    /// <param name="dryRun">Report what would change without writing anything.</param>
    /// <param name="ct">Cancels the operation between files.</param>
    /// <returns>One entry per file ripgrep matched: how many replacements were made, or why it was skipped.
    /// An error if ripgrep fails or the pattern is not a valid .NET regular expression.</returns>
    public async Task<ResultMonad<IReadOnlyList<FileReplacement>>> ReplaceAsync(
        SearchOptions options,
        string replacement,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(replacement);

        Regex regex;
        try
        {
            regex = BuildRegex(options);
        }
        catch (ArgumentException ex)
        {
            return new ErrorResult(new ArgumentException($"'{options.Pattern}' is not a valid .NET regular expression: {ex.Message}", nameof(options), ex));
        }
        string dotnetReplacement = options.FixedStrings ? replacement.Replace("$", "$$") : replacement;

        var files = Lines(await _runner.RunAsync(Ripgrep.FilesWithMatches(options), null, ct).ConfigureAwait(false), options);
        if (files is not SuccessResult<IReadOnlyList<string>> { Result: { } paths })
            return files is ErrorResult error ? error : new ErrorResult(new InvalidOperationException("Unexpected result."));

        string baseDirectory = options.WorkingDirectory ?? Directory.GetCurrentDirectory();
        List<FileReplacement> results = [];
        foreach (string relative in paths)
        {
            ct.ThrowIfCancellationRequested();
            string path = Path.GetFullPath(relative, baseDirectory);
            results.Add(ReplaceInFile(path, regex, dotnetReplacement, dryRun));
        }
        return new SuccessResult<IReadOnlyList<FileReplacement>>(results);
    }

    private static FileReplacement ReplaceInFile(string path, Regex regex, string replacement, bool dryRun)
    {
        string text;
        Encoding encoding;
        try
        {
            // Strict UTF-8 unless a BOM says otherwise: decoding a legacy code page as UTF-8 would corrupt it on write.
            using var reader = new StreamReader(path, new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            text = reader.ReadToEnd();
            encoding = reader.CurrentEncoding;
        }
        catch (DecoderFallbackException)
        {
            return new FileReplacement(path, 0, "Not valid UTF-8 and has no byte-order mark; left untouched to avoid corrupting it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileReplacement(path, 0, $"Could not read the file: {ex.Message}");
        }

        int count;
        string updated;
        try
        {
            count = regex.Count(text);
            if (count == 0)
                return new FileReplacement(path, 0, "ripgrep matched this file but the .NET regular expression did not; the pattern may use syntax the two engines treat differently.");
            updated = regex.Replace(text, replacement);
        }
        catch (RegexMatchTimeoutException)
        {
            return new FileReplacement(path, 0, $"The regular expression took longer than {RegexTimeout} on this file.");
        }

        if (dryRun || updated == text)
            return new FileReplacement(path, count);

        try
        {
            WriteAtomically(path, updated, encoding);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileReplacement(path, 0, $"Could not write the file: {ex.Message}");
        }
        return new FileReplacement(path, count);
    }

    // Write a temporary file next to the original, then swap it in, so a failure never leaves a half-written file.
    private static void WriteAtomically(string path, string contents, Encoding encoding)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, contents, encoding);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, File.GetUnixFileMode(path)); // keep permissions such as the executable bit
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static Regex BuildRegex(SearchOptions options)
    {
        string pattern = options.FixedStrings ? Regex.Escape(options.Pattern) : options.Pattern;
        if (options.WholeWord)
            pattern = $@"\b(?:{pattern})\b";

        // Line-based like ripgrep: ^ and $ match at each line; '.' does not match a newline.
        var flags = RegexOptions.Multiline | RegexOptions.CultureInvariant;
        bool ignoreCase = options.Case switch
        {
            CaseSensitivity.Insensitive => true,
            CaseSensitivity.Smart => !options.Pattern.Any(char.IsUpper),
            _ => false,
        };
        if (ignoreCase) flags |= RegexOptions.IgnoreCase;

        return new Regex(pattern, flags, RegexTimeout);
    }

    // When no paths were given, Ripgrep passes "." and rg reports ".\src\a.cs" or "./src/a.cs"; drop that prefix.
    private static string Relative(string path, FileFilter filter) =>
        filter.Paths.IsEmpty && path.Length > 2 && path[0] == '.' && (path[1] == '/' || path[1] == '\\')
            ? path[2..]
            : path;

    private static ResultMonad<IReadOnlyList<string>> Lines(ResultMonad<ProcessResult> result, FileFilter filter) => result switch
    {
        SuccessResult<ProcessResult> { Result: { } process } => new SuccessResult<IReadOnlyList<string>>(
            [.. process.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(path => Relative(path, filter))]),
        ErrorResult error => error,
        _ => new ErrorResult(new InvalidOperationException("Unexpected result.")),
    };
}
