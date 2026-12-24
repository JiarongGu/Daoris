using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

public sealed record Limit(string? Provider, string? Account, bool Summary, DateTimeOffset? Resets, int Attempts, int FailedProbes)
{
    public string? AccountId { get; init; }
    internal AccountScope Scope => AccountScope.Of(Provider!, Account, AccountId);

    internal static Limit From(Limit? previous, SessionFact.Limited? hit, SessionFact.RunOpened? run)
    {
        var account = hit?.Account ?? run?.Cast.Account;
        var id = run?.IdFor(account);
        if (previous is not null && previous.Scope != AccountScope.Of(run?.Provider!, account, id))
            previous = null;
        return new(run?.Provider, account, run?.Summary is not null, hit?.Resets, previous?.Attempts ?? 0, previous?.FailedProbes ?? 0)
            { AccountId = id };
    }

    internal Limit End(bool probe) => this with
    {
        Attempts = Attempts + 1,
        FailedProbes = probe && Attempts > 0 ? FailedProbes + 1 : FailedProbes,
    };

    internal AccountUsage.Reset Wait(DateTimeOffset now)
    {
        var due = Resets?.AddSeconds(5);
        var backoff = now.AddMinutes(15 << Math.Min(FailedProbes, 4));
        if (due > now) return new(Resets, Attempts > 1 && due < backoff ? backoff : due.Value, this);
        return new(null, backoff, this);
    }
}

/// <summary>The session's limit history, pending wake and committed destination (note 44).</summary>
public sealed record LimitState(ImmutableArray<LimitStep>? OnLimit = null)
{
    internal Limit? Last { get; init; }
    internal DateTimeOffset LimitedAt { get; private init; }
    SessionFact.RunOpened? Run { get; init; }
    internal SessionFact.Limited? Reported { get; init; }
    public Limit? Current => Reported is null ? Last : AtEnd;
    internal AccountUsage.Reset Reset => Current!.Wait(LimitedAt);
    public SessionFact.Waiting? Wait { get; private init; }
    internal long WaitSequence { get; private init; }
    internal AccountScope ProbeScope { get; private init; }
    internal SessionFact.Moved? Moving { get; private init; }
    /// <summary>The last move the person asked for, until a turn of its cast ends well.</summary>
    internal SessionFact.Moved? Unproven { get; private init; }
    /// <summary>The casts that failed this work, until a turn ends well: those a move went to that never opened and those the work left because they
    /// could not go on. No automatic move tries them again, so failing casts cannot pass the work round.</summary>
    internal ImmutableArray<Cast> Failed { get; private init; } = [];

    // Capture the scope once, before a move or a new run replaces the waiting cast.
    bool UnknownReset { get; init; }
    internal LimitState Waiting(SessionFact.Waiting wait, long seq) => this with
    {
        Wait = wait, WaitSequence = seq, UnknownReset = wait.Probe,
        ProbeScope = AccountScope.Of(wait.OnReset?.To.Provider ?? wait.Provider ?? Run?.Provider!, wait.Account, wait.AccountId),
    };

    public AccountScope Observed(SessionFact.TurnEnded end)
    {
        var provider = end.Ran?.Provider ?? Run?.Provider!;
        var account = end.Ran?.Account ?? Run?.Cast.Account;
        return AccountScope.Of(provider, account, provider == Run?.Provider ? Run?.IdFor(account) : null);
    }

    /// <summary>After folding the end, a hit sets its own account's limit. Only an observed
    /// successful yield clears one. Other endings leave the account unchanged.</summary>
    public (AccountScope Scope, Limit? Hit)? Change(SessionFact.TurnEnded end) =>
        Last is { } hit && end.LimitedAt.HasValue ? (hit.Scope, hit) :
        end.SuccessfulYield ? (Observed(end), null) : null;

    internal bool AnswersProbe(SessionFact.TurnEnded end, Limit? hit) =>
        Observed(end) == ProbeScope && (hit is null || hit.Scope == ProbeScope);

    internal Limit AtEnd => Limit.From(Last, Reported, Run);

    internal LimitState Finish(SessionFact.TurnEnded end)
    {
        var hit = end.Reason == "limited" ? AtEnd : null;
        return this with
        {
            Last = hit?.End(UnknownReset && AnswersProbe(end, hit)),
            LimitedAt = end.LimitedAt.GetValueOrDefault(), Reported = null, UnknownReset = false,
            Failed = end.SuccessfulYield ? [] : Failed, Unproven = end.SuccessfulYield ? null : Unproven,
        };
    }

    internal LimitState Start(bool reset) => this with { UnknownReset = reset && UnknownReset, Wait = null };

    internal LimitState Open(SessionFact.RunOpened run) => this with
    {
        Run = run, Reported = null, Last = Wait is null ? null : Last, Moving = run.Summary is null ? null : Moving,
    };

    internal LimitState Move(SessionFact.Moved move) => this with
    {
        Moving = move, Wait = null, Last = null, Reported = null, Unproven = move is { ByPerson: true, Back: null } ? move : null,
        Failed = move.Back is null && move.Failed is null ? Failed : Failed.Add(move.From),
    };

    /// <summary>The run at work goes on, so nothing opens. What last worked is still the cast before the first change nobody has seen work.</summary>
    internal LimitState Adjust(SessionFact.Moved move) =>
        (Unproven?.From ?? move.From) is var worked && worked == move.To ? this with { Unproven = null } : this with { Unproven = move with { From = worked } };

    internal LimitState Cancel(bool keepWake = false) => this with { Moving = null, Wait = keepWake ? Wait : null };
}
