using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Lines;

/// <summary>A line's story as rows (kind `story`, id `story/&lt;line&gt;/&lt;n&gt;`, `n` the fact's place in the log, so an id never moves): one row for each fact the owner
/// reads, at the moment the fact was written, Idle (nothing in a story is waited on). Which stand under a line and in what order is the window's to choose.</summary>
internal static class StoryRows
{
    public const string StoryKind = "story";
    /// <summary>The most characters of a saying or a last message a row holds; the fact keeps the whole.</summary>
    public const int Cap = 2000;

    public static IEnumerable<Row> Of(string line, IReadOnlyList<(DateTimeOffset At, LineFact Fact)> facts)
    {
        var agents = new Dictionary<int, string>();
        var tiers = new Dictionary<int, string>();
        for (var i = 0; i < facts.Count; i++)
        {
            var (at, fact) = facts[i];
            if (fact is PartOpened opened) agents[opened.Part] = opened.Agent;
            else if (fact is PartTier { Ran: not null } tier) tiers[tier.Part] = tier.Ran;
            var (title, detail) = Entry(fact);
            if (title is null) continue;
            // An agent's words (or any other speaker's) name who spoke and the tier that ran; the owner's are the owner's; the rest of the story is steps and short lines.
            var turn = fact as TurnEnded;
            var shape = fact switch { Said { By: "owner" } => Shape.SaidOwner, Said => Shape.SaidAgent, TurnEnded => Shape.SaidAgent, _ => Shape.Rule };
            if (turn is not null && agents.TryGetValue(turn.Part, out var agent)) detail = Text.Written(agent);
            yield return new Row($"story/{line}/{i.ToString("D6", CultureInfo.InvariantCulture)}", StoryKind, 0, title, detail, RowState.Idle, null, at, null, [],
                new Evidence("read", at, turn is not null ? tiers.GetValueOrDefault(turn.Part) : null), [], shape);
        }
    }

    static (Text? Title, Text? Detail) Entry(LineFact fact) => fact switch
    {
        Started s => (Say(LinesWords.StoryStarted, ("title", s.Title)), null),
        PartOpened p => (Say(LinesWords.StoryPartOpened, ("agent", p.Agent), ("account", p.Account)), null),
        Said s => (Text.Written(Cut(s.Words)), Say(LinesWords.StorySaid, ("by", s.By))),
        TurnEnded t => (Text.Written(Cut(t.Last)), Say(LinesWords.StoryTurn, ("part", t.Part.ToString(CultureInfo.InvariantCulture)))),
        PartEnded e => (Say(LinesWords.StoryPartEnded, ("part", e.Part.ToString(CultureInfo.InvariantCulture)), ("how", e.How)), null),
        Submitted s => (Say(LinesWords.StorySubmitted, ("commit", s.Commit)), null),
        Stopped s => (Say(LinesWords.StoryStopped, ("why", s.Reason)), null),
        LandedOn l => (Say(LinesWords.StoryLanded, ("tip", l.Tip)), null),
        Closed c => (Say(LinesWords.StoryClosed, ("tip", c.Tip)), null),
        _ => (null, null),
    };

    static string Cut(string text) => text.Length <= Cap ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[Cap - 1]) ? Cap - 1 : Cap), "…");   // never inside a surrogate pair

    static Text Say(string key, params (string, string)[] args) => Text.Of(key, args.ToDictionary(a => a.Item1, a => a.Item2));
}
