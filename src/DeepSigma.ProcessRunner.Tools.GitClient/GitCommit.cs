namespace DeepSigma.ProcessRunner.Tools.GitClient;

/// <summary>
/// One commit, as returned by <see cref="GitRepository.LogAsync"/>.
/// </summary>
/// <param name="Hash">The full commit hash.</param>
/// <param name="ShortHash">The abbreviated hash git would show.</param>
/// <param name="AuthorName">The author's name.</param>
/// <param name="AuthorEmail">The author's email address.</param>
/// <param name="AuthoredAt">When the commit was authored, with the author's UTC offset.</param>
/// <param name="Subject">The first line of the commit message.</param>
/// <param name="Body">The rest of the message after the subject, without trailing newlines. Empty if none.</param>
public sealed record GitCommit(
    string Hash,
    string ShortHash,
    string AuthorName,
    string AuthorEmail,
    DateTimeOffset AuthoredAt,
    string Subject,
    string Body);
