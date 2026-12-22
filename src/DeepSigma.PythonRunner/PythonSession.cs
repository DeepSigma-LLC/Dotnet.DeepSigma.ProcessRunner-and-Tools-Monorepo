using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DeepSigma.PythonRunner;

/// <summary>
/// A long-lived Python interpreter you run code in turn by turn, like the Python REPL: variables,
/// imports and loaded data persist between calls. Each call returns what the code printed, the value of
/// its last expression, and any exception, and an exception does not end the session.
/// </summary>
/// <remarks>
/// <para>It does not scrape REPL prompts. Python runs a small built-in script (<see cref="PythonSessionScript"/>)
/// that exchanges one JSON message per request with .NET, so results are exact however much the code prints.</para>
/// <para>Calls are serialized: concurrent calls wait their turn. Cancelling a call stops Python and ends the
/// session, because running Python code cannot be interrupted safely through a pipe; start a new session afterwards.</para>
/// </remarks>
public sealed class PythonSession : IAsyncDisposable
{
    /// <summary>How long <see cref="StartAsync(CancellationToken)"/> waits for Python to become ready.</summary>
    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    private readonly Process _process;
    private readonly string _marker;
    private readonly StreamWriter _stdin;
    private readonly SemaphoreSlim _oneCallAtATime = new(1, 1);
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource<string> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringBuilder _unclaimedErrors = new();
    private readonly Task _stderrPump;
    private readonly Task _stdoutPump;
    private Turn? _turn;
    private int _nextId;
    private volatile bool _ended;

    private sealed class Turn(Action<OutputLine>? onOutput)
    {
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public readonly List<string> Output = [];
        public readonly List<string> Errors = [];
        public readonly TaskCompletionSource<(string? Value, PythonError? Error)> Completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Id;

        public void Add(OutputStream stream, string text)
        {
            lock (this)
            {
                (stream == OutputStream.StandardOutput ? Output : Errors).Add(text);
                onOutput?.Invoke(new OutputLine(stream, text));
            }
        }
    }

    private PythonSession(Process process, string marker, string interpreter)
    {
        _process = process;
        _marker = marker;
        Interpreter = interpreter;
        _stdin = process.StandardInput;
        _stderrPump = Task.Run(PumpStandardErrorAsync);
        _stdoutPump = Task.Run(PumpStandardOutputAsync);
    }

    /// <summary>The interpreter running the session.</summary>
    public string Interpreter { get; }

    /// <summary>The Python version, e.g. "3.14.0".</summary>
    public string PythonVersion { get; private set; } = "";

    /// <summary>True until the session is disposed, cancelled, or Python exits.</summary>
    public bool IsRunning => !_ended;

    /// <summary>
    /// Starts a session with the default interpreter (<see cref="Python.Interpreter"/>).
    /// For a virtual environment, use <see cref="PythonEnvironment.StartSessionAsync"/>.
    /// </summary>
    /// <param name="ct">Cancels starting.</param>
    /// <returns>The ready session, or an error: Python is not installed (<see cref="ToolNotFoundException"/>),
    /// or it failed to start or did not become ready within <see cref="StartTimeout"/>.</returns>
    public static Task<ResultMonad<PythonSession>> StartAsync(CancellationToken ct = default) => StartAsync(Python.Tool, ct);

    internal static async Task<ResultMonad<PythonSession>> StartAsync(ToolInfo interpreter, CancellationToken ct)
    {
        if (!interpreter.IsInstalled)
            return new ErrorResult(new ToolNotFoundException(interpreter));

        // A random tag that user code cannot produce by accident; plain ASCII so it survives any command line.
        string marker = $"#DS-{Guid.NewGuid():N}#";
        // -u: unbuffered, so every message arrives immediately.
        var command = Python.Command(interpreter, ["-u", "-c", PythonSessionScript.Code, marker]);

        Process process;
        try
        {
            process = Start(command);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return new ErrorResult(new ProcessStartException(interpreter.Executable, ex));
        }

        var session = new PythonSession(process, marker, interpreter.Executable);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(StartTimeout);
        try
        {
            session.PythonVersion = await session._ready.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
            return new SuccessResult<PythonSession>(session);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await session.DisposeAsync().ConfigureAwait(false);
            return new ErrorResult(new TimeoutException($"Python did not become ready within {StartTimeout}."));
        }
        catch (InvalidOperationException ex)
        {
            await session.DisposeAsync().ConfigureAwait(false);
            return new ErrorResult(ex);
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Runs code in the session. State from earlier calls (variables, functions, imports) is available.
    /// </summary>
    /// <param name="code">Python code: any number of statements. If the last line is an expression, its value is returned.</param>
    /// <param name="onOutput">Optional callback for each line the code prints, as it prints it.</param>
    /// <param name="ct">Cancels the call. This stops Python and ends the session (see remarks on <see cref="PythonSession"/>).</param>
    /// <returns>The result; or an error holding <see cref="PythonException"/> when the code raised (the session is still usable),
    /// or <see cref="InvalidOperationException"/> when the session has ended.</returns>
    public async Task<ResultMonad<PythonResult>> ExecuteAsync(
        string code,
        Action<OutputLine>? onOutput = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        await _oneCallAtATime.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_ended)
                return Ended();

            var turn = new Turn(onOutput) { Id = ++_nextId };
            lock (_gate) _turn = turn;
            try
            {
                await _stdin.WriteLineAsync(Request(turn.Id, code)).ConfigureAwait(false);
                await _stdin.FlushAsync(ct).ConfigureAwait(false);

                var (value, error) = await turn.Completion.Task.WaitAsync(ct).ConfigureAwait(false);
                PythonResult result;
                lock (turn)
                    result = new PythonResult(code, string.Join('\n', turn.Output), string.Join('\n', turn.Errors), value, error, turn.Clock.Elapsed);
                return error is null
                    ? new SuccessResult<PythonResult>(result)
                    : new ErrorResult(new PythonException(result));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Kill(); // running Python code cannot be interrupted safely; end the session instead
                throw;
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException)
            {
                return new ErrorResult(ex is InvalidOperationException ? ex : Ended().Exception);
            }
            finally
            {
                lock (_gate)
                    if (_turn == turn) _turn = null;
            }
        }
        finally
        {
            _oneCallAtATime.Release();
        }
    }

