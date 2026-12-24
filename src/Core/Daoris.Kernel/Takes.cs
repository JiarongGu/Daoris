using System.Text.Json.Nodes;

namespace Daoris.Kernel;

public static partial class Core
{
    static void HoldStarts(State s, Changes x, DateTimeOffset now)
    {
        bool Lost(Take t) => !t.Started || t.Group is { } group && !s.Groups[group].StartAtCommit
            || t.Request && s.Requests.GetValueOrDefault(t.Seq) is not { Keyed: true };
        Abandon(s, x, [.. s.Takes.Values.Where(Lost).OrderBy(t => t.Receipt)], "the kernel stopped while it was being carried out", now);
        foreach (var take in s.Takes.Values)
            if (!take.Recorded || take.Request && !s.Requests.ContainsKey(take.Seq)) Untake(s, x, take, now);
            else if (s.Live(take.Taker))
            {
                var held = take with { Until = now + Lease(s, take.Group) };
                s.Takes = s.Takes.SetItem(take.Receipt, held);
                x.Held.Add(held);
            }
    }

    static Take? HeldTake(State s, JsonObject body)
    {
        if (Number(body, "seq") is not { } seq) return null;
        var group = Text(body, "group");
        if (body["group"] is not null && group is null) return null;
        return s.Takes.Values.FirstOrDefault(t => t.Seq == seq && t.Group == group && !s.Live(t.Taker));
    }

    static (long?, string?) Resume(State s, Changes x, long from, long verb, JsonObject body, DateTimeOffset now)
    {
        if (HeldTake(s, body) is not { } held) return (null, "no such take is held for resume");
        Untake(s, x, held, now);
        if (held.Group is null) Keep(s, x, s.Requests[held.Seq] with { About = from });
        var take = held with { Taker = from, Receipt = ++s.LastTake, Until = now + Lease(s, held.Group) };
        s.Takes = s.Takes.Add(take.Receipt, take);
        x.Taken.Add(take);
        x.Resumed.Add(verb, take);
        return (take.Receipt, null);
    }

    /// <summary>What a consumer may read now, in read-position order: of what is about it and of each group it joined, the first row whose time has come; of a
    /// taking group, a new one only while its takes and what it gave back are fewer than its limit. A replay reads its watch alone.</summary>
    public static IEnumerable<(Reading At, long Pos, Row Row)> Readable(State s, long consumer, DateTimeOffset now,
        (string Watch, long Through)? replay = null, bool? watches = null, string? group = null)
    {
        (Reading At, long Pos, Row Row) First(Reading at, bool room) =>
            s.Rows(at).FirstOrDefault(p => !(p.Value.NextAt > now) && (room || p.Value.Attempts > 0)) is { Value: { } row } p ? (at, p.Key, row) : default;
        if (replay is { } range)
        {
            if (!s.CanReplay(consumer, range.Watch) || s.Replaying.ContainsKey(range.Watch)) return [];
            var next = First(new(range.Watch), true);
            return next.Row is not null && next.Pos <= range.Through ? [next] : [];
        }
        var joined = s.Joined.GetValueOrDefault(consumer) ?? [];
        if (group is not null)
        {
            if (!joined.Contains(group) || s.Replaying.ContainsKey(group)) return [];
            joined = [group];
        }
        else if (watches != false && joined.Overlaps(s.Replaying.Keys)) return [];
        var groups = joined.Select(name => s.Groups[name]).Where(g => watches is null || g.Watches == watches).Select(g => First(new(g.Name),
            g.Watches || s.Takes.Values.Count(t => t.Group == g.Name) + s.Rows(new(g.Name)).Values.Count(r => r.Attempts > 0) < g.Limit));
        if (group is null && watches != true) groups = groups.Prepend(First(new(null, consumer), true));
        // What an interceptor has keeps its sender waiting and has no read position to compare, so it is read before what is on the bus.
        return groups.Where(p => p.Row is not null).OrderByDescending(p => p.At.Group is { } name && s.Groups[name].Intercepts)
            .ThenBy(p => p.Pos).ThenBy(p => p.At.Group, StringComparer.Ordinal);
    }

    /// <summary>A watch only advances its cursor. Any real take stops the request's deadline, even before work starts.</summary>
    static Take? Read(State s, Changes x, Command.Read read, DateTimeOffset now)
    {
        var consumer = read.Consumer;
        if (Readable(s, consumer, now, read.Replay, read.Watches, read.Group).FirstOrDefault() is not (var at, var pos, { } row)) return null;
        var group = at.Group is { } name ? s.Groups[name] : null;
        Clear(s, x, at, pos);
        if (group is { Intercepts: false } && pos > group.Cursor) s.Put(x, group with { Cursor = pos });
        if (group is { Watches: true }) return new Take(0, consumer, group.Name, pos, row.Seq, false, 1, now, Started: false);
        var open = s.Requests.GetValueOrDefault(row.Seq);
        var take = new Take(++s.LastTake, consumer, at.Group, pos, row.Seq, open is not null, row.Attempts + 1,
            now + (group?.Lease ?? s.Lease), Started: group?.StartAtCommit != true) { Offered = group?.Intercepts == true };
        if (open is { Taken: false }) Mark(s, x, open with { Taken = true }, now, take.Started ? "started" : "taken");
        else if (open is not null && take.Started && !s.Takes.Values.Any(t => t.Seq == take.Seq && t.Started))
            Fact(x, take.Seq, now, "started", Verdict.Admitted);
        s.Takes = s.Takes.SetItem(take.Receipt, take);
        x.Taken.Add(take);
        return take;
    }

