namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// The outcome of one <see cref="PythonSession.ExecuteAsync"/> call.
/// </summary>
/// <param name="Code">The code that was run.</param>
/// <param name="Output">What the code printed to stdout, lines joined by '\n'.</param>
/// <param name="Errors">What the code printed to stderr (warnings, logging), lines joined by '\n'.</param>
/// <param name="Value">
/// The repr() of the last line's value when the code ends with an expression (like the Python REPL shows),
/// e.g. "42" or "'text'". Null when the code ends with a statement or the value is None.
/// </param>
/// <param name="Error">The exception the code raised, or null if it completed.</param>
/// <param name="Duration">How long the call took.</param>
public sealed record PythonResult(string Code, string Output, string Errors, string? Value, PythonError? Error, TimeSpan Duration)
{
    /// <summary>True when the code completed without raising an exception.</summary>
    public bool IsSuccess => Error is null;
}
