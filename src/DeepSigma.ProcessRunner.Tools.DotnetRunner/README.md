# DeepSigma.ProcessRunner.Tools.DotnetRunner

Run the dotnet CLI (build, test, anything else) and .NET file-based apps (`dotnet run app.cs`) from .NET. Built on `DeepSigma.ProcessRunner`.

Every command sets `DOTNET_NOLOGO` and `DOTNET_CLI_TELEMETRY_OPTOUT`, so no banner or telemetry notice is mixed into the output.

## Install

```
dotnet add package DeepSigma.ProcessRunner.Tools.DotnetRunner
```

Requires the .NET SDK on PATH; a missing SDK fails with `ToolNotFoundException` and install instructions.

## dotnet CLI

```csharp
using DeepSigma.ProcessRunner.Tools.DotnetRunner;
using DeepSigma.ProcessRunner;

await Terminal.RunAsync(Dotnet.Build("MyApp.sln"), line => Console.WriteLine(line.Text));
await Terminal.RunAsync(Dotnet.Test("MyApp.sln"));
var sdks = await Terminal.GetOutputAsync(Dotnet.Run("--list-sdks"));
```

`Build` and `Test` default to a 30-minute timeout; everything else to 5. Change it with `.WithTimeout(...)`. `Dotnet.Build("script.cs")` also compiles a single-file app.

## File-based apps

```csharp
await Terminal.RunAsync(DotnetScript.Run("tool.cs", "--verbose"));         // arguments go to the script
await Terminal.RunAsync(DotnetScript.RunCached("tool.cs"));                // skip restore: faster when #:package lines haven't changed
await Terminal.RunAsync(DotnetScript.RunSource("Console.WriteLine(42);")); // C# from a string, nothing written to disk
Terminal.Run(DotnetScript.ConvertToProject("tool.cs"));
Terminal.Run(DotnetScript.CleanArtifacts(unusedForDays: 30));
```

`DotnetScript.Run` always passes `--file` and puts script arguments after `--`. Without `--file`, a `.csproj` in the working directory would silently run instead of your script, and exit 0. Without `--`, flags like `--verbose` would go to dotnet rather than your script.

The first run of a file-based app restores packages and compiles, which can take 10 to 30 seconds or more.
