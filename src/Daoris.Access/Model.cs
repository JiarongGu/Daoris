namespace Daoris.Access;

/// <summary>What a rule does: allow (done, nobody asked), ask (its resolver answers: a role's holder or root) and deny (refused, nobody asked). Root is never evaluated, so a deny never
/// refuses a press of root.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum Effect { Allow, Ask, Deny }

/// <summary>An outward act put to the gate (D396), one form: a Daoris act (`land` with the paths it changes, `ask.part`) or a harness's ask to `run` a command or a tool, which carries,
/// for each simple command it lowers to, whether a rule's pattern matches that part (the caller lowers it to argv, as Claude Code and Codex do; none where it cannot be lowered, so the
/// root answers; a predicate that overruns its time throws a <see cref="System.Text.RegularExpressions.RegexMatchTimeoutException"/>). The role is whoever makes the call and the session the caller's own; root is
/// never evaluated.</summary>
public sealed record Call(string? Role, string Actor, string Act, string Place, IReadOnlyList<Func<string, bool>>? Parts, IReadOnlyList<string>? Paths, string? Session = null)
{
    public const string Run = "run", Land = "land", Part = "ask.part", Any = "*";

    public static Call Of(string act, string place, string actor, string? role = null, IReadOnlyList<string>? paths = null, string? session = null) => new(role, actor, act, place, null, paths, session);

    public static Call Running(string role, string place, string actor, IReadOnlyList<Func<string, bool>> parts, string? session = null) => new(role, actor, Run, place, parts, null, session);
}

/// <summary>One rule of the policy: for a role (or `*` for any) an act on a place (`machine`, a group or a repository's, covering every place under it) and its effect. The act is a verb
/// of the closed list, or `*` for every act that carries no pattern; `run` carries a pattern of argv tokens (a last `*` any remaining tokens, then `!&lt;glob&gt;` tokens none of them may match;
/// `{repo}/&lt;glob&gt;` a place inside the session's copy). Paths (globs from the repository, a landing's alone) must match one of the call's paths. An ask names its resolver. Made when and by
/// whom (`seed` for the starting rules), last used and how often: what tidying reads. An allow may end: at `Until` (read off the clock at each act) or with a session (`Session`, the asker's: it matches only that session's calls); an ask or a deny never does.</summary>
public sealed record Rule(string Role, string Act, string? Pattern, string Place, IReadOnlyList<string>? Paths, Effect Effect, string? Resolver, DateTimeOffset Made, string By, DateTimeOffset? Used = null, int Uses = 0, DateTimeOffset? Until = null, string? Session = null);

/// <summary>What the evaluation says: the effect, the resolver where it is an ask, the rule that decided (none where none matched) and why, one short word of the four below, and where it is not an allow but a rule that has ended would have made it one, when that rule ended.</summary>
public sealed record Decision(Effect Effect, string? Resolver, Rule? Rule, string Reason, DateTimeOffset? Ended = null)
{
    public const string Matched = "matched", Unmatched = "unmatched", Unknown = "unknown", Unreadable = "unreadable";
}

/// <summary>Why the policy would not write: the caller has no permission to grant it, the write would leave a role looser than the writer is (`Wider`, the message its role), the rule is malformed or names a rule that is gone, files on an act that names none, an empty pattern, or a policy
/// that cannot be read. The caller says it in its own words.</summary>
public enum Refusal { Permission, Row, Gone, Paths, Field, Unreadable, Wider }

public sealed class AccessRefusedException(Refusal reason, string message) : Exception(message)
{
    public Refusal Reason { get; } = reason;
}
