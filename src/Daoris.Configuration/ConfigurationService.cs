using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration on the bus (note 39), a charter member. At its start it declares and joins its groups, `config` on the requests it serves and
/// `config.asks`, which takes the kernel's one ask, registers the allow its sessions' helpers pass by, takes its write lease and its watch on its folder
/// under Daoris's home through the Hal service, loads every settings file there and tells what it loaded; then it serves the sessions' prepares and
/// releases, answers every ask no (a restricted session's at once, any other until configuration makes its request `config.ask@1`, which the window's
/// group reads, slice 7), and reloads on each change its watch reports.</summary>
public sealed class ConfigurationService
{
    public const string Requests = "config", Asks = "config.asks";
    public const string Loaded = "config.loaded@1", Rejected = "config.rejected@1", Answer = "config.answer@1";
    /// <summary>What a reload tells: what is in force changed since it was last told, its body as `config.loaded@1`'s with the cause and each file that
    /// differs whole; and, about a session's consumer, what it is given changed, its body <see cref="Given"/>.</summary>
    public const string Changed = "config.changed@1", GivenChanged = "config.given.changed@1";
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
    readonly Func<Task<CallResult<FolderWatch>>> watching;
    readonly Folder settings;
    readonly Sessions sessions;
    FolderWatch? watch;

