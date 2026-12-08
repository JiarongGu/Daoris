using Daoris.Drivers;
using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Sessions;

/// <summary>The sessions as rows: kind `line`, its parts as children of kind `part`, published through the kernel's <see cref="RowFeed"/>; a row no longer
/// published (a queued word said or taken back) is removed.</summary>
internal sealed class SessionRows : IRowSource
{
    public const string HandOver = "hand-over:", MainClass = "main";   // the verb of handing a session to the agent after the colon
    public const string SessionRowKind = "line", PartKind = "part", WordKind = "word", OutputKind = "output", CallsEarlier = "calls-earlier", QuestionsEarlier = "questions-earlier", SpokeEarlier = "spoke-earlier";

    readonly ISessionDeeds deeds;
    readonly Func<string?, Words> who;
    readonly RowFeed feed;

    public SessionRows(Func<IReadOnlyList<(string Id, string Title, SessionState State, IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> Facts, IReadOnlyList<(string Tool, int Count, DateTimeOffset Last)> Allowed, IReadOnlyDictionary<int, PartFigures> Figures, (string Name, Words Why, DateTimeOffset Until)? Machine, string? Asked)>> states, ISessionDeeds deeds, TimeProvider clock, Func<string?, Words> who,
        Func<IReadOnlySet<string>> stands, Func<string, long>? questionsEarlier = null)
    {
        this.who = who;
        earlier = questionsEarlier;
        this.deeds = deeds;
        feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds(), () => { var standing = stands(); var ready = deeds.ReadyAgents(); return [.. states().SelectMany(s => Describe(s.Id, s.Title, s.State, deeds.Limit(s.Id, s.State), s.Figures, who, earlier?.Invoke(s.Id) ?? 0, s.Machine, s.Asked, [.. ready.Where(agent => agent != s.State.Parts.LastOrDefault()?.Agent)], StoryRows.Earlier(s.Facts))
            .Concat(StoryRows.Of(s.Id, s.Title, s.Facts, who, s.State.Parts)).Concat(StoryRows.Calls(s.Id, s.Facts, who, s.Allowed, standing)))]; });
    }

    /// <summary>How many of a session's ended questions Work no longer shows as rows, which the session's row counts.</summary>
    readonly Func<string, long>? earlier;

    public string Kind => SessionRowKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (feed.Find(press.RowId) is not { } row) return Refuse(SessionManagerWords.RefusedRow, ("id", press.RowId));
        if (!row.Offers(press.Verb)) return Refuse(SessionManagerWords.RefusedVerb, ("verb", press.Verb));
        var session = SessionOf(row.Id);
        var by = press.By ?? Actor.Anonymous;
        string? Payload(string name) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) ? v.GetString() : null;
        try
        {
            switch (press.Verb)
            {
                case "stop": await deeds.StopAsync(session, by, ct); break;
                case "stop-turn": await deeds.StopTurnAsync(session, by, ct); break;
                case "finish": await deeds.FinishAsync(session, by, ct); break;
                case "go-on": await deeds.GoOnAsync(session, by, ct); break;
                case var handing when handing.StartsWith(HandOver, StringComparison.Ordinal):   // one act for each agent offered: the verb names it, so no payload does
                    await deeds.HandOverAsync(session, handing[HandOver.Length..], by, ct);
                    break;
                case "remove": await deeds.WithdrawAsync(session, WordOf(row.Id), by, ct); break;
                case "send-now": await deeds.SendNowAsync(session, WordOf(row.Id), by, ct); break;
                default:   // say, say-now and edit carry root's words
                    if (Payload("words") is not { } words || string.IsNullOrWhiteSpace(words)) return Refuse($"lines.refused.{press.Verb}.words");
                    await (press.Verb == "edit" ? deeds.RewordAsync(session, WordOf(row.Id), words, by, ct) : deeds.SayAsync(session, words, press.Verb == "say-now" ? Level.Now : Level.Ordinary, by, ct, Payload("place")));
                    break;
            }
        }
        catch (SessionRefusedException e) { return new Answer(null, new Words($"lines.refused.{press.Verb}.{e.Reason}", e.Args.Count == 0 ? null : e.Args)); }   // each act's refusals are its own keys
        return new Answer(feed.Find($"{SessionRowKind}/{session}") ?? throw new KeyNotFoundException(session), null) { Made = press.Verb == "say" && row.Class == MainClass ? $"session/{session}" : null };   // her words open her session
    }

    /// <summary>The session a row belongs to: `line/id` for a session, `kind/id/n` for what stands under it.</summary>
    static string SessionOf(string id)
    {
        var from = id.IndexOf('/') + 1;
        return id[..(from - 1)] == SessionRowKind ? id[from..] : id[from..id.LastIndexOf('/')];
    }

    static int WordOf(string id) => int.Parse(id[(id.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture);

    public void Refresh() => feed.Refresh();

    static Answer Refuse(string key, params (string, string)[] args) => new(null, SessionManagerWords.Say(key, args));

    /// <summary>Whether the session waits at the limit its last part ended on: only then do the accounts say when it goes on, and which other is ready.</summary>
    public static bool AtLimit(SessionState state) => state.Waits == Session.PlaceWait && state.Parts.LastOrDefault() is { Ended: "Limit" or "Parked" };

    static Dictionary<string, string> Args(params (string Name, string Value)[] args) => args.ToDictionary(a => a.Name, a => a.Value);

    /// <summary>The session's row, a row for each of its parts (each with the output it has given) and one for each word root still has queued. `limit` is what
    /// the accounts say of a session that waits at a limit, read by the caller. `askedOf` is the repository of a session it asked that has not answered. `machine` is why its next part waits for the machine and until when, read live from its ask. Since is when the session came to stand where it stands; a wait's instant is its Deadline.</summary>
    public static IEnumerable<Row> Describe(string session, string title, SessionState state, LimitView? limit = null, IReadOnlyDictionary<int, PartFigures>? figures = null, Func<string?, Words>? who = null, long questionsEarlier = 0, (string Name, Words Why, DateTimeOffset Until)? machine = null, string? askedOf = null, IReadOnlyList<string>? handTo = null, long storyEarlier = 0)
    {
        var id = $"{SessionRowKind}/{session}";
        limit = AtLimit(state) ? limit : null;
        var (rowState, waits, deadline) = state switch
        {
            { Tip: not null } => (RowState.Done, null, null),
            { UnchangedBy: not null } => (RowState.Done, null, null),
            { Stopped: not null } => (who?.Invoke(state.StoppedBy).Key == "actor.root" ? RowState.Stopped : RowState.Failed, null, null),   // root stopped it, or Daoris gave up on it
            { RootAsks.Count: > 0 } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsPermission), null),
            _ when machine is { } held => (RowState.Waiting, new Text(held.Why, null), (DateTimeOffset?)held.Until),   // its next part waits for the machine, read live from its ask: why, and until when it may
            { Waits: Session.TransientWait } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsTransient, Args(("try", state.Tries.ToString(CultureInfo.InvariantCulture)))), state.RetryAt),
            { TransientAsk: "supervisor", Waits: "ended:Transient" } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsTransientSpent), null),
            { Waits: { } w } when w.StartsWith("ended:", StringComparison.Ordinal) => (RowState.NeedsYou, new Text(new Words(SessionManagerWords.WaitsEnded, null, new Dictionary<string, Words> { ["kind"] = SessionManagerWords.Ended(w["ended:".Length..]) }), null), null),
            { Waits: Session.PlaceWait, Failures: > 0, FailedAgent: { } agent } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsRetryAccount, Args(("agent", agent))), null),   // no account of the agent ready: its own words, not the exception's English
            { Waits: Session.PlaceWait, Failures: > 0 } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsRetry, Args(("why", state.FailedWhy ?? ""))), null),
            { Waits: Session.PlaceWait } when limit is not null =>
                (RowState.Waiting, Text.Of(limit.At is null ? SessionManagerWords.WaitsLimitUnknown : SessionManagerWords.WaitsLimit, Args(("account", limit.Account))), limit.At),
            { Waits: Session.PlaceWait } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsPlace), null),
            { Waits: Session.StallWait } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsStalled), null),
            { Waits: { } w } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsFault, Args(("why", w["fault:".Length..]))), null),
            { StoppedTurn: not null } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsStopped), null),
            { Running: true } => (RowState.Working, null, null),
            { Uncertain.Count: > 0 } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsUncertain, Args(("count", state.Uncertain.Count.ToString(CultureInfo.InvariantCulture)))), null),
            { Asked: "nobody" } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsNobody), null),
            { Asked: "supervisor" } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsSupervisor), state.AskedUntil),
            { SaidDone: true, Submitted: null, Running: false } => (RowState.NeedsYou, Text.Of(SessionManagerWords.WaitsDone), null),   // the builder said nothing needs changing: Finish ends it
            { Parked: true } when askedOf is not null => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsPart, Args(("repo", askedOf))), (DateTimeOffset?)null),   // the session it asked of another repository not yet heard
            { Parked: true } when state.OpenSays.Any() => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsSay), (DateTimeOffset?)null),
            { Parked: true, Submitted: not null } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsLanding), (DateTimeOffset?)null),
            { Parked: true } => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsParked), (DateTimeOffset?)null),
            _ => (RowState.Waiting, Text.Of(SessionManagerWords.WaitsWord), (DateTimeOffset?)null),   // its part between turns, or its first not yet open
        };
        // Stopping the session is held to confirm; finishing it (Daoris tells the builder to wrap up at the turn's end, waking a parked one) and stopping its turn (while one runs) are presses of their own.
        RowAction[] goOn = limit?.Ready is { } ready ? [SessionManagerWords.Do("go-on", SessionManagerWords.ActGoOn, false, false, ("account", ready))] : [];
        var standing = state.Started.Standing;   // it has no landing to finish and no session to stop: only its turn stops
        RowAction[] finish = state.Finishing || standing ? [] : [SessionManagerWords.Do("finish", SessionManagerWords.ActFinish, false)];
        RowAction[] end = standing ? [] : [SessionManagerWords.Do("stop", SessionManagerWords.ActStop, true)];
        RowAction[] stopTurn = state.Running ? [SessionManagerWords.Do("stop-turn", SessionManagerWords.ActStopTurn, false)] : [];
        IReadOnlyList<RowAction> acts = state.Over ? [] : [.. (handTo ?? []).Select(agent => new RowAction(HandOver + agent, SessionManagerWords.Say(SessionManagerWords.ActHandTo, ("agent", agent)), false, false, SessionManagerWords.Say(SessionManagerWords.ActHandOverTip), SessionManagerWords.Say(SessionManagerWords.ActHandOver))), .. goOn, .. finish, .. stopTurn, .. end];
        // What root says to a live session goes in a box of its own: saying is the form's send (at the end of the turn) or its urgent send (now), not one of the session's other acts.
        var form = state.Over ? null : new FormSpec(SessionManagerWords.Do("say", SessionManagerWords.ActSay, false), "words", SessionManagerWords.Say(SessionManagerWords.FormWords), 3,
            Urgent: SessionManagerWords.Do("say-now", SessionManagerWords.ActSayNow, false));
        var parts = state.Parts.Select(p => PartRow(session, p, state, limit, figures?.GetValueOrDefault(p.Id), who)).ToList();
        // A session is published under its ledger session's id: what a landing and a question about it name. It counts the calls its story no longer shows as rows, and the
        // questions about it Work no longer shows.
        var earlier = new Dictionary<string, long>();
        if (state.Calls > StoryRows.CallsShown) earlier[CallsEarlier] = state.Calls - StoryRows.CallsShown;
        if (questionsEarlier > 0) earlier[QuestionsEarlier] = questionsEarlier;
        if (storyEarlier > 0) earlier[SpokeEarlier] = storyEarlier;
        // Named by its repository, never its id; a standing session is its owner's main session, titled in the catalogue (its title is the key) and bearing how its newest part is cast.
        yield return new Row(id, SessionRowKind, 0, standing ? Text.Of(title) : Text.Written(title), standing ? parts.LastOrDefault()?.Detail : Text.Written(state.Started.Repo), rowState, waits, state.StateSince, deadline,
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: session, Form: form,
            Figures: earlier.Count == 0 ? null : earlier, Class: standing ? MainClass : null);
        foreach (var part in parts)
        {
            yield return part;
            yield return OutputRow(session, part, state);
        }
        foreach (var reported in state.Parts.SelectMany(p => Reported(session, p, figures?.GetValueOrDefault(p.Id)))) yield return reported;
        // The accounts the session ran on, the newest part's last (Since), each naming its account's row: the usage card and its ring show their windows.
        foreach (var account in state.Parts.GroupBy(p => p.AccountId).OrderBy(g => g.Max(p => p.Id)))
            yield return new Row($"fact/{session}/account/{account.Key}", "fact", 0, Text.Of(SessionManagerWords.FactAccount), Text.Written(account.Last().Account), RowState.Idle, null, account.Last().At, null, [],
                new Evidence("read", state.Since, null), [account.Key], Shape.Fact, session, Class: "account");
        foreach (var word in state.Queued) yield return WordRow(session, word, state);
        foreach (var word in state.Told) yield return ToldRow(session, word, state);
        // Where the session runs, for the panes: its repository, the access its builder has (from the part that last opened) and, once it has, where it landed.
        Row Fact(string name, string key, Text detail) => new($"fact/{session}/{name}", "fact", 0, Text.Of(key), detail, RowState.Idle, null, null, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, session, Class: name);
        if (!standing) yield return Fact("repo", SessionManagerWords.FactRepo, Text.Written(state.Started.Repo));
        if (state.Parts.LastOrDefault(p => p.Access is not null) is { Access: { } access } opened)   // the mode the agent last reported, in words; its own id for it under it
        {
            var said = opened.Mode is { Length: > 0 } mode ? new Row($"fact/{session}/access/said", "fact", 0, Text.Written(mode), Text.Of(SessionManagerWords.AccessSaid), RowState.Idle, null, null, null, [],
                new Evidence("read", state.Since, null), [], Shape.Inline, session, Class: "access-said") : null;
            var (key, named) = access switch   // the mode named by the Kernel's one word for it (`mode.<id>`), what its asks come to in SessionManager' own
            {
                "full" => (SessionManagerWords.AccessFull, "full"), "readonly" => (SessionManagerWords.AccessRead, null), "own" => (SessionManagerWords.AccessOwn, "own"), "review" => (SessionManagerWords.AccessReview, "own"),
                "asks" => (opened.PreAllowed ? SessionManagerWords.AccessAsksAllowed : SessionManagerWords.AccessAsks, "ask"), _ => (SessionManagerWords.AccessUnreported, (string?)null),
            };
            yield return Fact("access", SessionManagerWords.FactAccess, new Text(new Words(key, null, named is null ? null : new Dictionary<string, Words> { ["mode"] = new("mode." + named) }), null))
                with { Children = said is null ? [] : [said.Id] };
            if (said is not null) yield return said;
        }
        if (state.Landing is { } landed) yield return Fact("landed", SessionManagerWords.FactLanded, Text.Written(landed.Line));
        foreach (var kept in state.Kept ?? []) yield return Fact("kept/" + kept, SessionManagerWords.FactKept, Text.Written(kept)) with { Title = Text.Of(SessionManagerWords.FactKept, new Dictionary<string, string> { ["branch"] = kept }), Detail = null };   // never lost: why it stays
        if (state is not { Work: { } work, Tidied: true }) yield break;   // what landed, as a held copy's are (the Changes pane), once the copy that stated them is returned
        Row Change(string id, string @class, Text title, Text detail, Dictionary<string, long>? figures = null) =>
            new($"landed/{session}/{id}", "change", 0, title, detail, RowState.Idle, null, state.Since, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, session, Class: @class, Figures: figures);
        yield return Change("commit", "commit", Text.Written(work.Message), Text.Written(work.Commit[..Math.Min(7, work.Commit.Length)]));
        foreach (var f in work.Files)
            yield return Change($"file/{Uri.EscapeDataString(f.Path)}", "file", Text.Written(f.Path), f.Binary ? Text.Of("copies.file.binary")
                : Text.Of("copies.file", Args(("added", f.Added.ToString(CultureInfo.InvariantCulture)), ("removed", f.Removed.ToString(CultureInfo.InvariantCulture)))),
                new() { ["added"] = f.Added, ["removed"] = f.Removed });
    }

    /// <summary>A word root has queued, labelled with what it truly waits for: the turn's end, their next word after a stopped turn, or the session going on.</summary>
    static Row WordRow(string session, WordView word, SessionState state) =>
        new($"{WordKind}/{session}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Written(word.Words),
            Text.Of(state.Running ? SessionManagerWords.WordQueued : state.StoppedTurn is not null ? SessionManagerWords.WordNextWord : SessionManagerWords.WordHeld), RowState.Waiting, null, null, null,
            [SessionManagerWords.Do("send-now", SessionManagerWords.ActSendNow, false), SessionManagerWords.Do("remove", SessionManagerWords.ActRemove, false)],
            new Evidence("read", state.Since, null), [], Shape.Form, session,
            Form: new FormSpec(SessionManagerWords.Do("edit", SessionManagerWords.ActEdit, false), "words", SessionManagerWords.Say(SessionManagerWords.FormWords), 3, Initial: word.Words));

    /// <summary>A word of Daoris's own that waits for the turn: its subject in the catalogue's words (what the builder or the assistant is told stands in its turn, as written), root may take it back and may not change it.</summary>
    static Row ToldRow(string session, WordView word, SessionState state) =>
        new($"{WordKind}/{session}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Of("lines.story." + word.Key!.Split('/')[0]),
            Text.Of(state.Running ? SessionManagerWords.WordQueued : state.StoppedTurn is not null ? SessionManagerWords.WordNextWord : SessionManagerWords.WordHeld), RowState.Waiting, null, null, null,
            [SessionManagerWords.Do("remove", SessionManagerWords.ActRemove, false)], new Evidence("read", state.Since, null), [], Shape.Inline, session);

    /// <summary>What a part gave, read from the facts: its last message of a turn, as a text that scrolls inside its own box.</summary>
    static Row OutputRow(string session, Row part, SessionState state)
    {
        var number = part.Id[(part.Id.LastIndexOf('/') + 1)..];
        var last = state.Turns.LastOrDefault(t => t.Part.ToString(CultureInfo.InvariantCulture) == number) is { } turn ? turn.Rest is null ? turn.Last : turn.Last + "…" : null;   // the file is the builder's, never a row's
        return new Row(part.Children[0], OutputKind, 0, string.IsNullOrEmpty(last) ? Text.Of(SessionManagerWords.PartSilent) : Text.Written(last), null, RowState.Idle, null, null, null, [],
            new Evidence("read", part.Evidence.AsOf, null), [], Shape.Well, session);
    }

    /// <summary>What a part's agent reports, for the Agents pane (a start's opened body), a row of each named by its part: its context now (opened: what Daoris
    /// sent it, by Daoris's own estimate, and the rest the agent's own), the servers Daoris gave its session (opened: each with the calls through it), and its
    /// tokens summed over its turns (opened: by model). Where the agent has reported nothing yet a figure is *not reported*, never a zero; what is kept in memory
    /// alone (the context, the servers) is *not kept across a restart* for a part opened before this host began (no figures), while its tokens are the facts'.</summary>
    static IEnumerable<Row> Reported(string session, PartView part, PartFigures? f)
    {
        var n = part.Id.ToString(CultureInfo.InvariantCulture);
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);   // grouped, as both catalogues write a figure
        static Dictionary<string, long> Counts(Spent t) => new() { ["input"] = t.Input, ["cached"] = t.Cached, ["output"] = t.Output };
        static Text Tokens(Spent t) => Text.Of(SessionManagerWords.Tokens, Args(("input", N(t.Input)), ("cached", N(t.Cached)), ("output", N(t.Output))));
        var name = Text.Of(SessionManagerWords.PartName, Args(("agent", part.Agent), ("part", n)));
        Row Fact(string id, string kind, Text title, Text? detail, Dictionary<string, long>? figures = null, IReadOnlyList<string>? children = null, RowState state = RowState.Idle) =>
            new(id, kind, 0, title, detail, state, null, part.At, null, [], new Evidence("read", part.At, part.Tier), children ?? [], Shape.Fact, session, Figures: figures);

        var context = $"context/{session}/{n}";
        var sent = f is null ? new List<Row>() : new[] { (SessionManagerWords.SentBrief, "brief", f.Daoris), (SessionManagerWords.SentTools, "tools", f.Tools), (SessionManagerWords.SentWords, "words", f.Root) }
            .Where(s => s.Item3 > 0).Select(s => Fact($"{context}/{s.Item2}", "sent", Text.Of(s.Item1), Text.Of(SessionManagerWords.SentEstimate, Args(("tokens", N(s.Item3))))))
            .Append(Fact($"{context}/own", "sent", Text.Of(SessionManagerWords.SentOwn), null)).ToList();
        var share = f is { Used: { } used, Size: { } size and > 0 } ? (long)Math.Round(100.0 * used / size) : (long?)null;
        yield return Fact(context, "context", name, f is null ? Text.Of(SessionManagerWords.NotKept) : share is null ? Text.Of(SessionManagerWords.NotReported)
            : Text.Of(SessionManagerWords.ContextShare, Args(("share", N(share.Value)), ("used", N(f.Used!.Value)), ("size", N(f.Size!.Value)))), share is null ? null : new() { ["share"] = share.Value }, [.. sent.Select(s => s.Id)]);
        foreach (var s in sent) yield return s;

        // A server Daoris gave: *given* until a call through it ends, then *answered*, or *failed* once every call through it failed (Daoris's own server, which it
        // saw reached, is never failed: a call's error there is its tool's); its figure counts the calls that ended, by call id.
        var servers = f is null ? new List<Row>() : f.Servers.Select(s =>
        {
            var (state, key) = s.Value.Ended.Count == 0 ? (RowState.Idle, s.Value.Connected ? SessionManagerWords.ServerConnected : SessionManagerWords.ServerGiven)
                : !s.Value.Connected && s.Value.Ended.Values.All(e => e == CallState.Failed) ? (RowState.Failed, SessionManagerWords.ServerFailed) : (RowState.Done, SessionManagerWords.ServerAnswered);
            return Fact($"server/{session}/{n}/{s.Key}", "server", Text.Written(s.Key), Text.Of(key, Args(("calls", N(s.Value.Ended.Count)))), new() { ["calls"] = s.Value.Ended.Count }, state: state);
        }).ToList();
        yield return Fact($"mcp/{session}/{n}", "mcp", name, f is null ? Text.Of(SessionManagerWords.NotKept) : Text.Of(SessionManagerWords.McpGiven, Args(("count", N(servers.Count)))),
            f is null ? null : new() { ["servers"] = servers.Count }, [.. servers.Select(s => s.Id)]);
        foreach (var s in servers) yield return s;

        var usage = $"usage/{session}/{n}";
        var models = (part.Used?.ByModel ?? new Dictionary<string, Spent>()).OrderBy(m => m.Key, StringComparer.Ordinal)
            .Select(m => Fact($"{usage}/{m.Key}", "model", Text.Written(m.Key), Tokens(m.Value), Counts(m.Value))).ToList();
        yield return Fact(usage, "usage", name, part.Used is { } t ? Tokens(t) : Text.Of(SessionManagerWords.NotReported), part.Used is { } c ? Counts(c) : null, [.. models.Select(m => m.Id)]);
        foreach (var m in models) yield return m;
    }

    static Row PartRow(string session, PartView part, SessionState state, LimitView? limit, PartFigures? figures, Func<string?, Words>? who)
    {
        var args = new Dictionary<string, string> { ["account"] = part.Account };
        // The actor's own session (its role and agent, `Actors.Describe`) heads the part's detail; a tier not reported and how it ended are the catalogue's words.
        var said = new Dictionary<string, Words>();
        if (part.Tier is { } tier) args["tier"] = tier;
        else said["tier"] = new Words(SessionManagerWords.TierUntold);
        if (part.Ended is { } kind) said["kind"] = SessionManagerWords.Ended(kind);
        if (who is not null) said["actor"] = who(part.Actor);
        var detail = new Text(new Words(part.Ended is null ? SessionManagerWords.PartRunning : SessionManagerWords.PartEnded, args, said), null);
        var running = part.Ended is null && state.Running;
        var rowState = part.Ended switch { null => running ? RowState.Working : RowState.Idle, "Done" or "Cancelled" or "Parked" => RowState.Done, _ => RowState.Failed };
        // What the part does now: it asks root's leave, it is in a tool (a call its agent reported is open in the turn), it thinks, it is between turns, it is at
        // its limit (until the deadline, where a reset is known), or it has ended.
        var atLimit = part.Ended == "Limit" && limit is not null && state.Parts[^1].Id == part.Id;
        var now = part.Ended switch
        {
            null when state.RootAsks.Count > 0 => Text.Of(SessionManagerWords.PartPermission),
            null when running && figures?.InTool == true => Text.Of(SessionManagerWords.PartTool),
            null => Text.Of(running ? SessionManagerWords.PartThinking : SessionManagerWords.PartIdle),
            _ when atLimit => Text.Of(limit!.At is null ? SessionManagerWords.PartLimitedUnknown : SessionManagerWords.PartLimited),
            _ => null,
        };
        RowAction[] stop = running ? [SessionManagerWords.Do("stop-turn", SessionManagerWords.ActStopTurn, false)] : [];
        var number = part.Id.ToString(CultureInfo.InvariantCulture);
        return new Row($"{PartKind}/{session}/{number}", PartKind, 0, Text.Of(SessionManagerWords.PartName, Args(("agent", part.Agent), ("part", number))), detail, rowState, now, part.At, atLimit ? limit!.At : null, stop,
            new Evidence("read", part.At, part.Tier), [$"{OutputKind}/{session}/{number}", $"context/{session}/{number}", $"mcp/{session}/{number}", $"usage/{session}/{number}"], Shape.Agent, session);
    }
}

