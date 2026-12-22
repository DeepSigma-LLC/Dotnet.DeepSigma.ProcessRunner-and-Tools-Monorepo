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
}
