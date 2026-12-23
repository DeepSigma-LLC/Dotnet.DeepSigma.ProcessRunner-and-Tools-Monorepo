# DeepSigma.ProcessRunner.Tools.NodeRunner

Run Node.js (JavaScript and TypeScript) scripts, npm and yarn from .NET. Built on `DeepSigma.ProcessRunner`.

On Windows, `npm` and `yarn` are `.cmd` batch files, which programs cannot start directly. They have to go through `cmd.exe`, where characters like `&`, `|`, `%` and `^` would otherwise be interpreted. This package escapes every argument so it reaches npm or yarn exactly as written. On Linux and macOS they run directly.

## Install

```
dotnet add package DeepSigma.ProcessRunner.Tools.NodeRunner
```

Requires Node.js on PATH (yarn separately: `npm install --global yarn`). A missing tool fails with `ToolNotFoundException` and install instructions.

## Usage

```csharp
using DeepSigma.ProcessRunner.Tools.NodeRunner;
using DeepSigma.ProcessRunner;

await Terminal.RunAsync(Npm.CleanInstall().In(@"C:\code\web"), line => Console.WriteLine(line.Text));
await Terminal.RunAsync(Npm.RunScript("build").In(@"C:\code\web"));
await Terminal.RunAsync(Npm.RunScript("test", "--watch=false").In(@"C:\code\web")); // passed after '--'

Terminal.Run(Yarn.Add("left-pad").In(@"C:\code\web"));
Terminal.Run(Node.Script("server.js", "--port", "8080"));
var version = await Terminal.GetOutputAsync(Node.Inline("console.log(process.version)"));
```

| | |
|---|---|
| `Node` | `Run`, `Script`, `Inline` |
| `Npm` | `Run`, `Install`, `CleanInstall` (`npm ci`), `RunScript` |
| `Yarn` | `Run`, `Install`, `Add`, `RunScript` |

Installs (`Npm.Install`, `Npm.CleanInstall`, `Yarn.Install`, `Yarn.Add`) default to a 30-minute timeout; everything else to 5. Change it with `.WithTimeout(...)`.
