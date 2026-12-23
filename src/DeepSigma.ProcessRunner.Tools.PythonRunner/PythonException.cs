namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Code run in a <see cref="PythonSession"/> raised a Python exception. The session is still usable.
/// The full <see cref="PythonResult"/>, including output printed before the exception, is attached.
/// </summary>
public sealed class PythonException(PythonResult result)
    : Exception($"{result.Error?.Type}: {result.Error?.Message}")
{
    /// <summary>The result of the call, with <see cref="PythonResult.Error"/> set.</summary>
    public PythonResult Result { get; } = result;

    /// <summary>The Python exception.</summary>
    public PythonError Error => Result.Error!;
}
