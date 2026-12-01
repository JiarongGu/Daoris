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
    public const string LineKind = "line", PartKind = "part", WordKind = "word", OutputKind = "output";

    readonly Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts)>> states;
    readonly ILineDeeds deeds;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];
    readonly long start;

    public LineRows(Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts)>> states, ILineDeeds deeds, IClock clock)
    {
        this.states = states;
        this.deeds = deeds;
        start = clock.Now.ToUnixTimeMilliseconds();
    }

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
            var current = states().SelectMany(s => Describe(s.Id, s.State, deeds.Limit(s.Id, s.State)).Concat(StoryRows.Of(s.Id, s.Facts))).ToList();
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
    public static IEnumerable<Row> Describe(string line, LineState state, LimitView? limit = null)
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
            { Waits: { } w } when w.StartsWith("ended:", StringComparison.Ordinal) => (RowState.NeedsYou, Text.Of(LinesWords.WaitsEnded, Args(("kind", w["ended:".Length..]))), null),
            { Waits: Line.PlaceWait, Failures: > 0 } => (RowState.Waiting, Text.Of(LinesWords.WaitsRetry, Args(("why", state.FailedWhy ?? ""))), null),
            { Waits: Line.PlaceWait } when limit is not null =>
                (RowState.Waiting, Text.Of(limit.At is null ? LinesWords.WaitsLimitUnknown : LinesWords.WaitsLimit, Args(("account", limit.Account))), limit.At),
            { Waits: Line.PlaceWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsPlace), null),
            { Waits: { } w } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsFault, Args(("why", w["fault:".Length..]))), null),
            { StoppedTurn: not null } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsStopped), null),
            { Running: true } => (RowState.Working, null, null),
            { Uncertain.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsUncertain, Args(("count", state.Uncertain.Count.ToString(CultureInfo.InvariantCulture)))), null),
            { Asked: "nobody" } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsNobody), null),
            { Asked: "supervisor" } => (RowState.Waiting, Text.Of(LinesWords.WaitsSupervisor), null),
            _ => (RowState.Waiting, Text.Of(LinesWords.WaitsRun), (DateTimeOffset?)null),
        };
        // Stopping the line is held to confirm; finishing it (Daoris tells the builder to wrap up at the turn's end) and stopping its turn (while one runs) are presses of their own.
        Act[] goOn = limit?.Ready is { } ready ? [new Act("go-on", LinesWords.Say(LinesWords.ActGoOn, ("account", ready)), false)] : [];
        Act[] finish = state.Finishing ? [] : [new Act("finish", LinesWords.Say(LinesWords.ActFinish), false)];
        Act[] stopTurn = state.Running ? [new Act("stop-turn", LinesWords.Say(LinesWords.ActStopTurn), false)] : [];
        IReadOnlyList<Act> acts = state.Over ? [] : [new Act("hand-over", LinesWords.Say(LinesWords.ActHandOver), false, true), .. goOn, .. finish, .. stopTurn, new Act("stop", LinesWords.Say(LinesWords.ActStop), true)];
        // What the owner says to a live line goes in a box of its own: saying is the form's send (at the end of the turn) or its urgent send (now), not one of the line's other acts.
        var form = state.Over ? null : new FormSpec(new Act("say", LinesWords.Say(LinesWords.ActSay), false), "words", LinesWords.Say(LinesWords.FormWords), 3,
            Urgent: new Act("say-now", LinesWords.Say(LinesWords.ActSayNow), false));
        var parts = state.Parts.Select(p => PartRow(line, p, state, limit)).ToList();
        yield return new Row(id, LineKind, 0, Text.Written(state.Started.Title), Text.Written(state.Started.Branch), rowState, waits, state.StateSince, deadline,
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: line, Form: form);   // a line is published under its quest's id: what a run and a question about it name
        foreach (var part in parts)
        {
            yield return part;
            yield return OutputRow(line, part, state);
        }
        foreach (var word in state.Queued) yield return WordRow(line, word, state);
        // Where the line runs, for the rail: its repository, the access its builder has (from the part that last opened) and, once it has, where it landed.
        Row Fact(string name, string key, Text detail) => new($"fact/{line}/{name}", "fact", 0, Text.Of(key), detail, RowState.Idle, null, null, null, [], new Evidence("read", state.Since, null), [], Shape.Line, line, Class: name);
        yield return Fact("repo", LinesWords.FactRepo, Text.Written(state.Started.Repo));
        if (state.Parts.LastOrDefault(p => p.Access is not null)?.Access is { } access)
            yield return Fact("access", LinesWords.FactAccess, Text.Of(access == "full" ? LinesWords.AccessFull : LinesWords.AccessBuild));
        if (state.Landing is { } landed) yield return Fact("landed", LinesWords.FactLanded, Text.Written(landed.Line));
    }

    /// <summary>A word the owner has queued, labelled with what it truly waits for: the turn's end, their next word after a stopped turn, or the line going on.</summary>
    static Row WordRow(string line, WordView word, LineState state) =>
        new($"{WordKind}/{line}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Written(word.Words),
            Text.Of(state.Running ? LinesWords.WordQueued : state.StoppedTurn is not null ? LinesWords.WordNextWord : LinesWords.WordHeld), RowState.Waiting, null, null, null,
            [new Act("send-now", LinesWords.Say(LinesWords.ActSendNow), false), new Act("remove", LinesWords.Say(LinesWords.ActRemove), false)],
            new Evidence("read", state.Since, null), [], Shape.Form, line,
            Form: new FormSpec(new Act("edit", LinesWords.Say(LinesWords.ActEdit), false), "words", LinesWords.Say(LinesWords.FormWords), 3, Initial: word.Words));

    /// <summary>What a part gave, read from the facts: its last message of a turn, as a text that scrolls inside its own box.</summary>
    static Row OutputRow(string line, Row part, LineState state)
    {
        var number = part.Id[(part.Id.LastIndexOf('/') + 1)..];
        var last = state.Turns.LastOrDefault(t => t.Part.ToString(CultureInfo.InvariantCulture) == number)?.Last;
        return new Row(part.Children[0], OutputKind, 0, string.IsNullOrEmpty(last) ? Text.Of(LinesWords.PartSilent) : Text.Written(last), null, RowState.Idle, null, null, null, [],
            new Evidence("read", part.Evidence.AsOf, null), [], Shape.Well, line);
    }

    static Row PartRow(string line, PartView part, LineState state, LimitView? limit)
    {
        var args = new Dictionary<string, string> { ["tier"] = part.Tier ?? "-", ["account"] = part.Account };
        if (part.Ended is { } kind) args["kind"] = kind;
        var detail = Text.Of(part.Ended is null ? LinesWords.PartRunning : LinesWords.PartEnded, args);
        var running = part.Ended is null && state.Running;
        var rowState = part.Ended switch { null => running ? RowState.Working : RowState.Idle, "Done" or "Cancelled" => RowState.Done, _ => RowState.Failed };
        // What the part does now: it asks the owner's leave, it thinks (the agents' doors report no more of a turn), it is between turns, it is at its limit (until the
        // deadline, where a reset is known), or it has ended.
        var atLimit = part.Ended == "Limit" && limit is not null && state.Parts[^1].Id == part.Id;
        var now = part.Ended switch
        {
            null when state.OwnerAsks.Count > 0 => Text.Of(LinesWords.PartPermission),
            null => Text.Of(running ? LinesWords.PartThinking : LinesWords.PartIdle),
            _ when atLimit => Text.Of(limit!.At is null ? LinesWords.PartLimitedUnknown : LinesWords.PartLimited),
            _ => null,
        };
        Act[] stop = running ? [new Act("stop-turn", LinesWords.Say(LinesWords.ActStopTurn), false)] : [];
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
