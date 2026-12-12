using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration on the bus (note 39), a charter member. At its start it declares and joins its group `config.asks`, which takes the kernel's one
/// ask, takes its write lease on its folder under Daoris's home through the Hal service, loads every settings file there and tells what it loaded; then it
/// serves, answering every ask no until asks to root come (slice 7).</summary>
public sealed class ConfigurationService
{
    public const string Asks = "config.asks";
    public const string Loaded = "config.loaded@1", Rejected = "config.rejected@1", Answer = "config.answer@1";

    /// <summary>What every ask is answered with until then.</summary>
    public const string Later = "asks come later: until then configuration answers every ask no";

    readonly Handle handle;
    readonly ILease lease;

    ConfigurationService(Handle handle, ILease lease) => (this.handle, this.lease) = (handle, lease);

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its group declared, as at every
    /// start, and joined; its lease on the settings folder, which a first run makes; each settings file there read, one that does not parse told
    /// `config.rejected@1` (its subject the file, its text the sentence) and its scope read as absent; then `config.loaded@1` told, with each file loaded by
    /// its name and the SHA-256 of its bytes, and the revision, the SHA-256 of that list as told. <paramref name="lease"/> is how long a take of its group
    /// holds unrenewed and how soon Hal must take its lease's open; <paramref name="clock"/> is the kernel's. A declaration, a join or a tell the gate
    /// refuses, or a lease Hal does not give, is refused.</summary>
    public static async Task<ConfigurationService> OpenAsync(Handle handle, string home, TimeSpan lease, TimeProvider clock)
    {
        await Send(handle, new Message(Kinds.GroupCreate, Asks)
        {
            Body = JsonSerializer.Serialize(new { name = Asks, kinds = new[] { Kinds.Ask }, limit = 1, lease = (long)lease.TotalMilliseconds }),
        }).ConfigureAwait(false);
        await Send(handle, new Message(Kinds.GroupJoin, Asks) { Body = JsonSerializer.Serialize(new { group = Asks, consumer = handle.Consumer }) }).ConfigureAwait(false);
        var folder = $"{home.TrimEnd('/')}/{Scope.Folder}";
        var opened = await new HalClient(handle).OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true).ConfigureAwait(false);
        var held = opened.Value ?? throw new InvalidOperationException($"configuration's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        try
        {
            if (await held.StatAsync("").ConfigureAwait(false) is null) await held.CreateFolderAsync().ConfigureAwait(false);
            var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in await Listed(held).ConfigureAwait(false))
            {
                var name = $"{Scope.Folder}/{path}";
                if (Scope.Of(name) is not ({ } scope, var grants) || await held.ReadAsync(path).ConfigureAwait(false) is not { } bytes) continue;
                try
                {
                    _ = SettingsFile.Read(Encoding.UTF8.GetString(bytes), scope, grants);
                    hashes[name] = Hashes.Of(bytes);
                }
                catch (FormatException e)
                {
                    await Send(handle, new Message(Rejected, name) { Text = e.Message }).ConfigureAwait(false);
                }
            }
            var files = JsonSerializer.SerializeToUtf8Bytes(hashes);
            await Send(handle, new Message(Loaded, Scope.Folder) { Body = $$"""{"revision":"{{Hashes.Of(files)}}","files":{{Encoding.UTF8.GetString(files)}}}""" })
                .ConfigureAwait(false);
        }
        catch
        {
            held.Dispose();
            throw;
        }
        return new ConfigurationService(handle, held);
    }

    /// <summary>What the lease's folder holds, and what each folder in it holds, each path under it.</summary>
    static async Task<List<string>> Listed(ILease held)
    {
        var paths = new List<string>();
        foreach (var (path, entry) in await held.ListAsync().ConfigureAwait(false))
            if (!entry.Folder) paths.Add(path);
            else paths.AddRange((await held.ListAsync(path).ConfigureAwait(false)).Where(e => !e.Entry.Folder).Select(e => e.Path));
        return paths;
    }

    static async Task Send(Handle handle, Message m)
    {
        var sent = await handle.SendAsync(m).ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted) throw new InvalidOperationException($"configuration's {m.Kind} was refused: {sent.Reason}");
    }

    /// <summary>Serves until the handle's reads end, then lets its lease go. Every ask its group takes is answered no with <see cref="Later"/>, so the held
    /// message's maker reads it refused; anything else it reads is acknowledged.</summary>
    public async Task RunAsync()
    {
        using (lease)
            while (await handle.ReadAsync().ConfigureAwait(false) is { } read)
            {
                var m = read.Message.Message;
                try
                {
                    await handle.Acknowledge(read.Receipt, read.Request && m.Kind == Kinds.Ask
                        ? new Message(Answer, m.Subject) { Attrs = Attrs.None.With("answer", "refuse"), Text = Later }
                        : null).ConfigureAwait(false);
                }
                catch (Exception) { }   // one refused (the record, the handle detached, the kernel stopped) is its own
            }
    }
}
