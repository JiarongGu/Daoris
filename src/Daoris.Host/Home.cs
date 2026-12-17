using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Daoris.Hal;
using Daoris.Hal.Windows;
using IOPath = System.IO.Path;

namespace Daoris.Host;

/// <summary>Resolve once for either seat, before any single-instance check. Folder is the system
/// spelling for the desktop and SQLite. The bus services take the platform's spelling.</summary>
public sealed class Home
{
    Home(string folder)
    {
        Folder = IOPath.TrimEndingDirectorySeparator(IOPath.GetFullPath(folder));
        if (OperatingSystem.IsWindows())
        {
            var paths = new WindowsPaths();
            FolderComparer = paths.FolderComparer;
            Path = paths.FromSystem(Folder);
            Folder = paths.ToSystem(Path);
        }
        else Path = FilePath.Parse(Folder);

        var identity = OperatingSystem.IsWindows() ? Folder.ToUpperInvariant() : Folder;
        Instance = "daoris-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public string Folder { get; }
    public FilePath Path { get; }
    internal StringComparer FolderComparer { get; } = StringComparer.Ordinal;

    /// <summary>Use these together when creating the desktop, even on a second launch.</summary>
    public string Instance { get; }
    public string WebViewData => IOPath.Combine(Folder, "webview2");
    public string WindowState => IOPath.Combine(Folder, "window-state.json");

    public static Home Resolve(string? folder = null) =>
        new((folder ?? Environment.GetEnvironmentVariable("DAORIS_HOME")) is { Length: > 0 } set ? set
            : IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild"));

    // SQLite already excludes a second writer to the open record. This lock also covers
    // the interval between closing that record and opening it after a runtime loss.
    internal FileStream TakeLock()
    {
        Directory.CreateDirectory(Folder);
        var path = IOPath.Combine(Folder, "host.lock");
        FileStream held;
        // Windows can allow a diagnostic reader while excluding writers. Unix
        // requests a shared lock for any sharing, so hold an exclusive one there.
        var share = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;
        try { held = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, share); }
        catch (IOException failure) when (OperatingSystem.IsWindows() && Holder(path) is { } pid)
        {
            throw new IOException($"Another host holds this home (pid {pid}).", failure);
        }
        try
        {
            held.SetLength(0);
            held.Write(Encoding.UTF8.GetBytes(Environment.ProcessId.ToString(CultureInfo.InvariantCulture)));
            held.Flush();
            return held;
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    // Only the open file decides ownership. The number helps diagnose contention.
    static int? Holder(string path)
    {
        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var text = new StreamReader(read);
        return int.TryParse(text.ReadToEnd(), CultureInfo.InvariantCulture, out var pid) ? pid : null;
    }
}
