using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A line's story as rows: a long saying or a long last message is cut in the row; the facts keep the whole.</summary>
public class StoryRowsTests
{
    static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static IReadOnlyList<Row> Rows(params LineFact[] facts) => [.. StoryRows.Of("l", [.. facts.Select(f => (At, f))])];

    [Fact]
    public void A_saying_longer_than_the_cap_is_cut_with_an_ellipsis_and_a_last_message_as_its_turn_kept_it_and_a_short_one_stay_whole()
    {
        var long_ = new string('x', StoryRows.Cap + 500);
        var rows = Rows(new Said(1, long_, Level.Ordinary, "owner", null), new TurnEnded(1, long_), new Said(2, "short", Level.Ordinary, "owner", null));

        Assert.Equal((StoryRows.Cap + 1, true), (rows[0].Title.Authored!.Length, rows[0].Title.Authored!.EndsWith('…')));
        Assert.Equal((long_, "short"), (rows[1].Title.Authored, rows[2].Title.Authored));   // the builder's last message whole, bounded where its turn was kept
    }

    [Fact]
    public void A_word_Daoris_said_itself_is_worded_and_never_named_by_its_raw_author_and_the_owners_names_the_owner_through_the_one_wording_of_an_actor()
    {
        var rows = Rows(new Said(1, "carry on", Level.Ordinary, "lines", Line.NudgeKey), new Said(2, "gate is red", Level.Ordinary, "delivery", null, "/home/me/x.red.txt"),
            new Said(3, "gate is red", Level.Ordinary, "delivery", "red:2:moved"), new Said(4, "hi", Level.Ordinary, "reviewer", null),
            new Said(5, "Go on", Level.Ordinary, "lines", LineState.HeardKey("owner", "q0")), new Said(6, "carry on", Level.Ordinary, "owner", null));

        Assert.Equal((Shape.Fold, "lines.story.nudge.commit", "carry on"), (rows[0].Shape, rows[0].Title.Words!.Key, rows.Single(r => r.Id == rows[0].Children.Single()).Title.Authored));   // what Daoris reminded the builder of, the words it was told under it as written
        Assert.Equal(["lines.story.said-lines", "lines.story.said-delivery", "lines.story.said-delivery-moved", "lines.story.said"], rows.Skip(1).Take(4).Select(r => r.Detail!.Words!.Key));   // a red on a gate the candidate moved says main's runs
        Assert.Equal("gate is red…", rows[2].Title.Authored);   // the rest of its findings is in a file only the builder is told
        Assert.Equal(("actor.agent.alone", "reviewer"), (rows[4].Detail!.Words!.Parts!["by"].Key, rows[4].Detail!.Words!.Parts!["by"].Args!["role"]));
        Assert.Equal(("lines.story.heard.owner", "Go on"), (rows[5].Title.Words!.Key, rows.Single(r => r.Id == rows[5].Children.Single()).Title.Authored));   // who answered the builder's say
        Assert.Equal(("lines.story.said", "actor.owner"), (rows[^1].Detail!.Words!.Key, rows[^1].Detail!.Words!.Parts!["by"].Key));
    }

    [Fact]
    public void Each_entry_says_its_shape_and_an_agents_turn_names_the_agent_and_the_tier_that_ran()
    {
        var rows = Rows(new PartOpened(1, "claude-code", "a", "acc", "c", "why"), new PartTier(1, "sonnet-4"),
            new Said(1, "please add b", Level.Ordinary, "owner", null), new Said(2, "keep going", Level.Ordinary, "lines", null),
            new TurnEnded(1, "done, b added"), new Submitted("abc1234def5678abc1234def5678abc1234def56"));

        Assert.Equal([Shape.Rule, Shape.SaidOwner, Shape.SaidAgent, Shape.SaidAgent, Shape.Rule], rows.Select(r => r.Shape));
        Assert.Equal(("abc1234", "abc1234def5678abc1234def5678abc1234def56"), (rows[^1].Title.Words!.Args!["commit"], rows[^1].Detail!.Authored));   // a rule says the short commit, its evidence the whole
        var turn = rows.Single(r => r.Shape == Shape.SaidAgent && r.Evidence.Tier is not null);   // what anyone but the owner said is an agent's entry, never a full row card
        Assert.Equal(("claude-code", "sonnet-4"), (turn.Detail!.Authored, turn.Evidence.Tier));
    }
}
