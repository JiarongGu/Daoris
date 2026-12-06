using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A standing line: a role's conversation with a working folder and no copy, repository, ledger row or landing, which moves, parks, resumes and waits for the machine as any line does.</summary>
[Trait("Category", "Process")]
public class StandingTests
{
    static CancellationToken Bound => World.Bound;

    static Task Say(World world, SessionId line, string words) => world.Lines.SayAsync(line, words, Level.Ordinary, world.Actors.Root, Bound);

    static async Task Press(World world, string row, string verb) =>
        Assert.Null((await world.Lines.Rows.PressAsync(new Press(row, verb, null, By: world.Actors.Root), Bound)).Refusal);

    static bool Parked(IReadOnlyList<LineFact> facts, int count = 1) => facts.OfType<PartEnded>().Count(e => e.How == "Parked") >= count;

    [Fact]
    public async Task A_standing_line_opens_with_no_copy_repository_or_ledger_row_serves_only_its_own_tools_in_its_folder_and_runs_a_turn_that_owes_no_commit()
    {
        using var world = new World();
        var line = await world.Stand("stub:say hello");
        await world.Until(line, f => Parked(f), "the first turn settled and the part parked");

        var facts = world.Facts(line);
        var started = facts.OfType<Started>().Single();
        Assert.True(started.Standing);
        Assert.Equal(("", ""), (started.CopyId, started.Repo));
        Assert.DoesNotContain(line.Value, world.Work.WordsOfSessions().Keys);   // D401: no ledger session for it
        Assert.DoesNotContain(world.Work.Open(), o => o.Session == line);
        var request = Assert.Single(world.Spy.Started);
        Assert.Equal(world.StandingHome, request.WorkingDirectory);
        Assert.Equal(["note"], request.Tools.Select(t => t.Name));
        Assert.Equal("hello", Assert.Single(facts.OfType<TurnEnded>()).Last);
        Assert.Empty(facts.OfType<Submitted>());
        Assert.DoesNotContain(facts, f => f is Said { By: "lines" });   // no nudge: nothing is owed
        Assert.DoesNotContain(facts, f => f is Requested);   // and no stall is put to a supervisor
        Assert.DoesNotContain(facts, f => f is Waits);
    }

    [Fact]
    public async Task A_word_said_mid_turn_is_a_queued_word_row_and_withdrawn_it_is_never_said()
    {
        using var world = new World();
        var line = await world.Stand("stub:hold");
        await Say(world, line, "later");
        var row = await World.RowWhere(world.Lines.Rows, r => r.Kind == "word" && r.Id == $"word/{line.Value}/1");
        Assert.Equal(("later", "lines.word.queued"), (row.Title.Authored, row.Detail!.Words!.Key));

        await Press(world, row.Id, "remove");
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => Parked(f), "the turn ended and the part parked");

