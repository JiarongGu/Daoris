using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A profile compiled into its one rule set (note 39), each rule testing `consumer.profile`, the profile's hash, so it judges only a session that
/// carries the profile, at the session's own level: each declared door one rule on its kind, an allow, an ask (the kernel's `gate.ask`) or a deny as its
/// cell says, in the profile's order of its doors, so a rule's place names its door; then the full harness an allow of everything else, which a door's deny
/// wins over and its ask stands beside, the restricted none.</summary>
public static class Compiler
{
    public static ImmutableArray<Condition> Compile(Profile profile) =>
        Compile(profile.ProfileHash, profile.Harness, profile.Doors.Values, profile.AskSeconds);

    public static ImmutableArray<Condition> Compile(Given explanation) =>
        Compile(explanation.ProfileHash, explanation.Harness, explanation.Doors.Values, explanation.AskSeconds);

    static ImmutableArray<Condition> Compile(string hash, Harness harness, IEnumerable<Door> declarations, int askSeconds)
    {
        var carries = new Test("consumer.profile", Op.Eq, Value.Of(hash));
        Condition Rule(Effect effect, string kind) => new(0, effect, new Match(kind, [carries]))
        {
            AskFor = effect == Effect.Ask ? TimeSpan.FromSeconds(askSeconds) : null,
        };
        var doors = declarations.Select(d => Rule(d.Cell switch { Cell.Allow => Effect.Allow, Cell.Ask => Effect.Ask, _ => Effect.Deny }, d.Kind));
        return harness == Harness.Full ? [.. doors, Rule(Effect.Allow, "*")] : [.. doors];
    }
}
