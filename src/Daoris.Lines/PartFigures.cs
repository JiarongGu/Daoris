using System.Collections.Immutable;
using Daoris.Agents;

namespace Daoris.Lines;

/// <summary>What a part's agent reports while it runs, and what Daoris sent it, kept in memory and never in the line's facts (a part opened before this host
/// began has none: its rows say they were not kept across a restart): its context now, the tool calls open in its turn, the MCP servers Daoris gave its
/// session with the calls through each, and Daoris's own estimate, in tokens, of the brief with Daoris's own words, the tools served and the owner's words it
/// sent. A call through a server Daoris did not give is the agent's own and is not kept.</summary>
internal sealed record PartFigures
{
    public long? Used { get; init; }
    public long? Size { get; init; }
    public ImmutableHashSet<string> Open { get; init; } = [];
    public ImmutableSortedDictionary<string, ServerFigures> Servers { get; init; } = ImmutableSortedDictionary<string, ServerFigures>.Empty.WithComparers(StringComparer.Ordinal);
    public long Daoris { get; init; }
    public long Tools { get; init; }
    public long Owner { get; init; }

    public bool InTool => !Open.IsEmpty;

    public PartFigures Take(RunFact fact) => fact switch
    {
        ContextNow c => this with { Used = c.Used, Size = c.Size },
        Agents.TurnEnded => this with { Open = [] },   // a turn's end closes whatever call it left open
        ServerGiven g => this with { Servers = Servers.SetItem(g.Name, Servers.GetValueOrDefault(g.Name) is { } had ? had with { Connected = had.Connected || g.Connected } : new ServerFigures(g.Connected)) },
        ToolCalled t => this with
        {
            Open = t.State == CallState.Open ? Open.Add(t.Id) : Open.Remove(t.Id),
            Servers = t.State != CallState.Open && t.Server is { } name && Servers.TryGetValue(name, out var server) ? Servers.SetItem(name, server with { Ended = server.Ended.SetItem(t.Id, t.State) }) : Servers,
        },
        _ => this,
    };

    /// <summary>What Daoris sent the part: Text in all, of it Owner (an estimate) the owner's own words, the rest Daoris's own (the brief, a nudge, a restart's words).</summary>
    public PartFigures Sent(string text, long owner) => this with { Daoris = Daoris + Math.Max(0, Estimate(text) - owner), Owner = Owner + owner };

    /// <summary>Daoris's own count of what it sent, in tokens: a guess (about four characters a token, one a character for Han, kana and Hangul), shown as one.</summary>
    public static long Estimate(string text) => (long)Math.Ceiling(text.Sum(c => c < 0x2E80 ? 0.25 : 1));
}

/// <summary>An MCP server Daoris gave a part's session: whether the agent reached it (Daoris's own served server, which Daoris sees) and how each call
/// through it ended, by call id (an adapter may say a call's end twice).</summary>
internal sealed record ServerFigures(bool Connected)
{
    public ImmutableDictionary<string, CallState> Ended { get; init; } = ImmutableDictionary<string, CallState>.Empty;
}
