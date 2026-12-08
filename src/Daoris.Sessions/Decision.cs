using Daoris.Drivers;
using Daoris.Kernel;

namespace Daoris.Sessions;

/// <summary>A word kept, a turn's end, a part that cannot go on and needs a place (it hit a limit, or its process is gone), or a look at a hand-over that waits.</summary>
internal enum Trigger { WordKept, TurnEnded, Place, HandOver }

/// <summary>An agent's accounts as the line read them once, to be judged: Decide never reads an account itself, and the account it picks is
/// the account the line opens (one walk).</summary>
internal sealed record Candidate(AgentId Agent, IReadOnlyList<AccountReading> Accounts);

/// <summary>What a decision may weigh of accounts. Current is the account of the part that cannot go on; Picked root's choice for the line;
/// Same the accounts of the part's agent; Next the role's other agents in order; Named the accounts of the agent a hand-over names.</summary>
internal sealed record Reach(AccountId Current, AccountId? Picked, IReadOnlyList<AccountReading> Same, IReadOnlyList<Candidate> Next, IReadOnlyList<AccountReading> Named);

/// <summary>What one trigger comes to: the answer is one of these, and it never reads an account.</summary>
internal abstract record Decision
{
    /// <summary>Tell the open, idle part these words now.</summary>
    public sealed record Resume : Decision;
    /// <summary>Stop the running turn, then go on in the same conversation with the words.</summary>
    public sealed record Interrupt : Decision;
    /// <summary>Root stopped the turn and has spoken since (or a word of theirs goes now), or a word is held for a parked line: the conversation goes on, told the held words.</summary>
    public sealed record Reopen : Decision;
    /// <summary>The turn ended with no commit while the landing waits for one: say so once, as an ordinary word.</summary>
    public sealed record Nudge : Decision;
    /// <summary>Two such turns in a row: ask the role's supervisor.</summary>
    public sealed record Ask : Decision;
    /// <summary>Nothing to do until something changes.</summary>
    public sealed record Wait : Decision;
    /// <summary>The line is closed, stopped or has no part: nothing is done.</summary>
    public sealed record Hold : Decision;
    /// <summary>Open the next part on this agent and account: the part's own account, where it is ready again, goes on in its conversation;
    /// any other is briefed. Why is `limit`, `restart`, `transient`, `now` (root's word after a stopped turn), `wake` (a word for a parked line) or `agent`.</summary>
    public sealed record Move(AgentId Agent, AccountId Account, string Why) : Decision;
    /// <summary>No account is ready: wait for the earliest moment one is.</summary>
    public sealed record Later(DateTimeOffset Until) : Decision;
}

/// <summary>The one pure decision: a function of the line's facts, the trigger and what accounts were read for it.</summary>
static class Decider
{
    /// <summary>The waits before each try of a provider failure that passes, in the conversation the part had: 1, 2, 4, 8 and 16 minutes.</summary>
    static readonly TimeSpan[] RetryDelays = [.. new[] { 1, 2, 4, 8, 16 }.Select(m => TimeSpan.FromMinutes(m))];

    /// <summary>The wait before the next try when <paramref name="made"/> were made in a row; null once the five are spent.</summary>
    public static TimeSpan? RetryDelay(int made) => made < RetryDelays.Length ? RetryDelays[made] : null;

    public static Decision Decide(SessionState line, Trigger trigger, Reach? reach = null)
    {
        if (line.Tip is not null) return new Decision.Hold();
        if (line.Stopped is not null) return new Decision.Hold();
        if (trigger == Trigger.Place) return Place(line, reach!);
        if (trigger == Trigger.HandOver)
        {
            if (line.Open is null && line.StoppedTurn is null && !line.Parked || line.HandingTo is null) return new Decision.Hold();   // a line whose turn root stopped, or that is parked, is handed over at once
            if (line.Running) return new Decision.Wait();
            return HandOver(line, reach) is { } handing ? handing : new Decision.Wait();   // the look asks again
        }
        var pending = line.Pending;
        if (trigger == Trigger.WordKept)
        {
            if (pending.Count == 0) return new Decision.Wait();
            if (line.StoppedTurn is not null)   // the line waits for root's next word; nobody else's starts it
                return line.Open is not null ? new Decision.Wait()
                    : line.Woken || pending.Any(w => w.Level == Level.Now) ? new Decision.Reopen() : new Decision.Wait();
            if (line.Open is null) return (line.Parked || line.Started.Standing && line.Parts.Count == 0) && line.Landing is null ? new Decision.Reopen() : new Decision.Hold();   // a word wakes a parked line, unless its landing is seen; a standing line with no part opens its first at a word
            if (!line.Running) return new Decision.Resume();
            return pending.Any(w => w.Level == Level.Now) ? new Decision.Interrupt() : new Decision.Wait();
        }
        if (line.Open is null) return new Decision.Hold();
        if (line.Running) return new Decision.Wait();   // a word already started the next turn
        if (HandOver(line, reach) is { } hand) return hand;
        if (pending.Count > 0) return new Decision.Resume();
        if (!line.Owes) return new Decision.Wait();   // a standing line, or a builder that said its ask needs no commit: nobody asks for one
        return line.Streak switch
        {
            0 => new Decision.Wait(),
            1 => new Decision.Nudge(),
            _ => line.Asked is null ? new Decision.Ask() : new Decision.Wait(),
        };
    }

    /// <summary>A hand-over asked for goes ahead when an account of the named agent is ready; until then the line goes on as it was, words included.</summary>
    static Decision.Move? HandOver(SessionState line, Reach? reach) =>
        line.HandingTo is { } to && reach?.Named.FirstOrDefault(a => a.Ready) is { } named ? new Decision.Move(new AgentId(to), named.Id, "agent") : null;

    /// <summary>Where a part that cannot go on goes: the agent a hand-over names, where an account of it is ready; its own account where it is ready again, another ready account of the same agent, the
    /// role's next agent; else the earliest reset of any of them. A line root picked an account for has that account only.</summary>
    static Decision Place(SessionState line, Reach reach)
    {
        var last = line.Parts.LastOrDefault();
        var agent = new AgentId(last?.Agent ?? line.Started.Agent);
        var why = last?.Ended switch { "Lost" => "restart", "Transient" => "transient", "Cancelled" => "now", "Parked" => "wake", _ => "limit" };
        var picked = reach.Picked is { } p && reach.Same.Any(a => a.Id == p) ? p : null;   // a pick of another agent's account does not bind this one
        IReadOnlyList<AccountReading> same = picked is { } pick ? [.. reach.Same.Where(a => a.Id == pick)] : reach.Same;
        IReadOnlyList<Candidate> next = picked is null ? reach.Next : [];
        if (HandOver(line, reach) is { } hand) return hand;
        if (same.FirstOrDefault(a => a.Id == reach.Current && a.Ready) is { } own) return new Decision.Move(agent, own.Id, why);
        if (same.FirstOrDefault(a => a.Ready) is { } other) return new Decision.Move(agent, other.Id, why);
        foreach (var candidate in next)
            if (candidate.Accounts.FirstOrDefault(a => a.Ready) is { } ready) return new Decision.Move(candidate.Agent, ready.Id, "agent");
        var earliest = same.Concat(next.SelectMany(c => c.Accounts)).Min(a => a.ReadyAt);
        return earliest is { } at ? new Decision.Later(at) : new Decision.Hold();
    }
}
