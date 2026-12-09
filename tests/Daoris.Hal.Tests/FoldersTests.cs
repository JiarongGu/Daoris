using Daoris.Hal.Windows;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>Daoris's own folders: where each system expects them, or all under one home when one is set.</summary>
public sealed class FoldersTests
{
    static FilePath[] All(Folders f) => [f.Config, f.State, f.Cache, f.Logs, f.Run];

    [Fact]
    public void Under_a_home_each_folder_is_its_own_place_inside_it()
    {
        var home = FilePath.Parse(@"D:\daoris-home");
        var folders = Folders.Under(home);
        Assert.All(All(folders), f => Assert.True(f.IsUnder(home) && f != home));
        Assert.Equal(5, All(folders).Distinct().Count());
    }

    [Fact]
    public void A_set_home_holds_them_all_and_none_set_puts_them_where_windows_keeps_an_applications_files()
    {
        Assert.Equal(Folders.Under(FilePath.Parse(@"D:\x")), WindowsFolders.For(@"D:\x"));

        var folders = WindowsFolders.For(null);
        var roaming = FilePath.Parse(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var local = FilePath.Parse(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Assert.True(folders.Config.IsUnder(roaming) && folders.Config != roaming);
        Assert.All(new[] { folders.State, folders.Cache, folders.Logs, folders.Run }, f => Assert.True(f.IsUnder(local) && f != local));
        Assert.Equal(5, All(folders).Distinct().Count());
    }
}
