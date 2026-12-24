using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Extension;
using Daoris.Hal;

namespace Daoris.Host;

/// <summary>A native plugin on a home's list: its assembly's name and version, the file that starts it, the fingerprint of its
/// copy, and the contracts it extends. One that is not Enabled stays on the list and is loaded by no start. Where the plugin is described and
/// brings no code (<see cref="IDescription"/>), the file is the description, which gives the name and version.</summary>
public sealed record InstalledExtension(string Name, string Version, string Assembly, string Content, IReadOnlyList<string> Extends, bool Enabled = true);

/// <summary>The native plugins of one home. Its list alone decides what a start loads (D57), so a folder left behind is never read.
/// An installed copy never changes: a running Daoris keeps the one it began with, and an update is a new copy.</summary>
public sealed class Extensions(Home home)
{
    sealed record Listing(IReadOnlyList<InstalledExtension> Extensions);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>What an edit throws for the person to read: what they named, or the plugin itself, is not as it must be.</summary>
    internal static bool Refuses(Exception e) => e is ArgumentException or FormatException or IOException or UnauthorizedAccessException
        or BadImageFormatException or TypeLoadException or ReflectionTypeLoadException;

    /// <summary>What a folder's one extension is, read with none of its code run, and later its parts from the file that starts it.</summary>
    internal Func<string, InstalledExtension> Inspect { get; init; } = NativePlugin.Inspect;
    internal Func<string, IReadOnlyList<IExtension>> Open { get; init; } = NativePlugin.Load;

    /// <summary>The build's readers of folders that hold a description in place of an assembly.</summary>
    internal IReadOnlyList<IDescription> Descriptions { get; init; } = [];

    readonly IFiles files = home.Platform.Files;
    // A name is a folder here, so two spellings of one folder are one extension.
    readonly StringComparer names = home.Platform.Paths.FolderComparer;
    FilePath Folder => home.Path / "extensions";
    FilePath List => Folder / "installed.json";
    FilePath Copy(InstalledExtension entry) => Folder / entry.Name / entry.Content;

    // One editor at a time, whichever process it is in. A running Daoris holds the home, not this.
    Task<IDisposable> EditAsync() => home.HoldAsync(Folder / "edit.lock", "the extension list");

    public async Task<IReadOnlyList<InstalledExtension>> ListAsync(CancellationToken ct = default)
    {
        if (await files.ReadAsync(List, ct).ConfigureAwait(false) is not { } text) return [];
        try { return JsonSerializer.Deserialize<Listing>(text, Json)!.Extensions; }
        catch (JsonException e) { throw new FormatException($"{List} is not a list of extensions: {e.Message}", e); }
    }

    ValueTask WriteAsync(IReadOnlyList<InstalledExtension> entries, CancellationToken ct) =>
        files.WriteWholeAsync(List, JsonSerializer.SerializeToUtf8Bytes(new Listing(entries), Json), ct);

    /// <summary>Copy a plugin's folder into the home and list it, in place of the one of the same name. No code of it runs here.</summary>
    public async Task<InstalledExtension> InstallAsync(string from, CancellationToken ct = default)
    {
        var folder = home.Platform.Paths.FromSystem(from);
        if (Folder.RelativeTo(folder, names) is not null) throw new ArgumentException($"{folder} holds this home itself.");
        var found = await DescribedAsync(folder, ct).ConfigureAwait(false)   // before copying what may be a whole disk
            ?? Inspect(home.Platform.Paths.ToSystem(folder));
        using var edit = await EditAsync().ConfigureAwait(false);
        var stage = Folder / $".stage-{Guid.NewGuid():N}";
        try
        {
            var entry = found with { Content = await FingerprintAsync(folder, stage, ct).ConfigureAwait(false) };
            if (await files.StatAsync(Copy(entry)).ConfigureAwait(false) is null)
            {
                await files.CreateFolderAsync(Copy(entry).Parent!.Value).ConfigureAwait(false);
                await files.MoveAsync(stage, Copy(entry)).ConfigureAwait(false);
            }
            var entries = await ListAsync(ct).ConfigureAwait(false);
            await WriteAsync(entries.Any(e => names.Equals(e.Name, entry.Name))
                ? [.. entries.Select(e => names.Equals(e.Name, entry.Name) ? entry : e)] : [.. entries, entry], ct).ConfigureAwait(false);
            return entry;
        }
        finally { await files.DeleteAsync(stage, tree: true, CancellationToken.None).ConfigureAwait(false); }
    }

    /// <summary>Take a plugin off the list. A start that has it keeps it to its end.</summary>
    public Task<InstalledExtension> RemoveAsync(string name, CancellationToken ct = default) => ChangeAsync(name, _ => null, ct);

    /// <summary>Have the next start load a listed plugin or leave it out. Its copy and its place in the order stay.</summary>
    public Task<InstalledExtension> SwitchAsync(string name, bool enabled, CancellationToken ct = default) =>
        ChangeAsync(name, entry => entry with { Enabled = enabled }, ct);

