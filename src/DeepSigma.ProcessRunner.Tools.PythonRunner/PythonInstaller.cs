namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Which tool <see cref="PythonEnvironment.CreateAsync"/> uses to create the virtual environment and install packages.
/// </summary>
public enum PythonInstaller
{
    /// <summary>uv if it is installed (much faster), otherwise Python's own venv module and pip.</summary>
    Auto,

    /// <summary>uv ('uv venv', 'uv pip install'). Fails with install instructions if uv is missing.</summary>
    Uv,

    /// <summary>Python's own tools ('python -m venv', 'pip install').</summary>
    Pip,
}
