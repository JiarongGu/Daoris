using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration on the bus (note 39), a charter member. At its start it declares and joins its groups, `config` on the requests it serves and
/// `config.asks`, which takes the kernel's one ask, registers the allow its sessions' helpers pass by, takes its write lease on its folder under Daoris's
/// home through the Hal service, loads every settings file there and tells what it loaded; then it serves the sessions' prepares and releases, and answers
/// every ask no: a restricted session's at once, any other until configuration makes its request `config.ask@1`, which the window's group reads
/// (slice 7).</summary>
public sealed class ConfigurationService
{
    public const string Requests = "config", Asks = "config.asks";
    public const string Loaded = "config.loaded@1", Rejected = "config.rejected@1", Answer = "config.answer@1";
    /// <summary>The runtime's requests, each carrying its session's id (`session`, a text) and attempt (`attempt`, a number), a prepare its role and its
    /// place (`role`, `workspace`, and `repository` or `room`); and their answers: prepared, its body <see cref="Given"/>; released; or refused, its text
    /// the sentence.</summary>
    public const string Prepare = "config.session.prepare@1", Release = "config.session.release@1", Prepared = "config.session.prepared@1",
        Released = "config.session.released@1", Refused = "config.refused@1";
    /// <summary>The requests slice 8 serves, write and explain: declared with the group now, since a group's kinds never change under its name, and refused
    /// until then.</summary>
    public const string Write = "config.write@1", Explain = "config.explain@1";

    /// <summary>What an ask is answered with: a restricted session's, and any other until then.</summary>
    public const string Never = "a restricted session is never asked: it works only through its doors",
        Later = "asks come later: until then configuration answers every ask no";

    readonly Handle handle;
    readonly ILease lease;
    readonly Sessions sessions;

    /// <summary>What was loaded, the files in force and their revision, which a prepare resolves its profile from and names in its reply.</summary>
    readonly IReadOnlyList<SettingsFile> settings;
    readonly string revision;

    ConfigurationService(Handle handle, ILease lease, Sessions sessions, IReadOnlyList<SettingsFile> settings, string revision) =>
        (this.handle, this.lease, this.sessions, this.settings, this.revision) = (handle, lease, sessions, settings, revision);

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its groups declared, as at every
    /// start, and joined; the allow its sessions' helpers pass by registered; its lease on the settings folder, which a first run makes; each settings
    /// file there read, one that does not parse told `config.rejected@1` (its subject the file, its text the sentence) and read as absent; then
    /// `config.loaded@1` told, with each file loaded by its name and the SHA-256 of its bytes, and the revision, the SHA-256 of that list as told.
    /// <paramref name="lease"/> is how long a take of its groups holds unrenewed and how soon Hal must take its lease's open; <paramref name="clock"/> is the
    /// kernel's. A declaration, a join, a rule or a tell the gate refuses, or a lease Hal does not give, is refused.</summary>
    public static async Task<ConfigurationService> OpenAsync(Handle handle, string home, TimeSpan lease, TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, ["config.session.*", Write, Explain], 1, lease).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Asks, [Kinds.Ask], 1, lease).ConfigureAwait(false);
        var sessions = new Sessions(handle);
        await sessions.RegisterHelpersAsync().ConfigureAwait(false);
        var folder = $"{home.TrimEnd('/')}/{Scope.Folder}";
        var opened = await new HalClient(handle).OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true).ConfigureAwait(false);
        var held = opened.Value ?? throw new InvalidOperationException($"configuration's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        try
        {
            if (await held.StatAsync("").ConfigureAwait(false) is null) await held.CreateFolderAsync().ConfigureAwait(false);
            var (settings, hashes) = (new List<SettingsFile>(), new SortedDictionary<string, string>(StringComparer.Ordinal));
            foreach (var path in await Listed(held).ConfigureAwait(false))
            {
                var name = $"{Scope.Folder}/{path}";
                if (Scope.Of(name) is not ({ } scope, var grants) || await held.ReadAsync(path).ConfigureAwait(false) is not { } bytes) continue;
                try
                {
                    settings.Add(SettingsFile.Read(bytes, scope, grants));
                    hashes[name] = Hashes.Of(bytes);
                }
                catch (FormatException e)
                {
                    await handle.SendAdmittedAsync(new Message(Rejected, name) { Text = e.Message }).ConfigureAwait(false);
                }
            }
            var files = JsonSerializer.SerializeToUtf8Bytes(hashes);
            var revision = Hashes.Of(files);
            await handle.SendAdmittedAsync(new Message(Loaded, Scope.Folder) { Body = $$"""{"revision":"{{revision}}","files":{{Encoding.UTF8.GetString(files)}}}""" })
                .ConfigureAwait(false);
            return new ConfigurationService(handle, held, sessions, settings, revision);
        }
        catch
        {
            held.Dispose();
            throw;
        }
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

    /// <summary>Serves until the handle's reads end, one request at a time, then lets its lease go. A prepare, a release or an ask is the sessions', an ask
    /// answered no, so the held message's maker reads it refused; any other request is refused, and anything else read is acknowledged.</summary>
    public async Task RunAsync()
    {
        using (lease)
            while (await handle.ReadAsync().ConfigureAwait(false) is { } read)
            {
                var m = read.Message.Message;
                try
                {
                    if (!read.Request) await handle.Acknowledge(read.Receipt).ConfigureAwait(false);
                    else if (m.Kind == Prepare) await sessions.PrepareAsync(read, settings, revision).ConfigureAwait(false);
                    else if (m.Kind == Release) await sessions.ReleaseAsync(read).ConfigureAwait(false);
                    else if (m.Kind == Kinds.Ask) await sessions.AskAsync(read).ConfigureAwait(false);
                    else await handle.Acknowledge(read.Receipt, Refusal(m, "configuration does not serve it")).ConfigureAwait(false);
                }
                catch (Exception) { }   // an answer that cannot be given (the handle detached, the kernel stopped) is its own
            }
    }

    /// <summary>A request refused: its kind and why, in one sentence.</summary>
    internal static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
