using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>What this unit says of the policy it asks (the enforcement point's side, D394): the words of an effect in a row and a card, where an owner's "always" may hold, and a
/// refusal of the gate in this unit's words. The rules, their evaluation and their writes are <see cref="Gate"/>'s.</summary>
static class Policy
{
    internal const string Allow = "allow", Owner = "owner", Deny = "deny", Reviewed = "role:";   // the words of a rule's effect in a row: `role:<r>` an ask of a role, `owner` an ask of the owner
    internal const string Always = "always-";   // the verb of the owner's "always" at a scope, a role's after a colon: `always-machine`, `always-group:supervisor`

    /// <summary>The acts the owner may set, in order.</summary>

    /// <summary>Where an owner's "always" may hold for an ask at a place: its repository (below the machine), its group (the workspace above it, where it has one), everywhere.</summary>
    internal static IReadOnlyList<(string Scope, string Place)> Scopes(string place) =>
        [.. new[] { ("repository", place, 1), ("group", string.Join('/', place.Split('/').Take(2)), 2) }.Where(s => place.Split('/').Length > s.Item3).Select(s => (s.Item1, s.Item2)), ("machine", "machine")];

    /// <summary>A pattern broader than any the card suggests: a bare `*`, or one straight after a command, with no subcommand.</summary>
    internal static bool Broad(string pattern) => pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["*", ..] or [_, "*", ..];

    /// <summary>A pattern a rule may keep: some tokens.</summary>
    internal static string Checked(string pattern) => pattern.Trim() is { Length: > 0 } kept ? kept : throw WorkWords.Refuse("a rule needs a pattern", WorkWords.RefusedField);

    /// <summary>A rule's effect as a row says it: `allow`, `deny`, `role:&lt;resolver&gt;` or `owner`.</summary>
    internal static string Wire(Rule rule) => rule.Effect switch { Effect.Allow => Allow, Effect.Deny => Deny, _ => rule.Resolver == Gate.Owner ? Owner : Reviewed + rule.Resolver };

    /// <summary>The effect and resolver a row's word names, none where it names no effect.</summary>
    internal static (Effect Effect, string? Resolver)? Unwire(string word) => word switch
    {
        Allow => (Effect.Allow, null), Deny => (Effect.Deny, null), Owner => (Effect.Ask, Gate.Owner),
        _ when word.StartsWith(Reviewed, StringComparison.Ordinal) && word.Length > Reviewed.Length => (Effect.Ask, word[Reviewed.Length..]),
        _ => null,
    };

    /// <summary>The gate's refusal of a write, in this unit's words.</summary>
    internal static WorkRefusedException Refused(AccessRefusedException e) => e.Reason == Refusal.Permission ? WorkWords.NoPermission(Acts.Grant) : e.Reason == Refusal.Wider ? WorkWords.Refuse(e.Message, WorkWords.RefusedWider, ("role", e.Message)) : WorkWords.Refuse(e.Message, e.Reason switch
    {
        Refusal.Paths => WorkWords.RefusedPaths, Refusal.Field => WorkWords.RefusedField, Refusal.Unreadable => WorkWords.Unreadable, Refusal.Gone => WorkWords.RefusedNoRule, _ => WorkWords.RefusedRule,
    });

    /// <summary>A write to the gate, its refusal said in this unit's words.</summary>
    internal static async Task Written(Task write)
    {
        try { await write; }
        catch (AccessRefusedException e) { throw Refused(e); }
    }
}
