using DeepSigma.TestSupport;
using static DeepSigma.TestSupport.TestResults;
using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Processes;
using System.Diagnostics;
using Xunit;

namespace DeepSigma.ProcessRunner.Test.Processes;

public class ProcessManagementTest
{
    [Fact]
    public void GetProcesses_IncludesCurrentProcess()
    {
        var processes = ProcessManagement.GetProcesses();

        Assert.Contains(processes, p => p.Id == Environment.ProcessId);
    }

    [Fact]
    public void GetProcessesByName_FindsCurrentProcess()
    {
        using var self = Process.GetCurrentProcess();

        var result = ProcessManagement.GetProcessesByName(self.ProcessName);

        Assert.Contains(Value(result), p => p.Id == Environment.ProcessId);
    }

    [Fact]
    public void GetProcessesByName_ReturnsErrorForEmptyName()
    {
        var result = ProcessManagement.GetProcessesByName(" ");

        Assert.IsAssignableFrom<ArgumentException>(Error(result));
    }

    [Fact]
    public void KillProcessesByName_ReturnsZeroForNoMatchAndErrorForEmptyName()
    {
        var none = ProcessManagement.KillProcessesByName($"dsnone{Guid.NewGuid():N}"[..14]);
        var empty = ProcessManagement.KillProcessesByName("");

        Assert.Equal(0, Value(none));
        var exceptions = empty switch
        {
            ErrorResults errors => errors.Exceptions,
            _ => throw new InvalidOperationException("Expected process validation errors."),
        };
        Assert.IsType<ArgumentException>(Assert.Single(exceptions));
    }

    [Fact]
    public void KillProcessesByName_NeverKillsTheCallingProcess()
    {
        using var self = Process.GetCurrentProcess();

        // Other processes with the same name (e.g. other test hosts) may legitimately be killed,
        // so only run where that cannot happen: a name nothing else shares.
        Assert.SkipWhen(
            ProcessManagement.GetProcessesByName(self.ProcessName).TryGetValue(out var sameName) && sameName.Count > 1,
            "Another process shares this test host's name.");

        var result = ProcessManagement.KillProcessesByName(self.ProcessName);

        Assert.Equal(0, Value(result));
    }

    [Fact]
    public async Task KillProcessesByName_KillsTheProcessTreeAndWaitsForExit()
    {
        // Run a copy of the shell under a unique name (at most 15 characters, the Linux limit),
        // which starts a long-running child. If only the parent died, the child would keep the
        // stdout pipe open and the read below would not finish.
        string name = $"dskill{Guid.NewGuid():N}"[..14];
        using var dir = new TempDirectory("ds-kill-");
        // macOS /bin/sh is a stub that re-executes bash under bash's name, so copy bash itself there.
        string shellSource = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe")
            : OperatingSystem.IsMacOS() ? "/bin/bash"
            : "/bin/sh";
        string shell = dir.Child(OperatingSystem.IsWindows() ? name + ".exe" : name);
        File.Copy(shellSource, shell);

        var psi = new ProcessStartInfo(shell) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in OperatingSystem.IsWindows()
                     ? new[] { "/d", "/c", "ping -n 60 127.0.0.1" }
                     : ["-c", "sleep 60; echo done"])
            psi.ArgumentList.Add(arg);

        using var parent = Process.Start(psi)!;
        try
        {
            await WaitUntilAsync(() => ProcessManagement.GetProcessesByName(name).TryGetValue(out var found) && found.Count == 1);

            var result = ProcessManagement.KillProcessesByName(name);

            Assert.Equal(1, Value(result));
            Assert.True(parent.HasExited);
            var drained = parent.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.Same(drained, await Task.WhenAny(drained, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)));
        }
        finally
        {
            try { parent.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            parent.WaitForExit(5000);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the process to appear.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
