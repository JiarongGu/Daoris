namespace Daoris.Hal.Windows;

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
