using DeepSigma.Core.Monads;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DeepSigma.ProcessRunner;

/// <summary>
/// Runs a <see cref="TerminalCommand"/> to completion. Depend on this interface
/// so your own tests can substitute a fake instead of spawning real processes.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs the command to completion.
    /// </summary>
    /// <param name="command">The command to run.</param>
    /// <param name="onOutput">
    /// Optional callback for each line of stdout/stderr as it arrives. Calls are serialized,
    /// but they happen on a thread-pool thread.
    /// </param>
    /// <param name="ct">Cancels the run and kills the process tree. Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>
    /// Success with the <see cref="ProcessResult"/> when the exit code is a success code. Otherwise an error holding
    /// <see cref="ProcessFailedException"/> (bad exit code, output attached), <see cref="TimeoutException"/>
    /// or <see cref="ProcessStartException"/>.
    /// </returns>
    Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default);
}

/// <summary>
/// The default <see cref="IProcessRunner"/>, backed by <see cref="Process"/>.
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    /// <summary>A shared instance. The runner is stateless and thread-safe.</summary>
    public static SystemProcessRunner Instance { get; } = new();

    /// <inheritdoc />
    public async Task<ResultMonad<ProcessResult>> RunAsync(
        TerminalCommand command,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ct.ThrowIfCancellationRequested();

        var clock = Stopwatch.StartNew();
        Process process;
        try
        {
            process = Start(command);
        }
        catch (ProcessStartException ex)
        {
            return new ErrorResult(ex);
        }

        using (process)
        using (var timeout = new CancellationTokenSource(command.Timeout))
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token))
        using (stop.Token.Register(() => Kill(process)))
        {
            try
            {
                var gate = new Lock();
                Action<OutputLine>? report = onOutput is null
                    ? null
                    : line => { lock (gate) onOutput(line); };

                // All three pipes are serviced at once; doing them in turn can deadlock.
                var stdout = PumpAsync(process.StandardOutput, OutputStream.StandardOutput, report);
                var stderr = PumpAsync(process.StandardError, OutputStream.StandardError, report);
                var stdin = WriteInputAsync(process, command.StandardInput);
                await Task.WhenAll(stdout, stderr, stdin).ConfigureAwait(false);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested)
                    return new ErrorResult(new TimeoutException($"Timed out after {command.Timeout}: {command}"));

                int code = process.ExitCode;
                var result = new ProcessResult(
                    command.ToString(), code, command.SuccessExitCodes.Contains(code),
                    await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false), clock.Elapsed);

                return result.IsSuccess
                    ? new SuccessResult<ProcessResult>(result)
                    : new ErrorResult(new ProcessFailedException(result));
            }
            finally
            {
                Kill(process); // also covers exceptions thrown by the caller's onOutput callback
            }
        }
    }

    private static Process Start(TerminalCommand command)
    {
        var psi = new ProcessStartInfo(command.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = command.Encoding,
            StandardOutputEncoding = command.Encoding,
            StandardErrorEncoding = command.Encoding,
        };

        if (command.VerbatimArguments is { } verbatim && OperatingSystem.IsWindows())
            psi.Arguments = verbatim;
        else
            foreach (var arg in command.Arguments)
                psi.ArgumentList.Add(arg); // no quoting to get wrong

        foreach (var (key, value) in command.Environment)
        {
            if (value is null) psi.Environment.Remove(key);
            else psi.Environment[key] = value;
        }

        if (!string.IsNullOrEmpty(command.WorkingDirectory))
            psi.WorkingDirectory = command.WorkingDirectory;

        try
        {
            return Process.Start(psi) ?? throw new ProcessStartException(command.FileName, null);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new ProcessStartException(command.FileName, ex);
        }
    }

    private static async Task<string> PumpAsync(StreamReader reader, OutputStream stream, Action<OutputLine>? report)
    {
        var all = new StringBuilder();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (all.Length > 0) all.Append('\n');
            all.Append(line);
            report?.Invoke(new OutputLine(stream, line));
        }
        return all.ToString();
    }

    private static async Task WriteInputAsync(Process process, string? input)
    {
        try
        {
            if (input is not null)
                await process.StandardInput.WriteAsync(input).ConfigureAwait(false);
            process.StandardInput.Close(); // ALWAYS close: the EOF is what stops a child waiting on input
        }
        catch (IOException) { } // child exited early; its exit code and stderr say why
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
}
