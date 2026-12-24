namespace Daoris.Runtime.Protocol;

/// <summary>`"full"`, the agent's own harness as free as without Daoris, or `"restricted"`, only Daoris's doors and never asked.</summary>
public enum Harness { Full, Restricted }

/// <summary>What an act does: reads, writes, runs a program, fetches, acts through one of Daoris's doors, starts a helper of the provider's own, or anything
/// else.</summary>
public enum ActClass { Read, Write, Run, Fetch, Door, Helper, Other }

/// <summary>What a session does at a limit, step by step: another account of its cast, the role's next cast, a wait for the reset, or a stop.</summary>
public enum LimitStep { Account, Agent, Wait, Stop }

/// <summary>Who plays the role: a provider, its model, effort and account, each left to whoever resolves it where null.</summary>
public sealed record Cast(string? Provider = null, string? Model = null, string? Effort = null, string? Account = null)
{
    /// <summary>This cast on the named account: one naming no account takes it, one naming that account stays, one naming another cannot (none).</summary>
    public Cast? OnAccount(string? name) => Account is null ? this with { Account = name } : Account == name ? this : null;

    /// <summary>Another cast as this one binds it when its account is pinned: on the same provider it keeps this account, so one naming
    /// another account cannot follow (none); on any other provider it is free. The same rule serves a move, a reader and the Roles editor.</summary>
    public Cast? Binding(Cast next) => Account is not null && Provider == next.Provider ? next.OnAccount(Account) : next;

    /// <summary>The casts that may follow this one, in their order: bound to this cast's account where it is pinned, as they are where not.</summary>
    public IEnumerable<Cast> Following(IEnumerable<Cast> next, bool pinned) => pinned ? next.Select(Binding).OfType<Cast>() : next;
}