    async Task<InstalledExtension> ChangeAsync(string name, Func<InstalledExtension, InstalledExtension?> change, CancellationToken ct)
    {
        using var edit = await EditAsync().ConfigureAwait(false);
        var entries = await ListAsync(ct).ConfigureAwait(false);
        var entry = entries.FirstOrDefault(e => names.Equals(e.Name, name)) ?? throw new ArgumentException(entries.Count == 0
            ? $"No extension named {name} is installed, nor any other."
            : $"No extension named {name} is installed. There is {string.Join(", ", entries.Select(e => e.Name))}.");
        var next = change(entry);
        await WriteAsync([.. entries.Select(e => e == entry ? next : e).OfType<InstalledExtension>()], ct).ConfigureAwait(false);
        return next ?? entry;
    }

    /// <summary>Drop what an edit left behind, unless a Daoris is running: it may have loaded those files, and its next start sweeps.</summary>
    public async Task TidyAsync(CancellationToken ct = default)
    {
        IDisposable held;
        try { held = await home.HoldAsync().ConfigureAwait(false); }
        catch (IOException) { return; }
        using (held) await SweepAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Delete each copy the list no longer names. The caller holds the home, so no Daoris runs one.</summary>
    internal async Task SweepAsync(CancellationToken ct = default)
    {
        if (await files.StatAsync(Folder).ConfigureAwait(false) is null) return;
        try
        {
            using var edit = await EditAsync().ConfigureAwait(false);
            var kept = (await ListAsync(ct).ConfigureAwait(false)).Select(Copy).ToList();
            bool Holds(FilePath folder) => kept.Any(copy => copy.RelativeTo(folder, names) is not null);
            async Task<List<FilePath>> Folders(FilePath at) =>
                [.. (await files.ListAsync(at).ToListAsync(ct).ConfigureAwait(false)).Where(e => e.Kind == EntryKind.Folder).Select(e => e.Path)];
            foreach (var name in await Folders(Folder).ConfigureAwait(false))
                if (!Holds(name)) await files.DeleteAsync(name, tree: true, ct).ConfigureAwait(false);
                else foreach (var copy in await Folders(name).ConfigureAwait(false))
                    if (!Holds(copy)) await files.DeleteAsync(copy, tree: true, ct).ConfigureAwait(false);
        }
        catch (IOException) { }   // another program reads one, or installs one now: the next start sweeps again
    }

    /// <summary>What a folder's description says it is, none where it holds none.</summary>
    async Task<InstalledExtension?> DescribedAsync(FilePath folder, CancellationToken ct)
    {
        foreach (var reader in Descriptions)
            if (await files.ReadAsync(folder / reader.File, ct).ConfigureAwait(false) is { } text)
            {
                var found = reader.Read(Text(text));
                return new(found.Name, found.Version, reader.File, "", NativePlugin.Extended(found.Parts.Select(p => p.GetType())));
            }
        return null;
    }

    // An editor may put a mark before the first character.
    static string Text(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>What makes the parts of a listed plugin, from its own copy and no other: a file changed since is not what the person installed. Calling it
    /// runs the plugin's code.</summary>
    internal async Task<Func<IReadOnlyList<IExtension>>> FindAsync(InstalledExtension entry, CancellationToken ct = default)
    {
        if (await files.StatAsync(Copy(entry)).ConfigureAwait(false) is null) throw new IOException($"Its files are gone from {Copy(entry)}.");
        if (await FingerprintAsync(Copy(entry), null, ct).ConfigureAwait(false) != entry.Content)
            throw new IOException($"Its files in {Copy(entry)} are not the ones installed.");
        if (Descriptions.FirstOrDefault(d => d.File == entry.Assembly) is { } reader)
        {
            var text = Text((await files.ReadAsync(Copy(entry) / entry.Assembly, ct).ConfigureAwait(false))!);
            return () => reader.Read(text).Parts;
        }
        var file = home.Platform.Paths.ToSystem(Copy(entry) / entry.Assembly);
        return () => Open(file);
    }

    /// <summary>One value for a folder's files and their names, taken from the bytes that are also copied.</summary>
    async Task<string> FingerprintAsync(FilePath folder, FilePath? copy, CancellationToken ct)
    {
        List<string> lines = [];
        async Task Walk(FilePath at)
        {
            if (copy is { } to) await files.CreateFolderAsync(at == folder ? to : to / at.RelativeTo(folder)).ConfigureAwait(false);
            await foreach (var entry in files.ListAsync(at).WithCancellation(ct).ConfigureAwait(false))
            {
                if (entry.Link) throw new IOException($"{entry.Path} is a link, which leads out of what would be copied.");
                if (entry.Kind == EntryKind.Folder) { await Walk(entry.Path).ConfigureAwait(false); continue; }
                var bytes = await files.ReadAsync(entry.Path, ct).ConfigureAwait(false) ?? throw new IOException($"{entry.Path} is gone.");
                var name = entry.Path.RelativeTo(folder);
                if (copy is { } target) await files.WriteWholeAsync(target / name, bytes, ct).ConfigureAwait(false);
                lines.Add($"{Convert.ToHexStringLower(SHA256.HashData(bytes))} {name}");
            }
        }
        await Walk(folder).ConfigureAwait(false);
        lines.Sort(StringComparer.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..32];
    }
}
