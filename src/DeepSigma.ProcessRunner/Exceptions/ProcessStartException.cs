namespace DeepSigma.ProcessRunner.Exceptions;

/// <summary>
/// The process could not be started, usually because the executable is not installed or not on PATH.
/// When the command came from a tool package, the more specific <see cref="ToolNotFoundException"/> is used.
/// </summary>
public class ProcessStartException : Exception
{
    /// <summary>
    /// Creates the exception for an executable that could not be started.
    /// </summary>
    /// <param name="fileName">The executable that could not be started.</param>
    /// <param name="inner">The underlying error, if any.</param>
    public ProcessStartException(string fileName, Exception? inner)
        : this(fileName, $"Could not start '{fileName}'. Is it installed and on PATH?", inner)
    {
    }

    /// <summary>
    /// Creates the exception with a custom message, for derived exceptions.
    /// </summary>
    /// <param name="fileName">The executable that could not be started.</param>
    /// <param name="message">The error message.</param>
    /// <param name="inner">The underlying error, if any.</param>
    protected ProcessStartException(string fileName, string message, Exception? inner)
        : base(message, inner)
        => FileName = fileName;

    /// <summary>The executable that could not be started.</summary>
    public string FileName { get; }
}