    // Written by hand rather than with JsonSerializer, so it works in trimmed and native-AOT apps where
    // reflection-based serialization is disabled. The default encoder escapes non-ASCII, so the line is plain ASCII.
    private static string Request(int id, string code)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("id", id);
            json.WriteString("code", code);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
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
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var arg in command.Arguments)
            psi.ArgumentList.Add(arg);
        foreach (var (key, value) in command.Environment)
        {
            if (value is null) psi.Environment.Remove(key);
            else psi.Environment[key] = value;
        }
        return Process.Start(psi) ?? throw new InvalidOperationException("Process.Start returned null.");
    }

    private async Task PumpStandardOutputAsync()
    {
        try
        {
            while (await _process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (line.StartsWith(_marker, StringComparison.Ordinal))
                    Handle(line[_marker.Length..]);
                else
                    CurrentTurn()?.Add(OutputStream.StandardOutput, line); // e.g. a subprocess writing to the inherited handle
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }

        // Python has exited. Give stderr a moment to deliver its last lines (e.g. a startup traceback).
        await Task.WhenAny(_stderrPump, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        MarkEnded();
    }

    private async Task PumpStandardErrorAsync()
    {
        try
        {
            while (await _process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (CurrentTurn() is { } turn)
                    turn.Add(OutputStream.StandardError, line);
                else
                    lock (_gate) _unclaimedErrors.AppendLine(line);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
    }

    private void Handle(string json)
    {
        using var document = JsonDocument.Parse(json);
        var message = document.RootElement;
        switch (message.GetProperty("type").GetString())
        {
            case "ready":
                _ready.TrySetResult(message.GetProperty("version").GetString() ?? "");
                break;
            case "stdout":
                CurrentTurn()?.Add(OutputStream.StandardOutput, message.GetProperty("text").GetString() ?? "");
                break;
            case "stderr":
                CurrentTurn()?.Add(OutputStream.StandardError, message.GetProperty("text").GetString() ?? "");
                break;
            case "result":
                if (CurrentTurn() is { } turn && message.GetProperty("id").GetInt32() == turn.Id)
                    turn.Completion.TrySetResult((ReadString(message, "value"), ReadError(message)));
                break;
        }
    }

    private static string? ReadString(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static PythonError? ReadError(JsonElement message) =>
        message.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
            ? new PythonError(ReadString(error, "type") ?? "", ReadString(error, "message") ?? "", ReadString(error, "traceback") ?? "")
            : null;

    private Turn? CurrentTurn()
    {
        lock (_gate) return _turn;
    }

    private void MarkEnded()
    {
        _ended = true;
        string details;
        Turn? turn;
        lock (_gate)
        {
            details = _unclaimedErrors.ToString().Trim();
            turn = _turn;
        }
        string suffix = details.Length > 0 ? $" Python reported: {details}" : "";
        _ready.TrySetException(new InvalidOperationException($"Python exited before the session was ready.{suffix}"));
        turn?.Completion.TrySetException(new InvalidOperationException($"The Python session ended unexpectedly.{suffix}"));
    }

    private static ErrorResult Ended() =>
        new(new InvalidOperationException("The Python session has ended. Start a new one."));

    private void Kill()
    {
        _ended = true;
        try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }

    /// <summary>
    /// Ends the session: asks Python to exit (closing its input), and stops it if it has not exited within a few seconds.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _ended = true;
        try { _stdin.Close(); } catch (IOException) { }

        using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await _process.WaitForExitAsync(grace.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { Kill(); }

        try { await Task.WhenAll(_stdoutPump, _stderrPump).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (Exception ex) when (ex is TimeoutException or IOException) { }

        _process.Dispose();
        _oneCallAtATime.Dispose();
    }
}
