using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>Windows' spellings of a path, read into the one value and written back: pure, no system call.</summary>
public sealed class WindowsPathsTests : PathsChecks
{
    static readonly WindowsPaths Paths = new();

    protected override IPaths Open() => Paths;

    protected override FilePath? Uncarried => FilePath.Parse("C:/a:b");

    [Theory]
    [InlineData(@"C:\Data\x\a.txt", "C:/Data/x/a.txt")]
    [InlineData("c:/Data/x/", "C:/Data/x")]
    [InlineData(@"C:\a\.\b\..\c", "C:/a/c")]
    [InlineData(@"C:\a\\b", "C:/a/b")]
    [InlineData(@"\\server\share", "//server/share/")]
    [InlineData(@"\\server\share\a\..\b", "//server/share/b")]
    [InlineData(@"C:\work.\a.", "C:/work/a")]   // the plain spelling read as Windows reads it, its trailing dots trimmed
    [InlineData(@"\\?\C:\a.", "C:/a.")]           // the verbatim one kept as written
    [InlineData(@"\\?\UNC\server\share\a", "//server/share/a")]
    public void A_windows_spelling_reads_into_the_one_value_as_windows_reads_it(string system, string text) =>
        Assert.Equal(text, Paths.FromSystem(system).Text);

    [Fact]
    public void A_tool_can_use_a_verbatim_name_and_another_case_under_the_session_folder()
    {
        Assert.Equal("file.txt", Open().ReportedFile("C:/Work", @"\\?\C:\work\file.txt"));
        Assert.Equal("dir/file.txt", Open().ReportedFile("C:/Work", @".\dir\file.txt"));
        Assert.Equal("C:/worker/file.txt", Open().ReportedFile("C:/Work", @"C:\worker\file.txt"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("C:a")]
    [InlineData(@"\work")]   // on whatever drive is current
    [InlineData(@"C:\..")]
    [InlineData(@"\\server")]
    [InlineData(@"\\server\share\..")]
    [InlineData("C:\\a\\b\0\\..\\c")]   // a NUL ends the string Windows reads: another place
    public void What_names_no_absolute_place_is_refused(string system) =>
        Assert.Throws<ArgumentException>(() => Paths.FromSystem(system));

    [Fact]
    public void A_value_is_written_with_backslashes_and_a_name_windows_misreads_is_refused()
    {
        Assert.Equal(@"\\s\sh\x", Paths.ToSystem(FilePath.Parse("//s/sh/x")));
        foreach (var misread in new[] { "/x", @"C:/a\b", "C:/work/report.", "C:/work/report " })   // a program would read another place
            Assert.Throws<ArgumentException>(() => Paths.ToSystem(FilePath.Parse(misread)));
    }
}
