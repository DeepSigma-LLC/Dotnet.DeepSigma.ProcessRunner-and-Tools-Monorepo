namespace DeepSigma.ProcessRunner.Execution;

/// <summary>
/// Which stream a line of output came from.
/// </summary>
public enum OutputStream
{
    /// <summary>The process's standard output.</summary>
    StandardOutput,

    /// <summary>The process's standard error.</summary>
    StandardError,
}
