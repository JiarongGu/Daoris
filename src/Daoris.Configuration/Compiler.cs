using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A profile compiled into its one rule set (note 39), each rule testing `consumer.profile`, the profile's hash, so it judges only a session that
/// carries the profile, at the session's own level: the full harness an allow of everything else, the restricted none. The doors come with slice 5.</summary>
public static class Compiler
{
    public static ImmutableArray<Condition> Compile(Profile profile)
    {
        var carries = new Test("consumer.profile", Op.Eq, Value.Of(profile.ProfileHash));
        return profile.Harness == Harness.Full ? [new Condition(0, Effect.Allow, new Match("*", [carries]))] : [];
    }
}
