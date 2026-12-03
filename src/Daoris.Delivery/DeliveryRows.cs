using System.Globalization;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery;

/// <summary>The landings as rows (kind "landing"): one per open landing and one per landing finished in the last day, judged from the landing's facts and published through the
/// kernel's <see cref="RowFeed"/>.</summary>
internal sealed class DeliveryRows(Func<IReadOnlyList<Row>> build, Func<string, Actor, CancellationToken, Task> stop, Func<string, Actor, bool> mayStop, IClock clock) : IRowSource
{
    public const string RowKind = "landing", RequirementKind = "requirement";

    readonly RowFeed feed = new(clock.Now.ToUnixTimeMilliseconds(), build);

    public string Kind => RowKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (feed.Find(press.RowId) is not { } row) return Refuse(DeliveryWords.RefusedRow, ("id", press.RowId));
        if (row.Acts.All(a => a.Verb != press.Verb)) return Refuse(DeliveryWords.RefusedVerb, ("verb", press.Verb));
        var session = press.RowId[..(press.RowId.IndexOf('/') is var cut and > 0 ? cut : press.RowId.Length)];
        var by = press.By ?? Actor.Anonymous;
        if (!mayStop(session, by)) return Refuse(DeliveryWords.RefusedPermission, ("act", Acts.Close));   // the one check of the press: it sends the work back with nothing landed
        await stop(session, by, ct);   // a requirement or an actor of the landing sends the landing back
        return new Answer(feed.Find(press.RowId) ?? throw new KeyNotFoundException(press.RowId), null);
    }

    public void Refresh() => feed.Refresh();

    static Answer Refuse(string key, params (string, string)[] args) => new(null, DeliveryWords.Say(key, args));

    /// <summary>The row of one landing. Place is the landing's place in the land queue, 0 when it holds none.</summary>
    public static Row Describe(string id, LandingState landing, Waiting waiting, int place, IReadOnlyList<Row> requirements)
    {
        var state = waiting.Step switch
        {
            Step.Done => RowState.Done,
            Step.Red => RowState.Failed,   // the act's end for this candidate: the session is told, and its next commit is the next candidate
            Step.Stopped => RowState.Failed,
            _ => waiting.On switch
            {
                "code" => RowState.Working, "conflict" or "abandoned" or "requirement:owner" => RowState.NeedsYou, _ => RowState.Waiting,
            },
        };
        var on = waiting.On;
        var block = landing.Block;
        Text? waits = waiting.Step is Step.Done or Step.Stopped or Step.Red ? null : on switch
        {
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
        IReadOnlyList<Act> acts = waiting.Step is Step.Prove or Step.Land ? [new Act("stop", DeliveryWords.Say(DeliveryWords.ActStop), true)] : [];   // a candidate in hand: stopping sends it back to the session
        // The landing is headed by its own words (which attempt, and the short commit it judges), names its session by Subject, and keeps in Since the moment its first
        // candidate was submitted (its Land, till there is one): what it waits on moves with each step, so where it stands in the line's story must not.
        var title = Text.Of(DeliveryWords.LandingTitle, new Dictionary<string, string> { ["attempt"] = Math.Max(1, landing.Attempts).ToString(CultureInfo.InvariantCulture) });
        Text? commit = landing.Candidate is { } candidate ? Text.Of(DeliveryWords.LandingCommit, new Dictionary<string, string> { ["commit"] = candidate.Commit[..Math.Min(7, candidate.Commit.Length)] }) : null;
        return new Row(id, RowKind, 0, title, commit, state, waits, landing.FirstSubmittedAt ?? landing.LandAt, waiting.Deadline,
            acts, new Evidence("read", waiting.Since, null), [.. requirements.Select(r => r.Id)], Shape.Landing, id);
    }

    /// <summary>A landing queued for its line's landing lease names the session of the landing ahead of it (kind "wait", about the waiting landing's session, its Class the session of the landing ahead: the
    /// holder at place 1, the one before it after), so an ask's page can tell what waits on what across its sessions. None for a landing that holds it, is not queued, or whose landing ahead is not known.</summary>
    public static Row? Wait(string id, Waiting waiting, string? aheadSession, int place) =>
        place == 0 || aheadSession is null ? null
            : new Row($"{id}/wait", "wait", 0, Text.Of(DeliveryWords.WaitsLanding), null, RowState.Waiting, null, waiting.Since, null, [], new Evidence("read", waiting.Since, null), [], Shape.Item, id, Class: aheadSession);

    /// <summary>The ask open for a requirement, only while the landing is open: a stopped, landed or freed landing has no one at work, whatever its last ask was.</summary>
    static Given? OpenFor(LandingState landing, string name) => landing.Stopped is null && landing.Landed is null && landing.Open?.Requirement == name ? landing.Open : null;

    static readonly IReadOnlyList<Act> Stops = [new Act("stop", DeliveryWords.Say(DeliveryWords.ActStop), true)];

    /// <summary>What works for the landing, as actors the rail lists with the others: the process of the check that landings now (kind "process", with the landing's stop) and the
    /// agent that reads (kind "reader"; the tier that ran once it has answered). Each is about the landing's session, like its requirements.</summary>
    public static IReadOnlyList<Row> Actors(string id, LandingState landing, IReadOnlyList<Need> requirements, Func<RequestState, string?> agent)
    {
        var rows = new List<Row>();
        foreach (var need in requirements)
        {
            var name = need.Name;
            var open = OpenFor(landing, name);
            if (open is not null && open.Who.StartsWith("check:", StringComparison.Ordinal))
            {
                rows.Add(new Row($"{id}/{name}/process", "process", 0, Text.Written(name), Text.Of(DeliveryWords.ProcessRunning), RowState.Working, null, landing.OpenAt, open.Deadline, Stops,
                    new Evidence("measured", landing.OpenAt, null), [], Shape.Agent, id));
                continue;
            }
            var reply = landing.Passes(need) ? landing.Kept[name] : landing.History.LastOrDefault(h => h.Requirement == name);
            var answerer = open?.Who ?? reply?.Who ?? "";
            if (!need.Review || !answerer.StartsWith("role:", StringComparison.Ordinal)) continue;
            var reading = agent(open?.State ?? reply!.State) ?? "";
            var state = open is not null ? RowState.Working : reply?.Outcome == Outcome.Pass ? RowState.Done : RowState.Failed;
            var tier = reply?.Tier;
            rows.Add(new Row($"{id}/{name}/agent", "reader", 0, Text.Written(reading),
                tier is null ? Text.Of(DeliveryWords.ReaderReading) : Text.Of(DeliveryWords.ReaderTier, new Dictionary<string, string> { ["tier"] = tier }), state, null,
                open is not null ? landing.OpenAt : reply?.At, open?.Deadline, open is not null ? Stops : [], new Evidence("said", reply?.At ?? landing.OpenAt, tier), [], Shape.Agent, id));
        }
        return rows;
    }

    /// <summary>The route call the landing made last (kind `call`, class `route`, on its line's Calls card): the route, perform or state, and how its request
    /// ended, read from the bus.</summary>
    public static Row? Route(string id, LandingState landing, Func<string, RequestState?> request) =>
        landing.Routing is { Request: { } rid } routed && request(rid) is { } asked
            ? new Row($"{id}/route/{rid}", "call", 0, Text.Of(DeliveryWords.CallRoute, new Dictionary<string, string> { ["route"] = routed.Route, ["ask"] = routed.Ask }),
                asked.End is { } end ? new Text(end.Outcome is Outcome.Broken or Outcome.TimedOut   // ended by no plugin: the outcome alone, never the English of the job that ended it
                    ? new Words(DeliveryWords.CallEndedBare, null, new Dictionary<string, Words> { ["outcome"] = end.Outcome.Worded() })
                    : new Words(DeliveryWords.CallEnded, new Dictionary<string, string> { ["words"] = end.Words }, new Dictionary<string, Words> { ["outcome"] = end.Outcome.Worded() }), null) : null,
                asked.End?.Outcome switch { null => RowState.Waiting, Outcome.Pass => RowState.Done, Outcome.Red or Outcome.Refused => RowState.Off, _ => RowState.Failed },
                null, asked.Opened, asked.Asked.Deadline, [], new Evidence("read", asked.End?.At ?? asked.Opened, null), [], Shape.Line, id, Class: "route")
            : null;

    /// <summary>One row per requirement (kind "requirement"): its outcome and what answered it, which check ran or which agent read at which
    /// tier, and when. A pass kept from an earlier candidate that still fits shows as it was given.</summary>
    public static IReadOnlyList<Row> Requirements(string id, LandingState landing, IReadOnlyList<Need> requirements, Func<RequestState, string?> agent, Func<string?, Words> who) =>
    [
        .. requirements.Select(need =>
        {
            var name = need.Name;
            var open = OpenFor(landing, name);
            var reply = landing.Passes(need) ? landing.Kept[name] : landing.History.LastOrDefault(h => h.Requirement == name);
            var answerer = open?.Who ?? reply?.Who ?? "";
            var state = open is not null ? RowState.Working : reply?.Outcome switch
            {
                Outcome.Pass => RowState.Done,
                Outcome.Broken => landing.Stopped is null ? RowState.Waiting : RowState.Failed,
                null => RowState.Todo,
                _ => RowState.Failed,
            };
            var how = answerer.StartsWith("check:", StringComparison.Ordinal) ? "measured" : answerer.Length > 0 ? "said" : "read";
            // Who answered is worded by the one wording of an actor: a check is run by this unit's job, a reader is the agent that read (its session's, from the request's end), and a review says who answered it (root, or a role's holder).
            Text? detail = answerer.Length == 0 ? null : answerer == "holder" ? (open is null && reply is { } said ? new Text(new Words(DeliveryWords.EvidenceReview, null, new Dictionary<string, Words> { ["by"] = who(said.State.End!.By) }), null) : Text.Of(DeliveryWords.EvidenceHolder))
                : answerer.StartsWith("check:", StringComparison.Ordinal) ? new Text(new Words(DeliveryWords.EvidenceCheck, null, new Dictionary<string, Words> { ["by"] = Kernel.Actors.Worded(ActorKind.Job, "delivery") }), null)
                : new Text(new Words(DeliveryWords.EvidenceAgent, null, new Dictionary<string, Words> { ["by"] = Kernel.Actors.Worded(ActorKind.Agent, answerer.StartsWith("role:", StringComparison.Ordinal) ? answerer["role:".Length..] : null, agent: agent((open?.State ?? reply!.State))) }), null);
            var title = need.Review ? Text.Of(DeliveryWords.RequirementReview, new Dictionary<string, string> { ["name"] = name }) : Text.Written(name);
            return new Row($"{id}/{name}", RequirementKind, 0, title, detail, state, null, open is not null ? landing.OpenAt : reply?.At, open?.Deadline, open is not null && answerer.StartsWith("check:", StringComparison.Ordinal) ? Stops : [],
                new Evidence(how, reply?.At ?? landing.CandidateAt, reply?.Tier), [], Shape.Requirement, id, Class: need.Review ? "review" : "check");
        }),
    ];
}
