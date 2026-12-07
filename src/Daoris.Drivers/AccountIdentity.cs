using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace Daoris.Drivers;

/// <summary>Who an account is signed in as, as the agent's own profile says (its name, address and organisation, each where it gave one), and when that file was
/// written. It is the window's alone: shown on the account's card, in its detail, never logged, kept as a fact or put in a prompt.</summary>
internal sealed record AccountIdentity(string? Name, string? Email, string? Organisation, DateTimeOffset At)
{
    /// <summary>The name the card takes from the sign-in: the display name, else the address; never the organisation.</summary>
    public string? Label => new[] { Name, Email }.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));

    /// <summary>What the identity row says whole: the parts given, in that order.</summary>
    public string Said => string.Join(" · ", new[] { Name, Email, Organisation }.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>An identity of the parts given, or null where the profile gave none of them.</summary>
    internal static AccountIdentity? Of(string? name, string? email, string? organisation) =>
        new[] { name, email, organisation }.All(string.IsNullOrWhiteSpace) ? null : new(name, email, organisation, default);

    // Each profile as last read, by its path: read again only when the file changed, since it can be large and a card is built often.
    static readonly ConcurrentDictionary<string, (DateTime Written, long Length, AccountIdentity? Who)> read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The identity the newest of these profile files gives through `who`; a file that is missing, unreadable or not JSON gives none, and nothing of it is said anywhere.</summary>
    internal static AccountIdentity? Newest(IEnumerable<string> files, Func<JsonObject, AccountIdentity?> who) =>
        files.Select(file => Read(file, who)).OfType<AccountIdentity>().MaxBy(i => i.At);

    static AccountIdentity? Read(string file, Func<JsonObject, AccountIdentity?> who)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists) return null;
            if (read.TryGetValue(file, out var last) && last.Written == info.LastWriteTimeUtc && last.Length == info.Length) return last.Who;
            var found = Json.Parse(File.ReadAllText(file)) is { } profile ? who(profile) is { } given ? given with { At = info.LastWriteTimeUtc } : null : null;
            read[file] = (info.LastWriteTimeUtc, info.Length, found);
            return found;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }   // being written, or not ours to read: nothing to show, nothing said
    }
}
