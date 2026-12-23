namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// An exception raised by code run in a <see cref="PythonSession"/>.
/// </summary>
/// <param name="Type">The Python exception type, e.g. "ZeroDivisionError" or "SyntaxError".</param>
/// <param name="Message">The exception's message.</param>
/// <param name="Traceback">The formatted Python traceback, starting at the session's code.</param>
public sealed record PythonError(string Type, string Message, string Traceback);
