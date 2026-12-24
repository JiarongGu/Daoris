using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record AccountUsage
{
    public sealed record Reset(DateTimeOffset? Until, DateTimeOffset Next, Limit Last)
    {
        internal SessionFact.Waiting Waiting(string id, SessionFact.Moved? move = null) =>
            new(id, Last.Account, Until, Until is null, Last.Attempts, Next) { OnReset = move, Provider = Last.Provider, AccountId = Last.AccountId };
    }
    public Reset? Limit { get; init; }
    public DateTimeOffset? LimitedUntil => Limit?.Until ?? Limit?.Next;
    // Sessions can resume out of commit order, even when a clear arrives before the limit.
    internal long Sequence { get; init; }
    // An unrelated turn can commit before every waiter has consumed the probe's answer.
    internal sealed record Answer(long Sequence, Reset? Limit);
    internal Answer? Probe { get; init; }
}

/// <summary>The whole immutable fold of the session record. A helper's start also changes its parent,
/// and a limit belongs to an account across sessions. Feed the facts in watch order, keeping the
/// original record sequence for references and for account readings.</summary>
public sealed record SessionTable
{
    // A root can stop before its last descendant settles. Count the tree until then.
    // Conversations opened from one another can write in one folder side by side, so a folder lists its trees.
    internal sealed record Writer(string Root, int Members, string Family);
    internal ImmutableDictionary<string, ImmutableList<Writer>> Writers { get; init; }

    public SessionTable(StringComparer folders) => Writers = ImmutableDictionary.Create<string, ImmutableList<Writer>>(folders);

    /// <summary>The first conversation of the ones opened from one another or asked into one chat, whichever of them is asked.</summary>
    internal string Family(string id)
    {
        while (Sessions.GetValueOrDefault(id) is { } s && (s.Parent?.Session ?? s.Origin?.Session ?? s.Circle) is { } earlier) id = earlier;
        return id;
    }

    // A start holds its folder from the check to its first commit, before its own fact counts it.
    internal SessionTable Hold(string folder, string id, string? from) => this with
    {
        Writers = Writers.SetItem(folder, Writers.GetValueOrDefault(folder, []).Add(new(id, 0, Family(from ?? id)))),
    };

    internal SessionTable Unhold(string folder, string id) =>
        Writers.GetValueOrDefault(folder)?.Find(w => w.Root == id && w.Members == 0) is { } held ? Without(folder, held) : this;

    SessionTable Without(string folder, Writer writer)
    {
        var left = Writers[folder].Remove(writer);
        return this with { Writers = left.IsEmpty ? Writers.Remove(folder) : Writers.SetItem(folder, left) };
    }

    public ImmutableDictionary<string, Session> Sessions { get; private init; } = ImmutableDictionary<string, Session>.Empty;
    // An opening can precede a resume or just settle a stopped session's outstanding door.
    // Only active work counts. A reservation replaces that session's count until commit.
    ImmutableDictionary<string, Cast> Work { get; init; } = ImmutableDictionary<string, Cast>.Empty;
    ImmutableDictionary<string, Cast> Reserved { get; init; } = ImmutableDictionary<string, Cast>.Empty;
    internal ImmutableDictionary<string, Cast> Assignments =>
        Work.RemoveRange(Work.Keys.Where(id => Sessions[id].Inactive)).SetItems(Reserved);

    internal SessionTable Reserve(string id, Cast cast, bool resume) => Sessions[id].Inactive && !resume
        ? this : this with { Reserved = Reserved.SetItem(id, cast) };
    internal SessionTable Release(string id) => Reserved.ContainsKey(id) ? this with { Reserved = Reserved.Remove(id) } : this;

    ImmutableHashSet<string> Probes { get; init; } = [];
    public ImmutableDictionary<AccountScope, AccountUsage> Accounts { get; private init; } = ImmutableDictionary<AccountScope, AccountUsage>.Empty;

    internal AccountUsage.Answer? ProbeAnswer(Session s) => Accounts.GetValueOrDefault(s.Limits.ProbeScope)?.Probe is { } answer
        && answer.Sequence > s.Limits.WaitSequence ? answer : null;

    // Recheck in the waiter's inbox. A message, stop or changed policy can overtake the post.
    internal sealed record Wake(string Session, long Wait)
    {
        internal Input.Reset? Read(Session s) => Wait == s.Limits.WaitSequence ? new(s.Run, s.Turn, "continue") : null;
    }

    internal Machine.Step Reset(Session s, Machine.Step step, DateTimeOffset now)
    {
        // Another session can spend the scope while this waiter is busy, even after a successful probe.
        var answer = ProbeAnswer(s);
        if (Accounts.GetValueOrDefault(s.Limits.ProbeScope) is { Limit: { } newer } usage
            && usage.Sequence > (answer?.Sequence ?? s.Limits.WaitSequence) && newer.Next > now
            && (answer is not null || newer.Next > s.LimitWait!.Next))
            return new([newer.Waiting(s.Id, s.LimitWait!.OnReset) with { Re = usage.Sequence }], []);
        if (answer is null)
            return Probes.Any(id => Sessions[id].Limits.ProbeScope == s.Limits.ProbeScope) ? Machine.Nothing : step;
        if (answer.Limit is { } retry)
            return new([retry.Waiting(s.Id, s.LimitWait!.OnReset) with { Re = answer.Sequence }], []);
        var entry = step.Written.OfType<SessionFact.Entered>().Single(e => e.Entry.Kind == Entry.Reset);
        return step with { Written = step.Written.Replace(entry, entry with { Re = answer.Sequence }) };
    }

