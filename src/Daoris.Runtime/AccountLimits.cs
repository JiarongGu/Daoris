using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Each account's limit across every session, folded from the ends of turns in commit order. The runtime chooses accounts by it and the window
/// shows it, so both name the same next try (note 218).</summary>
public sealed record AccountLimits
{
    public ImmutableDictionary<AccountScope, AccountUsage> Accounts { get; private init; } = ImmutableDictionary<AccountScope, AccountUsage>.Empty;

    /// <summary>The session as its turn ends at a limit, with what every session has met on that account.</summary>
    public Session Before(Session session)
    {
        var hit = session.Limits.AtEnd;
        var usage = Accounts.GetValueOrDefault(hit.Scope);
        return session with { Limits = session.Limits with { Last = usage?.Limit?.Last } };
    }

    /// <param name="session">The session after the end was folded into it.</param>
    /// <param name="probing">Its turn was the account's probe.</param>
    public AccountLimits After(Session session, SessionFact.TurnEnded end, long seq, bool probing = false)
    {
        if (session.Runs.IsEmpty || session.Limits.Change(end) is not { } change) return this;
        var (key, hit) = change;
        var limit = hit is null ? null : session.Limits.Reset;
        var usage = Accounts.GetValueOrDefault(key) ?? new AccountUsage();
        if (seq > usage.Sequence) usage = usage with { Limit = limit, Sequence = seq };
        if (probing && !session.Summarising && session.Limits.AnswersProbe(end, hit) && seq > (usage.Probe?.Sequence ?? 0))
            usage = usage with { Probe = new(seq, limit) };
        return this with { Accounts = Accounts.SetItem(key, usage) };
    }
}
