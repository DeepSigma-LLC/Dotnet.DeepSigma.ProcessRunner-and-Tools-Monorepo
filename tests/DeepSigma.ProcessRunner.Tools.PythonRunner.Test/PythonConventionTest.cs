using DeepSigma.TestSupport;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.PythonRunner.Test;

/// <summary>
/// Every command this package builds must declare the tool it needs, so a missing tool
/// fails with install instructions. See <see cref="ToolConventions"/>.
/// </summary>
public class PythonConventionTest
{
    [Fact]
    public void EveryCommandDeclaresATool() =>
        ToolConventions.AssertEveryCommandDeclaresATool(typeof(Python).Assembly, Python.VirtualEnv(".venv"));
}
