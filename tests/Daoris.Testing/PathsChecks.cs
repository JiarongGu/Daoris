using Daoris.Hal;
using Xunit;

namespace Daoris.Testing;

/// <summary>The paths contract, written once: the stand-in and each system's implementation derive it.</summary>
public abstract class PathsChecks
{
    protected abstract IPaths Open();

    /// <summary>A value whose name the system cannot carry, when there is one.</summary>
    protected virtual FilePath? Uncarried => null;

    [Fact]
    public void A_path_the_implementation_gives_reads_back_as_the_same_value()
    {
        var paths = Open();
        foreach (var text in new[] { "C:/", "C:/a/b", "//server/share/x" })
            Assert.Equal(FilePath.Parse(text), paths.FromSystem(paths.ToSystem(FilePath.Parse(text))));
    }

    [Fact]
    public void What_names_no_absolute_place_or_cannot_be_carried_is_refused()
    {
        var paths = Open();
        Assert.Throws<ArgumentException>(() => paths.FromSystem("a/b"));
        Assert.Throws<ArgumentException>(() => paths.FromSystem("C:/a\0b"));
        if (Uncarried is { } path) Assert.Throws<ArgumentException>(() => paths.ToSystem(path));
    }
}