    internal SessionTable Fold(SessionFact fact, long seq, DateTimeOffset now, out IEnumerable<Wake> wakes)
    {
        var next = Fold(fact, seq, now);
        wakes = next.Wakes(this, fact, now);
        return next;
    }

    IEnumerable<Wake> Wakes(SessionTable before, SessionFact fact, DateTimeOffset now)
    {
        var id = fact.Session;
        if (before.Probes.Contains(id) && !Probes.Contains(id))
        {
            var scope = before.Sessions[id].Limits.ProbeScope;
            foreach (var s in Sessions.Values)
                if (s.ReadyWait is { } wait && s.Limits.ProbeScope == scope && (wait.Next <= now || ProbeAnswer(s) is not null))
                    yield return new(s.Id, s.Limits.WaitSequence);
            yield break;
        }
        // A helper's request can settle the last open door on its parent.
        id = fact is SessionFact.Requested { Parent: { } parent } ? parent.Session : id;
        var waiting = Sessions[id];
        if (waiting.ReadyWait is { } due && (fact is SessionFact.Opened or SessionFact.Waiting || before.Sessions[id].ReadyWait is null)
            && (due.Next <= now || ProbeAnswer(waiting) is not null))
            yield return new(id, waiting.Limits.WaitSequence);
    }

    public SessionTable Fold(SessionFact fact, long seq, DateTimeOffset at = default)
    {
        var sessions = Sessions;
        if (fact is SessionFact.Requested { Parent: { } parent })
            sessions = sessions.SetItem(parent.Session, Session.Fold(sessions[parent.Session], fact, seq, at));
        if (fact is SessionFact.Requested { Circle: { } circle } && sessions.TryGetValue(circle, out var first))
            sessions = sessions.SetItem(circle, first with { Joined = first.Joined.Add(fact.Session) });
        var before = sessions.GetValueOrDefault(fact.Session);
        // The first conversation is here whole, so the copy shares its words and reads nothing.
        if (fact is SessionFact.Branched branch) fact = branch.With(line => sessions[before!.Origin!.Session].EntryAt(line.Source));
        if (fact is SessionFact.TurnEnded { Reason: "limited" }) before = BeforeEnd(before!);
        var session = Session.Fold(before, fact, seq, at);
        return this with
        {
            Sessions = sessions.SetItem(fact.Session, session),
            Reserved = fact is SessionFact.Opened or SessionFact.Moved or SessionFact.Closed ? Reserved.Remove(session.Id) : Reserved,
            Work = fact switch
            {
                SessionFact.Closed => Work.Remove(session.Id),
                SessionFact.Became when session.Inactive => Work.Remove(session.Id),
                SessionFact.Opened { Resolved: { } cast } when !session.Ended => Work.SetItem(session.Id, cast),
                SessionFact.Moved move => Work.SetItem(session.Id, move.To),
                _ => Work,
            },
            Writers = Writing(sessions, before, session),
            Probes = fact switch
            {
                // A shared wake links to the answering turn. Only the original reset owns the probe.
                SessionFact.Entered { Entry.Kind: Entry.Reset, Re: null } => Probes.Add(session.Id),
                SessionFact.TurnEnded when !session.Summarising => Probes.Remove(session.Id),
                SessionFact.Closed or SessionFact.Became { State: SessionState.Stopped } => Probes.Remove(session.Id),
                _ => Probes,
            },
            Accounts = fact is SessionFact.TurnEnded end ? Measure(session, end, seq) : Accounts,
        };
    }

    ImmutableDictionary<string, ImmutableList<Writer>> Writing(ImmutableDictionary<string, Session> sessions, Session? before, Session after)
    {
        static bool Writes(Session? s) => s is { Ended: false } && (s.Parent is not null || s.State != SessionState.Stopped);
        if (Writes(before) == Writes(after)) return Writers;
        var (folder, root) = (after.Folder, after);
        while (root.Parent is { } parent && sessions.TryGetValue(parent.Session, out var above)) root = above;
        var held = Writers.GetValueOrDefault(folder, []);
        var writer = held.Find(w => w.Root == root.Id);
        var count = (writer?.Members ?? 0) + (Writes(after) ? 1 : -1);
        var rest = writer is null ? held : held.Remove(writer);
        if (count > 0) rest = rest.Add(new(root.Id, count, writer?.Family ?? Family(root.Origin?.Session ?? root.Circle ?? root.Id)));
        return rest.IsEmpty ? Writers.Remove(folder) : Writers.SetItem(folder, rest);
    }

    // Project the pending end and replay the committed end from the same scope's history.
    internal Session BeforeEnd(Session session)
    {
        var hit = session.Limits.AtEnd;
        var usage = Accounts.GetValueOrDefault(hit.Scope);
        return session with { Limits = session.Limits with { Last = usage?.Limit?.Last } };
    }

    ImmutableDictionary<AccountScope, AccountUsage> Measure(Session session, SessionFact.TurnEnded end, long seq)
    {
        if (session.Runs.IsEmpty || session.Limits.Change(end) is not { } change) return Accounts;
        var (key, hit) = change;
        var limit = hit is null ? null : session.Limits.Reset;
        var usage = Accounts.GetValueOrDefault(key) ?? new AccountUsage();
        if (seq > usage.Sequence) usage = usage with { Limit = limit, Sequence = seq };
        if (Probes.Contains(session.Id) && !session.Summarising && session.Limits.AnswersProbe(end, hit)
            && seq > (usage.Probe?.Sequence ?? 0))
            usage = usage with { Probe = new(seq, limit) };
        return Accounts.SetItem(key, usage);
    }
}
