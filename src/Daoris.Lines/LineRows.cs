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
    public const string LineKind = "line", PartKind = "part";

    readonly Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts)>> states;
    readonly Func<string, string, Level, CancellationToken, Task> say;
    readonly Func<string, CancellationToken, Task> stop;
    readonly Func<string, string, CancellationToken, Task> handOver;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];
    readonly long start;

    public LineRows(Func<IReadOnlyList<(string Id, LineState State, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> Facts)>> states, Func<string, string, Level, CancellationToken, Task> say,
        Func<string, CancellationToken, Task> stop, Func<string, string, CancellationToken, Task> handOver, IClock clock)
    {
        this.states = states;
        this.say = say;
        this.stop = stop;
        this.handOver = handOver;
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
        var line = press.RowId[(LineKind.Length + 1)..];
        if (press.Verb == "stop") await stop(line, ct);
        else if (press.Verb == "hand-over")
        {
            var agent = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("agent", out var a) ? a.GetString() : null;
            if (string.IsNullOrWhiteSpace(agent)) return Refuse(LinesWords.RefusedAgent);
            try { await handOver(line, agent, ct); }
            catch (InvalidOperationException e) { return Refuse(LinesWords.RefusedHandOver, ("why", e.Message)); }
        }
        else
        {
            var words = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("words", out var w) ? w.GetString() : null;
            if (string.IsNullOrWhiteSpace(words)) return Refuse(LinesWords.RefusedWords);
            var now = press.Payload!.Value.TryGetProperty("level", out var l) && l.GetString() == "now";
            await say(line, words, now ? Level.Now : Level.Ordinary, ct);
        }
        lock (gate)
        {
            Refresh();
            return new Answer(known[press.RowId].Row, null);
        }
    }

    public void Refresh()
    {
        lock (gate)
        {
            var current = states().SelectMany(s => Describe(s.Id, s.State).Concat(StoryRows.Of(s.Id, s.Facts))).ToList();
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
        }
    }

    static Answer Refuse(string key, params (string, string)[] args) => new(null, LinesWords.Say(key, args));

    /// <summary>The line's row and a row for each of its parts.</summary>
    public static IEnumerable<Row> Describe(string line, LineState state)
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
            { Waits: Line.PlaceWait } => (RowState.Waiting, Text.Of(LinesWords.WaitsPlace)),
            { Waits: { } w } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsFault, new Dictionary<string, string> { ["why"] = w["fault:".Length..] })),
            { Running: true } => (RowState.Working, null),
            { Uncertain.Count: > 0 } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsUncertain, new Dictionary<string, string> { ["count"] = state.Uncertain.Count.ToString(CultureInfo.InvariantCulture) })),
            { Asked: "nobody" } => (RowState.NeedsYou, Text.Of(LinesWords.WaitsNobody)),
            { Asked: "supervisor" } => (RowState.Waiting, Text.Of(LinesWords.WaitsSupervisor)),
            _ => (RowState.Waiting, Text.Of(LinesWords.WaitsRun)),
        };
        IReadOnlyList<Act> acts = state.Over ? [] :
            [new Act("hand-over", LinesWords.Say(LinesWords.ActHandOver), false, true), new Act("stop", LinesWords.Say(LinesWords.ActStop), true)];
        // What the owner says to a live line goes in a box of its own: saying is the form's send, not one of the line's other acts.
        var form = state.Over ? null : new FormSpec(new Act("say", LinesWords.Say(LinesWords.ActSay), false), "words", LinesWords.Say(LinesWords.FormWords), 3);
        var parts = state.Parts.Select(p => PartRow(line, p)).ToList();
        yield return new Row(id, LineKind, 0, Text.Written(state.Started.Title), Text.Written(state.Started.Branch), rowState, waits, state.Since, null,
            acts, new Evidence("read", state.Since, null), [.. parts.Select(p => p.Id)], Subject: line, Form: form);   // a line is published under its quest's id: what a run and a question about it name
        foreach (var part in parts) yield return part;
    }

    static Row PartRow(string line, PartView part)
    {
        var args = new Dictionary<string, string> { ["tier"] = part.Tier ?? "-", ["account"] = part.Account };
        if (part.Ended is { } kind) args["kind"] = kind;
        var detail = Text.Of(part.Ended is null ? LinesWords.PartRunning : LinesWords.PartEnded, args);
        var state = part.Ended switch { null => RowState.Working, "Done" or "Cancelled" => RowState.Done, _ => RowState.Failed };
        return new Row($"{PartKind}/{line}/{part.Id.ToString(CultureInfo.InvariantCulture)}", PartKind, 0, Text.Written(part.Agent), detail, state, null, part.At, null, [],
            new Evidence("read", part.At, part.Tier), []);
    }
}
