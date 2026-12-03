namespace Daoris.Access;

/// <summary>How strict a statement is, the strictest last: allow (done, nobody asked), review (the reviewer role's holder answers) and owner (root answers). A deny comes when an
/// owner asks for it.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum Effect { Allow, Review, Owner }

/// <summary>What is being decided (D394), one of two forms that never cross. A Daoris act (`daoris:&lt;kind&gt;`, made by <see cref="Act"/>) carries its action name, its place and the
/// paths it changes; a harness's ask to run a command or a tool (<see cref="Harness"/>, the action <see cref="Ask"/>) carries the asking role, its place and, for each simple command
/// it lowers to, whether a statement's pattern matches that part (the caller lowers it to argv, as Claude Code and Codex do; none where it cannot be lowered, so the owner answers; a
/// predicate that overruns its time throws a <see cref="System.Text.RegularExpressions.RegexMatchTimeoutException"/>). Root is never evaluated.</summary>
public sealed record Request(string? Principal, string Actor, string Action, IReadOnlyList<Func<string, bool>>? Parts, string Resource, IReadOnlyList<string>? Paths)
{
    public const string Ask = "permission.ask", DaorisPrefix = "daoris:";

    public static Request Act(string kind, string place, string actor, IReadOnlyList<string>? paths = null) => new(null, actor, DaorisPrefix + kind, null, place, paths);

    public static Request Harness(string role, string place, string actor, IReadOnlyList<Func<string, bool>> parts) => new(role, actor, Ask, parts, place, null);
}

/// <summary>One statement of the policy: for a principal (a role, or `*` for any) an action on a resource (a place: `machine`, a group or a repository's, covering every place under
/// it) and its effect. The action is a Daoris act (`daoris:&lt;kind&gt;` or `daoris:*`, for principal `*` only) or a harness pattern of argv tokens (a last `*` any remaining tokens,
/// then `!&lt;glob&gt;` tokens none of them may match; `{repo}/&lt;glob&gt;` a place inside the line's copy). Paths (globs from the repository, a landing's alone) must match one of the
/// request's paths. Review names its reviewer. Made when and by whom (`seed` for the starting statements), last used and how often: what tidying reads.</summary>
public sealed record Statement(string Principal, string Action, string Resource, IReadOnlyList<string>? Paths, Effect Effect, string? Reviewer, DateTimeOffset Made, string By, DateTimeOffset? Used = null, int Uses = 0);

/// <summary>What the evaluation says: the effect, the reviewer where it is a review, the statement that decided (none where none matched) and why, one short word of the four below.</summary>
public sealed record Decision(Effect Effect, string? Reviewer, Statement? Statement, string Reason)
{
    public const string Matched = "matched", Unmatched = "unmatched", Unknown = "unknown", Unreadable = "unreadable";
}

/// <summary>Why the policy would not write: the channel is not root's, the statement is malformed or names a statement that is gone, files on an act that names none, an empty
/// pattern, or a policy that cannot be read. The caller says it in its own words.</summary>
public enum Refusal { Channel, Row, Gone, Paths, Field, Unreadable }

public sealed class AccessRefusedException(Refusal reason, string message) : Exception(message)
{
    public Refusal Reason { get; } = reason;
}
