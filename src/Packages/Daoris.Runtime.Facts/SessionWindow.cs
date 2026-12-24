using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Daoris.Runtime;

/// <summary>The session.window reply: what the agent of a session has before it, and what happened to it over the session. The runtime writes it and
/// whoever asked reads it, both by this one type.</summary>
public sealed record SessionWindow : ContextAccount
{
    [JsonConstructor]
    public SessionWindow() { }

    public SessionWindow(ContextAccount account) : base(account) { }

    /// <summary>Its last run is over, but the system has not confirmed that its programs ended.</summary>
    public bool ExitWait { get; init; }
    /// <summary>Each agent that worked here, as it was opened, at the effort it has since taken in place (note 199).</summary>
    public IReadOnlyList<SessionFact.RunOpened> Runs { get; init; } = [];
    public IReadOnlyList<SessionFact.Trimmed> Compactions { get; init; } = [];
    /// <summary>The guidance from earlier work the agent goes by: what it was opened with, or what came since with the person's words.</summary>
    public IReadOnlyList<Lesson>? Lessons { get; init; }
    /// <summary>What its brief was made of, none where that is not known.</summary>
    public ImmutableArray<Source>? Sources { get; init; }

    public static SessionWindow Read(string body) => JsonSerializer.Deserialize<SessionWindow>(body, SessionFact.Wire)!;

    public string Write() => JsonSerializer.Serialize(this, SessionFact.Wire);
}
