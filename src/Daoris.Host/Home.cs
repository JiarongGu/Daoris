using System.Security.Cryptography;
using System.Text;
using Daoris.Hal;
using IOPath = System.IO.Path;

namespace Daoris.Host;

/// <summary>Resolve once for either seat, before any single-instance check. Folder is the system
/// spelling for the desktop and SQLite. The bus services take the platform's spelling.</summary>
public sealed class Home
{
    internal IPlatform Platform { get; }

    Home(IPlatform platform, string folder)
    {
        Platform = platform;
        Path = platform.Paths.FromSystem(IOPath.TrimEndingDirectorySeparator(IOPath.GetFullPath(folder)));
        Folder = platform.Paths.ToSystem(Path);
        var identity = platform.FolderKey(Path);
        Instance = "daoris-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public string Folder { get; }
    public FilePath Path { get; }

    /// <summary>Use these together when creating the desktop, even on a second launch.</summary>
    public string Instance { get; }
    public string WebViewData => IOPath.Combine(Folder, "webview2");
    public string WindowState => IOPath.Combine(Folder, "window-state.json");

    public static Home Resolve(IPlatform platform, string? folder = null) =>
        new(platform, (folder ?? Environment.GetEnvironmentVariable("DAORIS_HOME")) is { Length: > 0 } set ? set
            : IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild"));

    // SQLite already excludes a second writer to the open record. This lock also covers
    // the interval between closing that record and opening it after a runtime loss.
    internal IDisposable TakeLock() => Platform.Hold(Path / "host.lock");
}
