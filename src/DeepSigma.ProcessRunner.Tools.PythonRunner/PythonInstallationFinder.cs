using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Processes;
using System.Text.RegularExpressions;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Finds installed interpreters for <see cref="Python.GetInstallationsAsync"/>: collects candidate executables,
/// asks each one for its version and real path, and drops duplicates (one install is often reachable as
/// python, python3 and python3.13, or through the py launcher and PATH).
/// </summary>
internal static partial class PythonInstallationFinder
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(30);

    // Prints "major.minor.micro" then the real executable path. version_info is used rather than
    // platform.python_version(), whose "3.14.0rc1" style does not parse as a System.Version.
    private const string ProbeScript =
        "import os, sys; print('%d.%d.%d' % sys.version_info[:3]); print(os.path.realpath(sys.executable))";

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static async Task<IReadOnlyList<PythonInstallation>> FindAsync(IProcessRunner runner, CancellationToken ct)
    {
        // The default interpreter goes first, so it is the one kept when another candidate is the same install.
        List<string> candidates = [Python.Interpreter];
        if (OperatingSystem.IsWindows() && ProgramLocator.Exists("py"))
            candidates.AddRange(await LauncherPathsAsync(runner, ct).ConfigureAwait(false));
        candidates.AddRange(PathCandidates());

        var probes = await Task.WhenAll(candidates.Distinct(PathComparer).Select(c => ProbeAsync(runner, c, ct))).ConfigureAwait(false);

        HashSet<string> seen = new(PathComparer);
        List<PythonInstallation> found = [];
        for (int i = 0; i < probes.Length; i++)
        {
            if (probes[i] is { } probe && seen.Add(probe.Path))
                found.Add(new PythonInstallation(probe.Version, probe.Path, IsDefault: i == 0));
        }

        return [.. found.OrderByDescending(p => p.IsDefault).ThenByDescending(p => p.Version)];
    }

    /// <summary>
    /// The interpreters the Windows py launcher knows ('py -0p'), including ones that are not on PATH.
    /// </summary>
    private static async Task<IEnumerable<string>> LauncherPathsAsync(IProcessRunner runner, CancellationToken ct)
    {
        var command = new TerminalCommand { FileName = "py", Arguments = ["-0p"] }.WithTimeout(ProbeTimeout);
        return await runner.RunAsync(command, null, ct).ConfigureAwait(false) is SuccessResult<ProcessResult> { Result: { } run }
            ? ParseLauncherList(run.StandardOutput)
            : [];
    }

    /// <summary>
    /// Parses 'py -0p'. Each line is a tag, an optional '*' for the launcher's default, and the path:
    /// " -V:3.13 *        C:\...\python.exe" (launcher 3.11+) or " -3.8-64 *  C:\...\python.exe" (older).
    /// Lines without a path (e.g. "No Installed Pythons Found!") are skipped.
    /// </summary>
    internal static IReadOnlyList<string> ParseLauncherList(string output) =>
        [.. output.Split('\n')
            .Select(line => LauncherLine().Match(line.TrimEnd('\r')))
            .Where(m => m.Success)
            .Select(m => m.Groups["path"].Value.Trim())];

    [GeneratedRegex(@"^\s*-\S+\s+(\*\s+)?(?<path>\S.*)$")]
    private static partial Regex LauncherLine();

    /// <summary>
    /// Executables on PATH named python, python3 or python3.N (plus .exe on Windows). ProgramLocator's check
    /// skips the zero-byte Microsoft Store stubs and files that are not executable.
    /// </summary>
    private static IEnumerable<string> PathCandidates()
    {
        string[] directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string directory in directories)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                continue; // a PATH entry that is missing, unreadable or malformed
            }

            foreach (string file in files)
            {
                if (IsPythonName(System.IO.Path.GetFileName(file)) && ProgramLocator.Exists(file))
                    yield return file;
            }
        }
    }

    internal static bool IsPythonName(string fileName) => OperatingSystem.IsWindows()
        ? WindowsPythonName().IsMatch(fileName)
        : UnixPythonName().IsMatch(fileName);

    [GeneratedRegex(@"^python(3(\.\d+)?)?\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsPythonName();

    [GeneratedRegex(@"^python(3(\.\d+)?)?$")]
    private static partial Regex UnixPythonName();

    private static async Task<(Version Version, string Path)?> ProbeAsync(IProcessRunner runner, string executable, CancellationToken ct)
    {
        var command = Python.Command(new ToolInfo("Python", executable), ["-c", ProbeScript]).WithTimeout(ProbeTimeout);
        if (await runner.RunAsync(command, null, ct).ConfigureAwait(false) is not SuccessResult<ProcessResult> { Result: { } run })
            return null; // broken or not really Python: skip it rather than fail the whole search

        return ParseProbe(run.StandardOutput);
    }

    internal static (Version Version, string Path)? ParseProbe(string output)
    {
        string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 2 && Version.TryParse(lines[0], out var version)
            ? (version, lines[1])
            : null;
    }
}
