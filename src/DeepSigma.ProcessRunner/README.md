# DeepSigma.ProcessRunner

Run local processes and command-line tools from .NET, safely and predictably on Windows, Linux and macOS.

- **Typed results**: exit code, stdout, stderr and duration, returned as a `ResultMonad` instead of exceptions you have to remember to catch.
- **No hangs**: stdin is always closed, all pipes are read concurrently, every command has a timeout, and timeouts and cancellation kill the whole process tree.
- **No quoting bugs**: arguments are a list, passed to the program exactly as given. Windows `cmd.exe` and `.cmd`/`.bat` shims get correct escaping.
- **Streaming**: read output as it arrives, with a callback or `await foreach`.
- **Missing tools explained**: commands from tool packages fail with install instructions for the user's OS.

Tool packages built on this one: `DeepSigma.ProcessRunner.Tools.GitClient`, `DeepSigma.ProcessRunner.Tools.FileSearch` (ripgrep), `DeepSigma.ProcessRunner.Tools.PythonRunner`, `DeepSigma.ProcessRunner.Tools.DotnetRunner`, `DeepSigma.ProcessRunner.Tools.NodeRunner`.

## Install

```
dotnet add package DeepSigma.ProcessRunner
```

Requires .NET 11.

## Quick start

```csharp
using DeepSigma.ProcessRunner;

var result = await Terminal.RunAsync(TerminalCommand.Raw("git", "--version"));

if (result.TryGetValue(out var run))
    Console.WriteLine($"{run.StandardOutput} (exit {run.ExitCode}, {run.Duration.TotalMilliseconds:N0} ms)");
else if (result.TryGetError(out var error))
    Console.WriteLine($"Failed: {error.Message}");
```

Results are `ResultMonad` values from `DeepSigma.Core`. Read them with `TryGetValue` and `TryGetError` as above, or with its other members:

```csharp
using DeepSigma.Core.Monads; // for Map and Bind on Task<ResultMonad<T>>

if (result.IsSuccess) { /* ... */ }
string summary = result.Match(run => $"exit {run.ExitCode}", error => $"failed: {error.Message}");
var exitCode = result.Map(run => run.ExitCode);                  // ResultMonad<int>; an error passes through
var output = await Terminal.RunAsync(command).Map(run => run.StandardOutput);
```

`IsError` is the opposite of `IsSuccess`. `Bind` chains a step that can itself fail.

Pattern matching works too, and reads best when you test what kind of error it was (use `is`: casts and `as` do not compile on `ResultMonad`):

```csharp
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;

if (result is ErrorResult { Exception: ProcessFailedException { ExitCode: 128 } failed })
    Console.WriteLine(failed.Result.StandardError);
```

Just want the text? `Terminal.GetOutputAsync(command)` returns the trimmed stdout as a `ResultMonad<string>`.

## Building commands

A `TerminalCommand` is an immutable description of what to run. Build one with `TerminalCommand.Raw`, or get one from a tool package (`Git.Run(...)`, `Python.Script(...)`), then adjust it:

```csharp
var command = TerminalCommand.Raw("python", "train.py", "--epochs", "10")
    .In(@"C:\projects\model")                 // working directory
    .WithTimeout(TimeSpan.FromMinutes(20))    // default: 5 minutes
    .WithEnvironment("CUDA_VISIBLE_DEVICES", "0")
    .WithEnvironment("PYTHONPATH", null)      // null removes a variable
    .WithStandardInput("yes\n")               // written, then stdin is closed
    .WithSuccessExitCodes(0, 1);              // which exit codes count as success
```

Each argument reaches the program exactly as written: spaces, quotes and special characters need no escaping.

`Raw` is the escape hatch for tools without a package. It refuses two common mistakes: a shell given nothing to run (`Raw("bash")`), and a Windows batch file (`Raw("npm.cmd")`, which needs `Shell.RunBatch`).

## Results and errors

A successful run returns a `ProcessResult`: `ExitCode`, `IsSuccess`, `StandardOutput`, `StandardError`, `Duration`, `CommandLine`, and `EnsureSuccess()`.

| Error | When |
|---|---|
| `ProcessFailedException` | The exit code is not a success code. `.Result` holds the full output. |
| `ProcessTimeoutException` | The command ran past its timeout and its process tree was killed. `.Result` holds the output captured until then. Derives from `TimeoutException`. |
| `ToolNotFoundException` | The command's tool is not installed. The message says how to install it. |
| `ProcessStartException` | The program could not be started (base class of `ToolNotFoundException`). |

Success is judged by exit code only. Many tools (git, npm, pip, dotnet) write progress to stderr on success, so stderr is never treated as failure.

Cancelling the `CancellationToken` kills the process tree and throws `OperationCanceledException`.

## Streaming output

Three ways to read output, pick per call:

