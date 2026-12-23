# DeepSigma.ProcessRunner.Tools.PythonRunner

Run Python from .NET. Covers scripts, modules, pip and uv; virtual environments that are created and kept in sync with a requirements file; and multi-turn sessions where variables persist between calls. Built on `DeepSigma.ProcessRunner`.

## Install

```
dotnet add package DeepSigma.ProcessRunner.Tools.PythonRunner
```

Requires Python, and optionally [uv](https://docs.astral.sh/uv/) for faster environments. The interpreter is the first of `py`, `python`, `python3` on Windows (or `python3`, `python` elsewhere) that really exists: the Microsoft Store's placeholder `python.exe` is skipped. A missing install fails with `ToolNotFoundException` and install instructions.

## Run scripts and code

```csharp
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Tools.PythonRunner;

await Terminal.RunAsync(Python.Script("train.py", "--epochs", "10"), line => Console.WriteLine(line.Text));
var version = await Terminal.GetOutputAsync(Python.Inline("import sys; print(sys.version)"));
Terminal.Run(Python.Module("http.server", "8000"));
Terminal.Run(Python.Pip("install", "requests"));
```

Output arrives as it is printed (`PYTHONUNBUFFERED` is set), and non-ASCII text survives on Windows (`PYTHONIOENCODING=utf-8`).

## Installed versions

```csharp
foreach (var install in await Python.GetInstallationsAsync())
    Console.WriteLine($"{install.Version} {install.Path}{(install.IsDefault ? " (default)" : "")}");
// 3.14.0 C:\Users\me\AppData\Local\Programs\Python\Python314\python.exe (default)
// 3.13.5 C:\Users\me\AppData\Local\Programs\Python\Python313\python.exe
```

Lists every interpreter on PATH (`python`, `python3`, `python3.N`) and, on Windows, every one the `py` launcher knows, including installs not on PATH. Each is run once to read its exact version and real path, so an install reachable under several names appears once. The default (the one `Python.Script` and the other commands use) comes first, then newest first. Interpreters that fail to run are skipped; with no Python installed the list is empty. Virtual environments are not included.

To run a specific install, use its path: `TerminalCommand.Raw(install.Path, "script.py")`.

## Virtual environments

```csharp
using DeepSigma.Core.Monads;

var created = await PythonEnvironment.CreateAsync(".venv", new VirtualEnvOptions
{
    RequirementsFile = "requirements.txt",
    Packages = ["rich"],                   // optional extras
    Installer = PythonInstaller.Auto,      // uv if installed, else python -m venv + pip
});

if (created is SuccessResult<PythonEnvironment> { Result: var venv })
    await Terminal.RunAsync(venv.Script("app.py"));
```

- If the environment already exists it is reused, and the requirements are installed again: pip and uv skip what is already satisfied, so calling this at startup keeps the environment in sync.
- With uv, the environment is created with `--seed`, so it includes pip and `venv.Pip(...)` works on it.
- `Python.VirtualEnv(path)` wraps an existing environment. It has `Script`, `Inline`, `Module`, `Pip`, `Uv` and `Exists`.

## Interactive sessions

`PythonSession` keeps one interpreter running: variables, imports and loaded data persist between calls, like the Python REPL.

```csharp
if (await PythonSession.StartAsync() is not SuccessResult<PythonSession> { Result: var py })
    return;                                            // or venv.StartSessionAsync()
await using var _ = py;

await py.ExecuteAsync("import pandas as pd\ndf = pd.read_csv('data.csv')");
var shape = await py.ExecuteAsync("df.shape");         // Value: "(1000, 12)"

var result = await py.ExecuteAsync("print('hi'); 1 / 0", line => Console.WriteLine(line.Text));
if (result is ErrorResult { Exception: PythonException error })
    Console.WriteLine($"{error.Error.Type}: {error.Error.Message}\n{error.Error.Traceback}");
```

- Each call returns a `PythonResult`:
  - `Output`: what it printed, streamed line by line through the optional callback as it prints.
  - `Errors`: stderr.
  - `Value`: the repr of a final expression, like the REPL shows.
  - `Duration`.
- An exception comes back as a `PythonException` with the Python type, message and traceback. The session keeps working, even after `sys.exit()` or a syntax error.
- Calls run one at a time.
- **Cancelling a call ends the session.** Python code cannot be interrupted safely mid-run, so start a new session afterwards.
- It does not scrape REPL prompts. A small built-in script exchanges one JSON message per call with .NET, so results are exact however much the code prints.

## uv

```csharp
Terminal.Run(Uv.Sync());
Terminal.Run(Uv.PipInstall("requests"));
Terminal.Run(Uv.RunScript("tool.py"));
Terminal.Run(Uv.RunTool("ruff", "check", "."));   // like uvx
```

## Timeouts

Installs (`Pip`, `Uv.Sync`, `Uv.PipInstall`) default to 30 minutes; everything else to 5. Change one with `.WithTimeout(...)`, or set `VirtualEnvOptions.Timeout`.
