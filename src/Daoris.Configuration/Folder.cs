using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration's settings folder, read through its lease (note 39): every settings file in it and in each folder in it, a file named as no
/// scope's left out. Each read reads them all again against the last: a file whose bytes are as last read stays as it was; one that parses is in force; one
/// that does not is told `config.rejected@1` (its subject the file, its text the sentence) and keeps its last good in force, none at a start; and one no
/// longer there leaves.</summary>
sealed class Folder(Handle handle, ILease lease)
{
    readonly SortedDictionary<string, (SettingsFile File, string Hash)> inForce = new(StringComparer.Ordinal);

    /// <summary>The hash of each file's bytes as last read, whether they parsed or not.</summary>
    readonly Dictionary<string, string> seen = [];

    /// <summary>The files in force as told: each by its name and the SHA-256 of its bytes.</summary>
    string listing = "{}";

    public IReadOnlyList<SettingsFile> Files => [.. inForce.Values.Select(f => f.File)];

    /// <summary>The SHA-256 of the files in force as told.</summary>
    public string Revision => Hashes.Of(Encoding.UTF8.GetBytes(listing));

    /// <summary>Reads every file again; returns each whose version in force changed, its text whole, or none where it left.</summary>
    public async Task<SortedDictionary<string, string?>> ReadAsync()
    {
        var (changed, there) = (new SortedDictionary<string, string?>(StringComparer.Ordinal), new HashSet<string>());
        foreach (var path in await Listed().ConfigureAwait(false))
        {
            var name = $"{Scope.Folder}/{path}";
            if (Scope.Of(name) is not ({ } scope, var grants) || await lease.ReadAsync(path).ConfigureAwait(false) is not { } bytes) continue;
            there.Add(name);
            var hash = Hashes.Of(bytes);
            if (seen.GetValueOrDefault(name) == hash) continue;
            seen[name] = hash;
            try
            {
                var file = SettingsFile.Read(bytes, scope, grants);
                if (inForce.GetValueOrDefault(name).Hash == hash) continue;
                inForce[name] = (file, hash);
                changed[name] = Encoding.UTF8.GetString(bytes);
            }
            catch (FormatException e)
            {
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, name) { Text = e.Message }).ConfigureAwait(false);
            }
        }
        foreach (var gone in inForce.Keys.Where(name => !there.Contains(name)).ToList())
        {
            inForce.Remove(gone);
            changed[gone] = null;
        }
        foreach (var gone in seen.Keys.Where(name => !there.Contains(name)).ToList()) seen.Remove(gone);
        listing = JsonSerializer.Serialize(new SortedDictionary<string, string>(inForce.ToDictionary(f => f.Key, f => f.Value.Hash), StringComparer.Ordinal));
        return changed;
    }

    /// <summary>What is in force as configuration tells it: the files by their hashes and the revision over them.</summary>
    public string Told() => Told("");

    /// <summary>What is in force after a change, its cause and each changed file whole beside it.</summary>
    public string Told(Cause cause, IReadOnlyDictionary<string, string?> changed) =>
        Told($$""","cause":{{cause.ToJson()}},"changed":{{JsonSerializer.Serialize(changed)}}""");

    string Told(string more) => $$"""{"revision":"{{Revision}}","files":{{listing}}{{more}}}""";

    /// <summary>What the lease's folder holds, and what each folder in it holds, each path under it.</summary>
    async Task<List<string>> Listed()
    {
        var paths = new List<string>();
        foreach (var (path, entry) in await lease.ListAsync().ConfigureAwait(false))
            if (!entry.Folder) paths.Add(path);
            else paths.AddRange((await lease.ListAsync(path).ConfigureAwait(false)).Where(e => !e.Entry.Folder).Select(e => e.Path));
        return paths;
    }
}
