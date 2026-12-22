using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Processes;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DeepSigma.ProcessRunner.Execution;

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

        // Check the tool first: for batch shims (npm, yarn) cmd.exe always starts, so a missing
        // tool would otherwise only show up as an exit code and a message buried in stderr.
        if (command.Tool is { IsInstalled: false } tool)
            return new ErrorResult(new ToolNotFoundException(tool));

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
        using (stop.Token.Register(() => ProcessManagement.KillTree(process)))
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

                int code = process.ExitCode;
                bool timedOut = timeout.IsCancellationRequested;
                var result = new ProcessResult(
                    command.ToString(), code, !timedOut && command.SuccessExitCodes.Contains(code),
                    await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false), clock.Elapsed);

                // A timeout keeps the output captured so far, like a failure does.
                if (timedOut)
                    return new ErrorResult(new ProcessTimeoutException(result, command.Timeout));
                return result.IsSuccess
                    ? new SuccessResult<ProcessResult>(result)
                    : new ErrorResult(new ProcessFailedException(result));
            }
            finally
            {
                ProcessManagement.KillTree(process); // also covers exceptions thrown by the caller's onOutput callback
            }
        }
    }

    private static Process Start(TerminalCommand command)
    {
        try
        {
            return Process.Start(command.CreateStartInfo()) ?? throw new ProcessStartException(command.FileName, null);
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
}
