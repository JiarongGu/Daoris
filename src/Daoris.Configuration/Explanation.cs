using System.Collections.Immutable;
using System.Text.Json;

namespace Daoris.Configuration;

/// <summary>What explain answers (note 39): what a session of a role at a place is given from the settings in force, as prepare's reply says it but with no
/// consumer, since explain opens none; each key's origin, as the profile keeps it; and the files in force by the SHA-256 of their bytes, with the revision
/// over them, as `config.loaded@1` tells them, so a writer knows the hash it replaces.</summary>
public sealed record Explanation(Harness Harness, ImmutableSortedDictionary<string, Door> Doors, ImmutableSortedDictionary<string, string> Env, Cast Cast,
    ImmutableSortedDictionary<string, Origin> Origins, string ProfileHash, string GivenHash, string Revision, ImmutableSortedDictionary<string, string> Files)
{
    public static Explanation Of(Profile profile, ImmutableSortedDictionary<string, string> files, string revision) =>
        new(profile.Harness, profile.Doors, profile.Env, profile.Cast, profile.Origins, profile.ProfileHash, profile.GivenHash, revision, files);

    public string ToBody() => JsonSerializer.Serialize(this, Given.Wire);
}
