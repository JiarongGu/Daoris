using System.Globalization;
using Daoris.Kernel;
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
        var newest = facts.Select((f, n) => (f.Fact, n)).LastOrDefault(f => f.Fact is TurnEnded).n;   // the turn the owner reads whole; the earlier ones are one line each
        // A word stands as it is now: taken back, it says so and never what it would have said; changed, it says what was told.
        var taken = facts.Select(f => f.Fact).OfType<Withdrawn>().Select(w => w.Word).ToHashSet();
        var now = new Dictionary<int, string>();
        foreach (var r in facts.Select(f => f.Fact).OfType<Reworded>()) now[r.Word] = r.Words;
        for (var i = 0; i < facts.Count; i++)
        {
            var (at, fact) = facts[i];
            if (fact is PartOpened opened) agents[opened.Part] = opened.Agent;
            else if (fact is PartTier { Ran: not null } tier) tiers[tier.Part] = tier.Ran;
            if (fact is Said said && taken.Contains(said.Word)) fact = new TakenBack();
            else if (fact is Said changed && now.TryGetValue(changed.Word, out var words)) fact = changed with { Words = words };
            var (title, detail) = Entry(line, fact);
            if (title is null) continue;
            // An agent's words (or any other speaker's) name who spoke and the tier that ran; the owner's are the owner's; the rest of the story is steps and short lines.
            var turn = fact as TurnEnded;
            var shape = fact switch { Said { By: LinesOptions.Owner } => Shape.SaidOwner, Said => Shape.SaidAgent, TurnEnded => Shape.SaidAgent, _ => Shape.Rule };
            if (turn is not null && agents.TryGetValue(turn.Part, out var agent)) detail = Text.Written(agent);
            var number = i.ToString("D6", CultureInfo.InvariantCulture);
            var evidence = new Evidence("read", at, turn is not null ? tiers.GetValueOrDefault(turn.Part) : null);
            if (turn is not null && i != newest)
            {
                // An ended turn is one line that opens to what the agent said; a failure, the owner's words, a closing word, an outside effect and a part's boundary are never folded.
                var inside = $"said/{line}/{number}";
                yield return new Row($"story/{line}/{number}", StoryKind, 0, Text.Written(FirstLine(turn.Last)), detail, RowState.Idle, null, at, null, [], evidence, [inside], Shape.Fold, Class: Class(fact));
                yield return new Row(inside, StoryKind, 0, title, detail, RowState.Idle, null, at, null, [], evidence, [], Shape.SaidAgent);
                continue;
            }
            yield return new Row($"story/{line}/{number}", StoryKind, 0, title, detail, RowState.Idle, null, at, null, [], evidence, [], shape, Class: Class(fact));
        }
    }

    static (Text? Title, Text? Detail) Entry(string line, LineFact fact) => fact switch
    {
        Started s => (Say(LinesWords.StoryStarted, ("title", s.Title)), null),
        PartOpened p => (Say(LinesWords.StoryPartOpened, ("agent", p.Agent), ("account", p.Account)), null),
        Said s => (Text.Written(Cut(s.Words)), s.By switch { "lines" => Say(LinesWords.StorySaidLines), "delivery" => Say(LinesWords.StorySaidDelivery), _ => new Text(new Words(LinesWords.StorySaid, null, new Dictionary<string, Words> { ["by"] = Speaker(line, s.By) }), null) }),
        TurnEnded t => (Text.Written(Cut(t.Last)), Say(LinesWords.StoryTurn, ("part", t.Part.ToString(CultureInfo.InvariantCulture)))),
        PartEnded e => (Say(LinesWords.StoryPartEnded, ("part", e.Part.ToString(CultureInfo.InvariantCulture)), ("how", e.How)), null),
        Submitted s => (Say(LinesWords.StorySubmitted, ("commit", s.Commit)), null),
        Stopped s => (Say(LinesWords.StoryStopped, ("why", s.Reason)), null),
        LandedOn l => (Say(LinesWords.StoryLanded, ("tip", l.Tip)), null),
        Closed c => (Say(LinesWords.StoryClosed, ("tip", c.Tip)), null),
        TurnStopped => (Say(LinesWords.StoryTurnStopped), null),
        Finishing => (Say(LinesWords.StoryFinishing), null),
        TakenBack => (Say(LinesWords.StoryTakenBack), null),
        _ => (null, null),
    };

    /// <summary>A speaker of a line's story as the one wording of an actor says it: the owner, else an agent of that name on the line.</summary>
    static Words Speaker(string line, string by) => by == LinesOptions.Owner ? Kernel.Actors.Worded(ActorKind.Owner) : Kernel.Actors.Worded(ActorKind.Agent, by, line);

    /// <summary>A word the owner took back, as its story entry stands in for it.</summary>
    sealed record TakenBack : LineFact;

    /// <summary>What a story entry is among its kind, which the window counts by: the owner's words and acts, an agent's turn, a part's boundary, an outside effect, a failure, or a closing word.</summary>
    static string? Class(LineFact fact) => fact switch
    {
        Said { By: LinesOptions.Owner } or TurnStopped or Finishing or TakenBack => "owner",
        Said => "said",
        TurnEnded => "turn",
        PartOpened or PartEnded { How: "Done" or "Cancelled" } => "part",
        PartEnded or Stopped => "failure",
        Submitted => "effect",
        LandedOn or Closed => "close",
        Started => "start",
        _ => null,
    };

    static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 120 ? line : line[..(char.IsHighSurrogate(line[119]) ? 119 : 120)] + "…";
    }

    static string Cut(string text) => text.Length <= Cap ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[Cap - 1]) ? Cap - 1 : Cap), "…");   // never inside a surrogate pair

    static Text Say(string key, params (string, string)[] args) => Text.Of(key, args.ToDictionary(a => a.Item1, a => a.Item2));
}
