using System.Globalization;

namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// Parses 'git log -z --format=<see cref="Git.LogFormat"/>': commits separated by NUL, fields by 0x1F.
/// </summary>
internal static class GitLogParser
{
    private const char FieldSeparator = '\u001f';

    public static IReadOnlyList<GitCommit> Parse(string output)
    {
        List<GitCommit> commits = [];
        foreach (string raw in output.Split('\0'))
        {
            string record = raw.TrimStart('\n', '\r');
            if (record.Length == 0)
                continue;

            // The body is last and may contain anything, so split into at most 7 fields.
            string[] f = record.Split(FieldSeparator, 7);
            if (f.Length < 7)
                throw new FormatException($"Unexpected git log record with {f.Length} fields: '{record}'.");

            commits.Add(new GitCommit(
                Hash: f[0],
                ShortHash: f[1],
                AuthorName: f[2],
                AuthorEmail: f[3],
                AuthoredAt: DateTimeOffset.Parse(f[4], CultureInfo.InvariantCulture),
                Subject: f[5],
                Body: f[6].TrimEnd('\n', '\r')));
        }
        return commits;
    }
}
