using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>Configuration on the bus (note 39), a charter member. At its start it declares and joins its groups, `config` on the requests it serves and
/// `config.asks`, which takes the kernel's one ask, registers the allow its sessions' helpers pass by, takes its write lease and its watch on its folder
/// under Daoris's home through the Hal service, loads every settings file there, declares the queues they declare and tells what it loaded; then it serves
/// the sessions' prepares and releases and the reads, writes and explains of whoever the gate lets send them, puts each ask to whoever is at the window (a
/// restricted session's refused at once) and carries out the answer, and reloads on each change its watch reports.</summary>
public sealed class ConfigurationService
{
    public const string Requests = "config", Asks = "config.asks";
    public const string Loaded = ConfigurationProtocol.Loaded, Rejected = "config.rejected@1", Answer = "config.answer@1";
    /// <summary>A change or recovery carries the listing, cause, changed settings texts and outside hashes.</summary>
    public const string Changed = ConfigurationProtocol.Changed;
    /// <summary>A grant written from a window card (Re), its scope and whether reload confirmed it in force for the session.</summary>
    public const string Grant = "config.grant@1";
    /// <summary>The runtime's requests, each carrying its session's id (`session`, a text) and attempt (`attempt`, a number), a prepare its role and its
    /// place (`role`, `workspace`, and `repository` or `room`), requested cast and `except` account names. Answers: prepared, its body <see cref="Given"/>; released; or refused, its text
    /// the sentence.</summary>
    public const string Prepare = "config.session.prepare@1", Release = "config.session.release@1", Prepared = "config.session.prepared@1",
        Released = "config.session.released@1", Refused = "config.refused@1";
    /// <summary>An existing scope, a new kind and name, or the initial machine read. A repository
    /// or room may specify its workspace. Answered with a <see cref="ScopeReading"/>.</summary>
    public const string ReadScope = "config.read@1", ScopeRead = "config.scope@1";
    /// <summary>The window's and the assistant's requests, which the gate alone judges, and their answers: a write carries the file it writes by its scope's
    /// name (`scope`, with `.grants` after it for the grants), the hash of the file's bytes it replaces (`replaces`, empty or absent for no file) and the
    /// proposed text as its body, no text removing a plugin's registration. Settings supplies its revision and omits protected sources. Written gives the revision
    /// then in force (`revision`) and whether the file is active (`inForce`). An
    /// explain carries the role, place, requested cast and exclusions of a prepare, answered explained, its body <see cref="Given"/>.</summary>
    public const string Write = "config.write@1", Explain = "config.explain@1", Written = "config.written@1", Explained = "config.explained@1";
    static readonly Dictionary<string, Func<ConfigurationService, Read, Task>> handlers = new()
    {
        [Prepare] = (s, r) => s.sessions.PrepareAsync(r, s.settings.Files, s.settings.Revision),
        [Release] = (s, r) => s.sessions.ReleaseAsync(r),
        [ReadScope] = (s, r) => s.ReadScopeAsync(r),
        [Write] = (s, r) => s.WriteAsync(r),
        [Explain] = (s, r) => s.ExplainAsync(r),
    };
    internal static IEnumerable<string> Served => handlers.Keys;

    /// <summary>Configuration's request to whoever is at the window, read by the window's group (note 39), `re` the kernel's ask and its deadline the ask's:
    /// its body the act, its input and declarations, flags for once and refuse and the offered scope names.
    /// Its answer's `answer` is `once`, `refuse` or `always`, an always's `scope` one of those
    /// names, and its text the person's sentence.</summary>
    public const string Ask = "config.ask@1";
    public static Service Member { get; } = new(Requests, [Ask, Grant, Loaded, Changed, Rejected], [.. Served], []);

    public static Cast? RequestedCast(Message m)
    {
        var cast = new Cast(Sessions.Text(m, "provider"), Sessions.Text(m, "model"), Sessions.Text(m, "effort"), Sessions.Text(m, "account"));
        return cast == new Cast() ? null : cast;
    }

    public static Message OpenConsumer(string subject, Attrs attrs) =>
        new(Kinds.ConsumerOpen, subject) { Body = $$"""{"attrs":{{attrs.ToJson()}}}""" };

