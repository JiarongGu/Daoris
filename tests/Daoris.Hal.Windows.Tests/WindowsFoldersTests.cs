using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>Daoris's own folders on Windows: where it keeps an application's files, or all under one home when one is set.</summary>
public sealed class WindowsFoldersTests
{
    static readonly IPaths Paths = new WindowsPaths();
    static FilePath[] All(Folders f) => [f.Config, f.State, f.Cache, f.Logs, f.Run];

    [Fact]
    public void A_set_home_holds_them_all_and_none_set_puts_them_where_windows_keeps_an_applications_files()
    {
        Assert.Equal(Folders.Under(Paths.FromSystem(@"D:\x")), WindowsFolders.For(@"D:\x"));

        var folders = WindowsFolders.For(null);
        var roaming = Paths.FromSystem(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        var local = Paths.FromSystem(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Assert.True(folders.Config.IsUnder(roaming) && folders.Config != roaming);
        Assert.All(new[] { folders.State, folders.Cache, folders.Logs, folders.Run }, f => Assert.True(f.IsUnder(local) && f != local));
        Assert.Equal(5, All(folders).Distinct().Count());
    }
}
