namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// What one <see cref="PythonSession.ExecuteAsync"/> call printed and returned. A call that raised a Python
/// exception is an error result instead, holding a <see cref="PythonException"/>, whose
/// <see cref="PythonException.Result"/> has the output printed before the exception.
/// </summary>
/// <param name="Code">The code that was run.</param>
/// <param name="Output">What the code printed to stdout, lines joined by '\n'.</param>
/// <param name="Errors">What the code printed to stderr (warnings, logging), lines joined by '\n'.</param>
/// <param name="Value">
/// The repr() of the last line's value when the code ends with an expression (like the Python REPL shows),
/// e.g. "42" or "'text'". Null when the code ends with a statement, the value is None, or the code raised.
/// </param>
/// <param name="Duration">How long the call took.</param>
public sealed record PythonResult(string Code, string Output, string Errors, string? Value, TimeSpan Duration);
