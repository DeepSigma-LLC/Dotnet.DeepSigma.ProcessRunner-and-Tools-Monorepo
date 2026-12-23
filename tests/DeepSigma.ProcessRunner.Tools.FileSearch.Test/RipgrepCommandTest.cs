using DeepSigma.ProcessRunner;
using Xunit;

namespace DeepSigma.ProcessRunner.Tools.FileSearch.Test;

/// <summary>
/// Pure tests of the commands Ripgrep builds. Nothing is spawned.
/// </summary>
public class RipgrepCommandTest
{
    [Fact]
    public void Search_WithDefaults_UsesJsonAndProtectsPatternAndPaths()
    {
        var command = Ripgrep.Search(new SearchOptions("-starts-with-dash"));

        Assert.Equal("rg", command.FileName);
        Assert.Same(Ripgrep.Tool, command.Tool);
        Assert.Equal([0, 1], command.SuccessExitCodes);
        Assert.Equal(["--no-config", "--color=never", "--json", "--case-sensitive", "--regexp", "-starts-with-dash", "--", "."], command.Arguments);
        Assert.Null(command.WorkingDirectory);
    }

    [Fact]
    public void Search_WithEveryOption_PassesEachFlag()
    {
        var options = new SearchOptions("todo")
        {
            Case = CaseSensitivity.Insensitive,
            FixedStrings = true,
            WholeWord = true,
            MaxCountPerFile = 3,
            IncludeHidden = true,
            IncludeIgnored = true,
            Globs = ["*.cs", "!bin/**"],
            Paths = ["src", "tests"],
            WorkingDirectory = "/repo",
        };

        var command = Ripgrep.Search(options);

        Assert.Equal(
            ["--no-config", "--color=never", "--json", "--ignore-case", "--fixed-strings", "--word-regexp", "--max-count", "3",
             "--hidden", "--no-ignore", "--glob", "*.cs", "--glob", "!bin/**", "--regexp", "todo", "--", "src", "tests"],
            command.Arguments);
        Assert.Equal("/repo", command.WorkingDirectory);
    }

    [Fact]
    public void Search_SmartCase_UsesSmartCaseFlag()
    {
        Assert.Contains("--smart-case", Ripgrep.Search(new SearchOptions("x") { Case = CaseSensitivity.Smart }).Arguments);
    }

    [Fact]
    public void FilesWithMatches_ListsFilesAndIgnoresMaxCount()
    {
        var command = Ripgrep.FilesWithMatches(new SearchOptions("x") { MaxCountPerFile = 5 });

        Assert.Equal(["--no-config", "--color=never", "--files-with-matches", "--case-sensitive", "--regexp", "x", "--", "."], command.Arguments);
    }

    [Fact]
    public void ListFiles_PassesFilterOnly()
    {
        var command = Ripgrep.ListFiles(new FileFilter { Globs = ["*.md"], IncludeHidden = true, Paths = ["docs"] });

        Assert.Equal(["--no-config", "--color=never", "--files", "--hidden", "--glob", "*.md", "--", "docs"], command.Arguments);
    }

    [Fact]
    public void Timeout_IsAppliedWhenSet_OtherwiseTheDefault()
    {
        var hour = TimeSpan.FromHours(1);

        Assert.Equal(hour, Ripgrep.Search(new SearchOptions("x") { Timeout = hour }).Timeout);
        Assert.Equal(hour, Ripgrep.FilesWithMatches(new SearchOptions("x") { Timeout = hour }).Timeout);
        Assert.Equal(hour, Ripgrep.ListFiles(new FileFilter { Timeout = hour }).Timeout);
        Assert.Equal(Timeout.InfiniteTimeSpan, Ripgrep.ListFiles(new FileFilter { Timeout = Timeout.InfiniteTimeSpan }).Timeout);
        Assert.Equal(TerminalCommand.DefaultTimeout, Ripgrep.Search(new SearchOptions("x")).Timeout);
    }

    [Fact]
    public void Case_EveryValueMapsToAFlag_AndAnUnknownValueIsRejected()
    {
        Assert.Contains("--case-sensitive", Ripgrep.Search(new SearchOptions("x") { Case = CaseSensitivity.Sensitive }).Arguments);
        Assert.Contains("--ignore-case", Ripgrep.Search(new SearchOptions("x") { Case = CaseSensitivity.Insensitive }).Arguments);
        Assert.Throws<ArgumentOutOfRangeException>(() => Ripgrep.Search(new SearchOptions("x") { Case = (CaseSensitivity)99 }));
    }
}