```csharp
// 1. Just the result at the end.
var result = await Terminal.RunAsync(command);

// 2. A callback for each line as it arrives, plus the result at the end.
await Terminal.RunAsync(command, line => Console.WriteLine($"[{line.Stream}] {line.Text}"));

// 3. await foreach, plus the result at the end.
await using var stream = Terminal.Stream(command);
await foreach (var line in stream.Lines)
    Console.WriteLine(line.Text);
var final = await stream.Result;
```

`stream.Lines` replays from the first line even if you start reading late. A failure does not throw while reading lines; it is reported by `stream.Result`. Disposing the stream stops the command if it is still running.

## Shells

Use a shell only when you need shell features: builtins, pipes, redirection.

```csharp
using DeepSigma.ProcessRunner.Shells;

Terminal.Run(Shell.Run("dir /b | findstr .cs"));        // cmd.exe on Windows, /bin/sh elsewhere
Terminal.Run(PowerShell.Run("Get-ChildItem *.cs"));      // pwsh if installed, else Windows PowerShell
Terminal.Run(PowerShell.File("deploy.ps1", "-Env", "prod"));
Terminal.Run(Shell.RunBatch("build.cmd", "a & b", "100%")); // each argument delivered literally
```

> **Never build `Shell.Run` command lines from untrusted input.** The shell interprets the whole string. Pass untrusted values as arguments with `TerminalCommand.Raw` or a tool package instead, or with `Shell.RunBatch` for `.cmd`/`.bat` files.

## Long-lived shell sessions

`TerminalSession` keeps one shell (cmd.exe or /bin/sh) running across commands, so `cd`, environment variables and other state persist:

```csharp
using DeepSigma.ProcessRunner.Sessions;

await using var shell = TerminalSession.Start(@"C:\projects");
await shell.ExecuteAsync("cd app");
var dir = await shell.ExecuteAsync("dir");
if (dir.TryGetValue(out var listing))
    Console.WriteLine(listing.StandardOutput);
```

`ExecuteAsync` returns results like `Terminal.RunAsync`: a non-zero exit code is a `ProcessFailedException` with the output attached. Cancelling it stops waiting but cannot interrupt the command; the next call waits for it to finish and discards its output. For multi-turn Python, use `PythonSession` in `DeepSigma.ProcessRunner.Tools.PythonRunner`, which returns typed results instead of scraping prompts.

## Timeouts

| | Default |
|---|---|
| Any command | `TerminalCommand.DefaultTimeout` (5 minutes) |
| Builds, test runs, package installs, clones | `TerminalCommand.LongRunningTimeout` (30 minutes) |

Change any command's timeout with `.WithTimeout(...)`; `Timeout.InfiniteTimeSpan` means no limit.

## Finding programs and processes

```csharp
using DeepSigma.ProcessRunner.Processes;

bool hasGit = Terminal.Exists("git");                       // searched in-process, cached
var python = ProgramLocator.FirstAvailable("py", "python3", "python");
var allGits = ProgramLocator.LocateAll("git");              // every match on PATH, in order: finds shadowing

var notepads = ProcessManagement.GetProcessesByName("notepad");
var killed = ProcessManagement.KillProcessesByName("notepad"); // kills child processes too, waits for exit
```

`ProgramLocator` skips the zero-byte Microsoft Store stubs (e.g. `python3.exe` in WindowsApps) and follows winget's symbolic links.

Starting a process yourself? `command.CreateStartInfo()` gives the same `ProcessStartInfo` this library uses: arguments, environment and encodings applied, all streams redirected. Read stdout and stderr concurrently and close stdin. `ProcessManagement.KillTree(process)` stops a process and its children without throwing if it has already exited.

## Testing your own code

Depend on `IProcessRunner` instead of the static `Terminal`, and pass a fake in tests. `SystemProcessRunner.Instance` is the real one.

```csharp
public sealed class Deployer(IProcessRunner runner)
{
    public Task<ResultMonad<ProcessResult>> PushAsync() => runner.RunAsync(TerminalCommand.Raw("git", "push"));
}
```

## Namespaces

| Namespace | Contains |
|---|---|
| `DeepSigma.ProcessRunner` | `Terminal`, `TerminalCommand`, `ToolInfo` |
| `DeepSigma.ProcessRunner.Execution` | `ProcessResult`, `OutputLine`, `ProcessStream`, `IProcessRunner`, `SystemProcessRunner` |
| `DeepSigma.ProcessRunner.Exceptions` | `ProcessFailedException`, `ProcessTimeoutException`, `ProcessStartException`, `ToolNotFoundException` |
| `DeepSigma.ProcessRunner.Shells` | `Shell`, `PowerShell` |
| `DeepSigma.ProcessRunner.Sessions` | `TerminalSession` |
| `DeepSigma.ProcessRunner.Processes` | `ProgramLocator`, `ProcessManagement`, `ProcessInfo` |
