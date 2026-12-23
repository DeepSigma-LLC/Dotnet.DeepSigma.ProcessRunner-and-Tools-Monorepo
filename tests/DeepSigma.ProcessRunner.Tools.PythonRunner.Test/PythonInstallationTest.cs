using DeepSigma.ProcessRunner;
using DeepSigma.TestSupport;
using static DeepSigma.TestSupport.TestResults;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner.Test;

/// <summary>
/// Python.GetInstallationsAsync: the parsers on their own, then a search against the real machine.
/// </summary>
public class PythonInstallationTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void ParseLauncherList_ReadsCurrentAndOlderLauncherFormats()
    {
        const string current = """
             -V:3.14 *        C:\Users\me\AppData\Local\Programs\Python\Python314\python.exe
             -V:3.13          C:\Program Files\Python313\python.exe

            """;
        const string older = " -3.8-64 *      C:\\Python38\\python.exe\r\n -2.7-32        C:\\Python27\\python.exe\r\n";

        Assert.Equal([@"C:\Users\me\AppData\Local\Programs\Python\Python314\python.exe", @"C:\Program Files\Python313\python.exe"],
            PythonInstallationFinder.ParseLauncherList(current));
        Assert.Equal([@"C:\Python38\python.exe", @"C:\Python27\python.exe"], PythonInstallationFinder.ParseLauncherList(older));
        Assert.Empty(PythonInstallationFinder.ParseLauncherList("No Installed Pythons Found!\r\n"));
    }

    [Fact]
    public void ParseProbe_NeedsAVersionAndAPath()
    {
        Assert.Equal((new Version(3, 13, 1), "/usr/bin/python3.13"), PythonInstallationFinder.ParseProbe("3.13.1\n/usr/bin/python3.13\n"));
        Assert.Null(PythonInstallationFinder.ParseProbe("Python was not found; run without arguments to install from the Microsoft Store"));
        Assert.Null(PythonInstallationFinder.ParseProbe(""));
    }

    [Theory]
    [InlineData("python", true)]
    [InlineData("python3", true)]
    [InlineData("python3.13", true)]
    [InlineData("python3-config", false)]
    [InlineData("pythonw", false)]
    [InlineData("python2", false)]
    public void IsPythonName_MatchesInterpreterNamesOnly(string name, bool expected)
    {
        Assert.Equal(expected, PythonInstallationFinder.IsPythonName(OperatingSystem.IsWindows() ? name + ".exe" : name));
    }

    [Fact]
    public async Task GetInstallations_FindsTheDefaultInterpreterFirst_AndEachInstallOnce()
    {
        Assert.SkipUnless(Python.Tool.IsInstalled, "Python is not installed.");

        var installs = await Python.GetInstallationsAsync(ct: Ct);
        string defaultVersion = Value(await Terminal.GetOutputAsync(
            Python.Inline("import sys; print('%d.%d.%d' % sys.version_info[:3])"), Ct));

        Assert.NotEmpty(installs);
        Assert.True(installs[0].IsDefault);
        Assert.Single(installs, i => i.IsDefault);
        Assert.Equal(defaultVersion, installs[0].Version.ToString());
        Assert.All(installs, i => Assert.True(File.Exists(i.Path), i.Path));
        Assert.Equal(installs.Count, installs.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(installs.Skip(1).Select(i => i.Version).OrderDescending(), installs.Skip(1).Select(i => i.Version));
    }

    [Fact]
    public async Task GetInstallations_WithNothingRunnable_IsEmptyNotAnError()
    {
        var runner = new FakeProcessRunner { ReturnsError = new InvalidOperationException("nothing runs") };

        var installs = await Python.GetInstallationsAsync(runner, Ct);

        Assert.Empty(installs);
    }
}
