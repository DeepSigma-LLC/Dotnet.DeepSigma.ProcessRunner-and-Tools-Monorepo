using System.Globalization;

namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// Parses 'git status --porcelain=v2 --branch -z'. Entries are NUL-separated; a rename or copy is
/// followed by an extra entry holding the original path. See 'git help status', "Porcelain Format Version 2".
/// </summary>
internal static class GitStatusParser
{
    public static GitStatus Parse(string output)
    {
        string? commit = null, head = null, upstream = null;
        int ahead = 0, behind = 0;
        List<GitFileChange> changes = [];

        string[] entries = output.Split('\0');
        for (int i = 0; i < entries.Length; i++)
        {
            string entry = entries[i];
            if (entry.Length < 2)
                continue;

            switch (entry[0])
            {
                case '#':
                    ParseHeader(entry, ref commit, ref head, ref upstream, ref ahead, ref behind);
                    break;

                case '1': // 1 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <path>
                {
                    string[] f = entry.Split(' ', 9);
                    changes.Add(new GitFileChange(f[8], Kind(f[1][0]), Kind(f[1][1])));
                    break;
                }

                case '2': // 2 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <X><score> <path>, then NUL <origPath>
                {
                    string[] f = entry.Split(' ', 10);
                    string? original = i + 1 < entries.Length ? entries[++i] : null;
                    changes.Add(new GitFileChange(f[9], Kind(f[1][0]), Kind(f[1][1]), original));
                    break;
                }

                case 'u': // u <XY> <sub> <m1> <m2> <m3> <mW> <h1> <h2> <h3> <path>
                {
                    string[] f = entry.Split(' ', 11);
                    changes.Add(new GitFileChange(f[10], Kind(f[1][0]), Kind(f[1][1]), IsConflicted: true));
                    break;
                }

                case '?': // ? <path>
                    changes.Add(new GitFileChange(entry[2..], GitChangeKind.Unmodified, GitChangeKind.Untracked));
                    break;

                // '!' (ignored files) is only reported when asked for; unknown entry types are skipped
                // so a newer git cannot break parsing.
            }
        }

        return new GitStatus(new GitBranch(head, commit, upstream, ahead, behind), changes);
    }

    private static void ParseHeader(
        string entry, ref string? commit, ref string? head, ref string? upstream, ref int ahead, ref int behind)
    {
        if (Value(entry, "# branch.oid ") is { } oid)
            commit = oid == "(initial)" ? null : oid;
        else if (Value(entry, "# branch.head ") is { } name)
            head = name == "(detached)" ? null : name;
        else if (Value(entry, "# branch.upstream ") is { } up)
            upstream = up;
        else if (Value(entry, "# branch.ab ") is { } ab) // +<ahead> -<behind>
        {
            string[] counts = ab.Split(' ');
            ahead = int.Parse(counts[0].TrimStart('+'), CultureInfo.InvariantCulture);
            behind = int.Parse(counts[1].TrimStart('-'), CultureInfo.InvariantCulture);
        }
    }

    private static string? Value(string entry, string prefix) =>
        entry.StartsWith(prefix, StringComparison.Ordinal) ? entry[prefix.Length..] : null;

    private static GitChangeKind Kind(char code) => code switch
    {
        '.' => GitChangeKind.Unmodified,
        'M' => GitChangeKind.Modified,
        'T' => GitChangeKind.TypeChanged,
        'A' => GitChangeKind.Added,
        'D' => GitChangeKind.Deleted,
        'R' => GitChangeKind.Renamed,
        'C' => GitChangeKind.Copied,
        'U' => GitChangeKind.Unmerged,
        _ => GitChangeKind.Modified, // unknown codes from a newer git: report as a change rather than fail
    };
}
