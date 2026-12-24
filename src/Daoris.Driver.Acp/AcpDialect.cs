using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>What became of a tool server the session was given: its tools can be called, or why it did not start. Neither while it starts.</summary>
public sealed record ServerState(string Name, bool Ready = false, string? Failure = null);

/// <summary>What the reply that ends a prompt says of the turn, each part none where it does not say.</summary>
public sealed record TurnFacts(string? Model = null, long? Input = null, long? Output = null, long? Fill = null);

/// <summary>What fills a session by the program's own account: its model, the tokens in that model's window, and the parts it counts apart, none inside another.</summary>
public sealed record ContextFacts(string Model, long Tokens, int Window, ImmutableArray<Report.ContextCategory> Parts);

/// <summary>What one program says beside the published protocol, or otherwise than it. Each default is the protocol's own. A maker's driver overrides
/// what its program does differently, so nothing of a maker stands in the session or its run.</summary>
public class AcpDialect(string provider)
{
    public string Provider => provider;

    /// <summary>How the program joins a server's name and its tool's. The protocol has no field for the server.</summary>
    public ImmutableArray<string> Joins { get; init; } = ["{server}_{tool}", "{server}__{tool}", "mcp__{server}__{tool}"];

    /// <summary>Words in a failed prompt that say its account has reached a limit. The protocol has no code for one.</summary>
    public ImmutableArray<string> Limits { get; init; } = [];

    /// <summary>Where it says what the protocol has no field for.</summary>
    public AcpPointers Pointers { get; init; } = new();

    public virtual string? Kind(JsonElement call) => call.Optional("kind");
    public virtual string? Tool(JsonElement call) => call.Said("name");
    public virtual bool Service(string name, IEnumerable<string> servers) => servers.Any(server =>
        name.StartsWith(server + "/", StringComparison.Ordinal) || Joins.Any(join =>
        {
            var pattern = join.Replace("{server}", server, StringComparison.Ordinal);
            int at = pattern.IndexOf("{tool}", StringComparison.Ordinal);
            return at >= 0 && name.Length > pattern.Length - 6 && name.StartsWith(pattern[..at], StringComparison.Ordinal)
                && name.EndsWith(pattern[(at + 6)..], StringComparison.Ordinal);
        }));

    /// <summary>The tool a call is of, its server included. A title counts only for a tool of no known name and kind: a command's title is the command,
    /// which the agent writes, and naming a door there must not pass as calling it.</summary>
    /// <param name="kind">The kind, by all that was told of the call.</param>
    /// <param name="tool">The name, by all that was told of it.</param>
    public virtual string? Called(JsonElement call, string? kind, string? tool) => tool ?? (kind is null or "other" ? call.Said("title") : null);

    /// <summary>What a failed prompt says of a limit, none where it tells of none. The words can stand in its message or in what goes with it.</summary>
    public virtual Report.LimitHit? Limit(JsonElement error) =>
        Words(error).Any(said => Limits.Any(words => said.Contains(words, StringComparison.OrdinalIgnoreCase))) ? new(Resets: Time(AcpPointers.Find(error, Pointers.Resets))) : null;

    // The name of a field is not the program's word: a failure of another kind can show the state of a limit too.
    static IEnumerable<string> Words(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString()!],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Words),
        JsonValueKind.Object => value.EnumerateObject().SelectMany(field => Words(field.Value)),
        _ => [],
    };

    // Seconds since 1970 come to this many only in the year 5138, and milliseconds did in 1973.
    const long Milliseconds = 100_000_000_000;

    static DateTimeOffset? Time(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var at) && at is > 0 and < Milliseconds * 1000 =>
            at < Milliseconds ? DateTimeOffset.FromUnixTimeSeconds(at) : DateTimeOffset.FromUnixTimeMilliseconds(at),
        JsonValueKind.String when DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) => at,
        _ => null,
    };

    /// <summary>The model that an update of the session says answered, none where it does not say.</summary>
    public virtual string? Answering(JsonElement update) => AcpPointers.Find(update, Pointers.Model) is { ValueKind: JsonValueKind.String } name && name.GetString() is { Length: > 0 } model ? model : null;

    /// <summary>The usage beside a prompt's reply is still a proposal to the protocol, which programs already send.</summary>
    public virtual TurnFacts Facts(JsonElement result)
    {
        var usage = result.Field("usage");
        return new(Input: usage.ReadCount("inputTokens"), Output: usage.ReadCount("outputTokens"));
    }

    /// <summary>A model as a list beside the options has it, none where the row names none. The protocol has a name and a description there. Its window comes
    /// with the usage instead, and its efforts with a session that is on it.</summary>
    public virtual Model? Listed(JsonElement row) =>
        row.Said("modelId") is { } id ? new(id, null) { DisplayName = row.Said("name"), Description = row.Said("description") } : null;

    /// <summary>The model a new session names can be a suggestion until one is set. The model asked for is then set even where the session names it already.</summary>
    public virtual bool Suggests => true;

    /// <summary>A program can print the reply to a request of its own beside the numbered ones we sent.</summary>
    public virtual bool OwnReply(string id, JsonElement result) => false;

    /// <summary>The request that asks what fills the session, given at a notice that its model has just answered. The protocol has neither: its usage
    /// update gives a total alone.</summary>
    public virtual string? AsksContext(string method, JsonElement given) => null;
    /// <summary>What the reply to that request says, none where it does not say.</summary>
    public virtual ContextFacts? Context(JsonElement result) => null;

    /// <summary>The program itself says when a server's tools can be called (<see cref="Server"/>). Where it does not, its asking for their list tells.</summary>
    public virtual bool TellsServers => false;
    public virtual ServerState? Server(string method, JsonElement given) => null;
}
