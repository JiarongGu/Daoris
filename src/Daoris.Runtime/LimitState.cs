using System.Collections.Immutable;
using Daoris.Configuration;

namespace Daoris.Runtime;

public sealed record Limit(string? Provider, string? Account, bool Summary, DateTimeOffset? Resets, int Attempts, int FailedProbes)
{
    internal (string? Provider, string? Account) Scope => (Provider, Account);

    internal static Limit From(Limit? previous, SessionFact.Limited? hit, SessionFact.RunOpened? run)
    {
        var account = hit?.Account ?? run?.Cast.Account;
        if (previous is not null && previous.Scope != (run?.Provider, account))
            previous = null;
        return new(run?.Provider, account, run?.Summary is not null, hit?.Resets, previous?.Attempts ?? 0, previous?.FailedProbes ?? 0);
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
    internal bool Changed { get; init; }
    internal Limit? Last { get; init; }
    internal DateTimeOffset LimitedAt { get; private init; }
    internal (SessionFact.Limited Hit, SessionFact.RunOpened? Run)? Reported { get; init; }
    public Limit? Current => Reported is { } r ? AtEnd(r.Run) : Last;
    internal AccountUsage.Reset Reset => Current!.Wait(LimitedAt);
    public SessionFact.Waiting? Wait { get; init; }
    internal SessionFact.Moved? Moving { get; private init; }

    (string? Provider, string? Account)? Probe { get; init; }
    (string? Provider, string? Account)? ScheduledProbe => Wait is { Probe: true } wait
        ? (wait.OnReset?.To.Provider ?? Current?.Provider, wait.Account) : null;

    internal Limit AtEnd(SessionFact.RunOpened? run) => Limit.From(Last, Reported?.Hit, run);

    internal LimitState Finish(SessionFact.TurnEnded end, SessionFact.RunOpened? run)
    {
        var hit = end.Reason == "limited" ? AtEnd(run) : null;
        return this with
        {
            Last = hit?.End(Probe == hit.Scope), LimitedAt = end.LimitedAt.GetValueOrDefault(),
            Reported = null, Probe = null,
        };
    }

    internal LimitState Start(bool reset) => this with { Probe = reset ? ScheduledProbe ?? Probe : null, Wait = null };

    internal LimitState Open(bool summary) => this with
    {
        Reported = null, Last = Wait is null ? null : Last, Moving = summary ? Moving : null,
    };

    internal LimitState Move(SessionFact.Moved move) => this with
    {
        Moving = move, Wait = null, Last = null, Reported = null, Probe = ScheduledProbe,
    };

    internal LimitState Cancel(bool keepWake = false) => this with { Moving = null, Wait = keepWake ? Wait : null };

    internal static (Cast Cast, bool Pinned)? Selected(Session s) => s.Limits.Moving is { } move ? (move.To, move.Pinned)
        : (s.Limits.Wait is not null || s.Parent is not null) && s.Runs.LastOrDefault(r => r.Summary is null) is { } work ? (work.Cast, work.Pinned) : null;
}
