using DeepSigma.TestSupport;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.DotnetRunner.Test;

/// <summary>
/// Every command this package builds must declare the tool it needs, so a missing tool
/// fails with install instructions. See <see cref="ToolConventions"/>.
/// </summary>
public class DotnetConventionTest
{
    [Fact]
    public void EveryCommandDeclaresATool() =>
        ToolConventions.AssertEveryCommandDeclaresATool(typeof(Dotnet).Assembly);
}
