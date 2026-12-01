using Xunit;

namespace Daoris.Copies.Tests;

public class GlobTests
{
    [Theory]
    [InlineData("*.lock", "api.lock", true)]               // no slash: a file at any depth
    [InlineData("*.lock", "a/b/api.lock", true)]
    [InlineData("*.lock", "api.lock.txt", false)]
    [InlineData("**/x", "x", true)]                        // `**/` may be empty: the top level too
    [InlineData("**/x", "a/b/x", true)]
    [InlineData("**/x", "ax", false)]
    [InlineData("a/*.js", "a/b.js", true)]                 // a slash in the middle anchors at the root, and `*` stops at `/`
    [InlineData("a/*.js", "a/c/b.js", false)]
    [InlineData("a/*.js", "z/a/b.js", false)]
    [InlineData("docs/index/**", "docs/index/a/b.md", true)]
    [InlineData("dir/", "dir/a.txt", true)]                // a trailing slash names the folder: its contents, at any depth of the folder
    [InlineData("dir/", "dir/sub/a.txt", true)]
    [InlineData("dir/", "x/dir/a.txt", true)]
    [InlineData("dir/", "dir", false)]
    [InlineData("dir/", "directory/a.txt", false)]
    [InlineData("/x", "x", true)]                          // a leading slash anchors at the root
    [InlineData("/x", "a/x", false)]
    [InlineData("a?c", "abc", true)]
    [InlineData("a?c", "a/c", false)]
    [InlineData("a.b", "aXb", false)]                      // a dot is a dot
    public void A_pattern_matches_a_path_by_the_standard_rules(string pattern, string path, bool matches) =>
        Assert.Equal(matches, PathGlobs.Parse([pattern]).Matches(path));

    [Fact]
    public void Case_is_ignored_on_windows_only() =>
        Assert.Equal(OperatingSystem.IsWindows(), PathGlobs.Parse(["*.LOCK"]).Matches("api.lock"));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("/")]
    [InlineData("a\\b")]
    [InlineData("!a")]
    [InlineData("a[bc]")]
    public void An_invalid_pattern_is_refused_when_the_list_is_read_with_its_words(string pattern)
    {
        var refused = Assert.Throws<CopyRefusedException>(() => PathGlobs.Parse(["ok", pattern]));
        Assert.Equal("copies.refused.glob", refused.Reason.Key);
    }
}
