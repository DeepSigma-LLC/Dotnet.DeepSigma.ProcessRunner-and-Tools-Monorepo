using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using DeepSigma.ProcessRunner.Processes;
using System.Diagnostics;
using System.Text;

namespace DeepSigma.ProcessRunner.Sessions;

/// <summary>
/// A long-lived shell process you can send commands to repeatedly.
/// Output is streamed via <see cref="OutputReceived"/> / <see cref="ErrorReceived"/>,
/// and <see cref="ExecuteAsync"/> gives request/response semantics on top of that stream.
/// </summary>
public sealed class TerminalSession : IAsyncDisposable
{
    // stderr carries no completion marker, so we let it settle briefly after stdout finishes.
    private const int StderrSettleMs = 50;

    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _oneCommandAtATime = new(1, 1);
    private readonly Task _stdoutPump;
    private readonly Task _stderrPump;
    private readonly string _promptToken;
    private readonly bool _isWindows;
    private readonly object _gate = new();

    private readonly StringBuilder _rawStdout = new();
    private readonly StringBuilder _rawStderr = new();

    // Carry-over so a prompt token split across two reads still gets stripped.
    private string _stdoutCarry = string.Empty;

    // WaitForAsync only matches text that arrived after its previous match.
    private int _stdoutWaitFrom;
    private int _stderrWaitFrom;

    private TaskCompletionSource<bool>? _pendingMarker;
    private string? _pendingMarkerText;
    private volatile bool _disposed;

    /// <summary>
    /// Raw stdout chunks, prompt noise removed. Fires on a thread-pool thread.
    /// </summary>
    public event Action<string>? OutputReceived;

    /// <summary>
    /// Raw stderr chunks. Fires on a thread-pool thread.
    /// </summary>
    public event Action<string>? ErrorReceived;

    /// <summary>Raised when the shell process terminates for any reason.</summary>
    public event Action<int>? Exited;

