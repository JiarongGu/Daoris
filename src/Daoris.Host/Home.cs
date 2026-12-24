using System.Security.Cryptography;
using System.Text;
using Daoris.Hal;

namespace Daoris.Host;

/// <summary>Resolve once for either seat, before any single-instance check. Folder is the system
/// spelling for the desktop and SQLite. The bus services take the platform's spelling.</summary>
public sealed class Home
{
    internal IPlatform Platform { get; }

    Home(IPlatform platform, string? folder)
    {
        Platform = platform;
        Path = platform.ResolveHome(folder);
        Folder = platform.Paths.ToSystem(Path);
        // A name is needed here, not a comparison: one for every spelling this system takes for the same folder.
        var identity = platform.Paths.FolderComparer.Equals("a", "A") ? Folder.ToUpperInvariant() : Folder;
        Instance = "daoris-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public string Folder { get; }
    public FilePath Path { get; }

    /// <summary>Use these together when creating the desktop, even on a second launch.</summary>
    public string Instance { get; }

    public static Home Resolve(IPlatform platform, string? folder = null) => new(platform, folder);
    internal string File(string name) => Platform.Paths.ToSystem(Path / name);

    // SQLite already excludes a second writer to the open record. This hold also covers
    // the interval between closing that record and opening it after a runtime loss.
    internal Task<IDisposable> HoldAsync() => HoldAsync(Path / "host.lock", "this home");

    internal async Task<IDisposable> HoldAsync(FilePath file, string what)
    {
        await Platform.Files.CreateFolderAsync(file.Parent!.Value).ConfigureAwait(false);
        var (hold, holder) = await Platform.Files.TryHoldAsync(file, new Dictionary<string, string>()).ConfigureAwait(false);
        return hold ?? throw new IOException($"Another process holds {what}{(HeldFile.Pid(holder) is { } pid ? $" (pid {pid})" : "")}.");
    }
}
