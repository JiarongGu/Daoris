using Daoris.Drivers;
using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Sessions;

/// <summary>The lines as rows: kind `line`, its parts as children of kind `part`, published through the kernel's <see cref="RowFeed"/>; a row no longer
/// published (a queued word said or taken back) is removed.</summary>
internal sealed class LineRows : IRowSource
{
    public const string HandOver = "hand-over:", MainClass = "main";   // the verb of handing a line to the agent after the colon
    public const string LineKind = "line", PartKind = "part", WordKind = "word", OutputKind = "output", CallsEarlier = "calls-earlier", QuestionsEarlier = "questions-earlier", SpokeEarlier = "spoke-earlier";

    readonly ILineDeeds deeds;
    readonly Func<string?, Words> who;
    readonly RowFeed feed;

    public LineRows(Func<IReadOnlyList<(string Id, string Title, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts, IReadOnlyList<(string Tool, int Count, DateTimeOffset Last)> Allowed, IReadOnlyDictionary<int, PartFigures> Figures, (string Name, Words Why, DateTimeOffset Until)? Machine, string? Asked)>> states, ILineDeeds deeds, TimeProvider clock, Func<string?, Words> who,
        Func<IReadOnlySet<string>> stands, Func<string, long>? questionsEarlier = null)
    {
        this.who = who;
        earlier = questionsEarlier;
        this.deeds = deeds;
        feed = new(clock.GetUtcNow().ToUnixTimeMilliseconds(), () => { var standing = stands(); var ready = deeds.ReadyAgents(); return [.. states().SelectMany(s => Describe(s.Id, s.Title, s.State, deeds.Limit(s.Id, s.State), s.Figures, who, earlier?.Invoke(s.Id) ?? 0, s.Machine, s.Asked, [.. ready.Where(agent => agent != s.State.Parts.LastOrDefault()?.Agent)], StoryRows.Earlier(s.Facts))
            .Concat(StoryRows.Of(s.Id, s.Title, s.Facts, who, s.State.Parts)).Concat(StoryRows.Calls(s.Id, s.Facts, who, s.Allowed, standing)))]; });
    }

    /// <summary>How many of a line's ended questions Work no longer shows as rows, which the line's row counts.</summary>
    readonly Func<string, long>? earlier;

