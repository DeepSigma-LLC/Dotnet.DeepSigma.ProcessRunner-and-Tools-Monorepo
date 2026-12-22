namespace DeepSigma.ProcessRunner.Exceptions;

/// <summary>
/// The process could not be started, usually because the executable is not installed or not on PATH.
/// </summary>
public sealed class ProcessStartException(string fileName, Exception? inner)
    : Exception($"Could not start '{fileName}'. Is it installed and on PATH?", inner)
{
    /// <summary>The executable that could not be started.</summary>
    public string FileName { get; } = fileName;
}
