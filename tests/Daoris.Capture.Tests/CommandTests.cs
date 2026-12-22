using Xunit;

namespace Daoris.Captures.Tests;

// The tool's entry names no driver: each driver's capture reads its own word, options and help.
public sealed class CommandTests
{
    [Theory]
    [InlineData("claude", "", true)]
    [InlineData("claude", "--dedicated-home", true)]
    [InlineData("claude", "--dedicated-home --dedicated-home", false)]
    [InlineData("claude", "--other", false)]
    [InlineData("codex", "", true)]
    [InlineData("codex", "--dedicated-home", false)]
    [InlineData("unknown", "", false)]
    public void Each_driver_takes_only_its_own_options(string word, string options, bool takes)
    {
        string[] args = [word, "account", "model", .. options.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        var provider = Command.Choose(args);
        Assert.Equal(takes, provider != null);
        if (provider != null) Assert.Equal(word, provider.Word);
    }

    [Fact]
    public void The_help_carries_each_drivers_own_usage()
    {
        var help = Command.Help().ToArray();
        foreach (var word in new[] { "claude", "codex" })
        {
            Assert.NotNull(Command.Choose([word, "account", "model"]));
            Assert.Contains(help, line => line.TrimStart().StartsWith(word, StringComparison.Ordinal));
        }
        Assert.Contains(help, line => line.TrimStart().StartsWith("claude", StringComparison.Ordinal) && line.Contains("--dedicated-home"));
    }
}
