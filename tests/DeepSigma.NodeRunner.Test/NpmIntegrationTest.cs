using DeepSigma.ProcessRunner;
using Xunit;
using static DeepSigma.TestSupport.TestResults;

namespace DeepSigma.NodeRunner.Test;

public class NpmIntegrationTest
{
    [Fact]
    public void Npm_Version_RunsThroughShim()
    {
        Assert.SkipUnless(Terminal.Exists("npm"), "npm is not installed.");

        var result = Unwrap(Terminal.Run(Npm.Run("--version")));

        Assert.Matches(@"^\d+\.\d+\.\d+", result.StandardOutput.Trim());
    }
}
