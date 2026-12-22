using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Processes;
using System.Diagnostics;
using Xunit;

namespace DeepSigma.ProcessRunner.Test.Processes;

public class ProgramLocatorTest
{
    [Fact]
    public void ProgramLocator_ReportsResolvedAndMissingPrograms()
    {
        using var process = Process.GetCurrentProcess();
        string executable = process.MainModule!.FileName;
        string missing = $"deepsigma-missing-{Guid.NewGuid():N}";
        var success = ProgramLocator.Locate(executable);
        var error = ProgramLocator.Locate(missing);

        Assert.True(success is SuccessResult<string> { Result: var path } && path == executable);
        Assert.True(error is ErrorResult { Exception: FileNotFoundException });
        Assert.True(ProgramLocator.Exists(executable));
        Assert.False(ProgramLocator.Exists(missing));
    }

    [Fact]
    public void ProgramLocator_FindsAProgramInstalledAfterAMiss()
    {
        string dir = Directory.CreateTempSubdirectory("ds-locator-").FullName;
        string program = Path.Combine(dir, OperatingSystem.IsWindows() ? "late-tool.exe" : "late-tool");
        try
        {
            Assert.False(ProgramLocator.Exists(program));

            File.WriteAllText(program, "not empty"); // Windows treats zero-byte files as Store stubs
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            // No ClearCache(): misses are not cached, so the new program is found.
            Assert.True(ProgramLocator.Exists(program));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string Executable(string dir, string name)
    {
        string path = Path.Combine(dir, OperatingSystem.IsWindows() ? name + ".exe" : name);
        File.WriteAllText(path, "not empty");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private static string SymbolicLink(string dir, string name, string target)
    {
        string link = Path.Combine(dir, OperatingSystem.IsWindows() ? name + ".exe" : name);
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Cannot create symbolic links here (on Windows this needs Developer Mode or admin): {ex.Message}");
        }
        return link;
    }

    [Fact]
    public void ProgramLocator_FollowsSymbolicLinksLikeWingetInstalls()
    {
        // winget installs tools as WinGet\Links\tool.exe -> WinGet\Packages\...\tool.exe; the link itself is 0 bytes.
        string dir = Directory.CreateTempSubdirectory("ds-locator-").FullName;
        try
        {
            string target = Executable(dir, "real-tool");
            string link = SymbolicLink(dir, "linked-tool", target);

            Assert.True(ProgramLocator.Exists(link));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ProgramLocator_RejectsBrokenSymbolicLinks()
    {
        string dir = Directory.CreateTempSubdirectory("ds-locator-").FullName;
        try
        {
            string link = SymbolicLink(dir, "broken-tool", Path.Combine(dir, "does-not-exist.exe"));

            Assert.False(ProgramLocator.Exists(link));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ProgramLocator_StillRejectsZeroByteStoreStubs()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Store stubs are a Windows concern.");
        string dir = Directory.CreateTempSubdirectory("ds-locator-").FullName;
        try
        {
            string stub = Path.Combine(dir, "stub-tool.exe");
            File.WriteAllBytes(stub, []);

            Assert.False(ProgramLocator.Exists(stub));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
