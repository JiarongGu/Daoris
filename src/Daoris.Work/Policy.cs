using Daoris.Access;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>What this unit says of the policy it asks (the enforcement point's side, D394): the words of an effect in a row and a card, where an owner's "always" may hold, and a
/// refusal of the decision point in this unit's words. The statements, their evaluation and their writes are <see cref="Pdp"/>'s.</summary>
static class Policy
{
    internal const string Allow = "allow", Owner = "owner", Reviewed = "role:";   // the words of a statement's effect in a row: `role:<r>` is a review
    internal const string Always = "always-";   // the verb of the owner's "always" at a scope, a role's after a colon: `always-machine`, `always-group:supervisor`

    /// <summary>The acts the owner may set, in order.</summary>
    internal static IReadOnlyList<string> Settable => Pdp.Actions;

    /// <summary>Where an owner's "always" may hold for an ask at a place: its repository (below the machine), its group (the workspace above it, where it has one), everywhere.</summary>
    internal static IReadOnlyList<(string Scope, string Place)> Scopes(string place) =>
        [.. new[] { ("repository", place, 1), ("group", string.Join('/', place.Split('/').Take(2)), 2) }.Where(s => place.Split('/').Length > s.Item3).Select(s => (s.Item1, s.Item2)), ("machine", "machine")];

    /// <summary>A pattern broader than any the card suggests: a bare `*`, or one straight after a command, with no subcommand.</summary>
    internal static bool Broad(string pattern) => pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["*", ..] or [_, "*", ..];

    /// <summary>A pattern a statement may keep: some tokens.</summary>
    internal static string Checked(string pattern) => pattern.Trim() is { Length: > 0 } kept ? kept : throw WorkWords.Refuse("a statement needs a pattern", WorkWords.RefusedField);

    /// <summary>A statement's effect as a row says it: `allow`, `role:&lt;reviewer&gt;` or `owner`.</summary>
    internal static string Wire(Statement statement) => statement.Effect switch { Effect.Allow => Allow, Effect.Review => Reviewed + statement.Reviewer, _ => Owner };

    /// <summary>The effect and reviewer a row's word names, none where it names no effect.</summary>
    internal static (Effect Effect, string? Reviewer)? Unwire(string word) => word switch
    {
        Allow => (Effect.Allow, null), Owner => (Effect.Owner, null),
        _ when word.StartsWith(Reviewed, StringComparison.Ordinal) && word.Length > Reviewed.Length => (Effect.Review, word[Reviewed.Length..]),
        _ => null,
    };

    /// <summary>The decision point's refusal of a write, in this unit's words.</summary>
    internal static WorkRefusedException Refused(AccessRefusedException e) => WorkWords.Refuse(e.Message, e.Reason switch
    {
        Refusal.Channel => WorkWords.RefusedChannel, Refusal.Paths => WorkWords.RefusedPaths, Refusal.Field => WorkWords.RefusedField, Refusal.Unreadable => WorkWords.Unreadable, Refusal.Gone => WorkWords.RefusedNoStatement, _ => WorkWords.RefusedStatement,
    });

    /// <summary>A write to the decision point, its refusal said in this unit's words.</summary>
    internal static async Task Written(Task write)
    {
        try { await write; }
        catch (AccessRefusedException e) { throw Refused(e); }
    }
}
