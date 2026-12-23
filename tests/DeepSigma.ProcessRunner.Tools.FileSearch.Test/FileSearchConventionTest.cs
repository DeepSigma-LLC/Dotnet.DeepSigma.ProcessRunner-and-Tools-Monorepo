using DeepSigma.TestSupport;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.FileSearch.Test;

/// <summary>
/// Every command this package builds must declare the tool it needs, so a missing tool
/// fails with install instructions. See <see cref="ToolConventions"/>.
/// </summary>
public class FileSearchConventionTest
{
    [Fact]
    public void EveryCommandDeclaresATool() =>
        ToolConventions.AssertEveryCommandDeclaresATool(typeof(Ripgrep).Assembly);
}