    ConfigurationService(Handle handle, ILease lease, Func<Task<CallResult<FolderWatch>>> watching, FolderWatch watch, Folder settings, Sessions sessions) =>
        (this.handle, this.lease, this.watching, this.watch, this.settings, this.sessions) = (handle, lease, watching, watch, settings, sessions);

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its groups declared, as at every
    /// start, and joined; the allow its sessions' helpers pass by registered; its lease on the settings folder, which a first run makes, and its watch there,
    /// opened before the first read so no edit after it goes unseen; each settings file there read, one that does not parse told `config.rejected@1` (its
    /// subject the file, its text the sentence) and read as absent; then `config.loaded@1` told, with each file loaded by its name and the SHA-256 of its
    /// bytes, and the revision, the SHA-256 of that list as told. <paramref name="lease"/> is how long a take of its groups holds unrenewed and how soon
    /// Hal must take its lease's and its watch's opens; <paramref name="clock"/> is the kernel's. A declaration, a join, a rule or a tell the gate refuses,
    /// or a lease or a watch Hal does not give, is refused.</summary>
    public static async Task<ConfigurationService> OpenAsync(Handle handle, string home, TimeSpan lease, TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, ["config.session.*", Write, Explain], 1, lease).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Asks, [Kinds.Ask], 1, lease).ConfigureAwait(false);
        var sessions = new Sessions(handle);
        await sessions.RegisterHelpersAsync().ConfigureAwait(false);
        var (hal, folder) = (new HalClient(handle), $"{home.TrimEnd('/')}/{Scope.Folder}");
        var opened = await hal.OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true).ConfigureAwait(false);
        var held = opened.Value ?? throw new InvalidOperationException($"configuration's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        FolderWatch? watch = null;
        try
        {
            if (await held.StatAsync("").ConfigureAwait(false) is null) await held.CreateFolderAsync().ConfigureAwait(false);
            Func<Task<CallResult<FolderWatch>>> watching = () => hal.WatchAsync(folder, 1, clock.GetUtcNow() + lease);
            var watched = await watching().ConfigureAwait(false);
            watch = watched.Value ?? throw new InvalidOperationException($"configuration's watch on {folder} was not given: {watched.Fault}, {watched.Reason}");
            var settings = new Folder(handle, held);
            await settings.ReadAsync().ConfigureAwait(false);
            await settings.TellLoadedAsync().ConfigureAwait(false);
            return new ConfigurationService(handle, held, watching, watch, settings, sessions);
        }
        catch
        {
            watch?.Dispose();
            held.Dispose();
            throw;
        }
    }

    /// <summary>Serves until the handle's reads end, then lets its watch and its lease go. Its one loop waits for whichever comes first, the handle's next
    /// read or the watch's next change, each asked for once at a time, and carries it out to its end before asking that one again, so configuration's state
    /// has one writer. A prepare, a release or an ask is the sessions', an ask answered no, so the held message's maker reads it refused; any other request is
    /// refused, and anything else read is acknowledged. A change reloads. A watch that ends is opened again, once for its end, and the folder read again.</summary>
    public async Task RunAsync()
    {
        using var stop = new CancellationTokenSource();
        using (lease)
        {
            IAsyncEnumerator<FolderChange>? changes = watch!.GetAsyncEnumerator(stop.Token);
            var (read, change) = (handle.ReadAsync(), (Task<bool>?)Next(changes));
            while (true)
                if (change is not null && await Task.WhenAny(read, change).ConfigureAwait(false) == change)
                {
                    if (!await change.ConfigureAwait(false))
                    {
                        await changes!.DisposeAsync().ConfigureAwait(false);
                        watch!.Dispose();
                        (watch, changes, change) = (await WatchAgainAsync().ConfigureAwait(false), null, null);
                        if (watch is null) continue;
                        changes = watch.GetAsyncEnumerator(stop.Token);
                    }
                    await Quietly(ReloadAsync()).ConfigureAwait(false);
                    change = Next(changes!);
                }
                else if (await read.ConfigureAwait(false) is { } taken)
                {
                    await Quietly(ServeAsync(taken)).ConfigureAwait(false);
                    read = handle.ReadAsync();
                }
                else break;
            stop.Cancel();
            if (change is not null) await change.ConfigureAwait(false);
            if (changes is not null) await changes.DisposeAsync().ConfigureAwait(false);
            watch?.Dispose();
        }
    }

    /// <summary>The watch opened again once the last ended; one not given is told `config.rejected@1`, its subject the folder, with its sentence, and
    /// configuration serves on without a watch.</summary>
    async Task<FolderWatch?> WatchAgainAsync()
    {
        try
        {
            var opened = await watching().ConfigureAwait(false);
            if (opened.Value is { } again) return again;
            await handle.SendAdmittedAsync(new Message(Rejected, Scope.Folder)
            {
                Text = $"{Scope.Folder}'s watch ended and was not given again: {opened.Fault}, {opened.Reason}; no edit on disk is read until configuration starts again",
            }).ConfigureAwait(false);
        }
        catch (Exception) { }   // the handle detached or the kernel stopped: the loop's reads end
        return null;
    }

    Task ServeAsync(Read read)
    {
        var m = read.Message.Message;
        if (!read.Request) return handle.Acknowledge(read.Receipt);
        if (m.Kind == Prepare) return sessions.PrepareAsync(read, settings.Files, settings.Revision);
        if (m.Kind == Release) return sessions.ReleaseAsync(read);
        if (m.Kind == Kinds.Ask) return sessions.AskAsync(read);
        return handle.Acknowledge(read.Receipt, Refusal(m, "configuration does not serve it"));
    }

    /// <summary>The settings read again; each live session resolved again from them where they changed since it was; and, where what is in force differs
    /// from what was last told, `config.changed@1` told last, its cause an edit on disk. A read the platform refuses (a file an editor holds while it saves)
    /// changes nothing and is told `config.rejected@1`, its subject the folder, its text the sentence: the watch reports the save's end, which reads again.</summary>
    async Task ReloadAsync()
    {
        try { await settings.ReadAsync().ConfigureAwait(false); }
        catch (HalFault e)
        {
            await handle.SendAdmittedAsync(new Message(Rejected, Scope.Folder) { Text = $"{Scope.Folder} is not read again: {e.Message}; the files in force stay" })
                .ConfigureAwait(false);
            return;
        }
        await sessions.ReloadAsync(settings.Files, settings.Revision).ConfigureAwait(false);
        await settings.TellChangedAsync("""{"is":"edit"}""").ConfigureAwait(false);
    }

    /// <summary>The watch's next change, or none once it ended or failed.</summary>
    static async Task<bool> Next(IAsyncEnumerator<FolderChange> changes)
    {
        try { return await changes.MoveNextAsync().ConfigureAwait(false); }
        catch (Exception) { return false; }
    }

    /// <summary>What cannot be carried out (an answer the handle detached or the kernel stopped before) is its own: the loop goes on.</summary>
    static async Task Quietly(Task work)
    {
        try { await work.ConfigureAwait(false); }
        catch (Exception) { }
    }

    /// <summary>A request refused: its kind and why, in one sentence.</summary>
    internal static Message Refusal(Message request, string why) => new(Refused, request.Subject) { Text = $"{request.Kind} is refused: {why}" };
}
