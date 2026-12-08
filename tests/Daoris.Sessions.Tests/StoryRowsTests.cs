using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>A session's story as rows: a long saying or a long last message is cut in the row; the facts keep the whole.</summary>
public class StoryRowsTests
{
    static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The one wording of an actor, for the speakers these facts name: `root`, else a role.</summary>
    internal static Words Who(string? by) => by == "root" ? new Words("actor.root") : Daoris.Kernel.Actors.Worded(Daoris.Kernel.ActorKind.Agent, by, true);

    static IReadOnlyList<Row> Rows(params SessionFact[] facts) => [.. StoryRows.Of("l", "T", [.. facts.Select(f => (At, f))], Who)];

    // A word the agent's door has for root as a part runs (Codex preparing its Windows sandbox) stands in the story in the reader's language, by its catalogue key.
    [Fact]
    public void A_notice_a_part_gave_stands_in_the_story_by_its_catalogue_key()
    {
        var row = Rows(new PartNoted(1, "agents.codex.sandbox-preparing")).Single();
        Assert.Equal("agents.codex.sandbox-preparing", row.Title.Words!.Key);
    }

    [Fact]
    public void A_saying_longer_than_the_cap_is_cut_with_an_ellipsis_and_a_last_message_as_its_turn_kept_it_and_a_short_one_stay_whole()
    {
        var long_ = new string('x', StoryRows.Cap + 500);
        var rows = Rows(new Said(1, long_, Level.Ordinary, "root", null), new TurnEnded(1, long_), new Said(2, "short", Level.Ordinary, "root", null));

        Assert.Equal((StoryRows.Cap + 1, true), (rows[0].Title.Authored!.Length, rows[0].Title.Authored!.EndsWith('…')));
        Assert.Equal((long_, "short"), (rows[1].Title.Authored, rows[2].Title.Authored));   // the builder's last message whole, bounded where its turn was kept
    }

    [Theory, InlineData("syntax", "lines.story.red.check", "syntax"), InlineData("reader", "lines.story.red.check", "reader"), InlineData("audit:review", "lines.story.red.review", "audit"), InlineData("conflict", "lines.story.red.conflict", null), InlineData("route", "lines.story.red.route", null)]
    public void A_word_Daoris_said_itself_is_worded_and_never_named_by_its_raw_author_and_a_relayed_red_names_what_is_red_over_its_output(string named, string key, string? gate)
    {
        var (red, said) = named.EndsWith(":review") ? (named[..^7], "red:2:review") : (named, null);   // a review is told from a check by the red's own mark, never by its name
        var rows = Rows(new Said(1, "carry on", Level.Ordinary, "lines", Session.NudgeKey), new Said(2, $"{red} is red: boom", Level.Ordinary, "delivery", said, red), new Said(3, "hi", Level.Ordinary, "reviewer", null));

        Assert.Equal((Shape.Fold, "lines.story.nudge.commit", "carry on"), (rows[0].Shape, rows[0].Title.Words!.Key, rows.Single(r => r.Id == rows[0].Children.Single()).Title.Authored));   // what Daoris reminded the builder of, the words it was told under it as written
        Assert.Equal(["lines.story.said-lines", key, "lines.story.said"], rows.Skip(1).Select(r => r.Detail!.Words!.Key));   // a relayed red: what is red named in words (a gate by its name), its output as written
        Assert.Equal((gate, "boom", "actor.agent.alone", "role.named", "reviewer"), (rows[2].Detail!.Words!.Args?.Values.FirstOrDefault(),rows[2].Title.Authored, rows[^1].Detail!.Words!.Parts!["by"].Key, rows[^1].Detail!.Words!.Parts!["by"].Parts!["role"].Key, rows[^1].Detail!.Words!.Parts!["by"].Parts!["role"].Args!["role"]));
    }

    [Fact]
    public void The_roots_word_names_root_through_the_one_wording_of_an_actor_and_a_sessions_end_a_runs_stop_a_moved_gates_red_and_a_says_answer_are_the_catalogues_words()
    {
        var rows = Rows(new Said(1, "carry on", Level.Ordinary, "root", null), new PartEnded(1, "Done"), new Stopped("reader: Refused from the role's holder", new Words("delivery.stop.holder")),
            new Said(2, "syntax is red: boom\n\nThe check runs as the line declares it; your change to it in daoris.json takes effect only once root moves it on the line.", Level.Ordinary, "delivery", "red:4:moved", "syntax", "lines/l.red-1.txt"), new Said(3, "Go on", Level.Ordinary, "lines", SessionState.HeardKey("root", "q0")));

        Assert.Equal(("lines.story.said", "actor.root", "lines.end.done", "delivery.stop.holder"), (rows[0].Detail!.Words!.Key, rows[0].Detail!.Words!.Parts!["by"].Key, rows[1].Title.Words!.Parts!["how"].Key, rows[2].Title.Words!.Parts!["why"].Key));
        Assert.Equal(("lines.story.red.check-moved", "boom…"), (rows[3].Detail!.Words!.Key, rows[3].Title.Authored));   // the line's declaration runs it, said in words (the builder's English is its own); the rest of its output is in a file only the builder is told
        Assert.Equal(("lines.story.heard.root", "Go on"), (rows[4].Title.Words!.Key, rows.Single(r => r.Id == rows[4].Children.Single()).Title.Authored));   // who answered the builder's say
    }

    [Fact]
    public void Each_entry_says_its_shape_and_an_agents_turn_names_the_agent_and_the_tier_that_ran()
    {
        var rows = Rows(new PartOpened(1, "claude-code", "a", "acc", "c", "why"), new PartTier(1, "sonnet-4"),
            new Said(1, "please add b", Level.Ordinary, "root", null), new Said(2, "keep going", Level.Ordinary, "lines", null),
            new TurnEnded(1, "done, b added"), new Submitted("abc1234def5678abc1234def5678abc1234def56"));

        Assert.Equal([Shape.Rule, Shape.SaidTo, Shape.SaidAgent, Shape.SaidAgent, Shape.Rule], rows.Select(r => r.Shape));
        Assert.Equal(("abc1234", "abc1234def5678abc1234def5678abc1234def56"), (rows[^1].Title.Words!.Args!["commit"], rows[^1].Detail!.Authored));   // a rule says the short commit, its evidence the whole
        var turn = rows.Single(r => r.Shape == Shape.SaidAgent && r.Evidence.Tier is not null);   // what anyone but root said is an agent's entry, never a full row card
        Assert.Equal(("claude-code", "sonnet-4"), (turn.Detail!.Words!.Args!["agent"], turn.Evidence.Tier));
    }

    [Fact]
    public void A_message_of_her_session_counts_as_a_message_in_the_digest_and_a_turns_end_as_a_turn()
    {
        var facts = new List<(DateTimeOffset, SessionFact)> { (At, new Started("", "", "", "", "stub", "", Standing: true)), (At, new PartOpened(1, "stub", "a", "acc", "c", "start")), (At, new Spoke(1, "one")), (At, new Spoke(1, "two"))};
        var builder = new List<(DateTimeOffset, SessionFact)> { (At, new PartOpened(1, "stub", "a", "acc", "c", "start")), (At, new TurnEnded(1, "done")) };

        Assert.Equal(["message", "message"], StoryRows.Of("l", "T", facts, Who).Where(r => r.Shape == Shape.SaidAgent).Select(r => r.Class));
        Assert.Equal(["turn"], StoryRows.Of("l", "T", builder, Who).Where(r => r.Shape == Shape.SaidAgent).Select(r => r.Class));
    }
}
