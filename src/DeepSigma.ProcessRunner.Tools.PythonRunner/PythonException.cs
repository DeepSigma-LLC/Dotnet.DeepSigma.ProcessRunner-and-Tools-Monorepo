namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Code run in a <see cref="PythonSession"/> raised a Python exception. The session is still usable.
/// </summary>
/// <param name="result">What the call printed before the exception, and how long it ran.</param>
/// <param name="error">The Python exception.</param>
public sealed class PythonException(PythonResult result, PythonError error)
    : Exception($"{error.Type}: {error.Message}")
{
    /// <summary>What the call printed before the exception, and how long it ran.</summary>
    public PythonResult Result { get; } = result;

    /// <summary>The Python exception: type, message and traceback.</summary>
    public PythonError Error { get; } = error;
}
