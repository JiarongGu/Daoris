using System.Security.Cryptography;
using System.Text;
using Daoris.Hal;
using Daoris.Kernel;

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

    /// <summary>The home a start opens, for either seat: the one named. Only where that says it is an earlier build's, or nothing is kept there, does its content go on in a folder beside it,
    /// and only in one whose own import says that it was brought from there (note 227). Its name ends in the number of its record, so it is found without a setting, and each build takes the
    /// newest it can read. One in use or damaged is no reason to open another: the start says so. <c>Into</c> is where to bring what is still an earlier build's.</summary>
    public static async Task<(Home Home, Home? Into)> OpeningAsync(IPlatform platform, string? folder = null)
    {
        var named = Resolve(platform, folder);
        var kept = await named.HasAsync(Record).ConfigureAwait(false);
        var earlier = kept && SqliteStore.VersionAt(named.File(Record)) < SqliteStore.Version;
        if (kept && !earlier || named.Path.Parent is not { } around) return (named, null);
        // A different home may have occupied the first name at import time and since moved away.
        // Read the actual names once instead of probing every version up to the first gap.
        var folders = platform.Paths.FolderComparer;
        var prefix = named.Path.Name + "-";
        var taken = new HashSet<string>(folders);
        Home? newest = null;
        var found = 0;
        if (await platform.Files.StatAsync(around).ConfigureAwait(false) is not null)
            await foreach (var item in platform.Files.ListAsync(around).ConfigureAwait(false))
            {
                var name = item.Path.Name;
                if (name.Length <= prefix.Length || !folders.Equals(name[..prefix.Length], prefix)) continue;
                taken.Add(name);
                var parts = name[prefix.Length..].Split('-');
                if (item.Kind != EntryKind.Folder || parts.Length > 2 || (parts.Length == 2 && !int.TryParse(parts[1], out _))
                    || !int.TryParse(parts[0], out var version) || version is < SqliteStore.Importable or > SqliteStore.Version || version <= found) continue;
                var beside = Resolve(platform, platform.Paths.ToSystem(item.Path));
                if (!await beside.HasAsync(Record).ConfigureAwait(false) || !(await beside.SourcesAsync().ConfigureAwait(false)).Contains(named.Folder, folders)) continue;
                newest = beside;
                found = version;
            }
        if (found == SqliteStore.Version || !earlier && newest is null) return (newest ?? named, null);
        for (var n = 1; ; n++)
        {
            var name = $"{prefix}{SqliteStore.Version}{(n == 1 ? "" : $"-{n}")}";
            var into = Resolve(platform, platform.Paths.ToSystem(around / name));
            if (!taken.Contains(name) || await into.HasAsync(Unfinished).ConfigureAwait(false)) return (newest ?? named, into);
        }
    }

    async Task<bool> HasAsync(string file) => await Platform.Files.StatAsync(Path / file).ConfigureAwait(false) is not null;

    /// <summary>The folders this home was brought from, the last one first: the lines its import's account begins with, once all of it is there.</summary>
    internal async Task<string[]> SourcesAsync() =>
        await Platform.Files.ReadAsync(Path / Account).ConfigureAwait(false) is { } account && !await HasAsync(Unfinished).ConfigureAwait(false)
            ? [.. Encoding.UTF8.GetString(account).Split('\n').Select(line => line.TrimEnd('\r')).TakeWhile(line => line.Length > 0)] : [];

    internal string File(string name) => Platform.Paths.ToSystem(Path / name);

    /// <summary>The record, the file that says who has the home open, the one that stands in it while an import has not brought everything yet, and what that import said once it had (note 227).</summary>
    internal const string Record = "record.db", Lock = "host.lock", Unfinished = "import.unfinished", Account = "imported.txt";

    // SQLite already excludes a second writer to the open record. This hold also covers
    // the interval between closing that record and opening it after a runtime loss.
    internal Task<IDisposable> HoldAsync() => HoldAsync(Path / Lock, "this home");

    // A stopped import can have a record already, while the files it names are not all there.
    internal async Task CheckCompleteAsync()
    {
        if (await Platform.Files.StatAsync(Path / Unfinished).ConfigureAwait(false) is not null)
            throw new ImportException(new("import.unfinished", new Dictionary<string, string> { ["file"] = File(Unfinished) }));
    }

    internal async Task<IDisposable> HoldAsync(FilePath file, string what)
    {
        await Platform.Files.CreateFolderAsync(file.Parent!.Value).ConfigureAwait(false);
        var (hold, holder) = await Platform.Files.TryHoldAsync(file, new Dictionary<string, string>()).ConfigureAwait(false);
        return hold ?? throw new IOException($"Another process holds {what}{(HeldFile.Pid(holder) is { } pid ? $" (pid {pid})" : "")}.");
    }
}
