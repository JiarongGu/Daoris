namespace Daoris.Hal.Windows;

/// <summary>Where Windows keeps an application's files: Config in the roaming application data, the rest in the local one,
/// each in a folder of its own; or all under the home the owner set.</summary>
public static class WindowsFolders
{
    public static Folders For(string? home)
    {
        if (!string.IsNullOrEmpty(home)) return Folders.Under(FilePath.Parse(home));
        var roaming = FilePath.Parse(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) / "Daoris";
        var local = FilePath.Parse(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) / "Daoris";
        return new(roaming, local / "State", local / "Cache", local / "Logs", local / "Run");
    }
}
