# DeepSigma.ProcessRunner

A family of .NET packages for running local processes and command-line tools: one core package that runs anything safely, and tool packages that add typed results for specific tools.

| Package | Use it to | Needs installed |
|---|---|---|
| [`DeepSigma.ProcessRunner`](src/DeepSigma.ProcessRunner/README.md) | Run any program or shell command: typed results, streaming, timeouts, cancellation, long-lived shell sessions | Nothing |
| [`DeepSigma.ProcessRunner.Tools.GitClient`](src/DeepSigma.ProcessRunner.Tools.GitClient/README.md) | Repository status, commit history, init, add, commit, pull, push, cloning with progress, any git command | git |
| [`DeepSigma.ProcessRunner.Tools.FileSearch`](src/DeepSigma.ProcessRunner.Tools.FileSearch/README.md) | Fast search and search-and-replace across files, respecting `.gitignore` | ripgrep (`rg`) |
| [`DeepSigma.ProcessRunner.Tools.PythonRunner`](src/DeepSigma.ProcessRunner.Tools.PythonRunner/README.md) | Python scripts, pip and uv, virtual environments, multi-turn interactive sessions | Python (uv optional) |
| [`DeepSigma.ProcessRunner.Tools.DotnetRunner`](src/DeepSigma.ProcessRunner.Tools.DotnetRunner/README.md) | dotnet build and test, file-based apps (`dotnet run app.cs`) | .NET SDK |
| [`DeepSigma.ProcessRunner.Tools.NodeRunner`](src/DeepSigma.ProcessRunner.Tools.NodeRunner/README.md) | Node.js scripts, npm and yarn, with safe arguments for the Windows shims | Node.js |

Every tool package depends on the core, so installing one brings in the other. All target .NET 11.

## Concepts shared by every package

**Results are `ResultMonad` values** (from `DeepSigma.Core`). Read them with `TryGetValue` and `TryGetError`:

```csharp
var result = await repo.StatusAsync();
if (result.TryGetValue(out var status)) { /* ... */ }
else if (result.TryGetError(out var error)) { /* ... */ }
```

They also have `IsSuccess`, `IsError` and `Match`, plus `Map` and `Bind` (also on `Task<ResultMonad<T>>`), so a chain of steps stops at the first error:

```csharp
var latest = await repo.LogAsync(1).Map(commits => commits[0].Subject);
```

Pattern matching works too, and reads best when testing the kind of error: `result is ErrorResult { Exception: ToolNotFoundException }`. Use `is`: casts and `as` do not compile on `ResultMonad`.

**Three ways to read output**, chosen per call: the full result at the end; a callback for each line as it arrives (`onOutput:`); or `await foreach` over `Terminal.Stream(command).Lines`.

**Missing tools are explained.** Each tool package's commands declare the program they need. If it is not installed, the call fails with `ToolNotFoundException`, whose message gives the install command for the user's OS. Example: "ripgrep was not found: 'rg' is not on PATH. Install it with: winget install --id BurntSushi.ripgrep.MSVC -e". Check up front with `Git.Tool.IsInstalled`, `Ripgrep.Tool.IsInstalled`, and so on.

**Timeouts**: 5 minutes by default, 30 minutes for builds, test runs, installs and clones. Change any command with `.WithTimeout(...)`.

## Repository layout

```
src/        one folder per package (each with its own README, packed into the package)
tests/      one test project per package; tests/Shared holds helpers every test project includes
assets/     the package icon
Directory.Build.props, src/ and tests/ Directory.Build.props   shared build settings
Directory.Packages.props   every package version, set once
nuget.config               package sources (see below)
```

## Building and testing

```
dotnet build
dotnet test
```

Tests that need a real tool (git, ripgrep, Python, uv, npm) **skip themselves when it is not installed**, so the suite passes anywhere. Install the tools to run everything.

On Windows, after installing a tool, restart the terminal or IDE before running tests: PATH only updates for programs started afterwards.

### Package sources

`DeepSigma.Core` is published to the DeepSigma GitHub Packages feed, not nuget.org. `nuget.config` maps `DeepSigma.*` packages to that feed and everything else to nuget.org. Restoring needs read access to the feed: a GitHub token in your user-level NuGet config, under the source name `DeepSigma.git`. Consumers of these packages need the same feed until `DeepSigma.Core` is available on nuget.org.

## Adding a tool package

1. **Create the projects.** Add `src/DeepSigma.ProcessRunner.Tools.<Name>/` with a `.csproj` that sets `Version` and `Description` and references `DeepSigma.ProcessRunner`, plus a `README.md`. Its namespace is the project name. Add `tests/DeepSigma.ProcessRunner.Tools.<Name>.Test/` referencing it. Give `<Name>` a suffix such as `Client` or `Runner` (`GitClient`, not `Git`): a namespace ending in the same name as a class inside it (`Tools.Git` containing `Git`) makes `Git.Run(...)` resolve to the namespace. Add both to `DeepSigma.ProcessRunner.slnx`. Shared settings, the icon and the test framework come from the `Directory.Build.props` files.
2. **Describe the tool.** Give each class that builds commands a public `static ToolInfo Tool` property: name, executable, install instructions per OS, and a website. Set `Tool = Tool` on every `TerminalCommand` it returns, so a missing tool fails with those instructions.
3. **Add the convention test.** In the test project:
   ```csharp
   [Fact]
   public void EveryCommandDeclaresATool() =>
       ToolConventions.AssertEveryCommandDeclaresATool(typeof(MyTool).Assembly);
   ```
   It fails, naming the method, if any class or command forgets its tool.
4. **Pick defaults.** Builders take only what the tool needs; callers adjust timeout, working directory and environment with the `With...` methods. Give slow operations (installs, builds, clones) `TerminalCommand.LongRunningTimeout`. A typed API that runs commands itself (like `GitRepository` or `FileSearcher`) must let callers set the timeout, through an options record or a parameter.
5. **Test against the real tool**, skipping when it is not installed (`Assert.SkipUnless(MyTool.Tool.IsInstalled, ...)`), alongside tests that use a fake `IProcessRunner`.

**Why a test and not an interface?** The natural contract would be `interface ITool { static abstract ToolInfo Tool { get; } }`. But the tool classes are static, and C# does not let static classes implement interfaces. An interface could also only require the property, not that every command uses it. If C# ever allows interfaces on static classes, switch the property check to an interface and keep the per-command check. The full reasoning is in `tests/Shared/ToolConventions.cs`.

## License

MIT. See [LICENSE](LICENSE).