    public string Kind => LineKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (feed.Find(press.RowId) is not { } row) return Refuse(LinesWords.RefusedRow, ("id", press.RowId));
        if (!row.Offers(press.Verb)) return Refuse(LinesWords.RefusedVerb, ("verb", press.Verb));
        var line = LineOf(row.Id);
        var by = press.By ?? Actor.Anonymous;
        string? Payload(string name) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) ? v.GetString() : null;
        try
        {
            switch (press.Verb)
            {
                case "stop": await deeds.StopAsync(line, by, ct); break;
                case "stop-turn": await deeds.StopTurnAsync(line, by, ct); break;
                case "finish": await deeds.FinishAsync(line, by, ct); break;
                case "go-on": await deeds.GoOnAsync(line, by, ct); break;
                case var handing when handing.StartsWith(HandOver, StringComparison.Ordinal):   // one act for each agent offered: the verb names it, so no payload does
                    await deeds.HandOverAsync(line, handing[HandOver.Length..], by, ct);
                    break;
                case "remove": await deeds.WithdrawAsync(line, WordOf(row.Id), by, ct); break;
                case "send-now": await deeds.SendNowAsync(line, WordOf(row.Id), by, ct); break;
                default:   // say, say-now and edit carry root's words
                    if (Payload("words") is not { } words || string.IsNullOrWhiteSpace(words)) return Refuse($"lines.refused.{press.Verb}.words");
                    await (press.Verb == "edit" ? deeds.RewordAsync(line, WordOf(row.Id), words, by, ct) : deeds.SayAsync(line, words, press.Verb == "say-now" ? Level.Now : Level.Ordinary, by, ct, Payload("place")));
                    break;
            }
        }
        catch (LineRefusedException e) { return new Answer(null, new Words($"lines.refused.{press.Verb}.{e.Reason}", e.Args.Count == 0 ? null : e.Args)); }   // each act's refusals are its own keys
        return new Answer(feed.Find($"{LineKind}/{line}") ?? throw new KeyNotFoundException(line), null) { Made = press.Verb == "say" && row.Class == MainClass ? $"session/{line}" : null };   // her words open her session
    }

    /// <summary>The line a row belongs to: `line/id` for a line, `kind/id/n` for what stands under it.</summary>
    static string LineOf(string id)
    {
        var from = id.IndexOf('/') + 1;
        return id[..(from - 1)] == LineKind ? id[from..] : id[from..id.LastIndexOf('/')];
    }

    static int WordOf(string id) => int.Parse(id[(id.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture);

    public void Refresh() => feed.Refresh();

    static Answer Refuse(string key, params (string, string)[] args) => new(null, LinesWords.Say(key, args));

    /// <summary>Whether the line waits at the limit its last part ended on: only then do the accounts say when it goes on, and which other is ready.</summary>
    public static bool AtLimit(LineState state) => state.Waits == Line.PlaceWait && state.Parts.LastOrDefault() is { Ended: "Limit" or "Parked" };

    static Dictionary<string, string> Args(params (string Name, string Value)[] args) => args.ToDictionary(a => a.Name, a => a.Value);

    /// <summary>The line's row, a row for each of its parts (each with the output it has given) and one for each word root still has queued. `limit` is what
    /// the accounts say of a line that waits at a limit, read by the caller. `askedOf` is the repository of a session it asked that has not answered. `machine` is why its next part waits for the machine and until when, read live from its ask. Since is when the line came to stand where it stands; a wait's instant is its Deadline.</summary>
    public static IEnumerable<Row> Describe(string line, string title, LineState state, LimitView? limit = null, IReadOnlyDictionary<int, PartFigures>? figures = null, Func<string?, Words>? who = null, long questionsEarlier = 0, (string Name, Words Why, DateTimeOffset Until)? machine = null, string? askedOf = null, IReadOnlyList<string>? handTo = null, long storyEarlier = 0)
    {
        var id = $"{LineKind}/{line}";
        limit = AtLimit(state) ? limit : null;
        var (rowState, waits, deadline) = state switch
        {
            { Tip: not null } => (RowState.Done, null, null),
            { UnchangedBy: not null } => (RowState.Done, null, null),
            { Stopped: not null } => (who?.Invoke(state.StoppedBy).Key == "actor.root" ? RowState.Stopped : RowState.Failed, null, null),   // root stopped it, or Daoris gave up on it
            { RootAsks.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsPermission), null),
            _ when machine is { } held => (RowState.Waiting, new Text(held.Why, null), (DateTimeOffset?)held.Until),   // its next part waits for the machine, read live from its ask: why, and until when it may
            { Waits: Line.TransientWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransient, Args(("try", state.Tries.ToString(CultureInfo.InvariantCulture)))), state.RetryAt),
            { TransientAsk: "supervisor", Waits: "ended:Transient" } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransientSpent), null),
            { Waits: { } w } when w.StartsWith("ended:", StringComparison.Ordinal) => (RowState.NeedsYou, new Text(new Words(LinesWords.WaitsEnded, null, new Dictionary<string, Words> { ["kind"] = LinesWords.Ended(w["ended:".Length..]) }), null), null),
            { Waits: Line.PlaceWait, Failures: > 0, FailedAgent: { } agent } => (RowState.Waiting, Text.Of(LinesWords.WaitsRetryAccount, Args(("agent", agent))), null),   // no account of the agent ready: its own words, not the exception's English
            { Waits: Line.PlaceWait, Failures: > 0 } => (RowState.Waiting, Text.Of(LinesWords.WaitsRetry, Args(("why", state.FailedWhy ?? ""))), null),
            { Waits: Line.PlaceWait } when limit is not null =>
                (RowState.Waiting, Text.Of(limit.At is null ? LinesWords.WaitsLimitUnknown : LinesWords.WaitsLimit, Args(("account", limit.Account))), limit.At),
            { Waits: Line.PlaceWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsPlace), null),
            { Waits: Line.StallWait } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsStalled), null),
            { Waits: { } w } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsFault, Args(("why", w["fault:".Length..]))), null),
            { StoppedTurn: not null } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsStopped), null),
            { Running: true } => (RowState.Working, null, null),
            { Uncertain.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsUncertain, Args(("count", state.Uncertain.Count.ToString(CultureInfo.InvariantCulture)))), null),
            { Asked: "nobody" } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsNobody), null),
            { Asked: "supervisor" } => (RowState.Waiting, Text.Of(LinesWords.WaitsSupervisor), state.AskedUntil),
            { SaidDone: true, Submitted: null, Running: false } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsDone), null),   // the builder said nothing needs changing: Finish ends it
            { Parked: true } when askedOf is not null => (RowState.Waiting, Text.Of(LinesWords.WaitsPart, Args(("repo", askedOf))), (DateTimeOffset?)null),   // the session it asked of another repository not yet heard
            { Parked: true } when state.OpenSays.Any() => (RowState.Waiting, Text.Of(LinesWords.WaitsSay), (DateTimeOffset?)null),
            { Parked: true, Submitted: not null } => (RowState.Waiting, Text.Of(LinesWords.WaitsLanding), (DateTimeOffset?)null),
            { Parked: true } => (RowState.Waiting, Text.Of(LinesWords.WaitsParked), (DateTimeOffset?)null),
            _ => (RowState.Waiting, Text.Of(LinesWords.WaitsWord), (DateTimeOffset?)null),   // its part between turns, or its first not yet open
        };
        // Stopping the line is held to confirm; finishing it (Daoris tells the builder to wrap up at the turn's end, waking a parked one) and stopping its turn (while one runs) are presses of their own.
        RowAction[] goOn = limit?.Ready is { } ready ? [LinesWords.Do("go-on", LinesWords.ActGoOn, false, false, ("account", ready))] : [];
        var standing = state.Started.Standing;   // it has no landing to finish and no session to stop: only its turn stops
        RowAction[] finish = state.Finishing || standing ? [] : [LinesWords.Do("finish", LinesWords.ActFinish, false)];
        RowAction[] end = standing ? [] : [LinesWords.Do("stop", LinesWords.ActStop, true)];
        RowAction[] stopTurn = state.Running ? [LinesWords.Do("stop-turn", LinesWords.ActStopTurn, false)] : [];
        IReadOnlyList<RowAction> acts = state.Over ? [] : [.. (handTo ?? []).Select(agent => new RowAction(HandOver + agent, LinesWords.Say(LinesWords.ActHandTo, ("agent", agent)), false, false, LinesWords.Say(LinesWords.ActHandOverTip), LinesWords.Say(LinesWords.ActHandOver))), .. goOn, .. finish, .. stopTurn, .. end];
        // What root says to a live line goes in a box of its own: saying is the form's send (at the end of the turn) or its urgent send (now), not one of the line's other acts.
        var form = state.Over ? null : new FormSpec(LinesWords.Do("say", LinesWords.ActSay, false), "words", LinesWords.Say(LinesWords.FormWords), 3,
            Urgent: LinesWords.Do("say-now", LinesWords.ActSayNow, false));
        var parts = state.Parts.Select(p => PartRow(line, p, state, limit, figures?.GetValueOrDefault(p.Id), who)).ToList();
        // A line is published under its session's id: what a landing and a question about it name. It counts the calls its story no longer shows as rows, and the
        // questions about it Work no longer shows.
        var earlier = new Dictionary<string, long>();
        if (state.Calls > StoryRows.CallsShown) earlier[CallsEarlier] = state.Calls - StoryRows.CallsShown;
        if (questionsEarlier > 0) earlier[QuestionsEarlier] = questionsEarlier;
        if (storyEarlier > 0) earlier[SpokeEarlier] = storyEarlier;
        // Named by its repository, never its id; a standing line is its owner's main session, titled in the catalogue (its title is the key) and bearing how its newest part is cast.
        yield return new Row(id, LineKind, 0, standing ? Text.Of(title) : Text.Written(title), standing ? parts.LastOrDefault()?.Detail : Text.Written(state.Started.Repo), rowState, waits, state.StateSince, deadline,
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: line, Form: form,
            Figures: earlier.Count == 0 ? null : earlier, Class: standing ? MainClass : null);
        foreach (var part in parts)
        {
            yield return part;
            yield return OutputRow(line, part, state);
        }
        foreach (var reported in state.Parts.SelectMany(p => Reported(line, p, figures?.GetValueOrDefault(p.Id)))) yield return reported;
        // The accounts the line ran on, the newest part's last (Since), each naming its account's row: the usage card and its ring show their windows.
        foreach (var account in state.Parts.GroupBy(p => p.AccountId).OrderBy(g => g.Max(p => p.Id)))
            yield return new Row($"fact/{line}/account/{account.Key}", "fact", 0, Text.Of(LinesWords.FactAccount), Text.Written(account.Last().Account), RowState.Idle, null, account.Last().At, null, [],
                new Evidence("read", state.Since, null), [account.Key], Shape.Fact, line, Class: "account");
        foreach (var word in state.Queued) yield return WordRow(line, word, state);
        foreach (var word in state.Told) yield return ToldRow(line, word, state);
        // Where the line runs, for the panes: its repository, the access its builder has (from the part that last opened) and, once it has, where it landed.
        Row Fact(string name, string key, Text detail) => new($"fact/{line}/{name}", "fact", 0, Text.Of(key), detail, RowState.Idle, null, null, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, line, Class: name);
        if (!standing) yield return Fact("repo", LinesWords.FactRepo, Text.Written(state.Started.Repo));
        if (state.Parts.LastOrDefault(p => p.Access is not null) is { Access: { } access } opened)   // the mode the agent last reported, in words; its own id for it under it
        {
            var said = opened.Mode is { Length: > 0 } mode ? new Row($"fact/{line}/access/said", "fact", 0, Text.Written(mode), Text.Of(LinesWords.AccessSaid), RowState.Idle, null, null, null, [],
                new Evidence("read", state.Since, null), [], Shape.Inline, line, Class: "access-said") : null;
            var (key, named) = access switch   // the mode named by the Kernel's one word for it (`mode.<id>`), what its asks come to in Lines' own
            {
                "full" => (LinesWords.AccessFull, "full"), "readonly" => (LinesWords.AccessRead, null), "own" => (LinesWords.AccessOwn, "own"), "review" => (LinesWords.AccessReview, "own"),
                "asks" => (opened.PreAllowed ? LinesWords.AccessAsksAllowed : LinesWords.AccessAsks, "ask"), _ => (LinesWords.AccessUnreported, (string?)null),
            };
            yield return Fact("access", LinesWords.FactAccess, new Text(new Words(key, null, named is null ? null : new Dictionary<string, Words> { ["mode"] = new("mode." + named) }), null))
                with { Children = said is null ? [] : [said.Id] };
            if (said is not null) yield return said;
        }
        if (state.Landing is { } landed) yield return Fact("landed", LinesWords.FactLanded, Text.Written(landed.Line));
        foreach (var kept in state.Kept ?? []) yield return Fact("kept/" + kept, LinesWords.FactKept, Text.Written(kept)) with { Title = Text.Of(LinesWords.FactKept, new Dictionary<string, string> { ["branch"] = kept }), Detail = null };   // never lost: why it stays
        if (state is not { Work: { } work, Tidied: true }) yield break;   // what landed, as a held copy's are (the Changes pane), once the copy that stated them is returned
        Row Change(string id, string @class, Text title, Text detail, Dictionary<string, long>? figures = null) =>
            new($"landed/{line}/{id}", "change", 0, title, detail, RowState.Idle, null, state.Since, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, line, Class: @class, Figures: figures);
        yield return Change("commit", "commit", Text.Written(work.Message), Text.Written(work.Commit[..Math.Min(7, work.Commit.Length)]));
        foreach (var f in work.Files)
            yield return Change($"file/{Uri.EscapeDataString(f.Path)}", "file", Text.Written(f.Path), f.Binary ? Text.Of("copies.file.binary")
                : Text.Of("copies.file", Args(("added", f.Added.ToString(CultureInfo.InvariantCulture)), ("removed", f.Removed.ToString(CultureInfo.InvariantCulture)))),
                new() { ["added"] = f.Added, ["removed"] = f.Removed });
    }

    /// <summary>A word root has queued, labelled with what it truly waits for: the turn's end, their next word after a stopped turn, or the line going on.</summary>
    static Row WordRow(string line, WordView word, LineState state) =>
        new($"{WordKind}/{line}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Written(word.Words),
            Text.Of(state.Running ? LinesWords.WordQueued : state.StoppedTurn is not null ? LinesWords.WordNextWord : LinesWords.WordHeld), RowState.Waiting, null, null, null,
            [LinesWords.Do("send-now", LinesWords.ActSendNow, false), LinesWords.Do("remove", LinesWords.ActRemove, false)],
            new Evidence("read", state.Since, null), [], Shape.Form, line,
            Form: new FormSpec(LinesWords.Do("edit", LinesWords.ActEdit, false), "words", LinesWords.Say(LinesWords.FormWords), 3, Initial: word.Words));

    /// <summary>A word of Daoris's own that waits for the turn: its subject in the catalogue's words (what the builder or the assistant is told stands in its turn, as written), root may take it back and may not change it.</summary>
    static Row ToldRow(string line, WordView word, LineState state) =>
        new($"{WordKind}/{line}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Of("lines.story." + word.Key!.Split('/')[0]),
            Text.Of(state.Running ? LinesWords.WordQueued : state.StoppedTurn is not null ? LinesWords.WordNextWord : LinesWords.WordHeld), RowState.Waiting, null, null, null,
            [LinesWords.Do("remove", LinesWords.ActRemove, false)], new Evidence("read", state.Since, null), [], Shape.Inline, line);

    /// <summary>What a part gave, read from the facts: its last message of a turn, as a text that scrolls inside its own box.</summary>
    static Row OutputRow(string line, Row part, LineState state)
    {
        var number = part.Id[(part.Id.LastIndexOf('/') + 1)..];
        var last = state.Turns.LastOrDefault(t => t.Part.ToString(CultureInfo.InvariantCulture) == number) is { } turn ? turn.Rest is null ? turn.Last : turn.Last + "…" : null;   // the file is the builder's, never a row's
        return new Row(part.Children[0], OutputKind, 0, string.IsNullOrEmpty(last) ? Text.Of(LinesWords.PartSilent) : Text.Written(last), null, RowState.Idle, null, null, null, [],
            new Evidence("read", part.Evidence.AsOf, null), [], Shape.Well, line);
    }

    /// <summary>What a part's agent reports, for the Agents pane (a start's opened body), a row of each named by its part: its context now (opened: what Daoris
    /// sent it, by Daoris's own estimate, and the rest the agent's own), the servers Daoris gave its session (opened: each with the calls through it), and its
    /// tokens summed over its turns (opened: by model). Where the agent has reported nothing yet a figure is *not reported*, never a zero; what is kept in memory
    /// alone (the context, the servers) is *not kept across a restart* for a part opened before this host began (no figures), while its tokens are the facts'.</summary>
    static IEnumerable<Row> Reported(string line, PartView part, PartFigures? f)
    {
        var n = part.Id.ToString(CultureInfo.InvariantCulture);
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);   // grouped, as both catalogues write a figure
        static Dictionary<string, long> Counts(Spent t) => new() { ["input"] = t.Input, ["cached"] = t.Cached, ["output"] = t.Output };
        static Text Tokens(Spent t) => Text.Of(LinesWords.Tokens, Args(("input", N(t.Input)), ("cached", N(t.Cached)), ("output", N(t.Output))));
        var name = Text.Of(LinesWords.PartName, Args(("agent", part.Agent), ("part", n)));
        Row Fact(string id, string kind, Text title, Text? detail, Dictionary<string, long>? figures = null, IReadOnlyList<string>? children = null, RowState state = RowState.Idle) =>
            new(id, kind, 0, title, detail, state, null, part.At, null, [], new Evidence("read", part.At, part.Tier), children ?? [], Shape.Fact, line, Figures: figures);

        var context = $"context/{line}/{n}";
        var sent = f is null ? new List<Row>() : new[] { (LinesWords.SentBrief, "brief", f.Daoris), (LinesWords.SentTools, "tools", f.Tools), (LinesWords.SentWords, "words", f.Root) }
            .Where(s => s.Item3 > 0).Select(s => Fact($"{context}/{s.Item2}", "sent", Text.Of(s.Item1), Text.Of(LinesWords.SentEstimate, Args(("tokens", N(s.Item3))))))
            .Append(Fact($"{context}/own", "sent", Text.Of(LinesWords.SentOwn), null)).ToList();
        var share = f is { Used: { } used, Size: { } size and > 0 } ? (long)Math.Round(100.0 * used / size) : (long?)null;
        yield return Fact(context, "context", name, f is null ? Text.Of(LinesWords.NotKept) : share is null ? Text.Of(LinesWords.NotReported)
            : Text.Of(LinesWords.ContextShare, Args(("share", N(share.Value)), ("used", N(f.Used!.Value)), ("size", N(f.Size!.Value)))), share is null ? null : new() { ["share"] = share.Value }, [.. sent.Select(s => s.Id)]);
        foreach (var s in sent) yield return s;

        // A server Daoris gave: *given* until a call through it ends, then *answered*, or *failed* once every call through it failed (Daoris's own server, which it
        // saw reached, is never failed: a call's error there is its tool's); its figure counts the calls that ended, by call id.
        var servers = f is null ? new List<Row>() : f.Servers.Select(s =>
        {
            var (state, key) = s.Value.Ended.Count == 0 ? (RowState.Idle, s.Value.Connected ? LinesWords.ServerConnected : LinesWords.ServerGiven)
                : !s.Value.Connected && s.Value.Ended.Values.All(e => e == CallState.Failed) ? (RowState.Failed, LinesWords.ServerFailed) : (RowState.Done, LinesWords.ServerAnswered);
            return Fact($"server/{line}/{n}/{s.Key}", "server", Text.Written(s.Key), Text.Of(key, Args(("calls", N(s.Value.Ended.Count)))), new() { ["calls"] = s.Value.Ended.Count }, state: state);
        }).ToList();
        yield return Fact($"mcp/{line}/{n}", "mcp", name, f is null ? Text.Of(LinesWords.NotKept) : Text.Of(LinesWords.McpGiven, Args(("count", N(servers.Count)))),
            f is null ? null : new() { ["servers"] = servers.Count }, [.. servers.Select(s => s.Id)]);
        foreach (var s in servers) yield return s;

        var usage = $"usage/{line}/{n}";
        var models = (part.Used?.ByModel ?? new Dictionary<string, Spent>()).OrderBy(m => m.Key, StringComparer.Ordinal)
            .Select(m => Fact($"{usage}/{m.Key}", "model", Text.Written(m.Key), Tokens(m.Value), Counts(m.Value))).ToList();
        yield return Fact(usage, "usage", name, part.Used is { } t ? Tokens(t) : Text.Of(LinesWords.NotReported), part.Used is { } c ? Counts(c) : null, [.. models.Select(m => m.Id)]);
        foreach (var m in models) yield return m;
    }

    static Row PartRow(string line, PartView part, LineState state, LimitView? limit, PartFigures? figures, Func<string?, Words>? who)
    {
        var args = new Dictionary<string, string> { ["account"] = part.Account };
        // The actor's own line (its role and agent, `Actors.Describe`) heads the part's detail; a tier not reported and how it ended are the catalogue's words.
        var said = new Dictionary<string, Words>();
        if (part.Tier is { } tier) args["tier"] = tier;
        else said["tier"] = new Words(LinesWords.TierUntold);
        if (part.Ended is { } kind) said["kind"] = LinesWords.Ended(kind);
        if (who is not null) said["actor"] = who(part.Actor);
        var detail = new Text(new Words(part.Ended is null ? LinesWords.PartRunning : LinesWords.PartEnded, args, said), null);
        var running = part.Ended is null && state.Running;
        var rowState = part.Ended switch { null => running ? RowState.Working : RowState.Idle, "Done" or "Cancelled" or "Parked" => RowState.Done, _ => RowState.Failed };
        // What the part does now: it asks root's leave, it is in a tool (a call its agent reported is open in the turn), it thinks, it is between turns, it is at
        // its limit (until the deadline, where a reset is known), or it has ended.
        var atLimit = part.Ended == "Limit" && limit is not null && state.Parts[^1].Id == part.Id;
        var now = part.Ended switch
        {
            null when state.RootAsks.Count > 0 => Text.Of(LinesWords.PartPermission),
            null when running && figures?.InTool == true => Text.Of(LinesWords.PartTool),
            null => Text.Of(running ? LinesWords.PartThinking : LinesWords.PartIdle),
            _ when atLimit => Text.Of(limit!.At is null ? LinesWords.PartLimitedUnknown : LinesWords.PartLimited),
            _ => null,
        };
        RowAction[] stop = running ? [LinesWords.Do("stop-turn", LinesWords.ActStopTurn, false)] : [];
        var number = part.Id.ToString(CultureInfo.InvariantCulture);
        return new Row($"{PartKind}/{line}/{number}", PartKind, 0, Text.Of(LinesWords.PartName, Args(("agent", part.Agent), ("part", number))), detail, rowState, now, part.At, atLimit ? limit!.At : null, stop,
            new Evidence("read", part.At, part.Tier), [$"{OutputKind}/{line}/{number}", $"context/{line}/{number}", $"mcp/{line}/{number}", $"usage/{line}/{number}"], Shape.Agent, line);
    }
}

