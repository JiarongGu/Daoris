using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class ExitWordsTests
{
    [Theory]
    [InlineData("en", "Waiting for program exit")]
    [InlineData("zh-Hans", "等待程序退出")]
    public void The_window_names_the_exit_wait(string language, string expected)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "../../../../../src/Daoris.Page/locales", language + ".json");
        Assert.Equal(expected, JsonNode.Parse(File.ReadAllText(file))!["state.waiting-for-exit"]?.ToString());
    }
}
