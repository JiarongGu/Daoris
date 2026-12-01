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
    public IReadOnlyList<string> Kinds => [LineKind, WordKind, PartKind];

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
                case "stop-turn": await deeds.SayAsync(line, Line.StopTurnWords, Level.Now, ct); break;
                case "finish": await deeds.SayAsync(line, Line.FinishWords, Level.Ordinary, ct); break;
                case "go-on": await deeds.GoOnAsync(line, ct); break;
                case "hand-over":
                    if (string.IsNullOrWhiteSpace(Payload("agent"))) return Refuse(LinesWords.RefusedAgent);
                    await deeds.HandOverAsync(line, Payload("agent")!, ct);
                    break;
                case "remove": await deeds.WithdrawAsync(line, WordOf(row.Id), ct); break;
                case "send-now": await deeds.SendNowAsync(line, WordOf(row.Id), ct); break;
                case "edit":
                    if (string.IsNullOrWhiteSpace(Payload("words"))) return Refuse(LinesWords.RefusedWords);
                    await deeds.RewordAsync(line, WordOf(row.Id), Payload("words")!, ct);
                    break;
                default:   // say
                    if (string.IsNullOrWhiteSpace(Payload("words"))) return Refuse(LinesWords.RefusedWords);
                    await deeds.SayAsync(line, Payload("words")!, Payload("level") == "now" ? Level.Now : Level.Ordinary, ct);
                    break;
            }
        }
        catch (InvalidOperationException e) { return Refuse(LinesWords.RefusedHandOver, ("why", e.Message)); }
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

    /// <summary>The line's row, a row for each of its parts (each with the output it has given) and one for each word still queued. `limit` is what the accounts
    /// say of a line that waits on one, read by the caller.</summary>
    public static IEnumerable<Row> Describe(string line, LineState state, LimitView? limit = null)
    {
        var id = $"{LineKind}/{line}";
        var (rowState, waits) = state switch
        {
            { Tip: not null } => (RowState.Done, null),
            { Stopped: not null } => (RowState.Failed, null),
            { OwnerAsks.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsPermission)),
            { Waits: Line.RetryWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransient, new Dictionary<string, string> { ["at"] = state.RetryAt?.ToString("u", CultureInfo.InvariantCulture) ?? "", ["try"] = state.Tries.ToString(CultureInfo.InvariantCulture) })),
            { TransientAsk: "supervisor", Waits: "ended:Transient" } => (RowState.Waiting, Text.Of(LinesWords.WaitsTransientSpent)),
            { Waits: { } w } when w.StartsWith("ended:", StringComparison.Ordinal) =>
                (RowState.NeedsYou, Text.Of(LinesWords.WaitsEnded, new Dictionary<string, string> { ["kind"] = w["ended:".Length..] })),
            { Waits: Line.PlaceWait, Failures: > 0 } => (RowState.Waiting, Text.Of(LinesWords.WaitsRetry, new Dictionary<string, string> { ["why"] = state.FailedWhy ?? "" })),
            { Waits: Line.PlaceWait } when limit is not null => (RowState.Waiting, Text.Of(LinesWords.WaitsLimit, new Dictionary<string, string> { ["account"] = limit.Account, ["at"] = limit.At?.ToString("u", CultureInfo.InvariantCulture) ?? "" })),
            { Waits: Line.PlaceWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsPlace)),
            { Waits: { } w } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsFault, new Dictionary<string, string> { ["why"] = w["fault:".Length..] })),
            { Running: true } => (RowState.Working, null),
            { Uncertain.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsUncertain, new Dictionary<string, string> { ["count"] = state.Uncertain.Count.ToString(CultureInfo.InvariantCulture) })),
            { Asked: "nobody" } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsNobody)),
            { Asked: "supervisor" } => (RowState.Waiting, Text.Of(LinesWords.WaitsSupervisor)),
            _ => (RowState.Waiting, Text.Of(LinesWords.WaitsRun)),
        };
        // Stopping the line is held to confirm; finishing it (the builder wraps up at the turn's end) and stopping its turn (the builder waits for the next word) are presses of their own.
        var goOn = state.Waits == Line.PlaceWait && limit?.Ready is { } ready ? new[] { new Act("go-on", LinesWords.Say(LinesWords.ActGoOn, ("account", ready)), false) } : [];
        IReadOnlyList<Act> acts = state.Over ? [] :
        [
            new Act("hand-over", LinesWords.Say(LinesWords.ActHandOver), false), .. goOn, new Act("finish", LinesWords.Say(LinesWords.ActFinish), false),
            new Act("stop-turn", LinesWords.Say(LinesWords.ActStopTurn), false), new Act("stop", LinesWords.Say(LinesWords.ActStop), true),
        ];
        // What the owner says to a live line goes in a box of its own: saying is the form's send (at the end of the turn) or its urgent send (now), not one of the line's other acts.
        var form = state.Over ? null : new FormSpec(new Act("say", LinesWords.Say(LinesWords.ActSay), false), "words", LinesWords.Say(LinesWords.FormWords), 3,
            Urgent: new Act("say", LinesWords.Say(LinesWords.ActSayNow), false));
        var parts = state.Parts.Select(p => PartRow(line, p, state, limit)).ToList();
        yield return new Row(id, LineKind, 0, Text.Written(state.Started.Title), Text.Written(state.Started.Branch), rowState, waits, state.Since, null,
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: line, Form: form);   // a line is published under its quest's id: what a run and a question about it name
        foreach (var part in parts)
        {
            yield return part;
            yield return OutputRow(line, part, state);
        }
        foreach (var word in state.Pending) yield return WordRow(line, word, state);
    }

    static Row WordRow(string line, WordView word, LineState state) =>
        new($"{WordKind}/{line}/{word.Id.ToString(CultureInfo.InvariantCulture)}", WordKind, 0, Text.Written(word.Words), Text.Of(LinesWords.WordQueued), RowState.Waiting, null, null, null,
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
        var rowState = part.Ended switch { null => RowState.Working, "Done" or "Cancelled" => RowState.Done, _ => RowState.Failed };
        // What the part does now: it asks the owner's leave, it thinks (the agents' doors report no more of a turn), it is limited until a time, or it has ended.
        var now = part.Ended switch
        {
            null when state.OwnerAsks.Count > 0 => Text.Of(LinesWords.PartPermission),
            null => Text.Of(LinesWords.PartThinking),
            "Limit" when limit is not null && state.Parts[^1].Id == part.Id => Text.Of(LinesWords.PartLimited, new Dictionary<string, string> { ["at"] = limit.At?.ToString("u", CultureInfo.InvariantCulture) ?? "" }),
            _ => null,
        };
        var stop = part.Ended is null ? new[] { new Act("stop-turn", LinesWords.Say(LinesWords.ActStopTurn), false) } : [];
        var number = part.Id.ToString(CultureInfo.InvariantCulture);
        return new Row($"{PartKind}/{line}/{number}", PartKind, 0, Text.Written(part.Agent), detail, rowState, now, part.At, null, stop,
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
    LimitView? Limit(string line, LineState state);
}
