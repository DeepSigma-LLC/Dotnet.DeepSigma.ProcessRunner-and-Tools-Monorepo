using DeepSigma.Core.Monads;
using DeepSigma.ProcessRunner;
using Xunit;
using System.Diagnostics;

namespace DeepSigma.ProcessRunner.Test;

public class ProcessManagementTest
{
    [Fact]
    public void GetAllActiveProcess_ShouldReturnProcesses()
    {
        var processes = ProcessManagement.GetAllActiveProcess();
        Assert.NotNull(processes);
        Assert.True(processes.Length > 0);
    }

    [Fact]
    public void GetActiveProcessByName_ShouldReturnProcesses()
    {
        ResultMonad<Process[]> result = ProcessManagement.GetActiveProcessByName("explorer");
        Assert.True(result is SuccessResult<Process[]>);
        if (result is SuccessResult<Process[]> success)
        {
            Assert.NotNull(success.Result);
            Assert.True(success.Result.Length > 0);
        }
    }

    [Fact]
    public void GetActiveProcessByName_ShouldReturnErrorForEmptyName()
    {
        var result = ProcessManagement.GetActiveProcessByName("");
        Assert.True(result is ErrorResult);
        if (result is ErrorResult error)
            Assert.IsType<ArgumentException>(error.Exception);
    }
}
