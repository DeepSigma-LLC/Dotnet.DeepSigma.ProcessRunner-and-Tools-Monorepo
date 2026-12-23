# DeepSigma.ProcessRunner.Tools.GitClient

Run git from .NET with typed results: repository status (branch, upstream, ahead/behind, changed files), commit history, init, add, commit, pull, push, and cloning with progress. Built on `DeepSigma.ProcessRunner`.

Every git command runs with credential prompts and pagers disabled, so it never hangs waiting for input nobody can give. It also runs without git's optional lock files, so reading status never blocks your own git commands.

## Install

```
dotnet add package DeepSigma.ProcessRunner.Tools.GitClient
```

Requires git on PATH. If it is missing, commands fail with `ToolNotFoundException` and install instructions (`winget install --id Git.Git -e`, `brew install git`, ...).

## Status and history

```csharp
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Tools.GitClient;

var repo = new GitRepository(@"C:\code\my-repo");   // the root or any folder inside it

if (await repo.StatusAsync() is SuccessResult<GitStatus> { Result: var status })
{
    Console.WriteLine($"{status.Branch.Name} -> {status.Branch.Upstream} (+{status.Branch.Ahead} -{status.Branch.Behind})");
    foreach (var change in status.Changes)
        Console.WriteLine($"{change.Staged,-10} {change.Unstaged,-10} {change.Path}");
}

if (await repo.LogAsync(maxCount: 10) is SuccessResult<IReadOnlyList<GitCommit>> { Result: var commits })
    foreach (var commit in commits)
        Console.WriteLine($"{commit.ShortHash} {commit.AuthoredAt:d} {commit.AuthorName}: {commit.Subject}");
```

- **`GitStatus`**:
  - `Branch`: `Name`, which is null when HEAD is detached; `Commit`, which is null before the first commit; `Upstream`; `Ahead`; `Behind`.
  - `Changes`: one entry per changed, untracked or conflicted file.
  - `IsClean` and `HasConflicts`.
- **`GitFileChange`**: `Path`, `Staged`, `Unstaged` (a `GitChangeKind`), `OriginalPath` for renames and copies, `IsConflicted`, `IsUntracked`, `HasStagedChanges`, `HasUnstagedChanges`.
- **`GitCommit`**: `Hash`, `ShortHash`, `AuthorName`, `AuthorEmail`, `AuthoredAt`, `Subject`, `Body`.
- A repository with no commits returns an empty log, not an error.

Status is read with `git status --porcelain=v2 -z`, a format designed for programs that is stable across git versions and languages, so any file name parses correctly.

## Cloning

```csharp
var cloned = await GitRepository.CloneAsync(
    "https://github.com/org/repo.git", @"C:\code\repo",
    branch: "dev", depth: 1,                       // optional
    timeout: TimeSpan.FromHours(1),                // default 30 minutes
    onOutput: line => Console.WriteLine(line.Text)); // git's progress, as it happens

if (cloned is SuccessResult<GitRepository> { Result: var clone })
    Console.WriteLine($"Cloned to {clone.Path}");
```

**Private repositories need stored credentials**, for example Git Credential Manager (installed with Git for Windows) or an SSH key. git will not prompt for a password: without credentials the clone fails straight away instead of hanging.

## Creating, staging, committing, pulling and pushing

```csharp
var repo = await GitRepository.InitAsync(@"C:\code\new-repo", initialBranch: "main"); // creates the folder if missing

if (repo is SuccessResult<GitRepository> { Result: var r })
{
    await r.AddAsync("README.md");                 // or AddAsync(["a.txt", "src"]), or AddAllAsync()
    if (await r.CommitAsync("Add readme\n\nLonger description.") is SuccessResult<GitCommit> { Result: var commit })
        Console.WriteLine($"Committed {commit.ShortHash}");

    await r.PullAsync();                            // fast-forward only by default
    await r.PushAsync("origin", "main", setUpstream: true);
}
```

- **`CommitAsync`** returns the new `GitCommit`. The message is kept exactly as given, line breaks included. Nothing staged fails with exit code 1 (pass `allowEmpty: true` to commit anyway); no configured user name and email fails with exit code 128.
- **`PullAsync`** only fast-forwards by default (`GitPullMode.FastForwardOnly`), so it never creates a merge commit or a conflict; it fails if the branches have diverged. Pass `GitPullMode.Merge` or `GitPullMode.Rebase` to integrate them instead. It never opens an editor.
- **`PushAsync`** never force-pushes: if the remote has commits you don't, it fails. Use `setUpstream: true` for a new branch's first push.
- Pull and push accept `timeout` (default 30 minutes) and an `onOutput` progress callback, like `CloneAsync`, and need stored credentials for private remotes.
- `AddAsync`, `AddAllAsync`, `PullAsync` and `PushAsync` return git's `ProcessResult`.

## Any other git command

`Git` builds commands you run with `Terminal` from `DeepSigma.ProcessRunner`:

```csharp
using DeepSigma.ProcessRunner;

Terminal.Run(Git.Run("checkout", "-b", "feature/x").In(@"C:\code\repo"));
await Terminal.RunAsync(Git.Run("push", "origin", "feature/x").In(@"C:\code\repo"),
    line => Console.WriteLine(line.Text));
```

Also available: `Git.Clone(...)`, `Git.Init(...)`, `Git.Add(...)`, `Git.AddAll()`, `Git.Commit(...)`, `Git.Pull(...)`, `Git.Push(...)`, `Git.Status()`, `Git.Log(n)`, `Git.HasCommits()`, and `Git.Tool` (check `Git.Tool.IsInstalled` up front).

For tests, `GitRepository` and `CloneAsync` accept an `IProcessRunner`.