    public static async Task EndConsumerAsync(Handle handle, long consumer, string session, string reason)
    {
        var sent = await handle.SendAsync(new Message(Kinds.ConsumerEnd, session) { Body = JsonSerializer.Serialize(new { consumer, reason }) }).ConfigureAwait(false);
        if (sent.Verdict != Verdict.Admitted && sent.Reason != Core.OnlyLiveEnds)
            throw new InvalidOperationException($"consumer {consumer} did not end: {sent.Reason}");
    }

    Func<Given, LaunchCheck>? CheckLaunch { get; init; }
    readonly Handle handle;
    readonly ILease lease;
    readonly FolderWatch watch;
    readonly Folder settings;
    readonly Sessions sessions;
    readonly RecordWrites writes;
    readonly TimeProvider clock;
    readonly SemaphoreSlim state = new(1);
    readonly CancellationTokenSource closing = new();

    /// <summary>The cause of a write or a grant whose reload could not read, kept for the next reload that brings a change into force.</summary>
    string? kept;

    /// <summary>Whether the record already says the starter templates could not be copied and why: said once, not on each prepare.</summary>
    bool unfilledTold;

    const string Edited = """{"is":"edit"}""";

    ConfigurationService(RecordWrites writes, ILease lease, FolderWatch watch, Folder settings, Sessions sessions)
    {
        (this.lease, this.watch, this.settings, this.sessions) = (lease, watch, settings, sessions);
        (this.writes, handle, clock) = (writes, writes.Handle, writes.Clock);
    }

