using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>What this unit says of the policy it asks (the enforcement point's side, D394): the words of an effect in a row and a card, where a root's "always" may hold, and a
/// refusal of the gate in this unit's words. The rules, their evaluation and their writes are <see cref="Gate"/>'s.</summary>
static class Policy
{
    internal const string Allow = "allow", Root = "root", Deny = "deny", Reviewed = "role:";   // the words of a rule's effect in a row: `role:<r>` an ask of a role, `root` an ask of root
    internal const string Always = "always-";   // the verb of root's "always" at a scope, a role's after a colon: `always-machine`, `always-group:supervisor`

    /// <summary>The times a card offers, in minutes: the one list (a verb `for-<minutes>`, its words `work.act.for.<minutes>`).</summary>
    internal static readonly int[] Lifetimes = [60, 1440];
    internal const string Session = "session", For = "for-";   // the verbs of a grant for the asking session and for a time
    internal const string Never = "never-", AnyRole = "*";   // the verb of root's *Never* at a scope (`never-group`), which refuses every role there

    /// <summary>Where a root's "always" may hold for an ask at a place: its repository (below the machine), its group (the workspace above it, where it has one), everywhere.</summary>
    internal static IReadOnlyList<(string Scope, string Place)> Scopes(string place) =>
        [.. new[] { ("repository", place, 1), ("group", string.Join('/', place.Split('/').Take(2)), 2) }.Where(s => place.Split('/').Length > s.Item3).Select(s => (s.Item1, s.Item2)), ("machine", "machine")];

    /// <summary>An answer of a card that writes rules: its verb, the scope its place is of, the effect it gives (an ask names its resolver) and the rules it writes, one a pattern of the ask (the role's allow, for a held act).</summary>
    internal sealed record Offer(string Verb, string Scope, string Place, Effect Effect, string? Resolver, IReadOnlyList<Rule> Rules);

    /// <summary>The one list of the answers a card may offer to write a rule for the asking role, in the card's order, which the card, the press that writes them and the ask that hides those changing nothing all read: for the asking session (`session`, none where
    /// it has none open) and each time of <see cref="Lifetimes"/> at the ask's own place, then under each place a rule may hold (<see cref="Scopes"/>) *always*, allowed and reviewed by each of the `reviewers` (an allow alone for a held act, `act`); last, *never* at each scope: a deny for every role, since a refusal is about the act and trust is the role's. A lifetime ends: at the time or with the session.</summary>
    internal static IReadOnlyList<Offer> Offers(string? place, string role, string? act, string? session, IReadOnlyList<string> patterns, IReadOnlyList<string> reviewers, DateTimeOffset now)
    {
        var scopes = Scopes(Casting.Normalize(place));
        Offer Make(string verb, (string Scope, string Place) at, Effect effect, string? resolver, DateTimeOffset? until = null, string? ofSession = null) => new(verb, at.Scope, at.Place, effect, resolver,
            [.. (act is null ? patterns.Select(p => (string?)Checked(p)) : [null]).Select(pattern => new Rule(effect == Effect.Deny ? AnyRole : role, act ?? Call.Run, pattern, at.Place, null, effect, resolver, default, "", Until: until, Session: ofSession))]);
        return
        [
            .. session is null ? [] : new[] { Make(Session, scopes[0], Effect.Allow, null, ofSession: session) },
            .. Lifetimes.Select(m => Make(For + m, scopes[0], Effect.Allow, null, now.AddMinutes(m))),
            .. scopes.SelectMany(at => new[] { Make(Always + at.Scope, at, Effect.Allow, null) }
                .Concat(act is null ? reviewers.Select(r => Make($"{Always}{at.Scope}:{r}", at, Effect.Ask, r)) : [])),
            .. scopes.Select(at => Make(Never + at.Scope, at, Effect.Deny, null)),   // *Never*: a deny for every role at each scope, strictest wins in the gate
        ];
    }

    /// <summary>A pattern broader than any the card suggests: a bare `*`, or one straight after a command, with no subcommand.</summary>
    internal static bool Broad(string pattern) => pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["*", ..] or [_, "*", ..];

    /// <summary>A pattern a rule may keep: some tokens.</summary>
    internal static string Checked(string pattern) => pattern.Trim() is { Length: > 0 } kept ? kept : throw WorkWords.Refuse("a rule needs a pattern", WorkWords.RefusedField);

    /// <summary>A rule's effect as a row says it: `allow`, `deny`, `role:&lt;resolver&gt;` or `root`.</summary>
    internal static string Wire(Rule rule) => rule.Effect switch { Effect.Allow => Allow, Effect.Deny => Deny, _ => rule.Resolver == IReviews.Root ? Root : Reviewed + rule.Resolver };

    /// <summary>The effect and resolver a row's word names, none where it names no effect.</summary>
    internal static (Effect Effect, string? Resolver)? Unwire(string word) => word switch
    {
        Allow => (Effect.Allow, null), Deny => (Effect.Deny, null), Root => (Effect.Ask, IReviews.Root),
        _ when word.StartsWith(Reviewed, StringComparison.Ordinal) && word.Length > Reviewed.Length => (Effect.Ask, word[Reviewed.Length..]),
        _ => null,
    };

    /// <summary>The gate's refusal of a write, in this unit's words.</summary>
    internal static WorkRefusedException Refused(AccessRefusedException e) => e.Reason == Refusal.Permission ? WorkWords.NoPermission(Acts.Grant) : e.Reason == Refusal.Wider ? WorkWords.Wider(e.Message) : WorkWords.Refuse(e.Message, e.Reason switch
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
