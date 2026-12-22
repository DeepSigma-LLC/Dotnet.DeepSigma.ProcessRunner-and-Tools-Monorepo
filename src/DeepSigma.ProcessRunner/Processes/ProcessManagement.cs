using DeepSigma.Core.Monads;
using System.Diagnostics;

namespace DeepSigma.ProcessRunner.Processes;

/// <summary>
/// Lists and stops processes on the local machine.
/// </summary>
public static class ProcessManagement
{
    /// <summary>How long <see cref="KillProcessesByName"/> waits for each process to exit by default.</summary>
    public static readonly TimeSpan DefaultKillTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Lists every process running on the local machine.
    /// </summary>
    public static IReadOnlyList<ProcessInfo> GetProcesses() => Snapshot(Process.GetProcesses());

    /// <summary>
    /// Lists the running processes with the given name.
    /// </summary>
    /// <param name="processName">The process name, e.g. "notepad". A trailing ".exe" is ignored on Windows.
    /// On Linux the kernel truncates process names to 15 characters.</param>
    /// <returns>The matching processes (possibly none), or an error if the name is empty.</returns>
    public static ResultMonad<IReadOnlyList<ProcessInfo>> GetProcessesByName(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return new ErrorResult(EmptyName());

        return new SuccessResult<IReadOnlyList<ProcessInfo>>(
            Snapshot(Process.GetProcessesByName(Normalize(processName))));
    }

    /// <summary>
    /// Kills every process with the given name, along with each one's child processes, and waits for each to exit.
    /// The calling process is never killed, even if its name matches.
    /// </summary>
    /// <param name="processName">The process name, e.g. "notepad". A trailing ".exe" is ignored on Windows.</param>
    /// <param name="timeout">How long to wait for each process to exit. Defaults to <see cref="DefaultKillTimeout"/>.</param>
    /// <returns>The number of processes killed, or every error encountered (for example access denied,
    /// or a <see cref="TimeoutException"/> for a process that did not exit in time).</returns>
    public static ResultMonadMultiError<int> KillProcessesByName(string processName, TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return new ErrorResults([EmptyName()]);

        TimeSpan wait = timeout ?? DefaultKillTimeout;
        List<Exception> errors = [];
        int killed = 0;

        Process[] processes = Process.GetProcessesByName(Normalize(processName));
        try
        {
            foreach (Process process in processes)
            {
                if (process.Id == Environment.ProcessId)
                    continue;

                try
                {
                    process.Kill(entireProcessTree: true);
                    if (process.WaitForExit(wait))
                        killed++;
                    else
                        errors.Add(new TimeoutException($"Process {process.Id} ('{processName}') did not exit within {wait}."));
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }
        }
        finally
        {
            foreach (Process process in processes)
                process.Dispose();
        }

        return errors.Count > 0
            ? new ErrorResults([.. errors])
            : new SuccessResult<int>(killed);
    }

    /// <summary>
    /// Kills a process and all of its child processes, if it is still running. Never throws: a process that
    /// has already exited, or was never started, is left alone.
    /// </summary>
    /// <param name="process">The process to stop.</param>
    public static void KillTree(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private static string Normalize(string processName)
    {
        processName = processName.Trim();
        return OperatingSystem.IsWindows() && processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;
    }

    private static IReadOnlyList<ProcessInfo> Snapshot(Process[] processes)
    {
        List<ProcessInfo> list = new(processes.Length);
        foreach (Process process in processes)
        {
            using (process)
            {
                try { list.Add(new ProcessInfo(process.Id, process.ProcessName)); }
                catch (InvalidOperationException) { } // exited between listing and reading its name
            }
        }
        return list;
    }

    private static ArgumentException EmptyName() =>
        new("Process name cannot be null or empty.", "processName");
}
