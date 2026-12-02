using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Secrets;

/// <summary>Where a home keeps its secrets, its clock, and what each secret is granted to: the plugins that ask for it by name, switched on with the surface
/// the owner granted, which the composition reads from the plugins unit, the one record of the owner's grant.</summary>
public sealed record SecretOptions(string Folder, IClock Clock)
{
    public Func<string, IReadOnlyList<string>> GrantedTo { get; init; } = _ => [];
    /// <summary>Told the name of a secret kept, replaced or forgotten.</summary>
    public Action<string> Changed { get; init; } = _ => { };
}

/// <summary>The owner's secrets (slice S, D389): each name with its value and when it was set, kept in one file of the home on this desktop (`secrets.bin`),
/// encrypted at rest with the user's own key of this machine (DPAPI, CurrentUser). A value comes in only through a masked field of its rows, the owner's press,
/// and goes out only through <see cref="Read"/>, which the plugins unit asks to hand it to a plugin granted it; nothing of a value is logged, kept in a row or
/// written anywhere else. Another store replaces this module alone: what reads it knows only the Kernel's port.</summary>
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
    /// Studio's Secrets section.</summary>
    public IRowSource Rows => rows;

    /// <summary>What a secret is granted to changed (a plugin switched, updated or accepted): its row says it again.</summary>
    public void Refresh() => rows.Refresh();

    public string? Read(string name)
    {
        lock (gate) return Load().GetValueOrDefault(name)?.Value;
    }

    internal IReadOnlyList<(string Name, DateTimeOffset Set)> List()
    {
        lock (gate) return [.. Load().OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value.Set))];
    }

    internal void Set(string name, string value, DateTimeOffset at)
    {
        lock (gate)
        {
            var all = Load();
            all[name] = new Kept(value, at);
            Save(all);
        }
    }

    internal void Forget(string name)
    {
        lock (gate)
        {
            var all = Load();
            if (all.Remove(name)) Save(all);
        }
    }

    Dictionary<string, Kept> Load() => File.Exists(path)
        ? JsonSerializer.Deserialize<Dictionary<string, Kept>>(Opened(File.ReadAllBytes(path))) ?? []
        : new Dictionary<string, Kept>(StringComparer.Ordinal);

    /// <summary>Written whole beside the store, then moved over it, so a write cut short leaves the store as it was.</summary>
    void Save(Dictionary<string, Kept> all)
    {
        var next = path + ".new";
        File.WriteAllBytes(next, Sealed(JsonSerializer.SerializeToUtf8Bytes(all)));
        File.Move(next, path, true);
    }

    static byte[] Sealed(byte[] plain) => OperatingSystem.IsWindows() ? ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser) : throw Unkept();

    static byte[] Opened(byte[] sealedBytes) => OperatingSystem.IsWindows() ? ProtectedData.Unprotect(sealedBytes, Purpose, DataProtectionScope.CurrentUser) : throw Unkept();

    static PlatformNotSupportedException Unkept() => new("the secrets store keeps its values with Windows' own key of the user, which this system has not");
}
