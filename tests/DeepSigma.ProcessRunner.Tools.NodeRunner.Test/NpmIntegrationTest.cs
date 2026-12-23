using DeepSigma.ProcessRunner;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.ProcessRunner.Tools.NodeRunner.Test;

public class NpmIntegrationTest
{
    [Fact]
    public void Npm_Version_RunsThroughShim()
    {
        Assert.SkipUnless(Terminal.Exists("npm"), "npm is not installed.");

        var result = Value(Terminal.Run(Npm.Run("--version")));

        Assert.Matches(@"^\d+\.\d+\.\d+", result.StandardOutput.Trim());
    }
}
