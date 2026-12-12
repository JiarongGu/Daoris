using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration on the bus (note 39), a charter member. At its start it declares and joins its groups, `config` on the requests it serves and
/// `config.asks`, which takes the kernel's one ask, registers the allow its sessions' helpers pass by, takes its write lease and its watch on its folder
/// under Daoris's home through the Hal service, loads every settings file there, declares the queues they declare and tells what it loaded; then it serves
/// the sessions' prepares and releases and the writes and explains of whoever the gate lets send them, puts each ask to whoever is at the window (a
/// restricted session's refused at once) and carries out the answer, and reloads on each change its watch reports.</summary>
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
    /// <summary>The window's and the assistant's requests, which the gate alone judges, and their answers: a write carries the file it writes by its scope's
    /// name (`scope`, with `.grants` after it for the grants), the hash of the file's bytes it replaces (`replaces`, empty or absent for no file) and the
    /// file's whole text as its body, answered written, its body the revision then in force (`revision`) and whether the write is in force (`inForce`); an
    /// explain carries a role and a place as a prepare does, answered explained, its body <see cref="Given"/> as explain answers it.</summary>
    public const string Write = "config.write@1", Explain = "config.explain@1", Written = "config.written@1", Explained = "config.explained@1";

    /// <summary>Configuration's request to whoever is at the window, read by the window's group (note 39), `re` the kernel's ask and its deadline the ask's:
    /// its body the act (`kind`, `subject`), the doors its rules reached (`doors`), what once and refuse do (`once`, `refuse`, a sentence each) and each scope
    /// "always" may take, by its name, with what it does (`always`). Its answer's `answer` is `once`, `refuse` or `always`, an always's `scope` one of those
    /// names, and its text the person's sentence.</summary>
    public const string Ask = "config.ask@1";

    /// <summary>What an ask is refused with at once: a restricted session's, and one no window reads.</summary>
    public const string Never = "a restricted session is never asked: it works only through its doors", NoWindow = "no window reads configuration's asks";

    /// <summary>What an always at a scope the settings in force no longer offer is answered with, the act going ahead once.</summary>
    public const string Overridden = "the grant is not written, since a cell a narrower file sets after it would override it";

    readonly Handle handle;
    readonly ILease lease;
    readonly FolderWatch watch;
    readonly Folder settings;
    readonly Sessions sessions;
    readonly TimeSpan renewal;
    readonly TimeProvider clock;

    /// <summary>The cause of a write or a grant whose reload could not read, kept for the next reload that brings a change into force.</summary>
    string? kept;

    const string Edited = """{"is":"edit"}""";

    ConfigurationService(Handle handle, ILease lease, FolderWatch watch, Folder settings, Sessions sessions, TimeSpan renewal, TimeProvider clock) =>
        (this.handle, this.lease, this.watch, this.settings, this.sessions, this.renewal, this.clock) = (handle, lease, watch, settings, sessions, renewal, clock);

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its groups declared, as at every
    /// start, and joined; the allow its sessions' helpers pass by registered; its lease on the settings folder, which a first run makes, and its watch there,
    /// opened before the first read so no edit after it goes unseen; each settings file there read, one that does not parse told `config.rejected@1` (its
    /// subject the file, its text the sentence) and read as absent; each queue they declare declared as a taking group; then `config.loaded@1` told, with
    /// each file loaded by its name and the SHA-256 of its
    /// bytes, and the revision, the SHA-256 of that list as told. `config.asks` takes as many asks as the kernel lets a group hold, since each waits only on
    /// a person. <paramref name="lease"/> is how long a take of its groups holds unrenewed and how soon Hal must take its lease's and its watch's opens;
    /// <paramref name="clock"/> is the kernel's. A declaration, a join, a rule or a tell the gate refuses,
    /// or a lease or a watch Hal does not give, is refused.</summary>
    public static async Task<ConfigurationService> OpenAsync(Handle handle, string home, TimeSpan lease, TimeProvider clock)
    {
        await handle.DeclareAndJoinAsync(Requests, ["config.session.*", Write, Explain], 1, lease).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Asks, [Kinds.Ask], int.MaxValue, lease).ConfigureAwait(false);
        var sessions = new Sessions(handle, lease);
        await sessions.RegisterHelpersAsync().ConfigureAwait(false);
        var (hal, folder) = (new HalClient(handle), $"{home.TrimEnd('/')}/{Scope.Folder}");
        var opened = await hal.OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true).ConfigureAwait(false);
        var held = opened.Value ?? throw new InvalidOperationException($"configuration's lease on {folder} was not given: {opened.Fault}, {opened.Reason}");
        FolderWatch? watch = null;
        try
        {
            if (await held.StatAsync("").ConfigureAwait(false) is null) await held.CreateFolderAsync().ConfigureAwait(false);
            var watched = await hal.WatchAsync(folder, 1, clock.GetUtcNow() + lease).ConfigureAwait(false);
            watch = watched.Value ?? throw new InvalidOperationException($"configuration's watch on {folder} was not given: {watched.Fault}, {watched.Reason}");
            var settings = new Folder(handle, held);
            await settings.ReadAsync().ConfigureAwait(false);
            await sessions.DeclareAsync(settings.Files).ConfigureAwait(false);
            await settings.TellLoadedAsync().ConfigureAwait(false);
            return new ConfigurationService(handle, held, watch, settings, sessions, lease / 2, clock);
        }
        catch
        {
            watch?.Dispose();
            held.Dispose();
            throw;
        }
    }

    /// <summary>Serves until the handle's reads end, then lets its watch and its lease go. Its one loop waits for whichever comes first, the handle's next
    /// read, the watch's next change or the window's answer to an ask, each asked for once at a time, and carries it out to its end before asking that one
    /// again, so configuration's state has one writer. A prepare or a release is the sessions'; a write or an explain is served here; an ask is put to the
    /// window, and the loop serves on while the person thinks; any other request is refused, and anything else read is acknowledged. A change reloads. A
    /// watch that ends (Hal records why, `watch.ended@1`) is told `config.rejected@1`, its subject the folder, and configuration serves on without one.</summary>
    public async Task RunAsync()
    {
        using var stop = new CancellationTokenSource();
        using (lease)
        using (watch)
        {
            var changes = watch.GetAsyncEnumerator(stop.Token);
            var (read, change, asks) = (handle.ReadAsync(), (Task<bool>?)Next(changes), new List<Task<Func<Task>>>());
            while (true)
            {
                Task[] waiting = change is null ? [read, .. asks] : [read, change, .. asks];
                var next = await Task.WhenAny(waiting).ConfigureAwait(false);
                if (next == read)
                {
                    if (await read.ConfigureAwait(false) is not { } taken) break;
                    if (taken.Request && taken.Message.Message.Kind == Kinds.Ask) asks.Add(AskAsync(taken));
                    else await Quietly(ServeAsync(taken)).ConfigureAwait(false);
                    read = handle.ReadAsync();
                }
                else if (next == change)
                {
                    if (await change.ConfigureAwait(false))
                    {
                        await Quietly(ReloadAsync(Edited)).ConfigureAwait(false);
                        change = Next(changes);
                        continue;
                    }
                    change = null;
                    await Quietly(handle.SendAdmittedAsync(new Message(Rejected, Scope.Folder)
                    {
                        Text = $"{Scope.Folder}'s watch ended: an edit on disk no longer reloads until configuration starts again, though a write's or a grant's reload still reads the folder",
                    })).ConfigureAwait(false);
                }
                else
                {
                    asks.Remove((Task<Func<Task>>)next);
                    await Quietly(Then((Task<Func<Task>>)next)).ConfigureAwait(false);
                }
            }
            stop.Cancel();
            if (change is not null) await change.ConfigureAwait(false);
            await changes.DisposeAsync().ConfigureAwait(false);
        }
    }

    Task ServeAsync(Read read)
    {
        var m = read.Message.Message;
        if (!read.Request) return handle.Acknowledge(read.Receipt);
        if (m.Kind == Prepare) return sessions.PrepareAsync(read, settings.Files, settings.Revision);
        if (m.Kind == Release) return sessions.ReleaseAsync(read);
        if (m.Kind == Write) return WriteAsync(read);
        if (m.Kind == Explain) return ExplainAsync(read);
        return handle.Acknowledge(read.Receipt, Refusal(m, "configuration does not serve it"));
    }

    /// <summary>A write, whoever the gate let send it: the file it names, a scope's or its grants, written whole through the lease where the hash it replaces
    /// is the file's on disk now, not the one in force, so an edit on disk before the write is not overwritten, and its text reads as that file; then a
    /// reload, its cause the write and its sender, and the answer the revision then in force and whether the write is in force (`inForce`): a reload that
    /// cannot read leaves it on disk only, until the next reload that reads. Anything else is refused with its sentence, nothing written.</summary>
    async Task WriteAsync(Read read)
    {
        var m = read.Message.Message;
        string name;
        try
        {
            name = Scope.Named(Sessions.Text(m, "scope"));
            SettingsFile.Replacing(m.Body, name, Sessions.Text(m, "replaces") ?? "", await settings.OnDiskAsync(name).ConfigureAwait(false));
            await settings.WriteAsync(name, m.Body).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await handle.Acknowledge(read.Receipt, Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var inForce = await ReloadAsync($$"""{"is":"write","by":{{read.Message.From}}}""").ConfigureAwait(false);
        await handle.Acknowledge(read.Receipt, new Message(Written, m.Subject)
        {
            Body = JsonSerializer.Serialize(new { revision = settings.Revision, inForce }),
            Text = inForce ? null : $"{name} is written and not yet in force: {Scope.Folder} could not be read again, and the next reload that reads it brings the write in",
        }).ConfigureAwait(false);
    }

    /// <summary>An explain: what applies at the role and the place it names, from the settings in force, why, and the files in force by their hashes; one
    /// naming no role, or both a repository and a room, or a scope's name refused, is refused with its sentence.</summary>
    Task ExplainAsync(Read read)
    {
        var m = read.Message.Message;
        Message answer;
        try
        {
            var (role, place) = Sessions.Where(m);
            var profile = Profile.Resolve(settings.Files, place, role);
            answer = new(Explained, m.Subject) { Body = (Given.Of(null, profile, settings.Revision) with { Origins = profile.Origins, Files = settings.Hashed }).ToBody() };
        }
        catch (Exception e)
        {
            answer = Refusal(m, e.Message);
        }
        return handle.Acknowledge(read.Receipt, answer);
    }

    /// <summary>An ask taken from `config.asks`: a restricted session's refused at once with <see cref="Never"/>, the session found by a level the ask names,
    /// so a helper's is found by its session's; any other put to the window as <see cref="Ask"/>, offering each scope of the session's place where a grant
    /// of the doors its rules reached would allow them. The answer is waited for beside the loop, and what it calls for is returned for the loop to carry
    /// out.</summary>
    async Task<Func<Task>> AskAsync(Read ask)
    {
        var (m, act) = (ask.Message.Message, JsonNode.Parse(ask.Message.Message.Body)!);
        var asking = sessions.Asking(act);
        var (session, doors) = (asking?.Session, asking?.Doors ?? []);
        if (session?.Given.Harness == Harness.Restricted)
        {
            await Answering(ask, "refuse", Never).ConfigureAwait(false);
            return () => Task.CompletedTask;
        }
        IReadOnlyList<Scope> offered = session is null ? [] : Profile.Offered(settings.Files, session.Place, session.Role, doors);
        var (kind, subject) = (act["kind"]!.GetValue<string>(), act["subject"]!.GetValue<string>());
        var answer = await AnswerAsync(ask, new Message(Ask, m.Subject)
        {
            Request = true, Deadline = m.Deadline, Re = ask.Message.Seq,
            Body = JsonSerializer.Serialize(new
            {
                kind, subject, doors,
                once = $"{kind} on {subject} goes ahead this time, and the next is asked again",
                refuse = $"{kind} on {subject} is refused, with your sentence if you give one",
                always = offered.ToDictionary(s => s.Name, s => $"{string.Join(", ", doors)} allowed to {session!.Role} at {s.Name} from now on, in {s.File(grants: true)}"),
            }),
        }).ConfigureAwait(false);
        return () => CarryAsync(ask, answer, session, doors);
    }

    /// <summary>The window's answer to the request, or the kernel's word on it, waited for beside the loop: the ask's take renewed each half of its group's
    /// lease while the answer is pending, and the request withdrawn at the ask's deadline, or once the ask ends first.</summary>
    async Task<Answer> AnswerAsync(Read ask, Message request)
    {
        var deadline = request.Deadline!.Value;
        using var withdraw = CancellationTokenSource.CreateLinkedTokenSource(ask.Ended);
        var call = handle.CallAsync(request, cancel: withdraw.Token);
        for (var now = clock.GetUtcNow(); now < deadline; now = clock.GetUtcNow())
        {
            try { return await call.WaitAsync(deadline - now < renewal ? deadline - now : renewal, clock).ConfigureAwait(false); }
            catch (TimeoutException) { }
            await handle.Renew(ask.Receipt).ConfigureAwait(false);
        }
        await withdraw.CancelAsync().ConfigureAwait(false);
        return await call.ConfigureAwait(false);
    }

    /// <summary>The window's answer carried out in the loop, with the doors the ask reached when it was asked. Once discharges the ask and stores nothing.
    /// Always writes each door's cell `"allow"` for the role into the grants of the scope chosen, reloads, its cause the grant and its ask, and discharges the
    /// ask, where the settings in force still offer that scope; where a cell an edit has since set in a narrower file would override the grant, none is
    /// written, and the ask is discharged with <see cref="Overridden"/>. Any other answer refuses it, with the person's sentence. The kernel is answered once
    /// either way: what always stores is the grant in the settings, never a rule of the kernel's. With no answer, what the request ended with decides: refused,
    /// since no window reads it, the ask is refused at once with <see cref="NoWindow"/>; interrupted, since the window's take of it went, the ask is given back
    /// now, to be put to the window again; anything else (the deadline came, or the ask ended first), it is given back at its deadline, where the kernel ends
    /// it as it ends any ask no one answered: the held act's maker is told `kernel.timed_out`.</summary>
    async Task CarryAsync(Read ask, Answer answer, Sessions.Session? session, ImmutableArray<string> doors)
    {
        if (answer.Reply?.Message is not { } said)
        {
            if (answer.Word == Kinds.Refused) await Answering(ask, "refuse", $"{NoWindow}: {answer.Reason}").ConfigureAwait(false);
            else await handle.GiveBack(ask.Receipt, answer.Word == Kinds.Interrupted ? clock.GetUtcNow() : ask.Message.Message.Deadline!.Value).ConfigureAwait(false);
            return;
        }
        var (chosen, name) = ((said.Attrs["answer"] as Value.Text)?.V, (said.Attrs["scope"] as Value.Text)?.V);
        string? unwritten = null;
        if (chosen == "always" && session is not null && Profile.Offered(settings.Files, session.Place, session.Role, doors).FirstOrDefault(s => s.Name == name) is { } scope)
        {
            await settings.WriteAsync(scope.File(grants: true), SettingsFile.Granted(settings.Files, scope, session.Role, doors)).ConfigureAwait(false);
            await ReloadAsync($$"""{"is":"grant","ask":{{ask.Message.Seq}}}""").ConfigureAwait(false);
        }
        else if (chosen == "always") unwritten = $"{Overridden} at {name}; the act goes ahead this once";
        await (chosen is "once" or "always" ? Answering(ask, "once", unwritten) : Answering(ask, "refuse", said.Text)).ConfigureAwait(false);
    }

    /// <summary>The kernel's ask answered `refuse` or `once`, with its sentence.</summary>
    Task<Sent> Answering(Read ask, string answer, string? text) =>
        handle.Acknowledge(ask.Receipt, new Message(Answer, ask.Message.Message.Subject) { Attrs = Attrs.None.With("answer", answer), Text = text });

    static async Task Then(Task<Func<Task>> asked) => await (await asked.ConfigureAwait(false))().ConfigureAwait(false);

    /// <summary>The settings read again; the queues new since the last read declared; each live session resolved again from them where they changed since
    /// it was; and, where what is in force differs
    /// from what was last told, `config.changed@1` told last, with its cause (an edit on disk, a write and its sender, or a grant and its ask). A read the
    /// platform refuses (a file an editor holds while it saves) changes nothing and is told `config.rejected@1`, its subject the folder, its text the
    /// sentence: the watch reports the save's end, which reads again. A write's or a grant's cause is then kept, and the next reload that brings a change
    /// into force is told with it. Whether it read.</summary>
    async Task<bool> ReloadAsync(string cause)
    {
        try { await settings.ReadAsync().ConfigureAwait(false); }
        catch (HalFault e)
        {
            if (cause != Edited) kept ??= cause;
            await handle.SendAdmittedAsync(new Message(Rejected, Scope.Folder) { Text = $"{Scope.Folder} is not read again: {e.Message}; the files in force stay" })
                .ConfigureAwait(false);
            return false;
        }
        await sessions.DeclareAsync(settings.Files).ConfigureAwait(false);
        await sessions.ReloadAsync(settings.Files, settings.Revision).ConfigureAwait(false);
        if (await settings.TellChangedAsync(kept ?? cause).ConfigureAwait(false)) kept = null;
        return true;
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
