using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner.TerminalFactory;
using System.Diagnostics;
using Xunit;

namespace DeepSigma.ProcessRunner.Test;

public class TerminalFactorIntegrationTest
{
    [Fact]
    public async Task Terminal_RunAsync_ReturnsOutputOnSuccess()
    {
        var result = await Terminal.RunAsync(Shell.Run("echo deepsigma-result"), CancellationToken.None);

        var output = result switch
        {
            SuccessResult<string> success => success.Result,
            ErrorResult error => throw error.Exception,
            _ => throw new InvalidOperationException("Unexpected terminal result.")
        };
        Assert.Equal("deepsigma-result", output);
    }

    [Fact]
    public void Terminal_Run_ReturnsErrorOnNonzeroExit()
    {
        var result = Terminal.Run(Shell.Run("exit 17"));

        var exception = result switch
        {
            ErrorResult error => error.Exception,
            _ => throw new InvalidOperationException("Expected a terminal error.")
        };
        Assert.Contains("Exit code 17", exception.Message);
    }

    [Fact]
    public void Terminal_Run_ReturnsErrorWhenExecutableIsMissing()
    {
        var result = Terminal.Run(TerminalCommand.Raw($"deepsigma-missing-{Guid.NewGuid():N}"));

        Assert.True(result is ErrorResult);
    }

    [Fact]
    public void Terminal_Exists_ReportsPresentAndMissingPrograms()
    {
        Assert.True(Terminal.Exists("dotnet"));
        Assert.False(Terminal.Exists($"deepsigma-missing-{Guid.NewGuid():N}"));
    }

    [Fact]
    public void ProgramLocator_ReportsResolvedAndMissingPrograms()
    {
        using var process = Process.GetCurrentProcess();
        string executable = process.MainModule!.FileName;
        string missing = $"deepsigma-missing-{Guid.NewGuid():N}";
        var success = ProgramLocator.Locate(executable);
        var error = ProgramLocator.Locate(missing);

        Assert.True(success is SuccessResult<string> { Result: var path } && path == executable);
        Assert.True(error is ErrorResult { Exception: FileNotFoundException });
        Assert.True(ProgramLocator.Exists(executable));
        Assert.False(ProgramLocator.Exists(missing));
    }

    [Fact]
    public void ProcessManager_MultiErrorResultPreservesSuccessAndValidationFailure()
    {
        var success = ProcessManagement.KillProcessByName($"deepsigma-missing-{Guid.NewGuid():N}");
        var failure = ProcessManagement.KillProcessByName("");

        Assert.True(success is SuccessResult<int> { Result: 0 });
        var exceptions = failure switch
        {
            ErrorResults errors => errors.Exceptions,
            _ => throw new InvalidOperationException("Expected process validation errors.")
        };
        var exception = Assert.Single(exceptions);
        Assert.IsType<ArgumentException>(exception);
    }
}
