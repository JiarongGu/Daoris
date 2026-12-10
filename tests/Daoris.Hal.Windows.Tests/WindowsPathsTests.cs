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
    [InlineData(@"\\?\C:\a", "C:/a")]
    [InlineData(@"\\?\UNC\server\share\a", "//server/share/a")]
    public void A_windows_spelling_reads_into_the_one_value(string system, string text) =>
        Assert.Equal(text, Paths.FromSystem(system).Text);

    [Theory]
    [InlineData("")]
    [InlineData("C:a")]
    [InlineData(@"C:\..")]
    [InlineData(@"\\server")]
    public void What_names_no_absolute_place_is_refused(string system) =>
        Assert.Throws<ArgumentException>(() => Paths.FromSystem(system));

    [Fact]
    public void A_value_is_written_with_backslashes_and_folds_case_and_a_name_windows_misreads_is_refused()
    {
        Assert.Equal(@"\\s\sh\x", Paths.ToSystem(FilePath.Parse("//s/sh/x")));
        Assert.True(Paths.FoldsCase);
        Assert.Throws<ArgumentException>(() => Paths.ToSystem(FilePath.Parse("/x")));
        Assert.Throws<ArgumentException>(() => Paths.ToSystem(FilePath.Parse(@"C:/a\b")));
    }
}
