using DeepSigma.ProcessRunner.Tools;
using Xunit;
using static DeepSigma.ProcessRunner.Test.TestResults;

namespace DeepSigma.ProcessRunner.Test.Tools;

public class NodeTest
{
    [Fact]
    public void Node_Npm_RunsThroughShim()
    {
        Assert.SkipUnless(Terminal.Exists("npm"), "npm is not installed.");

        var result = Unwrap(Terminal.Run(Node.Npm("--version")));

        Assert.Matches(@"^\d+\.\d+\.\d+", result.StandardOutput.Trim());
    }
}
