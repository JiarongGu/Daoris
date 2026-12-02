using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A line's story as rows: a long saying or a long last message is cut in the row; the facts keep the whole.</summary>
public class StoryRowsTests
{
    static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static IReadOnlyList<Row> Rows(params LineFact[] facts) => [.. StoryRows.Of("l", [.. facts.Select(f => (At, f))])];

    [Fact]
    public void A_saying_and_a_last_message_longer_than_the_cap_are_cut_with_an_ellipsis_and_a_short_one_stays_whole()
    {
        var long_ = new string('x', StoryRows.Cap + 500);
        var rows = Rows(new Said(1, long_, Level.Ordinary, "owner", null), new TurnEnded(1, long_), new Said(2, "short", Level.Ordinary, "owner", null));

        foreach (var cut in rows.Take(2))
        {
            Assert.Equal(StoryRows.Cap + 1, cut.Title.Authored!.Length);
            Assert.EndsWith("…", cut.Title.Authored);
        }
        Assert.Equal("short", rows[2].Title.Authored);
    }

    [Fact]
    public void A_word_Daoris_said_itself_is_worded_and_never_named_by_its_raw_author()
    {
        var rows = Rows(new Said(1, "carry on", Level.Ordinary, "lines", Line.NudgeKey), new Said(2, "syntax is red: boom", Level.Ordinary, "delivery", null, "syntax"), new Said(3, "hi", Level.Ordinary, "reviewer", null));

        Assert.Equal((Shape.Fold, "lines.story.nudge.commit", "carry on"), (rows[0].Shape, rows[0].Title.Words!.Key, rows.Single(r => r.Id == rows[0].Children.Single()).Title.Authored));   // what Daoris reminded the builder of, the words it was told under it as written
        Assert.Equal(["lines.story.said-lines", "lines.story.red.gate", "lines.story.said"], rows.Skip(1).Select(r => r.Detail!.Words!.Key));   // a relayed red: the gate named in words, its output as written
        Assert.Equal(("syntax", "boom", "actor.agent.alone", "role.named", "reviewer"), (rows[2].Detail!.Words!.Args!["gate"], rows[2].Title.Authored, rows[^1].Detail!.Words!.Parts!["by"].Key, rows[^1].Detail!.Words!.Parts!["by"].Parts!["role"].Key, rows[^1].Detail!.Words!.Parts!["by"].Parts!["role"].Args!["role"]));
    }

    [Fact]
    public void The_owners_word_names_the_owner_through_the_one_wording_of_an_actor_and_a_sessions_end_is_the_catalogues_word()
    {
        var rows = Rows(new Said(1, "carry on", Level.Ordinary, "owner", null), new PartEnded(1, "Done"));

        Assert.Equal(("lines.story.said", "actor.owner", "lines.end.done"), (rows[0].Detail!.Words!.Key, rows[0].Detail!.Words!.Parts!["by"].Key, rows[1].Title.Words!.Parts!["how"].Key));
    }

    [Fact]
    public void Each_entry_says_its_shape_and_an_agents_turn_names_the_agent_and_the_tier_that_ran()
    {
        var rows = Rows(new PartOpened(1, "claude-code", "a", "acc", "c", "why"), new PartTier(1, "sonnet-4"),
            new Said(1, "please add b", Level.Ordinary, "owner", null), new Said(2, "keep going", Level.Ordinary, "lines", null),
            new TurnEnded(1, "done, b added"), new Submitted("abc"));

        Assert.Equal([Shape.Rule, Shape.SaidOwner, Shape.SaidAgent, Shape.SaidAgent, Shape.Rule], rows.Select(r => r.Shape));
        var turn = rows.Single(r => r.Shape == Shape.SaidAgent && r.Evidence.Tier is not null);   // what anyone but the owner said is an agent's entry, never a full row card
        Assert.Equal(("claude-code", "sonnet-4"), (turn.Detail!.Authored, turn.Evidence.Tier));
    }
}
