using Daoris.Agents;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Lines;

/// <summary>The lines as rows: kind `line`, its parts as children of kind `part`. A row is sent again, with a higher version, only when its
/// content changed.</summary>
internal sealed class LineRows : IRowSource
{
    public const string LineKind = "line", PartKind = "part", WordKind = "word", OutputKind = "output", CallsEarlier = "calls-earlier", QuestionsEarlier = "questions-earlier";

    readonly Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts, IReadOnlyList<(string Kind, int Count, DateTimeOffset Last)> Allowed, IReadOnlyDictionary<int, PartFigures> Figures)>> states;
    readonly ILineDeeds deeds;
    readonly Func<string?, Words> who;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];
    readonly long start;

    public LineRows(Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts, IReadOnlyList<(string Kind, int Count, DateTimeOffset Last)> Allowed, IReadOnlyDictionary<int, PartFigures> Figures)>> states, ILineDeeds deeds, IClock clock, Func<string?, Words> who,
        Func<string, long>? questionsEarlier = null)
    {
        this.who = who;
        earlier = questionsEarlier;
        this.states = states;
        this.deeds = deeds;
        start = clock.Now.ToUnixTimeMilliseconds();
    }

    /// <summary>How many of a line's ended questions Work no longer shows as rows, which the line's row counts.</summary>
    readonly Func<string, long>? earlier;

    public string Kind => LineKind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        Row? row;
        lock (gate)
        {
            Refresh();
            row = known.GetValueOrDefault(press.RowId).Row;
        }
        if (row is null) return Refuse(LinesWords.RefusedRow, ("id", press.RowId));
        if (!row.Offers(press.Verb)) return Refuse(LinesWords.RefusedVerb, ("verb", press.Verb));
        var line = LineOf(row.Id);
        string? Payload(string name) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) ? v.GetString() : null;
        try
        {
            switch (press.Verb)
            {
                case "stop": await deeds.StopAsync(line, ct); break;
                case "stop-turn": await deeds.StopTurnAsync(line, ct); break;
                case "finish": await deeds.FinishAsync(line, ct); break;
                case "go-on": await deeds.GoOnAsync(line, ct); break;
                case "hand-over":
                    if (string.IsNullOrWhiteSpace(Payload("agent"))) return Refuse(LinesWords.RefusedHandOverAgent);
                    await deeds.HandOverAsync(line, Payload("agent")!, ct);
                    break;
                case "remove": await deeds.WithdrawAsync(line, WordOf(row.Id), ct); break;
                case "send-now": await deeds.SendNowAsync(line, WordOf(row.Id), ct); break;
                default:   // say, say-now and edit carry the owner's words
                    if (Payload("words") is not { } words || string.IsNullOrWhiteSpace(words)) return Refuse($"lines.refused.{press.Verb}.words");
                    await (press.Verb == "edit" ? deeds.RewordAsync(line, WordOf(row.Id), words, ct) : deeds.SayAsync(line, words, press.Verb == "say-now" ? Level.Now : Level.Ordinary, ct));
                    break;
            }
        }
        catch (LineRefusedException e) { return new Answer(null, new Words($"lines.refused.{press.Verb}.{e.Reason}", e.Args.Count == 0 ? null : e.Args)); }   // each act's refusals are its own keys
        lock (gate)
        {
            Refresh();
            return new Answer(known[$"{LineKind}/{line}"].Row, null);
        }
    }

    /// <summary>The line a row belongs to: `line/id` for a line, `kind/id/n` for what stands under it.</summary>
    static string LineOf(string id)
    {
        var from = id.IndexOf('/') + 1;
        return id[..(from - 1)] == LineKind ? id[from..] : id[from..id.LastIndexOf('/')];
    }

    static int WordOf(string id) => int.Parse(id[(id.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture);

    public void Refresh()
    {
        lock (gate)
        {
            var current = states().SelectMany(s => Describe(s.Id, s.State, deeds.Limit(s.Id, s.State), s.Figures, who, earlier?.Invoke(s.Id) ?? 0).Concat(StoryRows.Of(s.Id, s.Facts)).Concat(StoryRows.Calls(s.Id, s.Facts, who, s.Allowed))).ToList();
            foreach (var fresh in current)
            {
                var content = JsonSerializer.Serialize(fresh);
                if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) continue;
                var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start;
                high[fresh.Id] = version;
                var row = fresh with { Version = version };
                known[row.Id] = (content, row);
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
            }
            // A row that is no longer published (a queued word said or taken back) is removed, at a version above every one it had.
            var ids = current.Select(r => r.Id).ToHashSet();
            foreach (var gone in known.Keys.Where(k => !ids.Contains(k)).ToList())
            {
                known.Remove(gone);
                high[gone] += 1;
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Removed(gone, high[gone]));
            }
        }
    }

    static Answer Refuse(string key, params (string, string)[] args) => new(null, LinesWords.Say(key, args));

    /// <summary>Whether the line waits at the limit its last part ended on: only then do the accounts say when it goes on, and which other is ready.</summary>
    public static bool AtLimit(LineState state) => state.Waits == Line.PlaceWait && state.Parts.LastOrDefault() is { Ended: "Limit" };

    static Dictionary<string, string> Args(params (string Name, string Value)[] args) => args.ToDictionary(a => a.Name, a => a.Value);

    /// <summary>The line's row, a row for each of its parts (each with the output it has given) and one for each word the owner still has queued. `limit` is what
    /// the accounts say of a line that waits at a limit, read by the caller. Since is when the line came to stand where it stands; a wait's instant is its Deadline.</summary>
    public static IEnumerable<Row> Describe(string line, LineState state, LimitView? limit = null, IReadOnlyDictionary<int, PartFigures>? figures = null, Func<string?, Words>? who = null, long questionsEarlier = 0)
    {
        var id = $"{LineKind}/{line}";
        limit = AtLimit(state) ? limit : null;
        var (rowState, waits, deadline) = state switch
        {
            { Tip: not null } => (RowState.Done, null, null),
            { Stopped: not null } => (RowState.Failed, null, null),
            { OwnerAsks.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsPermission), null),
            { Waits: Line.RetryWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransient, Args(("try", state.Tries.ToString(CultureInfo.InvariantCulture)))), state.RetryAt),
            { TransientAsk: "supervisor", Waits: "ended:Transient" } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransientSpent), null),
            { Waits: { } w } when w.StartsWith("ended:", StringComparison.Ordinal) => (RowState.NeedsYou, new Text(new Words(LinesWords.WaitsEnded, null, new Dictionary<string, Words> { ["kind"] = LinesWords.Ended(w["ended:".Length..]) }), null), null),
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
            _ => (RowState.Waiting, Text.Of(LinesWords.WaitsRun), (DateTimeOffset?)null),
        };
        // Stopping the line is held to confirm; finishing it (Daoris tells the builder to wrap up at the turn's end) and stopping its turn (while one runs) are presses of their own.
        Act[] goOn = limit?.Ready is { } ready ? [LinesWords.Do("go-on", LinesWords.ActGoOn, false, false, ("account", ready))] : [];
        Act[] finish = state.Finishing ? [] : [LinesWords.Do("finish", LinesWords.ActFinish, false)];
        Act[] stopTurn = state.Running ? [LinesWords.Do("stop-turn", LinesWords.ActStopTurn, false)] : [];
        IReadOnlyList<Act> acts = state.Over ? [] : [LinesWords.Do("hand-over", LinesWords.ActHandOver, false, true), .. goOn, .. finish, .. stopTurn, LinesWords.Do("stop", LinesWords.ActStop, true)];
        // What the owner says to a live line goes in a box of its own: saying is the form's send (at the end of the turn) or its urgent send (now), not one of the line's other acts.
        var form = state.Over ? null : new FormSpec(LinesWords.Do("say", LinesWords.ActSay, false), "words", LinesWords.Say(LinesWords.FormWords), 3,
            Urgent: LinesWords.Do("say-now", LinesWords.ActSayNow, false));
        var parts = state.Parts.Select(p => PartRow(line, p, state, limit, figures?.GetValueOrDefault(p.Id), who)).ToList();
        // A line is published under its quest's id: what a run and a question about it name. It counts the calls its story no longer shows as rows, and the
        // questions about it Work no longer shows.
        var earlier = new Dictionary<string, long>();
        if (state.Calls > StoryRows.CallsShown) earlier[CallsEarlier] = state.Calls - StoryRows.CallsShown;
        if (questionsEarlier > 0) earlier[QuestionsEarlier] = questionsEarlier;
        yield return new Row(id, LineKind, 0, Text.Written(state.Started.Title), Text.Written(state.Started.Repo), rowState, waits, state.StateSince, deadline,   // named by its repository, never its id
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: line, Form: form,
            Figures: earlier.Count == 0 ? null : earlier);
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
        // Where the line runs, for the rail: its repository, the access its builder has (from the part that last opened) and, once it has, where it landed.
        Row Fact(string name, string key, Text detail) => new($"fact/{line}/{name}", "fact", 0, Text.Of(key), detail, RowState.Idle, null, null, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, line, Class: name);
        yield return Fact("repo", LinesWords.FactRepo, Text.Written(state.Started.Repo));
        if (state.Parts.LastOrDefault(p => p.Access is not null) is { Access: { } access } opened)   // the mode the agent last reported, by its own id
            yield return Fact("access", LinesWords.FactAccess, Text.Of(access switch
            {
                "full" => LinesWords.AccessFull, "readonly" => LinesWords.AccessRead, "own" => LinesWords.AccessOwn, "review" => LinesWords.AccessReview,
                "asks" => opened.PreAllowed ? LinesWords.AccessAsksAllowed : LinesWords.AccessAsks, _ => LinesWords.AccessUnreported,
            }, new Dictionary<string, string> { ["mode"] = opened.Mode ?? "" }));
        if (state.Landing is { } landed) yield return Fact("landed", LinesWords.FactLanded, Text.Written(landed.Line));
        if (state is not { Work: { } work, Tidied: true }) yield break;   // what landed, as a held copy's are (the rail's Changes), once the copy that stated them is returned
        Row Change(string id, string @class, Text title, Text detail, Dictionary<string, long>? figures = null) =>
            new($"landed/{line}/{id}", "change", 0, title, detail, RowState.Idle, null, state.Since, null, [], new Evidence("read", state.Since, null), [], Shape.Fact, line, Class: @class, Figures: figures);
        yield return Change("commit", "commit", Text.Written(work.Message), Text.Written(work.Commit[..Math.Min(7, work.Commit.Length)]));
        foreach (var f in work.Files)
            yield return Change($"file/{Uri.EscapeDataString(f.Path)}", "file", Text.Written(f.Path), f.Binary ? Text.Of("copies.file.binary")
                : Text.Of("copies.file", Args(("added", f.Added.ToString(CultureInfo.InvariantCulture)), ("removed", f.Removed.ToString(CultureInfo.InvariantCulture)))),
                new() { ["added"] = f.Added, ["removed"] = f.Removed });
    }

    /// <summary>A word the owner has queued, labelled with what it truly waits for: the turn's end, their next word after a stopped turn, or the line going on.</summary>
    static Row WordRow(string line, WordView word, LineState state) =>
        new($"{WordKind}/{line}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Written(word.Words),
            Text.Of(state.Running ? LinesWords.WordQueued : state.StoppedTurn is not null ? LinesWords.WordNextWord : LinesWords.WordHeld), RowState.Waiting, null, null, null,
            [LinesWords.Do("send-now", LinesWords.ActSendNow, false), LinesWords.Do("remove", LinesWords.ActRemove, false)],
            new Evidence("read", state.Since, null), [], Shape.Form, line,
            Form: new FormSpec(LinesWords.Do("edit", LinesWords.ActEdit, false), "words", LinesWords.Say(LinesWords.FormWords), 3, Initial: word.Words));

    /// <summary>What a part gave, read from the facts: its last message of a turn, as a text that scrolls inside its own box.</summary>
    static Row OutputRow(string line, Row part, LineState state)
    {
        var number = part.Id[(part.Id.LastIndexOf('/') + 1)..];
        var last = state.Turns.LastOrDefault(t => t.Part.ToString(CultureInfo.InvariantCulture) == number) is { } turn ? turn.Rest is null ? turn.Last : turn.Last + "…" : null;   // the file is the builder's, never a row's
        return new Row(part.Children[0], OutputKind, 0, string.IsNullOrEmpty(last) ? Text.Of(LinesWords.PartSilent) : Text.Written(last), null, RowState.Idle, null, null, null, [],
            new Evidence("read", part.Evidence.AsOf, null), [], Shape.Well, line);
    }

    /// <summary>What a part's agent reports, for the rail's Context, MCP and Usage cards, a row of each named by its part: its context now (opened: what Daoris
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
        var sent = f is null ? new List<Row>() : new[] { (LinesWords.SentBrief, "brief", f.Daoris), (LinesWords.SentTools, "tools", f.Tools), (LinesWords.SentWords, "words", f.Owner) }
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
        var rowState = part.Ended switch { null => running ? RowState.Working : RowState.Idle, "Done" or "Cancelled" => RowState.Done, _ => RowState.Failed };
        // What the part does now: it asks the owner's leave, it is in a tool (a call its agent reported is open in the turn), it thinks, it is between turns, it is at
        // its limit (until the deadline, where a reset is known), or it has ended.
        var atLimit = part.Ended == "Limit" && limit is not null && state.Parts[^1].Id == part.Id;
        var now = part.Ended switch
        {
            null when state.OwnerAsks.Count > 0 => Text.Of(LinesWords.PartPermission),
            null when running && figures?.InTool == true => Text.Of(LinesWords.PartTool),
            null => Text.Of(running ? LinesWords.PartThinking : LinesWords.PartIdle),
            _ when atLimit => Text.Of(limit!.At is null ? LinesWords.PartLimitedUnknown : LinesWords.PartLimited),
            _ => null,
        };
        Act[] stop = running ? [LinesWords.Do("stop-turn", LinesWords.ActStopTurn, false)] : [];
        var number = part.Id.ToString(CultureInfo.InvariantCulture);
        return new Row($"{PartKind}/{line}/{number}", PartKind, 0, Text.Written(part.Agent), detail, rowState, now, part.At, atLimit ? limit!.At : null, stop,
            new Evidence("read", part.At, part.Tier), [$"{OutputKind}/{line}/{number}"], Shape.Agent, line);
    }
}

/// <summary>What the accounts say of a line that waits on one: the account it was on, when it is believed to be ready again (null: not by waiting), and another
/// account of the agent that is ready now.</summary>
internal sealed record LimitView(string Account, DateTimeOffset? At, string? Ready);

/// <summary>What the rows' presses do, on the lines: the unit's own acts, and what the accounts say of a line that waits on one.</summary>
internal interface ILineDeeds
{
    Task SayAsync(string line, string words, Level level, CancellationToken ct);
    Task StopAsync(string line, CancellationToken ct);
    Task HandOverAsync(string line, string agent, CancellationToken ct);
    Task GoOnAsync(string line, CancellationToken ct);
    Task WithdrawAsync(string line, int word, CancellationToken ct);
    Task RewordAsync(string line, int word, string words, CancellationToken ct);
    Task SendNowAsync(string line, int word, CancellationToken ct);
    Task StopTurnAsync(string line, CancellationToken ct);
    Task FinishAsync(string line, CancellationToken ct);
    LimitView? Limit(string line, LineState state);
}
