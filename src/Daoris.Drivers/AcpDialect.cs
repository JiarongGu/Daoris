using System.Text.Json.Nodes;

namespace Daoris.Drivers;

/// <summary>Where an ACP agent's answers and asks differ from the shape Claude's and Codex's adapters share (<see cref="AcpShapes"/>), which the standard dialect reads. A driver
/// whose agent writes otherwise (each in its own `Providers/<Name>/` folder) overrides what differs, and the transport asks its adapter's dialect at each point.</summary>
internal class AcpDialect
{
    public static readonly AcpDialect Standard = new();

    /// <summary>The `authenticate` a run sends after `initialize` and before its session, for a kind handed its key over the protocol; none by default (a kind signs in on its own).</summary>
    public virtual JsonObject? Authenticate(string? key) => null;

    /// <summary>The model the session's open says it runs, where the agent says it there rather than through a config option.</summary>
    public virtual string? OpenedModel(JsonNode? opened) => null;

    public virtual (Tokens Turn, IReadOnlyDictionary<string, Tokens> ByModel)? TurnUsage(JsonNode? prompted) => AcpShapes.TurnUsage(prompted);

    public virtual string? ModelThatRan(JsonNode? prompted) => AcpShapes.ModelThatRan(prompted);

    /// <summary>True where a message chunk says the words so far were dropped (a retry's first chunk), so the last message starts again.</summary>
    public virtual bool Resets(JsonObject update) => false;

    /// <summary>A permission ask lowered to the gate's act, and the transport's own answer where the run's mode answers it without the gate; null where the standard reading applies
    /// (the tool named by the agent, a served tool's own rule).</summary>
    public virtual (PermissionAsk Ask, PermissionReply? Answer)? Lowered(JsonObject? call, RunMode mode) => null;
}