/// <summary>What the accounts say of a session that waits on one: the account it was on, when it is believed to be ready again (null: not by waiting), and another
/// account of the agent that is ready now.</summary>
internal sealed record LimitView(string Account, DateTimeOffset? At, string? Ready);

/// <summary>What the rows' presses do, on the sessions: the unit's own acts, and what the accounts say of a session that waits on one.</summary>
internal interface ISessionDeeds
{
    Task SayAsync(string session, string words, Level level, Actor by, CancellationToken ct, string? place = null);
    Task StopAsync(string session, Actor by, CancellationToken ct);
    Task HandOverAsync(string session, string agent, Actor by, CancellationToken ct);
    Task GoOnAsync(string session, Actor by, CancellationToken ct);
    Task WithdrawAsync(string session, int word, Actor by, CancellationToken ct);
    Task RewordAsync(string session, int word, string words, Actor by, CancellationToken ct);
    Task SendNowAsync(string session, int word, Actor by, CancellationToken ct);
    Task StopTurnAsync(string session, Actor by, CancellationToken ct);
    Task FinishAsync(string session, Actor by, CancellationToken ct);
    LimitView? Limit(string session, SessionState state);
    /// <summary>The agents with an account ready now, read once for a build: a session may be handed to each but the one it is on, so no act is offered that can only refuse.</summary>
    IReadOnlyList<string> ReadyAgents();
}
