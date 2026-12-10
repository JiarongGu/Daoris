namespace Daoris.Hal.Windows;

/// <summary>Where Windows keeps an application's files: Config in the roaming application data, the rest in the local one,
/// each in a folder of its own; or all under the home the owner set.</summary>
public static class WindowsFolders
{
    static readonly WindowsPaths Paths = new();

    public static Folders For(string? home)
    {
        if (!string.IsNullOrEmpty(home)) return Folders.Under(Paths.FromSystem(home));
        var roaming = Paths.FromSystem(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) / "Daoris";
        var local = Paths.FromSystem(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) / "Daoris";
        return new(roaming, local / "State", local / "Cache", local / "Logs", local / "Run");
    }
}