        var facts = world.Facts(line);
        Assert.Single(facts.OfType<Withdrawn>());
        Assert.Empty(facts.OfType<Sending>());
        Assert.Single(facts.OfType<PartOpened>());
    }

    [Fact]
    public async Task Stop_the_turn_cancels_it_and_nothing_restarts_until_root_speaks_then_the_kept_words_are_answered_with_theirs()
    {
        using var world = new World();
        var line = await world.Stand("stub:wait");
        await Say(world, line, "kept");   // queued behind the turn
        await Press(world, $"line/{line.Value}", "stop-turn");   // the part has ended when the press returns: nothing after it could have started yet, and nothing is waited for

        var facts = world.Facts(line);
        Assert.Single(facts.OfType<TurnStopped>());
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Empty(facts.OfType<Sending>());   // the kept word is not told, nor anything else
        var stopped = await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.stopped");
        Assert.Equal(RowState.NeedsYou, stopped.State);

        await Say(world, line, "stub:say back");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the next word's turn");
        facts = world.Facts(line);
        Assert.Equal("back", facts.OfType<TurnEnded>().First().Last);
        Assert.Equal([1, 2], facts.OfType<Delivered>().Select(d => d.Word).Order());
    }

    [Fact]
    public async Task At_a_limit_it_moves_to_another_ready_account_and_goes_on_in_its_conversation_briefed_with_what_it_said()
    {
        using var world = new World(second: true);
        var line = await world.Stand("stub:say ready");
        await world.Until(line, f => Parked(f), "the first turn settled");
        await Say(world, line, "stub:limit");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 3), "the turn after the move");

        var parts = world.Facts(line).OfType<PartOpened>().ToList();
        Assert.Equal("limit", parts[2].Why);
        Assert.NotEqual(parts[1].AccountId, parts[2].AccountId);   // the other account, which was ready
        var prompt = world.Spy.Started.Last().Prompt;
        Assert.Contains("stub:say ready", prompt);   // its own brief
        Assert.Contains("last message of a turn:\nready", prompt);   // and what it said before
        Assert.DoesNotContain("The ask, as written", prompt);   // a line with no ask
        Assert.Equal("ready", world.Facts(line).OfType<TurnEnded>().Last().Last);
    }

    [Fact]
    public async Task A_restart_resumes_it_where_a_turn_was_cut_in_the_same_conversation_told_why()
    {
        using var world = new World();
        var line = await world.Stand("stub:wait");
        await world.Until(line, f => f.OfType<PartOpened>().Any(), "the turn running");

        world.Reopen();
        await world.Stand("stub:wait");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the resumed turn");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("restart", parts[0].Conversation), (parts[1].Why, parts[1].Conversation));
        Assert.Contains(Line.RestartWords, world.Spy.Started.Last().Prompt);
        Assert.Contains(facts.OfType<PartEnded>(), e => e.How == "Lost");
    }

    [Fact]
    public async Task Its_turn_waits_for_the_machines_place_and_says_why_then_runs_when_the_place_is_free()
    {
        using var world = new World();
        var busy = await world.Busy();
        var line = await world.Stand("stub:say done");
        var row = await world.Waiting(line);

        Assert.Equal(RowState.Waiting, row.State);
        Assert.Empty(world.Facts(line).OfType<PartOpened>());
        await busy.DisposeAsync();
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn once the place was free");
    }

    [Fact]
    public async Task Every_message_of_a_turn_is_a_fact_and_a_row_stamped_with_the_tier_that_ran_and_the_turn_ending_adds_no_second_row()
    {
        using var world = new World();
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"),
            """{"vacancyHours":0,"roles":[{"role":"assistant","place":"machine","agent":"stub","account":"any","model":"stub-large","effort":"high"}]}""");
        var line = await world.Stand("stub:twice first|second");
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn");

        var facts = world.Facts(line);
        var spoke = facts.OfType<Spoke>().ToList();
        Assert.Equal(2, spoke.Count);   // the stub says the rest of its prompt after the second cue, so the second message holds more than its word
        Assert.Equal("first", spoke[0].Text);
        Assert.StartsWith("second", spoke[1].Text);
        foreach (var said in new[] { "first", "second" })   // each message's row names the tier its turn reported, though it was said before the report
            Assert.Equal("stub-large", (await World.RowWhere(world.Lines.Rows, r => r.Kind == "story" && r.Title.Authored?.StartsWith(said) == true)).Evidence.Tier);
        var story = StoryRows.Of(line.Value, "T", [.. facts.Select(f => (DateTimeOffset.UnixEpoch, f))], StoryRowsTests.Who);
        Assert.Single(story, r => r.Title.Authored?.StartsWith("second") == true);   // the turn's end repeats its last message: no row for it
    }

    [Fact]
    public void A_standing_line_offers_no_finish_or_stop_and_a_long_conversation_shows_its_newest_messages_and_counts_the_earlier()
    {
        var t = DateTimeOffset.UnixEpoch;
        var facts = new List<(DateTimeOffset, LineFact)> { (t, new Started("", "", "", "", "stub", "", Standing: true)), (t, new PartOpened(1, "stub", "a", "acc", "c", "start")) };
        facts.AddRange(Enumerable.Range(0, StoryRows.SpokeShown + 5).Select(n => (t.AddSeconds(n), (LineFact)new Spoke(1, $"m{n}"))));
        var state = LineState.Of(facts);

        var line = LineRows.Describe("q", "T", state).First();
        Assert.False(line.Offers("finish") || line.Offers("stop"));
        Assert.True(line.Offers("stop-turn") && line.Offers("say"));   // a turn runs (its part opened): it can be stopped
        Assert.Equal(5, line.Figures![LineRows.SpokeEarlier]);
        var story = StoryRows.Of("q", "T", facts, StoryRowsTests.Who).Where(r => r.Shape == Shape.SaidAgent).ToList();
        Assert.Equal(StoryRows.SpokeShown, story.Count);
        Assert.Equal("m5", story[0].Title.Authored);
    }
}
