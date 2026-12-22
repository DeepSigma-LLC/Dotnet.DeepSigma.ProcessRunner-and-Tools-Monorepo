using DeepSigma.Core.Monads;
using System.Collections.Concurrent;

namespace DeepSigma.ProcessRunner.Processes;

/// <summary>
/// Resolves an executable name to its full path by walking PATH directly.
/// No subprocess, no encoding issues, and it correctly rejects Windows Store alias stubs
/// that 'where.exe' reports as valid. 
/// Programs that are found are cached, so repeated lookups are cheap. Programs that are not found
/// are searched for again on the next call, so a tool installed mid-session is picked up.
/// Call ClearCache() if a tool is moved or uninstalled mid-session.
/// </summary>
public static class ProgramLocator
{
    private static readonly ConcurrentDictionary<string, string> Cache =
        new(System.OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>
    /// Full path to the executable, or an Error if it isn't on PATH.
    /// </summary>
    public static ResultMonad<string> Locate(string program)
    {
        // Only hits are cached: caching a miss would hide a tool installed after the first lookup.
        if (!Cache.TryGetValue(program, out var resolved))
        {
            resolved = Search(program).FirstOrDefault();
            if (resolved is not null) Cache[program] = resolved;
        }

        return resolved is not null
            ? new SuccessResult<string>(resolved)
            : new ErrorResult(new FileNotFoundException(
                $"'{program}' was not found on PATH.", program));
    }

    /// <summary>
    /// Determines whether the specified program can be located. 
    /// </summary>
    /// <param name="program">The name or path of the program.</param>
    /// <returns><see langword="true"/> if the program is located; otherwise, <see langword="false"/>.</returns>
    public static bool Exists(string program) => Locate(program) is SuccessResult<string>;

    /// <summary>
    /// EVERY match on PATH, in resolution order. The one that wins is [0].
    /// Use this when a tool is behaving strangely — it's usually a shadowing problem.
    /// </summary>
    public static IReadOnlyList<string> LocateAll(string program) => [.. Search(program)];

    /// <summary>First of the candidates that actually exists. For picking py vs python3 vs python.</summary>
    public static string? FirstAvailable(params string[] candidates) =>
        candidates.FirstOrDefault(Exists);

    /// <summary>
    /// Forgets every cached location. Call this if a tool is moved or uninstalled mid-session.
    /// </summary>
    public static void ClearCache() => Cache.Clear();

    private static IEnumerable<string> Search(string program)
    {
        // If it already contains a separator it's a path, not a PATH lookup.
        if (program.Contains(Path.DirectorySeparatorChar) ||
            program.Contains(Path.AltDirectorySeparatorChar))
        {
            var direct = Path.GetFullPath(program);
            if (IsRunnable(direct)) yield return direct;
            yield break;
        }

        var directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var extensions = ExtensionsToTry(program);

        // Directory-major, extension-minor — this is the order Windows itself resolves in.
        foreach (var directory in directories)
        {
            foreach (var extension in extensions)
            {
                string candidate;
                try
                {
                    // PATH routinely contains junk entries with invalid path characters.
                    candidate = Path.Combine(directory.Trim('"'), program + extension);
                }
                catch (ArgumentException)
                {
                    break;
                }

                if (IsRunnable(candidate))
                    yield return candidate;
            }
        }
    }

    private static string[] ExtensionsToTry(string program)
    {
        if (!System.OperatingSystem.IsWindows()) return [string.Empty];
        if (Path.HasExtension(program)) return [string.Empty];

        // PATHEXT is why 'git' finds git.exe and 'npm' finds npm.cmd.
        var pathExt = Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD";
        return [.. pathExt.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    private static bool IsRunnable(string candidate)
    {
        FileInfo info;
        try { info = new FileInfo(candidate); }
        catch { return false; }

        if (!info.Exists) return false;

        // Symbolic links report their own size (0 on Windows), not their target's. winget installs every
        // tool as one (WinGet\Links\rg.exe -> WinGet\Packages\...\rg.exe), so judge the final target instead.
        // A broken link is not runnable.
        if (info.LinkTarget is not null)
        {
            try
            {
                if (info.ResolveLinkTarget(returnFinalTarget: true) is not FileInfo { Exists: true } target)
                    return false;
                info = target;
            }
            catch (IOException) { return false; }
        }

        if (System.OperatingSystem.IsWindows())
        {
            // Microsoft Store app-execution aliases (e.g. WindowsApps\python.exe) are zero-byte
            // reparse points, but not symbolic links, so they reach this check unresolved.
            // 'where.exe' reports them as hits; launching one with UseShellExecute=false fails,
            // or opens the Store. Treat them as absent.
            return info.Length > 0;
        }

        const UnixFileMode anyExecute =
            UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

        return (info.UnixFileMode & anyExecute) != 0;
    }
}
