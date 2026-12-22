using Xunit;

namespace Daoris.Hal.Windows.Tests;

public sealed class WindowsFoldersTests
{
    [Fact]
    public void The_home_uses_the_supplied_folder_or_the_persons_windows_setting()
    {
        var platform = new WindowsPlatform();
        Assert.Equal(FilePath.Parse("D:/x"), platform.ResolveHome(@"D:\x\"));
        var expected = Environment.GetEnvironmentVariable("DAORIS_HOME") is { Length: > 0 } folder
            ? Path.GetFullPath(folder) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild");
        Assert.Equal(platform.Paths.FromSystem(expected), platform.ResolveHome(null));
    }
}
