using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    // The request loop starts sessions while other inboxes resume them. Reserve under
    // the fold's lock through the first commit. A refused or lost attempt leaves no writer.
    async Task WithFolderAsync(string folder, string id, Func<Do.Refuse?, Task> act)
    {
        Do.Refuse? refusal;
        lock (gate)
        {
            refusal = Machine.Refusal(table, folder, id);
            if (refusal is null) table = table with { Writers = table.Writers.Add(folder, new(id, 0)) };
        }
        if (refusal is not null) { await act(refusal).ConfigureAwait(false); return; }
        try { await act(null).ConfigureAwait(false); }
        finally
        {
            lock (gate)
                if (table.Writers.TryGetValue(folder, out var writer) && writer == new SessionTable.Writer(id, 0))
                    table = table with { Writers = table.Writers.Remove(folder) };
        }
    }

    // Hal opens the folder to resolve links anywhere in its path, including in the home.
    async Task<FileEntry?> FolderStatAsync(string path)
    {
        var hal = new HalClient(handle);
        var stat = await writes.RetryAsync(() => hal.StatAsync(path, writes.Deadline, cancel: stop.Token), stop.Token).ConfigureAwait(false);
        if (stat.Fault is { } fault) throw new HalFault(fault, stat.Reason);
        return stat.Value;
    }

    /// <summary>Record the start and give out its id, the start's seq, together.</summary>
    async Task StartAsync(Read read, ImmutableArray<LimitStep>? onLimit)
    {
        var id = read.Message.Seq.ToString(CultureInfo.InvariantCulture);
        var m = read.Message.Message;
        var folder = Text(m, "folder")?.Trim();
        if (string.IsNullOrEmpty(folder))
        {
            await AnswerAsync(read, Refusal(m, "a start needs a folder")).ConfigureAwait(false);
            return;
        }
        var copies = $"{home}/copies";
        string requested, root;
        FileEntry? directory;
        try
        {
            requested = canonicalFolder(folder);
            directory = await FolderStatAsync(requested).ConfigureAwait(false);
            folder = directory?.Resolved ?? requested;
            root = (await FolderStatAsync(copies).ConfigureAwait(false))?.Resolved ?? copies;
        }
        catch (Exception e) when (e is ArgumentException or HalFault)
        {
            await AnswerAsync(read, Refusal(m, e.Message)).ConfigureAwait(false);
            return;
        }
        var place = new Place(Text(m, "workspace"), Text(m, "repository"), Text(m, "room"));
        var start = new SessionFact.Requested(id, Text(m, "role")!, place, folder, m.Body, ConfigurationService.RequestedCast(m), OnLimit: onLimit)
        {
            Lease = Text(m, "lease"), ReadOnly = Text(m, "readOnly") == "true", Avoid = m.Attrs["avoid"] is Value.Texts avoid ? avoid.V : [],
            FolderIdentity = directory?.Identity, Task = Text(m, "lease") is null ? null : m.Subject,
            ReaderDoors = m.Attrs["readerDoors"] is Value.Texts extra ? extra.V : [],
            ReaderMay = m.Attrs["readerMay"] is Value.Texts may ? may.V : [],
        };
        // The managed tree includes setup, idle copies and trash, even with no writer.
        // Only Work can present a lease, and only for that exact checkout.
        var names = table.Writers.KeyComparer;
        bool Under(string path, string tree) => path.Length >= tree.Length && names.Equals(path[..tree.Length], tree)
            && (path.Length == tree.Length || path[tree.Length] == '/');
        var managed = Under(requested, copies) || Under(folder, root);
        if ((managed || start.Lease is not null || start.ReadOnly) &&
            (start.Lease is not { Length: > 0 } lease || lease.Contains('/') ||
             !names.Equals(folder, $"{root}/{lease}") || Services.From(read.Sender!) != ServicePrefix + "work"))
        {
            await AnswerAsync(read, Refusal(m, "a managed checkout needs its task lease from Work")).ConfigureAwait(false);
            return;
        }
        if (start.Lease is not null && read.Message.Seq <= handle.AtOpen(new(Requests)).Through)
        {
            await AnswerAsync(read, Refusal(m, Protocol.RuntimeProtocol.LeaseEnded)).ConfigureAwait(false);
            return;
        }
        if (start.Lease is not null && Text(m, "lessons") is { } lessons)
            start = start with { Lessons = JsonSerializer.Deserialize<ImmutableArray<Lesson>>(lessons, SessionFact.Wire) };
        // Work identifies the lost writer. Runtime alone knows which move actually happened, and which model can
        // continue it under the current role. Readers and fresh assignments always start from their own brief.
        if (start is { Lease: not null, ReadOnly: false } && Text(m, "previous") is { } previous
            && Table().TryGetValue(previous, out var writer) && writer.Close?.Fact.Failed == Protocol.RuntimeProtocol.LeaseEnded
            && names.Equals(writer.Folder, folder) && writer.Role == start.Role && writer.Handed is { } handed)
        {
            var (role, _) = await ExplainAsync(Session.Fold(null, start), null, null, stop.Token).ConfigureAwait(false);
            start = start with { Previous = previous, Asked = role is null ? null : HandOffs.Recipient(handed.To, role, Describe) };
        }
        var step = Machine.On(null, null, start).Following(read.Message.Seq);
        var reply = new Message(Started, id) { Attrs = Attrs.None.With("session", id) };
        try
        {
            await WithFolderAsync(folder, id, denied => denied is null
                ? WriteAsync(step, (u, on) => on(u.Acknowledge(read.Receipt, reply), () => Task.CompletedTask))
                : AnswerAsync(read, Refusal(m, denied))).ConfigureAwait(false);
        }
        catch (FactRefused e) { await AnswerAsync(read, Refusal(m, e.Message)).ConfigureAwait(false); }
    }

    // Configuration answers one request at a time. Take the snapshot at our turn and reserve
    // its reply before the next choice. Never hold up other starts on attachment or admission.
    readonly SemaphoreSlim choosing = new(1, 1);

    Task<T> AssignAsync<T>(string id, Func<CancellationToken, Task<T>> choose, Func<T, Cast?> destination, CancellationToken ct, bool resume = false) =>
        SerializedAsync(choosing, async until =>
        {
            var choice = await choose(until).ConfigureAwait(false);
            until.ThrowIfCancellationRequested();
            if (destination(choice) is { } cast) lock (gate) table = table.Reserve(id, cast, resume);
            return choice;
        }, ct);

    internal async Task<T> SerializedAsync<T>(SemaphoreSlim mutex, Func<CancellationToken, Task<T>> act, CancellationToken ct)
    {
        await mutex.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var expiry = new CancellationTokenSource(leases.Runtime, clock);
            using var until = CancellationTokenSource.CreateLinkedTokenSource(ct, expiry.Token);
            try { return await act(until.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (expiry.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                throw new RecordWrites.Expired();
            }
        }
        finally { mutex.Release(); }
    }

    string LoadExcept(string id)
    {
        ImmutableDictionary<string, Cast> assigned;
        lock (gate) assigned = table.Assignments;
        return AccountLoad.Body(assigned.Remove(id).Values);
    }

    async Task PrepareAsync(string id, Life life, Do.Prepare p, bool forCommand = false)
    {
        var session = Table()[id];
        (Given? Given, Handle? Agent, string? Why, long? Prepare, bool Fallback, (SessionFact.Waiting Wait, bool Waits)? Spent) opened;
        if (session.Parent is { } parent && life.Agent is null)
        {
            var (helper, stopped) = await life.PrepareAsync(p, ct => OpenHelperAsync(id, parent, p.Asked, ct, life.InHand?.Verb is Verb.Resume),
                atLimit: session.LimitWait is not null).ConfigureAwait(false);
            if (stopped)
            {
                if (helper.Agent is { } late) await late.DisposeAsync().ConfigureAwait(false);
                if (helper.Given?.Consumer is { } consumer)
                    await writes.RetryAsync(() => ConfigurationService.EndConsumerAsync(handle, consumer, id, "the open was stopped"), life.Token).ConfigureAwait(false);
                life.Token.ThrowIfCancellationRequested();
                if (life.InHand?.Verb is not Verb.Resume) return;
                helper.Why = "the open was stopped";
            }
            opened = (helper.Given, helper.Agent, helper.Why, null, false, null);
        }
        else
        {
            opened = await PrepareAttemptAsync(session, life, p, life.Agent).ConfigureAwait(false);
            // Work owns the vacancy deadline. Release the assignment lock while
            // waiting for a usable cast and keep the session responsive to Stop.
            while (session.ReadOnly && session.ReaderDoors.IsEmpty && opened.Why is not null)
            {
                var (_, stopped) = await life.PrepareAsync(p, async token =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), clock, token).ConfigureAwait(false);
                    return true;
                }).ConfigureAwait(false);
                if (stopped) return;
                opened = await PrepareAttemptAsync(session, life, p, life.Agent).ConfigureAwait(false);
            }
        }
        if (opened.Why is { } why)
        {
            // A parked session owes no turn to a terminal press. Refuse just that Run.
            if (!forCommand) await StepAsync(id, life, new Input.Unprepared(why)).ConfigureAwait(false);
            return;
        }
        life.Prepared = p.Attempt;
        life.Summary = null;
        var agent = life.Agent = opened.Agent!;
        var given = opened.Given!;
        // A helper takes its first pin from its parent's record. Later preparations use its own.
        var pin = session.Instructions ?? (session.Parent is { } owner ? Table()[owner.Session].Instructions
            : Lesson.Include(given.Instructions, session.Lessons));
        given = given with { Instructions = pin };
        life.Given = given;
        if (life.Work is null && p.Work is { } entered)
        {
            var (receipt, stopped) = await life.PrepareAsync(p, ct => ResumeAsync(agent, id, entered, ct)).ConfigureAwait(false);
            if (receipt is not null) life.Offer(receipt);
            if (stopped) return;
        }
        if (!await life.Direct.ReclaimAsync(life, p, (work, ct) => ResumeAsync(agent, id, work, ct)).ConfigureAwait(false)) return;
        life.Provider = Provider(given.Cast);
        life.Token.ThrowIfCancellationRequested();
        // Record the effective attempt after combining any inherited settings.
        var attempt = new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, agent.Consumer, !given.Queues.IsEmpty)
        {
            Re = opened.Prepare,
            Hashes = opened.Prepare is null ? null : new(given.ProfileHash, given.GivenHash, given.Revision),
            Resolved = given.Cast, Fallback = opened.Fallback, ReviseOnce = given.ReviseOnce,
        };
        await StepAsync(id, life, new Input.Prepared(attempt, session.PendingBrief is null ? null : pin, opened.Spent?.Wait, opened.Spent?.Waits ?? true))
            .ConfigureAwait(false);
    }

    async Task<(Given? Given, Handle? Agent, string? Why)> OpenHelperAsync(string id, Parent parent, Cast? asked, CancellationToken opening, bool resume)
    {
        opening.ThrowIfCancellationRequested();
        var attempt = await AttemptAsync(parent.Session).WaitAsync(opening).ConfigureAwait(false);
        if (attempt is null || opening.IsCancellationRequested) return (null, null, "the parent has no consumer");
        var session = Table()[id];
        async Task<Given> Choose(CancellationToken ct)
        {
            if (session.Selected is not { } selected)
                return await ForRunAsync(attempt.Given, asked, cast => ExplainAsync(session, cast, null, ct)).ConfigureAwait(false);
            var (choice, why) = await ExplainAsync(session, selected.Cast, session.Limits.Moving?.Except, ct,
                automatic: selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
            return choice is null ? attempt.Given with { Refusal = why } : attempt.Given.WithCastFrom(choice);
        }
        var given = await AssignAsync(id, Choose, g => g.Refusal is null ? g.Cast : null, opening, resume).ConfigureAwait(false);
        if (given.Refusal is { } why) return (null, null, why);
        var open = ConfigurationService.OpenConsumer(id, given.ConsumerAttrs("helper", id, session.Place).With("role", session.Role));
        var answer = await writes.RetryAsync(() => attempt.Agent.CallAsync(open, cancel: opening), opening).ConfigureAwait(false);
        if (answer.Made is not { } consumer) return (null, null, Machine.Why(answer));
        Handle? agent;
        try { agent = await attach(consumer, opening).ConfigureAwait(false); }
        // The consumer already exists. Return its id so the stopped preparation can end it.
        catch (OperationCanceledException) when (opening.IsCancellationRequested) { agent = null; }
        return (given with { Consumer = consumer, Queues = given.Queues.Clear() }, agent, null);
    }

    // A move reuses the consumer so a held take and the helper tree stay attached.
    async Task<(Given? Given, Handle? Agent, string? Why, long? Prepare, bool Fallback, (SessionFact.Waiting, bool)? Spent)> PrepareAttemptAsync(
        Session session, Life life, Do.Prepare p, Handle? reuse)
    {
        var id = session.Id;
        var selected = session.Selected;
        Answer prepared = null!;
        string? vacancy = null;
        (SessionFact.Waiting, bool)? held = null;
        var given = await AssignAsync(id, async ct =>
        {
            if (session.ReadOnly && selected is null)
            {
                var choice = await ReaderAsync(session, ct).ConfigureAwait(false);
                if (choice.Given is not { } reader) { vacancy = choice.Why; return null; }
                selected = (reader.Cast, reader.Pinned);
            }
            var cast = selected?.Cast ?? p.Asked;
            var automatic = selected is { Pinned: false, Cast.Account: not null };
            ImmutableArray<string> except = session.Limits.Moving?.Except ?? [];
            Task<Answer> Prepare(Cast? asked, ImmutableArray<string> excluded, bool chosen) => Configured(ConfigurationService.Prepare, id, p.Attempt,
                p.Role, p.Place, ct, asked, excluded, reuse?.Consumer, session.Parent is not null, chosen);
            bool Ready() => prepared.Reply?.Message.Kind == ConfigurationService.Prepared;
            // Every attempt rechecks the latest record. An automatic choice leaves a spent account when another is ready.
            var spent = await SpentAsync(session, cast, ct).ConfigureAwait(false);
            ImmutableArray<string> names = [.. spent.Select(a => a.Account)];
            var avoided = automatic && names.Contains(cast!.Account!) ? cast with { Account = null } : cast;
            prepared = await Prepare(avoided, [.. except.Union(names)], automatic && avoided == cast).ConfigureAwait(false);
            if (spent.IsEmpty || Ready() || prepared.Word == Kinds.Ended)
                return Ready() ? Given.FromBody(prepared.Reply!.Message.Body) : null;
            // None is ready. The account that frees first, or the pin, is known spent: onLimit decides on it before anything
            // is prepared or admitted. A person's resume, an existing wait, a move and a settling reopen go on as chosen.
            AccountUsage.Reset? Known(Cast c) => spent.FirstOrDefault(a => a.Reset.Last.Provider == c.Provider && a.Account == c.Account).Reset;
            var decides = session.Limits.Wait is null && session.Limits.Moving is null && !session.Inactive
                && life.InHand?.Verb is not Verb.Resume && !session.Waiting.Any(n => session.EntryAt(n).Kind == Entry.Message);
            SessionFact.Waiting? earlier = null;
            (Cast? Cast, ImmutableArray<string> Except, bool Automatic) target = (automatic ? cast! with { Account = null } : cast, [.. except.Union(names.Skip(1))], false);
            var (looked, _) = decides ? await ExplainAsync(session, target.Cast, target.Except, ct).ConfigureAwait(false) : default;
            if (looked is not null && Known(looked.Cast) is { } first)
            {
                var plan = MovePlan.Choose(session, looked.Cast, first.Next, session.Limits.OnLimit ?? looked.OnLimit, looked, clock.GetUtcNow(), policy.Reserve,
                    Describe, [.. Avoided(session).OfType<string>()]);
                var choice = plan as MovePlan.Decision ?? await ResolveAsync(session, plan, ct).ConfigureAwait(false);
                earlier = choice.Earlier;
                if (choice.Move is { } move) target = (move.To, move.Except, !move.Pinned && move.To.Account is not null);
            }
            prepared = await Prepare(target.Cast, target.Except, target.Automatic).ConfigureAwait(false);
            if (!Ready() && prepared.Word != Kinds.Ended) prepared = await Prepare(cast, except, automatic).ConfigureAwait(false);
            if (!Ready()) return null;
            var chosen = Given.FromBody(prepared.Reply!.Message.Body);
            if (decides && Known(chosen.Cast) is { } reset)
                held = (earlier ?? reset.Waiting(id), Machine.Waits(session.Limits.OnLimit ?? chosen.OnLimit));
            return chosen;
        }, g => g?.Cast, life.Token, resume: life.InHand?.Verb is Verb.Resume).ConfigureAwait(false);
        if (given is null)
        {
            if (vacancy is not null) return (null, null, vacancy, null, false, null);
            if (prepared.Word == Kinds.Ended) life.Token.ThrowIfCancellationRequested();
            return (null, null, prepared.Reply?.Message.Text ?? Machine.Why(prepared), null, false, null);
        }
        var agent = reuse ?? await attach(given.Consumer!.Value, life.Token).ConfigureAwait(false);
        var fallback = session.ReadOnly && FallsBack(Avoided(session), Describe(given.Cast)?.Maker(given.Cast.Model));
        return (session.Parent is null ? given : life.Given!.WithCastFrom(given), agent, null, prepared.Seq, fallback, held);
    }

    // This provider's spent accounts, in order of their next availability.
    // Only then is an unnamed provider looked up, so an ordinary start with nothing spent asks configuration once.
    async Task<ImmutableArray<(string Account, AccountUsage.Reset Reset)>> SpentAsync(Session session, Cast? cast, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var spent = AccountsAt(session).Where(a => a.Key.Account is not null && a.Value.Limit?.Next > now).ToArray();
        if (spent.Length == 0) return [];
        var provider = cast?.Provider ?? (await ExplainAsync(session, null, null, ct).ConfigureAwait(false)).Choice?.Cast.Provider;
        return [.. spent.Where(a => a.Key.Provider == provider).OrderBy(a => a.Value.Limit!.Next).Select(a => (a.Key.Account!, a.Value.Limit!))];
    }

    static Message ResumeTake(string id, WorkItem work) =>
        new(Kinds.TakeResume, id) { Body = JsonSerializer.Serialize(work, SessionFact.Wire) };

    async Task<Receipt?> ResumeAsync(Handle reader, string id, WorkItem work, CancellationToken ct = default)
    {
        var resume = ResumeTake(id, work);
        var answer = await writes.RetryAsync(() => reader.CallAsync(resume, cancel: ct), ct).ConfigureAwait(false);
        return answer.Resumed is { } read ? new(read, Renewing(reader, read)) : null;
    }

    async Task<(Given? Choice, string? Error)> ExplainAsync(Session s, Cast? cast, IEnumerable<string>? except, CancellationToken ct, bool automatic = false)
    {
        var answer = await Configured(ConfigurationService.Explain, s.Id, s.Attempt, s.Role, s.Place, ct, cast, except, automatic: automatic).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply) return (Given.FromBody(reply.Body), null);
        return (null, answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    // A helper or summary keeps the attempt's account unless it changes provider.
    internal static async Task<Given> ForRunAsync(Given attempt, Cast? request, Func<Cast, Task<(Given? Choice, string? Error)>> explain)
    {
        if (request is null) return attempt;
        if (request.Provider == attempt.Cast.Provider)
            return request.OnAccount(attempt.Cast.Account) is { } cast
                ? attempt with { Cast = cast, Pinned = attempt.Pinned || request.Account is not null }
                : attempt with { Cast = request, Refusal = "the same provider cannot use another account in this attempt" };
        if (request.Provider is null) return attempt with { Cast = request, Refusal = "no provider is cast for it" };
        var (choice, why) = await explain(request).ConfigureAwait(false);
        return choice is null ? attempt with { Cast = request, Refusal = why } : attempt.WithCastFrom(choice);
    }

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place, withdrawn where it is stopped.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, string? role = null, Place? place = null, CancellationToken stopped = default, Cast? cast = null,
        IEnumerable<string>? except = null, long? reuse = null, bool helper = false, bool automatic = false)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("role", role), ("workspace", place?.Workspace), ("repository", place?.Repository),
            ("room", place?.Room), ("provider", cast?.Provider), ("model", cast?.Model), ("effort", cast?.Effort), ("account", cast?.Account)])
            if (value is not null) attrs = attrs.With(name, value);
        if (except is not null) attrs = attrs.With("except", Value.List(except));
        if (automatic) attrs = attrs.With("selection", "automatic");
        if (reuse is { } consumer) attrs = attrs.With("reuse", consumer).With("kind", helper ? "helper" : "agent");
        var deadline = writes.Deadline;
        return writes.RetryAsync(() => handle.CallAsync(new Message(kind, id)
        {
            Request = true, Deadline = deadline, Attrs = attrs, Body = kind == ConfigurationService.Release ? "" : LoadExcept(id),
        }, cancel: stopped), stopped, deadline);
    }
}