    /// <summary>
    /// Indicates whether the shell process is still running. If false, the process has exited and no further commands can be sent.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            if (_disposed) return false;
            try { return !_process.HasExited; }
            catch (InvalidOperationException) { return false; } // the process object is gone
        }
    }

    private TerminalSession(Process process, string promptToken, bool isWindows)
    {
        _process = process;
        _promptToken = promptToken;
        _isWindows = isWindows;
        _stdin = process.StandardInput;
        _stdin.AutoFlush = false;

        _stdoutPump = Task.Run(() => PumpAsync(process.StandardOutput, isError: false));
        _stderrPump = Task.Run(() => PumpAsync(process.StandardError, isError: true));

        process.Exited += (_, _) =>
        {
            // Never leave a caller awaiting a marker that can no longer arrive.
            lock (_gate)
            {
                _pendingMarker?.TrySetException(
                    new InvalidOperationException($"Shell exited (code {_process.ExitCode}) before the command completed."));
            }
            Exited?.Invoke(_process.ExitCode);
        };
    }

    /// <summary>
    /// Starts a new shell process and returns a <see cref="TerminalSession"/> to manage it.
    /// </summary>
    /// <param name="workingDirectory">The shell's starting directory, or null for the current directory.</param>
    /// <returns>A running session. Dispose it to end the shell.</returns>
    public static TerminalSession Start(string? workingDirectory = null)
    {
        bool isWindows = OperatingSystem.IsWindows();
        string token = $"__P{Guid.NewGuid():N}__";

        var shell = new TerminalCommand
        {
            FileName = isWindows ? "cmd.exe" : "/bin/sh", // sh exists everywhere; bash is absent on Alpine

            // Windows: /q suppresses command echo, /k keeps the shell alive,
            //          and we set the prompt to a token we can strip out reliably.
            // Unix:    -s reads commands from the stdin pipe non-interactively,
            //          which emits no prompt and no echo at all.
            Arguments = isWindows ? ["/q", "/k", "prompt", token] : ["-s"],
            WorkingDirectory = workingDirectory,
        };

        var process = new Process { StartInfo = shell.CreateStartInfo(), EnableRaisingEvents = true };
        process.Start();

        var session = new TerminalSession(process, token, isWindows);

        if (isWindows)
        {
            // cmd defaults to an OEM codepage; without this, StandardOutputEncoding=UTF8 mangles non-ASCII.
            session.SendRawAsync("chcp 65001 > nul").GetAwaiter().GetResult();
        }

        return session;
    }

    /// <summary>
    /// Sends a command and waits for it to finish. Safe to call concurrently — calls are serialized.
    /// The exit code is the shell's last exit status; -1 if it could not be read.
    /// <para>
    /// Cancelling stops waiting, not the command: a shell cannot be interrupted through its input pipe.
    /// The command keeps running, and the next call waits for it to finish and discards its output,
    /// so results never mix. To stop a runaway command, dispose the session.
    /// </para>
    /// </summary>
    /// <param name="command">The command line, in cmd.exe syntax on Windows and sh syntax elsewhere.</param>
    /// <param name="ct">Stops waiting for the command (see above). Cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The result when the exit code is 0; otherwise an error holding <see cref="ProcessFailedException"/>
    /// (with the output), or <see cref="InvalidOperationException"/> if the shell has exited.</returns>
    public async Task<ResultMonad<ProcessResult>> ExecuteAsync(string command, CancellationToken ct = default)
    {
        if (!IsRunning)
            return Ended();

        await _oneCommandAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await ExecuteLockedAsync(command, ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) // the shell exited before the command completed
        {
            return new ErrorResult(ex);
        }
        catch (IOException)                 // the shell's input pipe is gone
        {
            return Ended();
        }
        finally
        {
            _oneCommandAtATime.Release();
        }
    }

    private static ErrorResult Ended() =>
        new(new InvalidOperationException("The shell session has exited. Start a new one."));

    private async Task<ResultMonad<ProcessResult>> ExecuteLockedAsync(string command, CancellationToken ct)
    {
        {
            // A previous call was cancelled while its command was still running. The shell is still
            // busy with it, so wait for it to finish and discard its output before starting ours.
            TaskCompletionSource<bool>? abandoned;
            lock (_gate) abandoned = _pendingMarker;
            if (abandoned is not null)
                await abandoned.Task.WaitAsync(ct).ConfigureAwait(false);

            var clock = Stopwatch.StartNew();
            var marker = $"__END_{Guid.NewGuid():N}__";
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            lock (_gate)
            {
                _rawStdout.Clear();
                _rawStderr.Clear();
                _stdoutWaitFrom = _stderrWaitFrom = 0;
                _pendingMarkerText = marker;
                _pendingMarker = completed;
            }

            await _stdin.WriteLineAsync(command).ConfigureAwait(false);
            await _stdin.WriteLineAsync(_isWindows
                ? $"echo {marker} %ERRORLEVEL%"
                : $"echo {marker} $?").ConfigureAwait(false);
            await _stdin.FlushAsync(ct).ConfigureAwait(false);

            // Cancelling stops the wait, not the command. The marker stays pending so the
            // next call can wait for it; see the top of this method.
            await completed.Task.WaitAsync(ct).ConfigureAwait(false);

            await Task.Delay(StderrSettleMs, CancellationToken.None).ConfigureAwait(false);

            lock (_gate)
            {
                _pendingMarker = null;
                _pendingMarkerText = null;

                string raw = _rawStdout.ToString();
                int idx = raw.IndexOf(marker, StringComparison.Ordinal);

                string body = idx >= 0 ? raw[..idx] : raw;
                string tail = idx >= 0 ? raw[(idx + marker.Length)..] : string.Empty;

                int exitCode = int.TryParse(
                    tail.Trim().Split('\n', 2)[0].Trim(), out int parsed) ? parsed : -1;

                var result = new ProcessResult(command, exitCode, exitCode == 0,
                    Strip(body).Trim(), _rawStderr.ToString().Trim(), clock.Elapsed);
                return result.IsSuccess
                    ? new SuccessResult<ProcessResult>(result)
                    : new ErrorResult(new ProcessFailedException(result));
            }
        }
    }

    /// <summary>
    /// Writes straight to stdin with no marker handshake. Use this to drive a REPL
    /// (python -i, dotnet fsi) where you're watching the stream yourself.
    /// </summary>
    public async Task SendRawAsync(string text, bool appendNewline = true, CancellationToken ct = default)
    {
        if (appendNewline)
            await _stdin.WriteLineAsync(text.AsMemory(), ct).ConfigureAwait(false);
        else
            await _stdin.WriteAsync(text.AsMemory(), ct).ConfigureAwait(false);

        await _stdin.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Waits until the given text appears in the stream. Needed for REPL prompts,
    /// which have no trailing newline and so never trip a line-based reader.
    /// Only output that arrived after the previous successful wait (or the last
    /// <see cref="ExecuteAsync"/>) is searched, so waiting for the same prompt twice
    /// waits for a new one. Note: Python's REPL writes its ">>> " prompt to STDERR, not stdout.
    /// </summary>
    /// <exception cref="TimeoutException">The text did not appear within <paramref name="timeout"/>.</exception>
    public async Task WaitForAsync(string needle, TimeSpan timeout, bool inStandardError = false, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(needle);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        try
        {
            while (true)
            {
                lock (_gate)
                {
                    if (TryConsume(inStandardError, needle))
                        return;
                }
                await Task.Delay(20, cts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Timed out waiting for '{needle}'.");
        }
    }

    // Caller holds _gate.
    private bool TryConsume(bool inStandardError, string needle)
    {
        var buf = inStandardError ? _rawStderr : _rawStdout;
        int from = inStandardError ? _stderrWaitFrom : _stdoutWaitFrom;
        int idx = buf.ToString(from, buf.Length - from).IndexOf(needle, StringComparison.Ordinal);
        if (idx < 0) return false;

        int consumedTo = from + idx + needle.Length;
        if (inStandardError) _stderrWaitFrom = consumedTo;
        else _stdoutWaitFrom = consumedTo;

        // In REPL use nothing else clears the buffers, so drop what has been consumed,
        // unless a command is in flight and will read the whole buffer.
        if (_pendingMarker is null)
        {
            buf.Remove(0, consumedTo);
            if (inStandardError) _stderrWaitFrom = 0;
            else _stdoutWaitFrom = 0;
        }
        return true;
    }

    private async Task PumpAsync(StreamReader reader, bool isError)
    {
        var buffer = new char[4096];
        try
        {
            while (true)
            {
                int read = await reader.ReadAsync(buffer.AsMemory(), _lifetime.Token).ConfigureAwait(false);
                if (read == 0) break; // EOF — the shell is gone.

                OnChunk(new string(buffer, 0, read), isError);
            }
        }
        catch (OperationCanceledException) { /* disposing */ }
        catch (IOException) { /* pipe torn down */ }
    }

    private void OnChunk(string chunk, bool isError)
    {
        string visible;

        lock (_gate)
        {
            if (isError)
            {
                _rawStderr.Append(chunk);
                visible = chunk;
            }
            else
            {
                int before = _rawStdout.Length;
                _rawStdout.Append(chunk);

                // Emit everything except a tail that might be a half-received prompt token.
                string pending = _stdoutCarry + chunk;
                int safe = Math.Max(0, pending.Length - (_promptToken.Length - 1));
                visible = Strip(pending[..safe]);
                _stdoutCarry = pending[safe..];

                if (_pendingMarkerText is { } marker)
                {
                    // Scan only the new text plus enough overlap to catch a marker split across chunks.
                    int from = Math.Max(0, before - (marker.Length - 1));
                    if (_rawStdout.ToString(from, _rawStdout.Length - from).Contains(marker, StringComparison.Ordinal))
                        _pendingMarker?.TrySetResult(true);
                }
            }
        }

        if (visible.Length == 0) return;

        if (isError) ErrorReceived?.Invoke(visible);
        else OutputReceived?.Invoke(visible);
    }

    private string Strip(string s) => s.Replace(_promptToken, string.Empty);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (!_process.HasExited)
            {
                await _stdin.WriteLineAsync("exit").ConfigureAwait(false);
                await _stdin.FlushAsync().ConfigureAwait(false);

                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await _process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    ProcessManagement.KillTree(_process);
                }
            }
        }
        catch { /* best effort */ }

        await _lifetime.CancelAsync().ConfigureAwait(false);
        try { await Task.WhenAll(_stdoutPump, _stderrPump).ConfigureAwait(false); } catch { }

        _process.Dispose();
        _lifetime.Dispose();
        _oneCommandAtATime.Dispose();
    }
}
