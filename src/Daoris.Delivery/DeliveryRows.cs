using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>The runs as rows (kind "run"): one per open run and one per run finished in the last day, judged from the run's facts.
/// A row is sent again, with a higher version, only when its content changed.</summary>
internal sealed class DeliveryRows : IRowSource
{
    public const string RowKind = "run", RequirementKind = "requirement";

    readonly Func<IReadOnlyList<Row>> build;
    readonly Func<string, CancellationToken, Task> stop;
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];   // the highest version each row has had, kept after its removal
    readonly long start;

    public DeliveryRows(Func<IReadOnlyList<Row>> build, Func<string, CancellationToken, Task> stop, IClock clock)
    {
        this.build = build;
        this.stop = stop;
        start = clock.Now.ToUnixTimeMilliseconds();
    }

    public string Kind => RowKind;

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
        if (row is null) return Refuse(DeliveryWords.RefusedRow, ("id", press.RowId));
        if (row.Acts.All(a => a.Verb != press.Verb)) return Refuse(DeliveryWords.RefusedVerb, ("verb", press.Verb));
        await stop(press.RowId[..(press.RowId.IndexOf('/') is var cut and > 0 ? cut : press.RowId.Length)], ct);   // a requirement or an actor of the run stops the run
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
            var current = build();
            foreach (var fresh in current)
            {
                var content = JsonSerializer.Serialize(fresh);
                if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) continue;
                var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start;   // a first sight starts at the clock
                high[fresh.Id] = version;
                var row = fresh with { Version = version };
                known[row.Id] = (content, row);
                Send(new Upserted(row));
            }
            foreach (var gone in known.Keys.Except(current.Select(r => r.Id)).ToList())
            {
                known.Remove(gone);
                Send(new Removed(gone, ++high[gone]));
            }
        }
    }

    void Send(RowChange change)
    {
        foreach (var watcher in watchers) watcher.Writer.TryWrite(change);
    }

    static Answer Refuse(string key, params (string, string)[] args) => new(null, DeliveryWords.Say(key, args));

    /// <summary>The row of one run. Place is the run's place in the land queue, 0 when it holds none.</summary>
    public static Row Describe(string id, RunState run, Waiting waiting, int place, IReadOnlyList<Row> requirements)
    {
        var state = waiting.Step switch
        {
            Step.Done => RowState.Done,
            Step.Stopped => RowState.Failed,
            _ => waiting.On switch
            {
                "builder" or "code" => RowState.Working, "conflict" or "abandoned" or "requirement:owner" => RowState.NeedsYou, _ => RowState.Waiting,
            },
        };
        var on = waiting.On;
        var block = run.Block;
        Text? waits = waiting.Step is Step.Done or Step.Stopped ? null : on switch
        {
            "builder" => Text.Of(DeliveryWords.WaitsBuilder),
            "lease" when place > 0 => Text.Of(DeliveryWords.WaitsLease, new Dictionary<string, string> { ["place"] = place.ToString(CultureInfo.InvariantCulture) }),
            "conflict" => Text.Of(DeliveryWords.WaitsConflict, new Dictionary<string, string> { ["paths"] = string.Join(", ", block?.Paths ?? []) }),
            "git" => Text.Of(DeliveryWords.WaitsGit, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "push" => Text.Of(DeliveryWords.WaitsPush, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "route" => Text.Of(DeliveryWords.WaitsRoute, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "abandoned" => Text.Of(DeliveryWords.WaitsAbandoned, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            "fault" => Text.Of(DeliveryWords.WaitsFault, new Dictionary<string, string> { ["why"] = block?.Why ?? "" }),
            _ when on.StartsWith("requirement:", StringComparison.Ordinal) =>
                Text.Of(DeliveryWords.WaitsRequirement, new Dictionary<string, string> { ["name"] = on["requirement:".Length..] }),
            _ => Text.Of(DeliveryWords.WaitsCode),
        };
        IReadOnlyList<Act> acts = waiting.Step is Step.Done or Step.Stopped ? [] : [new Act("stop", DeliveryWords.Say(DeliveryWords.ActStop), true)];
        // The run is headed by its own words (which attempt, and the short commit it judges), names the quest it delivers by Subject, and keeps in Since the moment its first
        // candidate was submitted (its taking, till there is one): what it waits on moves with each step, so where it stands in the line's story must not.
        var title = Text.Of(DeliveryWords.RunTitle, new Dictionary<string, string> { ["attempt"] = Math.Max(1, run.Attempts).ToString(CultureInfo.InvariantCulture) });
        Text? commit = run.Candidate is { } candidate ? Text.Of(DeliveryWords.RunCommit, new Dictionary<string, string> { ["commit"] = candidate.Commit[..Math.Min(7, candidate.Commit.Length)] }) : null;
        return new Row(id, RowKind, 0, title, commit, state, waits, run.FirstSubmittedAt ?? run.TakenAt, waiting.Deadline,
            acts, new Evidence("read", waiting.Since, null), [.. requirements.Select(r => r.Id)], Shape.Run, run.Taken.Quest);
    }

    /// <summary>A run queued for its line's landing lease names the quest of the run ahead of it (kind "wait", about the waiting run's quest, its Class the quest of the run ahead: the
    /// holder at place 1, the one before it after), so an ask's page can tell what waits on what across its lanes. None for a run that holds it, is not queued, or whose run ahead is not known.</summary>
    public static Row? Wait(string runId, RunState run, Waiting waiting, string? aheadQuest, int place) =>
        place == 0 || aheadQuest is null ? null
            : new Row($"{runId}/wait", "wait", 0, Text.Of(DeliveryWords.WaitsLanding), null, RowState.Waiting, null, waiting.Since, null, [], new Evidence("read", waiting.Since, null), [], Shape.Item, run.Taken.Quest, Class: aheadQuest);

    /// <summary>The ask open for a requirement, only while the run is open: a stopped, landed or freed run has no one at work, whatever its last ask was.</summary>
    static Asked? OpenFor(RunState run, string name) => run.Stopped is null && run.Landed is null && !run.Freed && run.Open?.Requirement == name ? run.Open : null;

    static readonly IReadOnlyList<Act> Stops = [new Act("stop", DeliveryWords.Say(DeliveryWords.ActStop), true)];

    /// <summary>What works for the run, as actors the rail lists with the others: the process of the gate that runs now (kind "process", with the run's stop) and the
    /// agent that reads (kind "reader"; the tier that ran once it has answered). Each is about the run's quest, like its requirements.</summary>
    public static IReadOnlyList<Row> Actors(string runId, RunState run, IReadOnlyList<string> requirements)
    {
        var rows = new List<Row>();
        foreach (var name in requirements)
        {
            var open = OpenFor(run, name);
            if (open is not null && open.Answerer.StartsWith("gate:", StringComparison.Ordinal))
            {
                rows.Add(new Row($"{runId}/{name}/process", "process", 0, Text.Written(name), Text.Of(DeliveryWords.ProcessRunning), RowState.Working, null, run.OpenAt, open.Deadline, Stops,
                    new Evidence("measured", run.OpenAt, null), [], Shape.Agent, run.Taken.Quest));
                continue;
            }
            var reply = run.Passes(name) ? run.Kept[name] : run.History.LastOrDefault(h => h.Requirement == name);
            var answerer = open?.Answerer ?? reply?.Answerer ?? "";
            if (name != "reader" || !answerer.StartsWith("agent:", StringComparison.Ordinal)) continue;
            var agent = answerer["agent:".Length..].Split(':')[0];
            var state = open is not null ? RowState.Working : reply?.Outcome == Outcome.Pass ? RowState.Done : RowState.Failed;
            var tier = reply?.Tier;
            rows.Add(new Row($"{runId}/{name}/agent", "reader", 0, Text.Written(agent),
                tier is null ? Text.Of(DeliveryWords.ReaderReading) : Text.Of(DeliveryWords.ReaderTier, new Dictionary<string, string> { ["tier"] = tier }), state, null,
                open is not null ? run.OpenAt : reply?.At, open?.Deadline, open is not null ? Stops : [], new Evidence("said", reply?.At ?? run.OpenAt, tier), [], Shape.Agent, run.Taken.Quest));
        }
        return rows;
    }

    /// <summary>The route call the run made last (kind `call`, class `route`, on its line's Calls card): the route, perform or state, and how its request
    /// ended, read from the bus.</summary>
    public static Row? Route(string runId, RunState run, Func<string, RequestState?> request) =>
        run.Routing is { Request: { } id } routed && request(id) is { } asked
            ? new Row($"{runId}/route/{id}", "call", 0, Text.Of(DeliveryWords.CallRoute, new Dictionary<string, string> { ["route"] = routed.Route, ["ask"] = routed.Ask }),
                asked.End is { } end ? new Text(end.Outcome is Outcome.Broken or Outcome.TimedOut   // ended by no plugin: the outcome alone, never the English of the job that ended it
                    ? new Words(DeliveryWords.CallEndedBare, null, new Dictionary<string, Words> { ["outcome"] = end.Outcome.Worded() })
                    : new Words(DeliveryWords.CallEnded, new Dictionary<string, string> { ["words"] = end.Words }, new Dictionary<string, Words> { ["outcome"] = end.Outcome.Worded() }), null) : null,
                asked.End?.Outcome switch { null => RowState.Waiting, Outcome.Pass => RowState.Done, Outcome.Red or Outcome.Refused => RowState.Off, _ => RowState.Failed },
                null, asked.Opened, asked.Asked.Deadline, [], new Evidence("read", asked.End?.At ?? asked.Opened, null), [], Shape.Line, run.Taken.Quest, Class: "route")
            : null;

    /// <summary>One row per requirement (kind "requirement"): its outcome and what answered it, which gate ran or which agent read at which
    /// tier, and when. A pass kept from an earlier candidate that still fits shows as it was given.</summary>
    public static IReadOnlyList<Row> Requirements(string runId, RunState run, IReadOnlyList<string> requirements) =>
    [
        .. requirements.Select(name =>
        {
            var open = OpenFor(run, name);
            var reply = run.Passes(name) ? run.Kept[name] : run.History.LastOrDefault(h => h.Requirement == name);
            var answerer = open?.Answerer ?? reply?.Answerer ?? "";
            var state = open is not null ? RowState.Working : reply?.Outcome switch
            {
                Outcome.Pass => RowState.Done,
                Outcome.Broken => run.Stopped is null ? RowState.Waiting : RowState.Failed,
                null => RowState.Todo,
                _ => RowState.Failed,
            };
            var how = answerer.StartsWith("gate:", StringComparison.Ordinal) ? "measured" : answerer.Length > 0 ? "said" : "read";
            // Who answered is worded by the one wording of an actor: a gate is run by this unit's job, a reader is the role's holder on the agent that read ("agent:{id}[:{account}]").
            Text? detail = answerer.Length == 0 ? null : answerer == "holder" ? Text.Of(DeliveryWords.EvidenceHolder)
                : answerer.StartsWith("gate:", StringComparison.Ordinal) ? new Text(new Words(DeliveryWords.EvidenceGate, null, new Dictionary<string, Words> { ["by"] = Kernel.Actors.Worded(ActorKind.Job, "delivery") }), null)
                : new Text(new Words(DeliveryWords.EvidenceAgent, null, new Dictionary<string, Words> { ["by"] = Kernel.Actors.Worded(ActorKind.Agent, "reader", null, answerer.Split(':')[1]) }), null);
            var title = name switch
            {
                "reader" => Text.Of(DeliveryWords.RequirementReader), "owner" => Text.Of(DeliveryWords.RequirementOwner), _ => Text.Written(name),
            };
            return new Row($"{runId}/{name}", RequirementKind, 0, title, detail, state, null, open is not null ? run.OpenAt : reply?.At, open?.Deadline, open is not null && answerer.StartsWith("gate:", StringComparison.Ordinal) ? Stops : [],
                new Evidence(how, reply?.At ?? run.CandidateAt, reply?.Tier), [], Shape.Requirement, run.Taken.Quest, Class: name is "reader" or "owner" ? name : "gate");
        }),
    ];
}
