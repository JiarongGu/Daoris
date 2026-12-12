using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration's settings folder, read through its lease (note 39): every settings file in it and in each folder in it, a file named as no
/// scope's left out. Each read reads them all again against those in force: a file whose bytes are those in force stays as it was; one that parses is in
/// force; one that does not is told `config.rejected@1` (its subject the file, its text the sentence) and keeps its last good in force, none at a start;
/// and one no longer there leaves. A read that fails changes nothing. What is in force is told against what was last told.</summary>
sealed class Folder(Handle handle, ILease lease)
{
    SortedDictionary<string, (SettingsFile File, string Hash, string Text)> inForce = new(StringComparer.Ordinal);

    /// <summary>Each file as last told, by the SHA-256 of its bytes.</summary>
    IReadOnlyDictionary<string, string> told = ImmutableSortedDictionary<string, string>.Empty;

    /// <summary>The files in force as told: each by its name and the SHA-256 of its bytes.</summary>
    string listing = "{}";

    public IReadOnlyList<SettingsFile> Files => [.. inForce.Values.Select(f => f.File)];

    /// <summary>The files in force, each by its name with the SHA-256 of its bytes.</summary>
    public ImmutableSortedDictionary<string, string> Hashed => inForce.ToImmutableSortedDictionary(f => f.Key, f => f.Value.Hash, StringComparer.Ordinal);

    /// <summary>The SHA-256 of the files in force as told.</summary>
    public string Revision => Hashes.Of(Encoding.UTF8.GetBytes(listing));

    public async Task ReadAsync()
    {
        var next = new SortedDictionary<string, (SettingsFile File, string Hash, string Text)>(StringComparer.Ordinal);
        foreach (var path in await Listed().ConfigureAwait(false))
        {
            var name = $"{Scope.Folder}/{path}";
            if (Scope.Of(name) is not ({ } scope, var grants) || await lease.ReadAsync(path).ConfigureAwait(false) is not { } bytes) continue;
            var (hash, was) = (Hashes.Of(bytes), inForce.GetValueOrDefault(name));
            try { next[name] = was.Hash == hash ? was : (SettingsFile.Read(bytes, scope, grants), hash, Encoding.UTF8.GetString(bytes)); }
            catch (FormatException e)
            {
                if (was.File is not null) next[name] = was;
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, name) { Text = e.Message }).ConfigureAwait(false);
            }
        }
        inForce = next;
        listing = JsonSerializer.Serialize(new SortedDictionary<string, string>(next.ToDictionary(f => f.Key, f => f.Value.Hash), StringComparer.Ordinal));
    }

    /// <summary>A file's bytes now, by its name under Daoris's home, read through the lease; none where there is no file.</summary>
    public async Task<byte[]?> OnDiskAsync(string name) => await lease.ReadAsync(Path(name)).ConfigureAwait(false);

    /// <summary>A file, by its name under Daoris's home, written whole through the lease, its folder made first where there is none.</summary>
    public async Task WriteAsync(string name, string text)
    {
        var path = Path(name);
        await lease.CreateFolderAsync(path[..Math.Max(path.LastIndexOf('/'), 0)]).ConfigureAwait(false);
        await lease.WriteWholeAsync(path, Encoding.UTF8.GetBytes(text)).ConfigureAwait(false);
    }

    static string Path(string name) => name[(Scope.Folder.Length + 1)..];

    /// <summary>`config.loaded@1`, at a start: the files in force by their hashes and the revision over them.</summary>
    public Task TellLoadedAsync() => TellAsync(ConfigurationService.Loaded, "");

    /// <summary>`config.changed@1` where the files in force differ from those last told: the same, with its cause (an object whose `is` names it) and each
    /// file that differs whole, none for one that left. Whether it told.</summary>
    public async Task<bool> TellChangedAsync(string cause)
    {
        var changed = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in inForce.Keys.Union(told.Keys))
            if (inForce.GetValueOrDefault(name).Hash != told.GetValueOrDefault(name)) changed[name] = inForce.GetValueOrDefault(name).Text;
        if (changed.Count > 0) await TellAsync(ConfigurationService.Changed, $$""","cause":{{cause}},"changed":{{JsonSerializer.Serialize(changed)}}""").ConfigureAwait(false);
        return changed.Count > 0;
    }

    async Task TellAsync(string kind, string more)
    {
        var telling = Hashed;
        await handle.SendAdmittedAsync(new Message(kind, Scope.Folder) { Body = $$"""{"revision":"{{Revision}}","files":{{listing}}{{more}}}""" })
            .ConfigureAwait(false);
        told = telling;
    }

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