/// <summary>What the accounts say of a line that waits on one: the account it was on, when it is believed to be ready again (null: not by waiting), and another
/// account of the agent that is ready now.</summary>
internal sealed record LimitView(string Account, DateTimeOffset? At, string? Ready);

/// <summary>What the rows' presses do, on the lines: the unit's own acts, and what the accounts say of a line that waits on one.</summary>
internal interface ILineDeeds
{
    Task SayAsync(string line, string words, Level level, Actor by, CancellationToken ct, string? place = null);
    Task StopAsync(string line, Actor by, CancellationToken ct);
    Task HandOverAsync(string line, string agent, Actor by, CancellationToken ct);
    Task GoOnAsync(string line, Actor by, CancellationToken ct);
    Task WithdrawAsync(string line, int word, Actor by, CancellationToken ct);
    Task RewordAsync(string line, int word, string words, Actor by, CancellationToken ct);
    Task SendNowAsync(string line, int word, Actor by, CancellationToken ct);
    Task StopTurnAsync(string line, Actor by, CancellationToken ct);
    Task FinishAsync(string line, Actor by, CancellationToken ct);
    LimitView? Limit(string line, LineState state);
    /// <summary>The agents with an account ready now, read once for a build: a line may be handed to each but the one it is on, so no act is offered that can only refuse.</summary>
    IReadOnlyList<string> ReadyAgents();
}