    /// <summary>The service at its start over Daoris's home (<paramref name="home"/>, a path as Hal's protocol takes one): its groups declared, as at every
    /// start, and joined; the allow its sessions' helpers pass by registered; its lease on the settings folder, which a first run makes, and its watch there,
    /// opened before the first read so no edit after it goes unseen; each settings file there read, one that does not parse told `config.rejected@1` (its
    /// subject the file, its text the sentence), a failed extension blocking that scope. Each queue is declared as a taking group, then `config.loaded@1` told, with
    /// each file loaded by its name and the SHA-256 of its bytes, and the revision, the SHA-256 of that list as told. `config.asks` takes as many asks as the kernel lets a group hold, since each waits only on
    /// a person. <paramref name="lease"/> is how long a take of its groups holds unrenewed and how soon Hal must take its lease's and its watch's opens;
    /// <paramref name="clock"/> is the kernel's; <paramref name="folders"/> and <paramref name="variables"/> are how the system tells two folders and two
    /// variables apart, and <paramref name="portable"/> spells a path a person wrote there as Hal's protocol takes one.
    /// A declaration, a join, a rule or a tell the gate refuses,
    /// or a lease or a watch Hal does not give, is refused.</summary>
    public static async Task<ConfigurationService> OpenAsync(Handle handle, Services services, string home, TimeSpan lease, TimeProvider clock,
        StringComparer folders, StringComparer variables, CancellationToken until = default, Func<Given, LaunchCheck>? checkLaunch = null,
        IAccountCatalog? accounts = null, Func<string, string>? portable = null)
    {
        await handle.DeclareAndJoinAsync(Requests, Served, int.MaxValue, lease, until: until).ConfigureAwait(false);
        await handle.DeclareAndJoinAsync(Asks, [Kinds.Ask], int.MaxValue, lease, until: until).ConfigureAwait(false);
        until.ThrowIfCancellationRequested();
        var sessions = new Sessions(handle, services, lease) { Variables = variables };
        await sessions.RegisterStandingAsync().ConfigureAwait(false);
        until.ThrowIfCancellationRequested();
        var (hal, folder) = (new HalClient(handle), $"{home.TrimEnd('/')}/{Scope.Folder}");
        T Require<T>(CallResult<T> result, string name) where T : class
        {
            if (result.Value is { } value) return value;
            until.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"configuration's {name} on {folder} was not given: {result.Fault}, {result.Reason}");
        }
        var held = Require(await hal.OpenLeaseAsync(folder, clock.GetUtcNow() + lease, write: true, cancel: until).ConfigureAwait(false), "lease");
        FolderWatch? watch = null;
        try
        {
            until.ThrowIfCancellationRequested();
            if (await held.StatAsync("").ConfigureAwait(false) is null) await held.CreateFolderAsync().ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
            watch = Require(await hal.WatchAsync(folder, 1, clock.GetUtcNow() + lease, cancel: until).ConfigureAwait(false), "watch");
            await watch.Ready.WaitAsync(until).ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
            var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
            var settings = new Folder(handle, folder, held, services, writes, accounts, folders, variables, portable ?? (text => text));
            (await settings.ReadAsync(until).ConfigureAwait(false))();
            until.ThrowIfCancellationRequested();
            await sessions.DeclareAsync(settings.Files, until).ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
            await settings.TellLoadedAsync().ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
            return new ConfigurationService(writes, held, watch, settings, sessions) { CheckLaunch = checkLaunch };
        }
        catch
        {
            watch?.Dispose();
            held.Dispose();
            throw;
        }
    }

    /// <summary>Serves until the handle's reads end, then lets its watch and its lease go. Its one loop waits for whichever comes first, the handle's next
    /// read, the watch's next change or a window answer. One writer orders edits, grants and reloads beside that loop.
    /// A prepare or a release is the sessions'. A write or an explain is served here. An ask is put to the
    /// window, and the loop serves on while the person thinks; any other request is refused, and anything else read is acknowledged. A change reloads. A
    /// watch that ends (Hal records why, `watch.ended@1`) is told `config.rejected@1`, its subject the folder, and configuration serves on without one.</summary>
    public async Task RunAsync()
    {
        using var stop = closing;
        // Serialize edits, including approved grants. Only applying a completed
        // read shares session state with the reader. Hal can wait beside it.
        var editor = Task.CompletedTask;
        async Task EditAsync(Task previous, Func<Task> edit)
        {
            await previous.ConfigureAwait(false);
            if (!stop.IsCancellationRequested) await Quietly(edit()).ConfigureAwait(false);
        }
        using (lease)
        using (watch)
        {
            var changes = watch.GetAsyncEnumerator(stop.Token);
            var (read, change, asks) = (handle.ReadAsync(), (Task<bool>?)Next(changes), new List<Task<Func<Task>>>());
            try
            {
                while (true)
                {
                    List<Task> waiting = [read, .. asks];
                    if (change is not null) waiting.Add(change);
                    var next = await Task.WhenAny(waiting).ConfigureAwait(false);
                    if (next == read)
                    {
                        if (await read.ConfigureAwait(false) is not { } taken) break;
                        if (taken.Request && taken.Message.Message.Kind is Write or ReadScope)
                            editor = EditAsync(editor, () => ServeAsync(taken));
                        else if (taken.Request && taken.Message.Message.Kind == Prepare && WantsStarters(taken.Message.Message))
                            editor = EditAsync(editor, () => ServeSessionAsync(taken, asks, starters: true));
                        else await ServeSessionAsync(taken, asks).ConfigureAwait(false);
                        read = handle.ReadAsync();
                    }
                    else if (next == change)
                    {
                        if (await change.ConfigureAwait(false))
                        {
                            editor = EditAsync(editor, () => ReloadAsync(Edited));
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
                        editor = EditAsync(editor, () => Then((Task<Func<Task>>)next));
                    }
                }
            }
            finally
            {
                stop.Cancel();
                await editor.ConfigureAwait(false);
                if (change is not null) await change.ConfigureAwait(false);
                await changes.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Whether a prepare comes where no settings declare a role (note 56 G). A request that names no place is not one: its prepare is refused as it is.</summary>
    bool WantsStarters(Message m)
    {
        // The files in force are enumerated only under the state a reload applies under. Where it is held, the editor decides: it serves the prepare as it
        // is where nothing is needed, and the loop is not held up behind a reload.
        if (!state.Wait(0)) return true;
        try { return Starters.Needed(settings.Files, Sessions.Where(m).Place); }
        catch (ArgumentException) { return false; }
        finally { state.Release(); }
    }

    /// <summary>Handle requests and permission asks against the settings in force. A prepare that needs starter roles
    /// first tries to copy them through the settings writer. A failed copy leaves the cast unfilled.</summary>
    async Task ServeSessionAsync(Read read, List<Task<Func<Task>>> asks, bool starters = false)
    {
        if (starters) await Quietly(TakeStartersAsync(read.Message.Message)).ConfigureAwait(false);
        await state.WaitAsync().ConfigureAwait(false);
        try
        {
            if (read.Request && read.Message.Message.Kind == Kinds.Ask) asks.Add(AskAsync(read));
            else
            {
                await Quietly(ServeAsync(read)).ConfigureAwait(false);
                // Releasing or reusing a consumer can retire stale rules. Report the remaining failures.
                if (settings.HasFailedSwitches && read.Message.Message.Kind is Release or Prepare)
                    await Quietly(settings.TellChangedAsync("""{"is":"session"}""", sessions.Failures)).ConfigureAwait(false);
            }
        }
        finally { state.Release(); }
    }

    async Task TakeStartersAsync(Message m)
    {
        var name = Scope.Machine.File(false);
        var disk = await settings.OnDiskAsync(name).ConfigureAwait(false);
        var place = Sessions.Where(m).Place;
        if (!Starters.Needed(settings.Files, place) || Starters.Copy(settings.Services, settings.Files, place, disk, settings.Variables) is not { } copy) return;
        if (copy.Text is null)
        {
            // No cast can be filled: said once, since the need stays until an account is ready or its settings change; the role is refused as before.
            if (unfilledTold) return;
            unfilledTold = true;
            await settings.TellStarterAsync(JsonSerializer.Serialize(new { @is = "starter", session = m.Subject, templates = copy.Copied, unfilled = copy.Unfilled, file = name, reason = copy.Why })).ConfigureAwait(false);
            return;
        }
        unfilledTold = false;
        await settings.ReplaceAsync(name, copy.Text, Hashes.Of(disk!), disk, closing.Token).ConfigureAwait(false);
        var cause = JsonSerializer.Serialize(new { @is = "starter", session = m.Subject, templates = copy.Copied, unfilled = copy.Unfilled, file = name });
        var held = kept is not null;
        // An earlier write's or grant's cause kept after a failed read is told with the next change in force; the copy is then told by its own record too.
        if (await ReloadAsync(cause).ConfigureAwait(false) && held) await settings.TellStarterAsync(cause).ConfigureAwait(false);
    }

    Task ServeAsync(Read read) => !read.Request ? handle.Acknowledge(read.Receipt)
        : handlers.TryGetValue(read.Message.Message.Kind, out var serve) ? serve(this, read)
        : handle.Acknowledge(read.Receipt, Refusal(read.Message.Message, "configuration does not serve it"));

    // Queue behind the same editor as reloads so a read following a rejection
    // cannot get ahead of the last good snapshot that reload retained.
    async Task ReadScopeAsync(Read read)
    {
        var m = read.Message.Message;
        Message answer;
        try
        {
            var target = Sessions.Text(m, "name") is { } member ? Scope.NewName(Sessions.Text(m, "scopeKind"), member)
                : Sessions.Text(m, "scope") ?? Scope.Machine.Name;
            var name = Scope.Named(target, Sessions.Text(m, "workspace"));
            var scope = await settings.InspectAsync(name, Sessions.Text(m, "workspace"), Sessions.Text(m, "permissionRole"),
                Sessions.Text(m, "requestKind")).ConfigureAwait(false);
            answer = new(ScopeRead, m.Subject) { Body = JsonSerializer.Serialize(scope, Given.Wire) };
        }
        catch (Exception e) { answer = Refusal(m, e.Message); }
        await handle.Acknowledge(read.Receipt, answer).ConfigureAwait(false);
    }

    /// <summary>A write, whoever the gate let send it: the file it names, a scope's or its grants, written whole through the lease where the hash it replaces
    /// is the file's on disk now, not the one in force, so an edit on disk before the write is not overwritten, and its text reads as that file; then a
    /// reload, its cause the write and its sender, and the answer the revision then in force and whether the write is in force (`inForce`): a reload that
    /// cannot read leaves it on disk only, until the next reload that reads. Anything else is refused with its sentence, nothing written.</summary>
    async Task WriteAsync(Read read)
    {
        var m = read.Message.Message;
        if (Sessions.Text(m, "revision") is { } revision && revision != settings.Revision)
        {
            var stale = Refusal(m, $"settings changed. The revision now is {settings.Revision}") with
                { Attrs = Attrs.None.With("currentRevision", settings.Revision) };
            await handle.Acknowledge(read.Receipt, stale).ConfigureAwait(false);
            return;
        }
        string name, text;
        try
        {
            name = Scope.Named(Sessions.Text(m, "scope"));
            var disk = await settings.OnDiskAsync(name).ConfigureAwait(false);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
            text = await settings.ReplaceAsync(name, m.Body, Sessions.Text(m, "replaces") ?? "", disk, cancel.Token,
                Sessions.Text(m, "editor") == "settings", checkCancellation: true).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await handle.Acknowledge(read.Receipt, Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var inForce = await ReloadAsync($$"""{"is":"write","by":{{read.Message.From}}}""").ConfigureAwait(false)
            && settings.ActiveHash(name) == (text.Length == 0 ? "" : Hashes.Of(System.Text.Encoding.UTF8.GetBytes(text)));
        await handle.Acknowledge(read.Receipt, new Message(Written, m.Subject)
        {
            Body = JsonSerializer.Serialize(new { revision = settings.Revision, inForce }),
            Text = inForce ? null : $"{name} is written but the reload did not put those bytes in force",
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
            var load = AccountLoad.Read(m.Body);
            var companion = Sessions.Text(m, "companion") is { } who ? Companion.Of(settings.Files, who) : null;
            Profile Resolved(Cast? cast, IReadOnlyCollection<string>? except = null, bool automatic = false)
            {
                var profile = Profile.Resolve(settings.Files, place, role, cast, except, automatic, load, settings.Variables);
                return companion?.Take(profile) ?? profile;
            }
            var profile = Resolved(RequestedCast(m), Sessions.Except(m), Sessions.Text(m, "selection") == "automatic");
            var explained = Plans.Preview(Given.Of(null, profile, settings.Revision), profile, role, place, settings.Services);
            // A successor runs under the same rules with its own provider's account and environment.
            var successors = profile.Cast.Following(profile.Next, profile.Pinned)
                .Select(cast => explained.WithCastFrom(Given.Of(null, Resolved(cast), settings.Revision)));
            answer = new(Explained, m.Subject)
            {
                Body = (explained with
                {
                    Origins = profile.Origins, Files = settings.Hashed,
                    Launch = CheckLaunch is { } check ? [check(explained), .. successors.Select(check)] : null,
                }).ToBody(),
            };
        }
        catch (Exception e)
        {
            answer = Refusal(m, e.Message);
        }
        return handle.Acknowledge(read.Receipt, answer);
    }

    /// <summary>An ask taken from `config.asks`, as its plan reached it (<see cref="Plans.Ask"/>): refused at once with its sentence, a restricted session's;
    /// any other put to the window as <see cref="Ask"/>, with the scopes offered. The answer is waited for beside the loop, and what it calls for is returned
    /// for the writer to carry out.</summary>
    async Task<Func<Task>> AskAsync(Read ask)
    {
        var (m, act) = (ask.Message.Message, JsonNode.Parse(ask.Message.Message.Body)!);
        var asked = sessions.Ask(act, settings);
        if (asked.Refused is { } why)
        {
            await Answering(ask, "refuse", why).ConfigureAwait(false);
            return () => Task.CompletedTask;
        }
        var (kind, subject, doors) = (act["kind"]!.GetValue<string>(), act["subject"]!.GetValue<string>(), asked.Doors);
        var input = act["body"]!.GetValue<string>();
        // Show the same two arguments the agent supplied. The held message stays untouched.
        if (kind == RuntimeProtocol.HandBack && act["attrs"]?["files"] is JsonArray { Count: > 0 } files)
            input = new JsonObject { ["result"] = input, ["files"] = files.DeepClone() }.ToString();
        var request = new Message(Ask, m.Subject)
        {
            Request = true, Deadline = m.Deadline, Re = ask.Message.Seq, Attrs = Attrs.None.With("watchEnd", "true"),
            Body = JsonSerializer.Serialize(new WindowCard(kind, subject, [.. doors], true, true,
                [.. asked.Offered.Select(s => s.Name)], (asked.Session?.Attrs["session"] as Value.Text)?.V,
                m.Re!.Value, input, act["attrs"]?["deliversRefusalReason"]?.ToString() == "true",
                asked.Declarations, asked.Earlier, asked.Session?.Role, act["attrs"]?["act"]?.ToString()), JsonSerializerOptions.Web),
        };
        var kept = new KeptTake(writes, ask, closing.Token);
        try
        {
            var answer = await AnswerAsync(kept.Lost, request).ConfigureAwait(false);
            return async () => { await using (kept.ConfigureAwait(false)) await CarryAsync(ask, answer, asked).ConfigureAwait(false); };
        }
        catch
        {
            await kept.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The take of an ask, held from its card until its answer is committed, also while that waits behind other edits. A renewal that could not be
    /// written is tried again while the lease lasts. Only a take that is gone is lost. The kernel then offers the ask again.</summary>
    sealed class KeptTake : IAsyncDisposable
    {
        readonly CancellationTokenSource done, lost;
        readonly Task renewing;
        /// <summary>The ask ended, or its take is gone. What a person would answer to it no longer counts.</summary>
        public CancellationToken Lost { get; }

        public KeptTake(RecordWrites writes, Read take, CancellationToken closing)
        {
            done = CancellationTokenSource.CreateLinkedTokenSource(closing, take.Ended);
            lost = CancellationTokenSource.CreateLinkedTokenSource(take.Ended);
            Lost = lost.Token;
            renewing = writes.RenewAsync(take, done.Token, retry: true, lost.Cancel);
        }

        public async ValueTask DisposeAsync()
        {
            await done.CancelAsync().ConfigureAwait(false);
            await renewing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            done.Dispose();
            lost.Dispose();
        }
    }

    // One timer cannot count longer than this, and a role can give a person longer to answer.
    static readonly TimeSpan LongestWait = TimeSpan.FromDays(1);

    /// <summary>The window's answer to the request, or the kernel's word on it, waited for beside the loop. The request is withdrawn at the ask's deadline, or
    /// once nobody's answer to it can count any more.</summary>
    async Task<Answer> AnswerAsync(CancellationToken lost, Message request)
    {
        var deadline = request.Deadline!.Value;
        using var withdraw = CancellationTokenSource.CreateLinkedTokenSource(lost);
        var call = writes.RetryAsync(() => handle.CallAsync(request, cancel: withdraw.Token), withdraw.Token, deadline);
        while (deadline - clock.GetUtcNow() is var left && left > TimeSpan.Zero)
            try { return await call.WaitAsync(left < LongestWait ? left : LongestWait, clock).ConfigureAwait(false); }
            catch (TimeoutException) { }
        await withdraw.CancelAsync().ConfigureAwait(false);
        return await call.ConfigureAwait(false);
    }

    /// <summary>The window's answer, or the kernel's word on the request, carried out by the writer as <see cref="Plans.Answered"/> says from the settings in
    /// force now and what the ask reached when it was asked: the approved declarations written into the grants of the scope chosen, then a reload, its
    /// cause the grant and its ask; then the kernel's ask answered, or given back: now, to be put to the window again, or at its deadline, where the kernel
    /// ends it as it ends any ask no one answered (the held act's maker told `kernel.timed_out`).</summary>
    async Task CarryAsync(Read ask, Answer answer, Asking asked)
    {
        // The gate ask can end while the window's reply waits for this loop. Only its take remains.
        if (ask.Ended.IsCancellationRequested)
        {
            await writes.RetryAsync(() => handle.Acknowledge(ask.Receipt), closing.Token).ConfigureAwait(false);
            return;
        }
        var (answering, text, grant, now, changed) = Plans.Answered(settings.Services, asked, settings.Files, settings.Variables, answer);
        var effect = changed ? Attrs.None.With("changed", "true") : Attrs.None;
        Message? evidence = null;
        if (grant is not null)
        {
            try
            {
                await settings.GrantAsync(grant, asked.Session!.Role, asked.Declarations).ConfigureAwait(false);
                evidence = new Message(Grant, ask.Message.Message.Subject)
                {
                    Re = answer.Seq,
                    Attrs = Attrs.None.With("grant", grant.Name).With("inForce", "false"),
                };
            }
            catch (Exception e) when (e is FormatException or HalFault)
            {
                text = $"the grant could not be written at {grant.Name}: {e.Message}";
            }
            if (evidence is not null)
            {
                try
                {
                    var loaded = await ReloadAsync($$"""{"is":"grant","ask":{{ask.Message.Seq}}}""").ConfigureAwait(false);
                    await state.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if (loaded && sessions.InForce(asked))
                            evidence = evidence with { Attrs = evidence.Attrs.With("inForce", "true") };
                    }
                    finally { state.Release(); }
                }
                catch (Exception e)
                {
                    text = $"the grant was written at {grant.Name} but reload failed: {e.Message}";
                    evidence = evidence with { Text = text };
                }
            }
        }
        if (answering is not null) await Answering(ask, answering, text, effect, evidence).ConfigureAwait(false);
        else await writes.RetryAsync(() => handle.GiveBack(ask.Receipt, now ? clock.GetUtcNow() : ask.Message.Message.Deadline!.Value), closing.Token).ConfigureAwait(false);
    }

    /// <summary>Commit the grant with the answer. A record failure rolls back both, and both are written again together: the person answers once.</summary>
    async Task Answering(Read ask, string answer, string? text, Attrs? effect = null, Message? evidence = null)
    {
        var reply = new Message(Answer, ask.Message.Message.Subject) { Attrs = (effect ?? Attrs.None).With("answer", answer), Text = text };
        if (evidence is not null)
        {
            async Task<bool> CommitAsync()
            {
                // A unit is single use.
                using var unit = handle.BeginUnit();
                unit.Send(evidence);
                var ack = unit.Acknowledge(ask.Receipt, reply);
                return (await unit.CommitAsync().ConfigureAwait(false))[ack].Verdict == Verdict.Admitted;
            }
            if (!ask.Ended.IsCancellationRequested && await writes.RetryAsync(CommitAsync, closing.Token).ConfigureAwait(false)) return;
            // The file was written even if the answer is late or the unit was refused.
            await Quietly(writes.RetryAsync(() => handle.SendAsync(evidence), closing.Token)).ConfigureAwait(false);
        }
        await writes.RetryAsync(() => handle.Acknowledge(ask.Receipt, reply), closing.Token).ConfigureAwait(false);
    }

    static async Task Then(Task<Func<Task>> asked) => await (await asked.ConfigureAwait(false))().ConfigureAwait(false);

    /// <summary>The settings read again; the queues new since the last read declared; each live session resolved again from them where they changed since
    /// it was; and, where what is in force differs from what was last told, `config.changed@1` told last, with its cause (an edit on disk, a starter copy, a write and its
    /// sender, or a grant and its ask). A read the platform refuses (a file an editor holds while it saves) changes nothing and is told `config.rejected@1`,
    /// its subject the folder, its text the sentence: the watch reports the save's end, which reads again. A write's or a grant's cause is then kept, and the next reload that brings a change
    /// into force is told with it. Whether it read.</summary>
    async Task<bool> ReloadAsync(string cause)
    {
        Action apply;
        try { apply = await settings.ReadAsync(closing.Token).ConfigureAwait(false); }
        catch (HalFault e)
        {
            if (cause != Edited) kept ??= cause;
            settings.ReadFailure = $"{Scope.Folder} is not read again: {e.Message}; the files in force stay";
            await handle.SendAdmittedAsync(new Message(Rejected, Scope.Folder) { Text = settings.ReadFailure })
                .ConfigureAwait(false);
            return false;
        }
        await state.WaitAsync().ConfigureAwait(false);
        try
        {
            apply();
            await sessions.DeclareAsync(settings.Files).ConfigureAwait(false);
            await sessions.ReloadAsync(settings.Files, settings.Revision).ConfigureAwait(false);
            if (await settings.TellChangedAsync(kept ?? cause, sessions.Failures).ConfigureAwait(false)) kept = null;
        }
        finally { state.Release(); }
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
