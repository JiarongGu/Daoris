using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Secrets;

/// <summary>Where a home keeps its secrets, its clock, what each secret is granted to (the plugins that ask for it by name, switched on with the surface the
/// owner granted, which the composition reads from the plugins unit, the one record of the owner's grant), and who is told of a secret kept, replaced or
/// forgotten (the plugins unit, which ends each running plugin that names it).</summary>
public sealed record SecretOptions(string Folder, IClock Clock)
{
    public Func<string, IReadOnlyList<string>> GrantedTo { get; init; } = _ => [];
    /// <summary>Told the name of a secret kept, replaced or forgotten.</summary>
    public Action<string> Changed { get; init; } = _ => { };
}

/// <summary>The owner's secrets (slice S, D389): each name with its value and when it was set, kept in one file of the home on this desktop (`secrets.bin`),
/// encrypted at rest with the user's own key of this machine (DPAPI, CurrentUser). A value comes in only through a masked field of its rows, the owner's press,
/// and goes out only through <see cref="Read"/>, which the plugins unit asks to hand it to a plugin granted it; nothing of a value is logged, kept in a row or
/// written anywhere else. A store that will not read (cut short, another user's, or not Windows) stops nothing: every read finds no value, its rows say so,
/// nothing writes over it, and the owner's *Start over* sets it aside and starts empty. Another store replaces this module alone: what reads it knows only
/// the Kernel's port.</summary>
public sealed class Secrets : ISecrets
{
    sealed record Kept(string Value, DateTimeOffset Set);

    static readonly byte[] Purpose = "Daoris secrets"u8.ToArray();
    readonly string path;
    readonly object gate = new();
    readonly SecretRows rows;

    public Secrets(SecretOptions options)
    {
        path = Path.Combine(Directory.CreateDirectory(options.Folder).FullName, "secrets.bin");
        rows = new SecretRows(this, options);
    }

    /// <summary>Kind `secret`: one row each (its name, when it was set, what it is granted to; *Replace* and *Forget*) and the form that keeps a new one, in the
    /// Studio's Secrets section; or, while the store will not read, one row that says so with *Start over*.</summary>
    public IRowSource Rows => rows;

    /// <summary>What a secret is granted to changed (a plugin switched, updated or accepted): its row says it again.</summary>
    public void Refresh() => rows.Refresh();

    public string? Read(string name)
    {
        lock (gate) return Load()?.GetValueOrDefault(name)?.Value;
    }

    /// <summary>Each secret's name and when it was set; null where the store will not read.</summary>
    internal IReadOnlyList<(string Name, DateTimeOffset Set)>? List()
    {
        lock (gate) return Load() is { } all ? [.. all.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value.Set))] : null;
    }

    /// <summary>Keeps the value under the name; false where the store will not read, which is never written over.</summary>
    internal bool Set(string name, string value, DateTimeOffset at) => Change(all => all[name] = new Kept(value, at));

    internal bool Forget(string name) => Change(all => all.Remove(name));

    bool Change(Action<Dictionary<string, Kept>> change)
    {
        lock (gate)
        {
            if (Load() is not { } all) return false;
            change(all);
            Save(all);
            return true;
        }
    }

    /// <summary>A store that will not read is set aside beside itself (`secrets.bin.&lt;when&gt;.unread`), never deleted, and the store starts empty; false
    /// where it reads, or could not be moved.</summary>
    internal bool StartOver(DateTimeOffset at)
    {
        lock (gate)
        {
            if (Load() is not null) return false;
            try { File.Move(path, $"{path}.{at.UtcDateTime:yyyyMMdd-HHmmss-fff}.unread"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
            return true;
        }
    }

    /// <summary>The secrets kept; null where the store will not read.</summary>
    Dictionary<string, Kept>? Load()
    {
        if (!File.Exists(path)) return new Dictionary<string, Kept>(StringComparer.Ordinal);
        try { return JsonSerializer.Deserialize<Dictionary<string, Kept>>(Opened(File.ReadAllBytes(path))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or PlatformNotSupportedException) { return null; }
    }

    /// <summary>Written whole beside the store and flushed to the disk, then moved over it, so a write cut short leaves the store as it was.</summary>
    void Save(Dictionary<string, Kept> all)
    {
        var next = path + ".new";
        using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(Sealed(JsonSerializer.SerializeToUtf8Bytes(all)));
            file.Flush(true);
        }
        File.Move(next, path, true);
    }

    static byte[] Sealed(byte[] plain) => OperatingSystem.IsWindows() ? ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser) : throw Unkept();

    static byte[] Opened(byte[] sealedBytes) => OperatingSystem.IsWindows() ? ProtectedData.Unprotect(sealedBytes, Purpose, DataProtectionScope.CurrentUser) : throw Unkept();

    static PlatformNotSupportedException Unkept() => new("the secrets store keeps its values with Windows' own key of the user, which this system has not");
}
