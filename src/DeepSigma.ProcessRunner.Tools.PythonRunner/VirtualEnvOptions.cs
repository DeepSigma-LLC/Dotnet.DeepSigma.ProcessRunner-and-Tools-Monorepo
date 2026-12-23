using System.Collections.Immutable;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// How <see cref="PythonEnvironment.CreateAsync"/> sets up a virtual environment.
/// </summary>
public sealed record VirtualEnvOptions
{
    /// <summary>A requirements file (e.g. "requirements.txt") to install from. Null installs none.</summary>
    public string? RequirementsFile { get; init; }

    /// <summary>Extra packages to install after the requirements file, e.g. "requests" or "numpy>=2".</summary>
    public ImmutableArray<string> Packages { get; init; } = [];

    /// <summary>Which tool creates the environment and installs packages. Defaults to <see cref="PythonInstaller.Auto"/>.</summary>
    public PythonInstaller Installer { get; init; } = PythonInstaller.Auto;

    /// <summary>
    /// How long each step (creating the environment, installing requirements, installing packages) may run.
    /// Null uses each command's default: <see cref="ProcessRunner.TerminalCommand.DefaultTimeout"/> to create,
    /// <see cref="ProcessRunner.TerminalCommand.LongRunningTimeout"/> to install.
    /// </summary>
    public TimeSpan? Timeout { get; init; }
}
