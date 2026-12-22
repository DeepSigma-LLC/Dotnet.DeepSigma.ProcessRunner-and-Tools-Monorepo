using DeepSigma.ProcessRunner.Tools;
using Xunit;
using static DeepSigma.ProcessRunner.Test.TestResults;

namespace DeepSigma.ProcessRunner.Test.Tools;

public class ShellTest
{
    [Fact]
    public void Shell_Run_PassesQuotesThroughToTheShell()
    {
        var result = Unwrap(Terminal.Run(Shell.Run("echo \"a  b\"")));

        Assert.Equal("\"a  b\"", result.StandardOutput.Trim());
    }

    public static TheoryData<string> HostileArguments =>
    [
        "plain", "two words", "", "x & echo INJECTED", "a|b", "<in>out", "100%", "%PATH%", "!bang!",
        "^caret", "(paren)", "semi;colon", "comma,", "quote\"inside", "\"wrapped\"", @"back\slash\", @"trail\\",
        "star*?", "tab\there", "naïve ✓",
    ];

    [Theory]
    [MemberData(nameof(HostileArguments))]
    public void Shell_RunBatch_DeliversEachArgumentLiterally(string argument)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Batch files are Windows-only.");
        Assert.SkipUnless(Terminal.Exists("node"), "node prints the argv the batch shim received.");

        string dir = Path.Combine(Path.GetTempPath(), $"ds shim {Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string shim = Path.Combine(dir, "argv.cmd");
            File.WriteAllText(shim,
                "@node -e \"process.stdout.write(JSON.stringify(process.argv.slice(1)))\" %*\r\n");

            var result = Unwrap(Terminal.Run(Shell.RunBatch(shim, "first", argument, "last")));

            string[]? argv = System.Text.Json.JsonSerializer.Deserialize<string[]>(result.StandardOutput);
            Assert.Equal(["first", argument, "last"], argv ?? []);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
