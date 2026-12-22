using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.Exceptions;
using DeepSigma.ProcessRunner.Execution;
using System.Diagnostics;
using Xunit;

namespace DeepSigma.PythonRunner.Test;

/// <summary>
/// PythonSession against real Python. Skipped when Python is not installed.
/// </summary>
public class PythonSessionTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<PythonSession> Start()
    {
        Assert.SkipUnless(Python.Tool.IsInstalled, "Python is not installed.");
        return await StartedFrom(PythonSession.StartAsync(Ct));
    }

    private static async Task<PythonSession> StartedFrom(Task<ResultMonad<PythonSession>> start) => await start switch
    {
        SuccessResult<PythonSession> { Result: { } session } => session,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected result."),
    };

    private static PythonResult Ok(ResultMonad<PythonResult> result) => result switch
    {
        SuccessResult<PythonResult> { Result: { } value } => value,
        ErrorResult error => throw error.Exception,
        _ => throw new InvalidOperationException("Unexpected result."),
    };

    private static PythonException Raised(ResultMonad<PythonResult> result) => result switch
    {
        ErrorResult { Exception: PythonException exception } => exception,
        _ => throw new InvalidOperationException($"Expected a Python exception, got {result}."),
    };

    [Fact]
    public async Task State_PersistsBetweenCalls_AndTheLastExpressionIsReturned()
    {
        await using var py = await Start();

        var assign = Ok(await py.ExecuteAsync("x = 21", ct: Ct));
        var define = Ok(await py.ExecuteAsync("import math\ndef double(n):\n    return n * 2", ct: Ct));
        var use = Ok(await py.ExecuteAsync("double(x)", ct: Ct));
        var text = Ok(await py.ExecuteAsync("'a' + 'b'", ct: Ct));
        var none = Ok(await py.ExecuteAsync("None", ct: Ct));

        Assert.Null(assign.Value);
        Assert.Null(define.Value);
        Assert.Equal("42", use.Value);
        Assert.Equal("'ab'", text.Value);
        Assert.Null(none.Value);
        Assert.Matches(@"^3\.\d+", py.PythonVersion);
    }

    [Fact]
    public async Task Output_IsCapturedPerCall_AndStreamedAsItIsPrinted()
    {
        await using var py = await Start();
        List<OutputLine> live = [];

        var result = Ok(await py.ExecuteAsync(
            "import sys\nfor i in range(3):\n    print('line', i)\nprint('warn', file=sys.stderr)\nprint('no newline at end', end='')",
            live.Add, Ct));
        var next = Ok(await py.ExecuteAsync("print('only mine')", ct: Ct));

        Assert.Equal("line 0\nline 1\nline 2\nno newline at end", result.Output);
        Assert.Equal("warn", result.Errors);
        Assert.Equal(["line 0", "line 1", "line 2", "no newline at end"],
            live.Where(l => l.Stream == OutputStream.StandardOutput).Select(l => l.Text));
        Assert.Equal("only mine", next.Output);
    }

    [Fact]
    public async Task Exception_IsReturnedWithACleanTraceback_AndTheSessionKeepsWorking()
    {
        await using var py = await Start();
        Ok(await py.ExecuteAsync("total = 5", ct: Ct));

        var error = Raised(await py.ExecuteAsync("print('before')\ndef f():\n    return 1 / 0\nf()", ct: Ct));
        var after = Ok(await py.ExecuteAsync("total", ct: Ct));

        Assert.Equal("ZeroDivisionError", error.Error.Type);
        Assert.Equal("division by zero", error.Error.Message);
        Assert.Contains("File \"<session>\", line 3, in f", error.Error.Traceback);
        Assert.DoesNotContain("_run", error.Error.Traceback); // the helper script's own frames are hidden
        Assert.Equal("before", error.Result.Output);
        Assert.Equal("5", after.Value);
        Assert.True(py.IsRunning);
    }

    [Fact]
    public async Task SyntaxErrorAndExit_AreReportedWithoutEndingTheSession()
    {
        await using var py = await Start();

        var syntax = Raised(await py.ExecuteAsync("def broken(:", ct: Ct));
        var exit = Raised(await py.ExecuteAsync("import sys; sys.exit(3)", ct: Ct));
        var still = Ok(await py.ExecuteAsync("1 + 1", ct: Ct));

        Assert.Equal("SyntaxError", syntax.Error.Type);
        Assert.Equal("SystemExit", exit.Error.Type);
        Assert.Equal("2", still.Value);
    }

    [Fact]
    public async Task OutputFromSubprocesses_IsIncludedInTheCallsOutput()
    {
        await using var py = await Start();

        var result = Ok(await py.ExecuteAsync("import subprocess, sys\nsubprocess.run([sys.executable, '-c', 'print(\"from child\")'])\n'done'", ct: Ct));

        Assert.Contains("from child", result.Output);
        Assert.Equal("'done'", result.Value);
    }

    [Fact]
    public async Task NonAsciiText_RoundTrips()
    {
        await using var py = await Start();

        var result = Ok(await py.ExecuteAsync("s = 'naïve ✓ 日本'\nprint(s)\ns", ct: Ct));

        Assert.Equal("naïve ✓ 日本", result.Output);
        Assert.Equal("'naïve ✓ 日本'", result.Value);
    }

    [Fact]
    public async Task LargeOutput_IsComplete()
    {
        await using var py = await Start();

        var result = Ok(await py.ExecuteAsync("for i in range(5000):\n    print(i)", ct: Ct));

        var lines = result.Output.Split('\n');
        Assert.Equal(5000, lines.Length);
        Assert.Equal("4999", lines[^1]);
    }

    [Fact]
    public async Task ConcurrentCalls_RunOneAtATime()
    {
        await using var py = await Start();
        Ok(await py.ExecuteAsync("import time\nlog = []", ct: Ct));

        await Task.WhenAll(
            py.ExecuteAsync("log.append('a-start'); time.sleep(0.3); log.append('a-end')", ct: Ct),
            py.ExecuteAsync("log.append('b-start'); time.sleep(0.3); log.append('b-end')", ct: Ct));
        var log = Ok(await py.ExecuteAsync("log", ct: Ct)).Value;

        Assert.True(log is "['a-start', 'a-end', 'b-start', 'b-end']" or "['b-start', 'b-end', 'a-start', 'a-end']", log);
    }

    [Fact]
    public async Task Cancelling_StopsPythonAndEndsTheSession()
    {
        await using var py = await Start();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(500));
        var clock = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => py.ExecuteAsync("import time; time.sleep(60)", ct: cts.Token));
        var afterwards = await py.ExecuteAsync("1", ct: Ct);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}");
        Assert.False(py.IsRunning);
        Assert.True(afterwards is ErrorResult { Exception: InvalidOperationException });
    }

    [Fact]
    public async Task Dispose_EndsTheSession()
    {
        var py = await Start();

        await py.DisposeAsync();

        Assert.False(py.IsRunning);
    }

    [Fact]
    public async Task VirtualEnv_ThatDoesNotExist_ExplainsHowToCreateIt()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"ds-missing-venv-{Guid.NewGuid():N}");

        var result = await Python.VirtualEnv(missing).StartSessionAsync(Ct);

        Assert.True(result is ErrorResult { Exception: ToolNotFoundException notFound } && notFound.Message.Contains("-m venv"));
    }

    [Fact]
    public async Task VirtualEnv_SessionRunsInsideTheEnvironment()
    {
        Assert.SkipUnless(Python.Tool.IsInstalled, "Python is not installed.");
        string dir = Directory.CreateTempSubdirectory("ds-session-venv-").FullName;
        try
        {
            var venv = await PythonEnvironment.CreateAsync(Path.Combine(dir, ".venv"),
                new VirtualEnvOptions { Installer = PythonInstaller.Pip }, ct: Ct) switch
            {
                SuccessResult<PythonEnvironment> { Result: { } environment } => environment,
                ErrorResult error => throw error.Exception,
                _ => throw new InvalidOperationException(),
            };

            await using var py = await StartedFrom(venv.StartSessionAsync(Ct));
            string? prefix = Ok(await py.ExecuteAsync("import sys; sys.prefix", ct: Ct)).Value;

            Assert.Equal($"'{venv.Path}'".ToLowerInvariant(), prefix?.Replace(@"\\", @"\").ToLowerInvariant());
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
