using DeepSigma.TestSupport;
using Xunit;

namespace DeepSigma.ProcessRunner.Test;

/// <summary>
/// Proves the shared tool convention check catches what it is meant to catch.
/// </summary>
public class ToolConventionsTest
{
    private static readonly ToolInfo FakeTool = new("Fake", "fake");

    private static class GoodTool
    {
        public static ToolInfo Tool => FakeTool;
        public static TerminalCommand Run(params string[] args) => new() { FileName = "fake", Arguments = [.. args], Tool = Tool };
        public static TerminalCommand Build(string path, int level, bool verbose) => Run(path, level.ToString(), verbose.ToString());
    }

    private static class NoToolProperty
    {
        public static TerminalCommand Run(params string[] args) => new() { FileName = "fake", Arguments = [.. args], Tool = FakeTool };
    }

    private static class ForgotToolOnOneCommand
    {
        public static ToolInfo Tool => FakeTool;
        public static TerminalCommand Run(params string[] args) => new() { FileName = "fake", Arguments = [.. args], Tool = Tool };
        public static TerminalCommand Sneaky(string arg) => new() { FileName = "fake", Arguments = [arg] };
    }

    private sealed class InstanceTool
    {
        public ToolInfo Tool => FakeTool;
        public TerminalCommand Run(string arg) => new() { FileName = "fake", Arguments = [arg], Tool = Tool };
    }

    private static string Violations(params Type[] types)
    {
        var exception = Record.Exception(() => ToolConventions.AssertEveryCommandDeclaresATool(types));
        return Assert.IsType<Xunit.Sdk.FailException>(exception).Message;
    }

    [Fact]
    public void PassesForTypesThatFollowTheConvention()
    {
        ToolConventions.AssertEveryCommandDeclaresATool([typeof(GoodTool), typeof(InstanceTool)], new InstanceTool());
    }

    [Fact]
    public void FailsForATypeWithoutAToolProperty()
    {
        Assert.Contains("NoToolProperty: builds commands but has no public 'Tool' property", Violations(typeof(NoToolProperty)));
    }

    [Fact]
    public void FailsForACommandWithoutATool()
    {
        Assert.Contains("ForgotToolOnOneCommand.Sneaky(String): returns a command without a Tool.", Violations(typeof(ForgotToolOnOneCommand)));
    }

    [Fact]
    public void FailsWhenAnInstanceTypeIsNotGivenAnInstance()
    {
        Assert.Contains("InstanceTool: has instance command methods; pass an instance", Violations(typeof(InstanceTool)));
    }

    [Fact]
    public void FailsWhenThereAreNoCommandsToCheck()
    {
        Assert.Contains("No public methods returning TerminalCommand were found", Violations(typeof(string)));
    }
}
