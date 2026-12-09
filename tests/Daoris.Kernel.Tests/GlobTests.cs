using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class GlobTests
{
    [Theory]
    [InlineData("tool.*@1", "tool.shell@1", true)]
    [InlineData("tool.*@1", "tool.shell@2", false)]
    [InlineData("a?c", "abc", true)]
    [InlineData("*", "", true)]
    [InlineData("a*b*c", "aXbYbZc", true)]
    [InlineData("a*b*c", "aXbYbZ", false)]
    [InlineData("src/*", "src/app/main.cs", true)]
    [InlineData("src/*", "srcx/app", false)]
    [InlineData("a*b", "a*xb", true)]
    public void A_glob_is_stars_and_marks_over_the_text_as_written(string glob, string text, bool matches) => Assert.Equal(matches, Glob.Word(glob, text));
}
