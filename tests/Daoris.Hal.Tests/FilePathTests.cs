using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The path value: one printed form on every system, read only as printed.</summary>
public sealed class FilePathTests
{
    [Theory]
    [InlineData("c:/Data/x/", "C:/Data/x")]
    [InlineData("C:/", "C:/")]
    [InlineData("C://a///b", "C:/a/b")]
    [InlineData("//server/share/x", "//server/share/x")]
    [InlineData("//server/share", "//server/share/")]
    [InlineData("/home//x/", "/home/x")]
    [InlineData("/", "/")]
    public void The_printed_form_parses_to_one_spelling(string printed, string text) =>
        Assert.Equal(text, FilePath.Parse(printed).Text);

    [Theory]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("C:")]
    [InlineData(@"C:\a")]   // a backslash is a character of a name: this is a drive with no root
    [InlineData("C:/a/../b")]
    [InlineData("/./x")]
    [InlineData("//server")]
    [InlineData("//./pipe/x")]   // a device, not a share
    [InlineData("C:/a\0b")]
    public void What_names_no_absolute_place_is_refused(string printed) =>
        Assert.Throws<ArgumentException>(() => FilePath.Parse(printed));

    [Fact]
    public void A_name_differing_in_case_or_holding_a_backslash_is_its_own()
    {
        Assert.NotEqual(FilePath.Parse("C:/A"), FilePath.Parse("C:/a"));
        Assert.Equal(@"a\b", FilePath.Parse(@"C:/a\b").Name);
    }

    [Fact]
    public void Joining_adds_names_and_refuses_what_would_climb_or_name_nothing()
    {
        var folder = FilePath.Parse("C:/a");
        Assert.Equal(FilePath.Parse("C:/a/b/c"), folder / "b//c/");
        Assert.Equal(@"b\c", (folder / @"b\c").Name);
        foreach (var bad in new[] { "../b", "./b", "/b", "D:/b", "", "b\0c" })
            Assert.Throws<ArgumentException>(() => folder / bad);
    }

    [Fact]
    public void A_parent_and_a_name_take_the_path_apart_down_to_its_root()
    {
        var path = FilePath.Parse("//server/share/x/y.txt");
        Assert.Equal("y.txt", path.Name);
        Assert.Equal(FilePath.Parse("//server/share/x"), path.Parent);
        Assert.Equal(FilePath.Parse("//server/share"), path.Parent!.Value.Parent);
        Assert.Null(path.Parent!.Value.Parent!.Value.Parent);
        Assert.Equal("", FilePath.Parse("/").Name);
    }

    [Fact]
    public void A_path_is_under_itself_and_its_folders_and_reads_relative_to_them()
    {
        var path = FilePath.Parse("C:/a/b/c");
        Assert.True(path.IsUnder(FilePath.Parse("C:/a")) && path.IsUnder(path));
        Assert.False(FilePath.Parse("C:/ab").IsUnder(FilePath.Parse("C:/a")));
        Assert.False(FilePath.Parse("//s/sh/x").IsUnder(FilePath.Parse("/")));
        Assert.Equal(("b/c", ""), (path.RelativeTo(FilePath.Parse("C:/a")), path.RelativeTo(path)));
        Assert.Throws<ArgumentException>(() => path.RelativeTo(FilePath.Parse("C:/x")));
    }
}
