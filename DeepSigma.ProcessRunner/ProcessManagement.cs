using DeepSigma.Core.Monads;
using System.Diagnostics;

namespace DeepSigma.ProcessRunner;

/// <summary>
/// A class to manage processes on the local machine.
/// </summary>
public static class ProcessManagement
{
    /// <summary>
    /// Get all processes running on the local machine
    /// </summary>
    /// <returns></returns>
    public static Process[] GetAllActiveProcess() => Process.GetProcesses();

    /// <summary>
    /// Get all active processes by name.
    /// </summary>
    /// <param name="processName">The name of the process.</param>
    /// <returns>A <see cref="ResultMonad{Process[]}"/> containing the active processes or an error.</returns>
    public static ResultMonad<Process[]> GetActiveProcessByName(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            ArgumentException exception = new("Process name cannot be null or empty.", nameof(processName));
            return new ErrorResult(exception);
        }
        return new SuccessResult<Process[]>(Process.GetProcessesByName(processName));
    }


    /// <summary>
    /// Attempts to kill all processes with the specified name. If successful, returns the count of processes killed.
    /// </summary>
    /// <param name="processName">The name of the process.</param>
    /// <returns>A <see cref="ResultMonadMultiError{int}"/> containing the count of processes killed or errors.</returns>
    public static ResultMonadMultiError<int> KillProcessByName(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return new ErrorResults([new ArgumentException("Process name cannot be null or empty.", nameof(processName))]);
        }

        List<Exception> error_log = [];
        int count = 0;
        Process[]? processes = Process.GetProcessesByName(processName);
        foreach (Process process in processes)
        {
            try
            {
                process.Kill();
                count++;
            }
            catch (Exception ex)
            {
                error_log.Add(ex);
            }
        }

        return (error_log.Count >= 1) ?
            new ErrorResults(error_log.ToArray())
            : new SuccessResult<int>(count);
    }
}
