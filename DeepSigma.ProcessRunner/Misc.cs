
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace DeepSigma.ProcessRunner;

/// <summary>What to run. Immutable, so it is safe to share and vary using "with".</summary>
public sealed record ProcessSpec(string FileName, params string[] Arguments)
{
    public string? WorkingDirectory { get; init; }
    public IReadOnlyDictionary<string, string?>? Environment { get; init; }
    public string? Input { get; init; }
    public TimeSpan? Timeout { get; init; }
    public IReadOnlyCollection<int> SuccessExitCodes { get; init; } = [0];
    public Encoding Encoding { get; init; } = new UTF8Encoding(false);
}

/// <summary>What happened.</summary>
public sealed record ProcessResult(
    string FileName, int ExitCode, bool IsSuccess, string Output, string Error, TimeSpan Duration)
{
    public ProcessResult EnsureSuccess() =>
        IsSuccess ? this : throw new ProcessFailedException(FileName, ExitCode, Error);
}

public sealed class ProcessFailedException : Exception
{
    public ProcessFailedException(string fileName, int exitCode, string error)
        : base($"{fileName} exited with code {exitCode}: {error.Trim()}")
        => (ExitCode, Error) = (exitCode, error);

    public int ExitCode { get; }
    public string Error { get; }
}

public sealed class ProcessStartException : Exception
{
    public ProcessStartException(string fileName, Exception? inner)
        : base($"Could not start '{fileName}'. Is it installed and on PATH?", inner) { }
}

public interface IProcessRunner
{
    /// <summary>Runs to completion and returns all output.</summary>
    Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default);

    /// <summary>Yields output lines as they arrive. Throws at the end on a failure exit code.</summary>
    IAsyncEnumerable<string> StreamLinesAsync(ProcessSpec spec, CancellationToken ct = default);
}

public sealed class SystemProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var clock = Stopwatch.StartNew();
        using var process = Start(spec);
        using var stop = CreateStopSource(spec, ct);
        using var killOnStop = stop.Token.Register(() => Kill(process));
        try
        {
            // All pipes are serviced at once; doing them in turn can deadlock.
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(output, error, WriteInputAsync(process, spec.Input)).ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            ThrowIfStopped(spec, stop, ct);

            var code = process.ExitCode;
            return new ProcessResult(spec.FileName, code, spec.SuccessExitCodes.Contains(code),
                await output.ConfigureAwait(false), await error.ConfigureAwait(false), clock.Elapsed);
        }
        finally { Kill(process); }
    }

    public async IAsyncEnumerable<string> StreamLinesAsync(
        ProcessSpec spec, [EnumeratorCancellation] CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var process = Start(spec);
        using var stop = CreateStopSource(spec, ct);
        using var killOnStop = stop.Token.Register(() => Kill(process));
        try
        {
            var error = process.StandardError.ReadToEndAsync();
            var input = WriteInputAsync(process, spec.Input);

            while (await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                ThrowIfStopped(spec, stop, ct);
                yield return line;
            }

            await Task.WhenAll(error, input).ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            ThrowIfStopped(spec, stop, ct);

            if (!spec.SuccessExitCodes.Contains(process.ExitCode))
                throw new ProcessFailedException(
                    spec.FileName, process.ExitCode, await error.ConfigureAwait(false));
        }
        finally { Kill(process); } // also runs if the caller breaks out of the loop
    }

    private static Process Start(ProcessSpec spec)
    {
        var psi = new ProcessStartInfo(spec.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = spec.Encoding,
            StandardOutputEncoding = spec.Encoding,
            StandardErrorEncoding = spec.Encoding,
            WorkingDirectory = spec.WorkingDirectory ?? ""
        };
        foreach (var arg in spec.Arguments) psi.ArgumentList.Add(arg);
        if (spec.Environment is not null)
            foreach (var (key, value) in spec.Environment)
                if (value is null) psi.Environment.Remove(key);
                else psi.Environment[key] = value;

        try
        {
            return Process.Start(psi) ?? throw new ProcessStartException(spec.FileName, null);
        }
        catch (Win32Exception ex) { throw new ProcessStartException(spec.FileName, ex); }
    }

    private static async Task WriteInputAsync(Process process, string? input)
    {
        try
        {
            if (input is not null)
                await process.StandardInput.WriteAsync(input).ConfigureAwait(false);
            process.StandardInput.Close(); // always close, so the child never waits for input
        }
        catch (IOException) { } // child exited early; its exit code and stderr say why
    }

    private static CancellationTokenSource CreateStopSource(ProcessSpec spec, CancellationToken ct)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (spec.Timeout is { } timeout) source.CancelAfter(timeout);
        return source;
    }

    private static void ThrowIfStopped(
        ProcessSpec spec, CancellationTokenSource stop, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (stop.IsCancellationRequested)
            throw new TimeoutException($"{spec.FileName} exceeded its {spec.Timeout} timeout.");
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
}