    static void Keep(State s, Changes x, OpenRequest r)
    {
        s.Requests = s.Requests.SetItem(r.Seq, r);
        x.Opened.Add(r);
    }

    static void Mark(State s, Changes x, OpenRequest r, DateTimeOffset now, string outcome)
    {
        Keep(s, x, r);
        Fact(x, r.Seq, now, outcome, Verdict.Admitted);
    }

    static readonly Sent Stale = new(0, Verdict.Denied, "not a take this consumer holds");

    /// <summary>The take a receipt names, where it is the consumer's: any other changes nothing.</summary>
    static Take? Current(State s, long consumer, long receipt) => s.Takes.TryGetValue(receipt, out var t) && t.Taker == consumer && s.Live(consumer) ? t : null;

    static Sent StartTake(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        if (take.Started) return new Sent(take.Seq, Verdict.Denied, "the take has already started");
        if (take.Request && !s.Requests.ContainsKey(take.Seq)) return new Sent(take.Seq, Verdict.Denied, "the request is not open");
        s.Takes = s.Takes.SetItem(receipt, take with { Started = true });
        x.Started.Add(receipt);
        return take.Request ? Fact(x, take.Seq, now, "started", Verdict.Admitted) : new Sent(take.Seq, Verdict.Admitted);
    }

    /// <summary>A taker acknowledges its take, ending it. A request taken is acknowledged with its answer, which ends it answered and is about its maker, `re`
    /// the request (an ask's, refuse, once or always), refused late where the request already ended; anything else with none.</summary>
    static Sent Ack(State s, Changes x, long consumer, long receipt, Message? answer, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        if (take.Offered) return Settle(s, x, take, answer, now);
        var open = s.Requests.GetValueOrDefault(take.Seq);
        if (answer is null)
        {
            if (open is not null) return new Sent(take.Seq, Verdict.Denied, "acknowledging an open request requires its answer");
            Untake(s, x, take, now);
            return new Sent(take.Seq, Verdict.Admitted);
        }
        if (!take.Request) return new Sent(take.Seq, Verdict.Denied, "only a request is answered");
        var wrong = Shape(answer, now, answer: true);
        var st = Record(s, x, consumer, wrong is not null ? new Message(answer.Kind ?? "", answer.Subject ?? "") { Re = take.Seq }
            : answer with { About = open?.Maker, Re = take.Seq }, now);
        if (wrong is not null) return Fact(x, st.Seq, now, "denied", Verdict.Denied, reason: wrong);
        if (open is null)
        {
            var decision = Fact(x, st.Seq, now, "late", Verdict.Denied, reason: "the request is not open");
            Late(s, x, take, st);
            return decision;
        }
        if (open.Holds is not null) return Answer(s, x, st, open, take, now);
        Close(s, x, open.Seq, now, answered: take.Receipt, reply: st);
        Untake(s, x, take, now);
        Fact(x, open.Seq, now, "finished", Verdict.Admitted);
        return new Sent(st.Seq, Verdict.Admitted);
    }

