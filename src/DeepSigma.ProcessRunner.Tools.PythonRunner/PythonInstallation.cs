namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// A Python interpreter installed on this machine, as found by <see cref="Python.GetInstallationsAsync"/>.
/// </summary>
/// <param name="Version">The interpreter's version, e.g. 3.13.1, as reported by the interpreter itself.</param>
/// <param name="Path">The interpreter's executable, with symbolic links resolved.</param>
/// <param name="IsDefault">True for the interpreter <see cref="Python.Interpreter"/> runs, which
/// <see cref="Python.Script"/> and the other <see cref="Python"/> commands use.</param>
public sealed record PythonInstallation(Version Version, string Path, bool IsDefault);
