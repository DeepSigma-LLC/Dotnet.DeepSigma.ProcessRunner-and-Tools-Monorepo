# DeepSigma.ProcessRunner.Tools.FileSearch

Fast file search and search-and-replace from .NET, powered by [ripgrep](https://github.com/BurntSushi/ripgrep) (`rg`). Matches come back typed and streamed. Searches respect `.gitignore` and skip hidden and binary files by default. Built on `DeepSigma.ProcessRunner`.

## Install

```
dotnet add package DeepSigma.ProcessRunner.Tools.FileSearch
```

Requires ripgrep on PATH: `winget install --id BurntSushi.ripgrep.MSVC -e`, `brew install ripgrep`, or `sudo apt install ripgrep`. If it is missing, searches fail with `ToolNotFoundException` and these instructions. On Windows, restart your terminal or IDE after installing: PATH only updates for programs started afterwards.

## Search

```csharp
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Tools.FileSearch;

var search = new SearchOptions("TODO")
{
    WorkingDirectory = @"C:\code\app",
    Globs = ["*.cs", "!**/bin/**"],
    Case = CaseSensitivity.Smart,
};

// Streamed as ripgrep finds them; stop any time and ripgrep is stopped too.
await foreach (var match in FileSearcher.Default.SearchAsync(search))
    Console.WriteLine($"{match.Path}:{match.LineNumber}:{match.Column}  {match.LineText}");

// Or collect everything.
if (await FileSearcher.Default.FindAsync(search) is SuccessResult<IReadOnlyList<SearchMatch>> { Result: var matches })
    Console.WriteLine($"{matches.Count} matching lines");
```

Each `SearchMatch` has `Path` (relative to the working directory), `LineNumber`, `Column`, `LineText`, and `Submatches`: every match on the line, with its text and character positions.

### Options

| `SearchOptions` / `FileFilter` | |
|---|---|
| `Pattern` | A regular expression (ripgrep's syntax), or literal text with `FixedStrings = true` |
| `Case` | `Sensitive` (default), `Insensitive`, or `Smart` (insensitive unless the pattern has capitals) |
| `WholeWord`, `MaxCountPerFile` | |
| `Paths`, `WorkingDirectory` | What to search; default is the working directory |
| `Globs` | Include (`"*.cs"`) or exclude (`"!bin/**"`) files |
| `IncludeHidden`, `IncludeIgnored` | Also search hidden files, or files `.gitignore` / `.ignore` would skip |
| `Timeout` | Default 5 minutes; raise it for huge trees or network drives |

`ListFilesAsync(new FileFilter { ... })` lists the files ripgrep would search, without searching them.

## Replace

ripgrep picks the files (so ignore rules and globs apply); the replacement itself is done in .NET, so nothing else needs installing.

```csharp
var preview = await FileSearcher.Default.ReplaceAsync(
    new SearchOptions(@"(\w+)Async\(") { WorkingDirectory = @"C:\code\app", Globs = ["*.cs"] },
    replacement: "${1}(",
    dryRun: true);                       // report what would change; write nothing

if (preview is SuccessResult<IReadOnlyList<FileReplacement>> { Result: var files })
    foreach (var file in files)
        Console.WriteLine(file.Skipped ? $"skipped {file.Path}: {file.SkippedReason}" : $"{file.Replacements} in {file.Path}");
```

- The replacement uses .NET syntax: `$1` or `${name}` for groups, `$$` for a literal `$`. With `FixedStrings = true`, both the pattern and the replacement are literal text.
- Files keep their encoding (UTF-8 with or without a byte-order mark, UTF-16), line endings and Unix permissions. Each file is written to a temporary copy first, so a failure never leaves a half-written file.
- **Files that are not valid UTF-8 and have no byte-order mark are skipped**, not changed, so legacy-encoded files are never corrupted.
- The pattern runs in two engines: ripgrep's to find files, .NET's to replace. Common syntax behaves the same. A file ripgrep matched but .NET did not is reported as skipped.

## Running ripgrep yourself

`Ripgrep.Search(options)`, `Ripgrep.FilesWithMatches(options)`, `Ripgrep.ListFiles(filter)` and `Ripgrep.Run(args)` build commands to run with `Terminal`. They always pass `--no-config`, so a user's ripgrep config file cannot change the output. For tests, `new FileSearcher(runner)` accepts an `IProcessRunner`.
