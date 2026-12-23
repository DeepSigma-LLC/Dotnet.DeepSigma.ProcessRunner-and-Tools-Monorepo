namespace DeepSigma.ProcessRunner.Tools.FileSearch;

/// <summary>
/// How letter case is matched.
/// </summary>
public enum CaseSensitivity
{
    /// <summary>"Foo" only matches "Foo". ripgrep's default.</summary>
    Sensitive,

    /// <summary>"foo" matches "foo", "Foo" and "FOO".</summary>
    Insensitive,

    /// <summary>Case-insensitive if the pattern is all lowercase, otherwise case-sensitive.</summary>
    Smart,
}
