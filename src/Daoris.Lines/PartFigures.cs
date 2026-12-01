using System.Collections.Immutable;
using Daoris.Agents;

namespace Daoris.Lines;

/// <summary>What a part's agent reports while it runs, and what Daoris sent it, kept in memory and never in the line's facts (a restart forgets it until the
/// agent reports again): its context now, the tool calls open, the MCP servers Daoris gave its session with the calls through each, and Daoris's own estimate,
/// in tokens, of the brief, the tools served and the owner's words it sent. A call through a server Daoris did not give is the agent's own and is not kept.</summary>
internal sealed record PartFigures
{
    public long? Used { get; init; }
    public long? Size { get; init; }
    public ImmutableHashSet<string> Open { get; init; } = [];
    public ImmutableSortedDictionary<string, ServerFigures> Servers { get; init; } = ImmutableSortedDictionary<string, ServerFigures>.Empty.WithComparers(StringComparer.Ordinal);
    public int Brief { get; init; }
    public int Tools { get; init; }
    public int Words { get; init; }

    public bool InTool => !Open.IsEmpty;

    public PartFigures Take(RunFact fact) => fact switch
    {
        ContextNow c => this with { Used = c.Used, Size = c.Size },
        ServerGiven g => this with { Servers = Servers.SetItem(g.Name, (Servers.GetValueOrDefault(g.Name) ?? new ServerFigures(false, 0, null)) with { Connected = g.Connected || Servers.GetValueOrDefault(g.Name)?.Connected == true }) },
        ToolCalled t => this with
        {
            Open = t.State == CallState.Open ? Open.Add(t.Id) : Open.Remove(t.Id),
            Servers = t.State != CallState.Open && t.Server is { } name && Servers.TryGetValue(name, out var server) ? Servers.SetItem(name, server with { Calls = server.Calls + 1, Last = t.State }) : Servers,
        },
        _ => this,
    };

    /// <summary>Daoris's own count of what it sent, in tokens: a guess (about four characters a token, one a character for Han, kana and Hangul), shown as one.</summary>
    public static int Estimate(string text) => (int)Math.Ceiling(text.Sum(c => c < 0x2E80 ? 0.25 : 1));
}

/// <summary>An MCP server Daoris gave a part's session: whether the agent reached it (Daoris's own served server), how many calls through it ended, and how the last did.</summary>
internal sealed record ServerFigures(bool Connected, int Calls, CallState? Last);