    /// <summary>After recording a late decision, release the take and tell a watch only if
    /// the request really ended. A refused unit may have undone the withdrawal.</summary>
    static void Late(State s, Changes x, Take take, Stored reply)
    {
        if (s.Requests.ContainsKey(take.Seq)) return;
        Untake(s, x, take, reply.At);
        if (take.WatchLate)
            Emit(s, x, new Message(Kinds.RequestLate, reply.Message.Subject)
                { Re = take.Seq, Body = reply.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture) }, reply.At);
    }

    /// <summary>A taker gives a message back with the time to read it again: a row again of its reading where it still waits (anything but a request that
    /// ended), read next no sooner than that time, its attempts counted; a request is untaken, its deadline holding again, only once no take holds it.</summary>
    static Sent GiveBack(State s, Changes x, long consumer, long receipt, DateTimeOffset at, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        if (take.Started && take.Group is { } group && s.Groups[group].StartAtCommit)
            return new Sent(take.Seq, Verdict.Denied, "the take has already started");
        ReturnTake(s, x, take, at, now);
        if (take.Offered) GoPast(s, x, group => !s.HasMember(group), now);
        return new Sent(take.Seq, Verdict.Admitted);
    }

    static void ReturnTake(State s, Changes x, Take take, DateTimeOffset at, DateTimeOffset now)
    {
        Untake(s, x, take, now);
        x.GivenBack.Add(take.Receipt);
        var request = s.Requests.GetValueOrDefault(take.Seq);
        if (take.Request && request is null) return;

        Put(s, x, take.Reading, take.Pos, new Row(take.Seq, take.Attempt, at));
        if (request is not null && !s.Takes.Values.Any(t => t.Seq == request.Seq))
            Mark(s, x, request with { Taken = false }, now, "given_back");
    }

    static TimeSpan Lease(State s, string? group) => group is null ? s.Lease : s.Groups[group].Lease;

    static Sent Renew(State s, Changes x, long consumer, long receipt, DateTimeOffset now)
    {
        if (Current(s, consumer, receipt) is not { } take) return Stale;
        s.Takes = s.Takes.SetItem(receipt, take with { Until = now + Lease(s, take.Group) });   // in memory only: a renewal writes nothing
        return new Sent(take.Seq, Verdict.Admitted);
    }

    /// <summary>A take ends (acknowledged, given back or abandoned): it holds its place in its group's limit no more.</summary>
    static void Untake(State s, Changes x, Take take, DateTimeOffset now)
    {
        if (!s.Live(take.Taker))
            foreach (var resume in s.Held.Values.Where(w => w.Message.Kind == Kinds.TakeResume
                && Body(w.Message) is { } body && HeldTake(s, body) == take).OrderBy(w => w.Seq))
                EndWait(s, x, resume, Kinds.Ended, now, "the take is no longer held");
        s.Takes = s.Takes.Remove(take.Receipt);
        if (take.Offered) s.Heard = s.Heard.SetItem(take.Group!, now);
        x.Untaken.Add(take);
    }

    /// <summary>The takes and calls of a handle that detached while its consumer lives, as they were when it detached: ended as its taker's going ends them,
    /// together (one whose lease lapsed went already, as lapsed). With no handle it stands before nothing, so it leaves the groups it intercepts for. A
    /// consumer opened with its handle ends with it.</summary>
    static void Cut(State s, Changes x, Command.Cut cut, DateTimeOffset now)
    {
        Abandon(s, x, [.. cut.Takes.Select(receipt => Current(s, cut.Consumer, receipt)).OfType<Take>()], "its taker's handle detached", now);
        foreach (var seq in cut.Calls) s.RemoveCaller(seq, cut.Consumer);
        if (cut.Ends && s.Live(cut.Consumer)) End(s, x, cut.Consumer, "its handle closed", now);
        foreach (var group in (s.Joined.GetValueOrDefault(cut.Consumer) ?? []).Where(name => s.Groups[name].Intercepts)) Leave(s, cut.Consumer, group);
        GoPast(s, x, group => !s.HasMember(group), now);
    }

    /// <summary>Lose all the taker's receipts together. Only unstarted work goes back to its group.</summary>
    static void Abandon(State s, Changes x, IReadOnlyList<Take> going, string reason, DateTimeOffset now)
    {
        foreach (var take in going)
        {
            if (take.Offered)
            {
                // It may have been about to refuse this one, and nobody can tell. The sender hears so and may send it again.
                var lost = $"its interceptor {take.Group} was lost: {reason}";
                EndWait(s, x, s.Held[take.Seq], Kinds.Refused, now, lost, text: lost);
                continue;
            }
            if (!take.Started)
            {
                if (take.Request && s.Requests.ContainsKey(take.Seq)) x.Fired.Add(take.Receipt);
                ReturnTake(s, x, take, now, now);
                continue;
            }
            if (s.Requests.TryGetValue(take.Seq, out var r)) Interrupt(s, x, r, now, reason, going);
            else if (!take.Request)
                Fact(x, take.Seq, now, "interrupted", Verdict.Denied, reason: take.Group is { } g ? $"its take in group {g}: {reason}" : reason);
            Untake(s, x, take, now);
        }
    }

    /// <summary>End the request once and refuse any message its ask was holding. One nobody had begun is refused as unread, so its maker knows that
    /// nothing of it happened.</summary>
    static void Interrupt(State s, Changes x, OpenRequest r, DateTimeOffset now, string reason, IReadOnlyList<Take> going, bool begun = true)
    {
        if (begun)
        {
            Close(s, x, r.Seq, now, Kinds.Interrupted, going: going);
            Fact(x, r.Seq, now, "interrupted", Verdict.Denied, reason: reason);
        }
        else
        {
            Close(s, x, r.Seq, now, Kinds.Refused, going: going, reason: reason);
            Fact(x, r.Seq, now, "unread", Verdict.Unread, reason: reason);
        }
        if (r.Holds is not { } held || !s.Held.TryGetValue(held, out var waiting)) return;
        EndWait(s, x, waiting, Kinds.Refused, now, $"its ask {r.Seq} was interrupted");
    }
}
