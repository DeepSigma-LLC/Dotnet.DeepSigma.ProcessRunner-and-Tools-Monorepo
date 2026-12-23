using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Execution;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// Represents a Python virtual environment, allowing you to run Python scripts, modules, and pip commands within that environment.
/// </summary>
/// <param name="venvPath">The path to the virtual environment.</param>
public sealed class PythonEnvironment(string venvPath)
{
    /// <summary>The full path to the virtual environment.</summary>
    public string Path { get; } = System.IO.Path.GetFullPath(venvPath);

    /// <summary>The venv's own interpreter.</summary>
    public string Interpreter => System.IO.Path.Combine(Path,
        OperatingSystem.IsWindows() ? @"Scripts\python.exe" : "bin/python");

    /// <summary>
    /// The venv's interpreter, with instructions for creating the venv when it does not exist.
    /// </summary>
    public ToolInfo Tool => new("Python virtual environment", Interpreter)
    {
        Install = $"python -m venv \"{Path}\"",
    };

    /// <summary>True when the venv's interpreter exists, i.e. the environment has been created.</summary>
    public bool Exists => Tool.IsInstalled;

    /// <summary>
    /// Starts a <see cref="PythonSession"/> that runs code with this environment's interpreter and packages.
    /// </summary>
    /// <param name="ct">Cancels starting.</param>
    /// <returns>The ready session, or an error, e.g. <see cref="ProcessRunner.Exceptions.ToolNotFoundException"/>
    /// (with instructions to create it) when the environment does not exist.</returns>
    public Task<ResultMonad<PythonSession>> StartSessionAsync(CancellationToken ct = default) =>
        PythonSession.StartAsync(Tool, ct);

    /// <summary>
    /// Creates a virtual environment (or reuses an existing one) and installs requirements into it.
    /// </summary>
    /// <remarks>
    /// <para>With uv (see <see cref="VirtualEnvOptions.Installer"/>), the environment is created with
    /// 'uv venv --seed', so pip is included and <see cref="Pip"/> works on it, and packages are installed
    /// with 'uv pip install'. Otherwise it uses 'python -m venv' and the environment's own pip.</para>
    /// <para>If the environment already exists it is not recreated, but the requirements and packages are
    /// still installed: pip and uv skip anything already satisfied, so calling this again keeps the
    /// environment in sync with the requirements file.</para>
    /// </remarks>
    /// <param name="path">Where the virtual environment lives, e.g. ".venv".</param>
    /// <param name="options">What to install and how. Null creates an empty environment with <see cref="PythonInstaller.Auto"/>.</param>
    /// <param name="onOutput">Optional callback for the output of each step as it arrives.</param>
    /// <param name="runner">Runs the commands. Defaults to <see cref="SystemProcessRunner.Instance"/>; pass a fake in tests.</param>
    /// <param name="ct">Cancels the current step and stops it. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The ready environment, or the first error: a missing requirements file
    /// (<see cref="FileNotFoundException"/>), a missing Python or uv install (<see cref="ProcessRunner.Exceptions.ToolNotFoundException"/>),
    /// or a failed step such as an unresolvable requirement (<see cref="ProcessRunner.Exceptions.ProcessFailedException"/>,
    /// with the tool's output attached).</returns>
    public static async Task<ResultMonad<PythonEnvironment>> CreateAsync(
        string path,
        VirtualEnvOptions? options = null,
        Action<OutputLine>? onOutput = null,
        IProcessRunner? runner = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        options ??= new VirtualEnvOptions();
        runner ??= SystemProcessRunner.Instance;
        var environment = new PythonEnvironment(path);

        string? requirements = null;
        if (options.RequirementsFile is { } file)
        {
            requirements = System.IO.Path.GetFullPath(file);
            if (!File.Exists(requirements))
                return new ErrorResult(new FileNotFoundException($"The requirements file '{requirements}' does not exist.", requirements));
        }

        bool useUv = options.Installer switch
        {
            PythonInstaller.Uv => true,
            PythonInstaller.Pip => false,
            PythonInstaller.Auto => PythonRunner.Uv.Tool.IsInstalled,
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Installer, "Unknown PythonInstaller value."),
        };

        List<TerminalCommand> steps = [];
        if (!environment.Exists)
            steps.Add(useUv
                ? PythonRunner.Uv.Run("venv", "--seed", environment.Path)
                : Python.Module("venv", environment.Path));
        if (requirements is not null)
            steps.Add(environment.Install(useUv, ["-r", requirements]));
        if (!options.Packages.IsEmpty)
            steps.Add(environment.Install(useUv, [.. options.Packages]));

        foreach (var step in steps)
        {
            var command = options.Timeout is { } timeout ? step.WithTimeout(timeout) : step;
            if (await runner.RunAsync(command, onOutput, ct).ConfigureAwait(false) is ErrorResult error)
                return error;
        }
        return new SuccessResult<PythonEnvironment>(environment);
    }

    private TerminalCommand Install(bool useUv, string[] args) => useUv
        ? PythonRunner.Uv.PipInstall(args).WithEnvironment("VIRTUAL_ENV", Path)
        : Pip(["install", .. args]);

    /// <summary>
    /// Run a Python script within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="path">The path to the Python script.</param>
    /// <param name="args">Arguments to pass to the script.</param>
    public TerminalCommand Script(string path, params string[] args) => Python.Command(Tool, [path, .. args]);

    /// <summary>
    /// Run inline Python code within the virtual environment.
    /// </summary>
    /// <param name="code">The Python code to execute.</param>
    public TerminalCommand Inline(string code) => Python.Command(Tool, ["-c", code]);

    /// <summary>
    /// Run a Python module within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="module">The name of the Python module to run.</param>
    /// <param name="args">Arguments to pass to the module.</param>
    public TerminalCommand Module(string module, params string[] args) => Python.Command(Tool, ["-m", module, .. args]);

    /// <summary>
    /// Run the pip package manager within the virtual environment with the specified arguments.
    /// </summary>
    /// <param name="args">Arguments to pass to pip.</param>
    /// <remarks>Times out after <see cref="TerminalCommand.LongRunningTimeout"/> by default; change it with <see cref="TerminalCommand.WithTimeout"/>.</remarks>
    public TerminalCommand Pip(params string[] args) =>
        Module("pip", args).WithTimeout(TerminalCommand.LongRunningTimeout);

    /// <summary>
    /// Run uv against this virtual environment. uv selects the environment from VIRTUAL_ENV,
    /// so 'uv pip install ...' installs into this venv.
    /// </summary>
    /// <param name="args">Arguments to pass to uv.</param>
    public TerminalCommand Uv(params string[] args) => PythonRunner.Uv.Run(args).WithEnvironment("VIRTUAL_ENV", Path);
}
