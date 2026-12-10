using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The path value: one spelling on every system, so two spellings of one place compare equal above the platform.</summary>
public sealed class FilePathTests
{
    [Theory]
    [InlineData(@"C:\Data\x\a.txt", "C:/Data/x/a.txt")]
    [InlineData("c:/Data/x/", "C:/Data/x")]
    [InlineData(@"C:\", "C:/")]
    [InlineData(@"C:\a\.\b\..\c", "C:/a/c")]
    [InlineData(@"C:\a\\b", "C:/a/b")]
    [InlineData(@"\\server\share\x", "//server/share/x")]
    [InlineData(@"\\server\share", "//server/share/")]
    [InlineData(@"\\?\C:\a", "C:/a")]
    [InlineData(@"\\?\UNC\server\share\a", "//server/share/a")]
    [InlineData("/home/x/../y", "/home/y")]
    [InlineData("/", "/")]
    public void A_system_spelling_parses_to_the_one_spelling(string system, string text) =>
        Assert.Equal(text, FilePath.Parse(system).Text);

    [Theory]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("C:a")]
    [InlineData(@"C:\..")]
    [InlineData("/../x")]
    [InlineData(@"\\server")]
    [InlineData("C:/a\0b")]   // a native call would read only to the NUL: another place
    public void What_names_no_absolute_place_is_refused(string system) =>
        Assert.Throws<ArgumentException>(() => FilePath.Parse(system));

    [Fact]
    public void Two_spellings_of_one_place_are_equal_and_a_name_differing_in_case_is_not()
    {
        Assert.Equal(FilePath.Parse(@"C:\a\b"), FilePath.Parse("c:/a/b/"));
        Assert.NotEqual(FilePath.Parse("C:/A"), FilePath.Parse("C:/a"));
    }

    [Fact]
    public void Joining_adds_names_and_refuses_what_would_climb_or_name_nothing()
    {
        var folder = FilePath.Parse("C:/a");
        Assert.Equal(FilePath.Parse("C:/a/b/c"), folder / @"b\c");
        Assert.Equal(FilePath.Parse("C:/a/b"), folder / "./b/");
        Assert.Throws<ArgumentException>(() => folder / "../b");
        Assert.Throws<ArgumentException>(() => folder / "/b");
        Assert.Throws<ArgumentException>(() => folder / "D:/b");
        Assert.Throws<ArgumentException>(() => folder / "");
        Assert.Throws<ArgumentException>(() => folder / "b\0c");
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
        Assert.True(path.IsUnder(FilePath.Parse("C:/a")));
        Assert.True(path.IsUnder(path));
        Assert.False(FilePath.Parse("C:/ab").IsUnder(FilePath.Parse("C:/a")));
        Assert.False(path.IsUnder(FilePath.Parse("C:/A")));
        Assert.False(FilePath.Parse("//s/sh/x").IsUnder(FilePath.Parse("/")));
        Assert.Equal("b/c", path.RelativeTo(FilePath.Parse("C:/a")));
        Assert.Equal("", path.RelativeTo(path));
        Assert.Throws<ArgumentException>(() => path.RelativeTo(FilePath.Parse("C:/x")));
    }
}
