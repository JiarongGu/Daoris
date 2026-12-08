using Daoris.Access;
using Daoris.Drivers;
using Daoris.Drivers.Tests;
using Daoris.Kernel;
using Daoris.Work;
using Daoris.Kernel.Rows;
using Xunit;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Sessions.Tests;

/// <summary>A standing session: a role's conversation with a working folder and no copy, repository, ledger row or landing, which moves, parks, resumes and waits for the machine as any session does.</summary>
[Trait("Category", "Process")]
public class StandingTests
{
    static CancellationToken Bound => World.Bound;

    static Task Say(World world, SessionId session, string words) => world.SessionManager.SayAsync(session, words, Level.Ordinary, world.Actors.Root, Bound);

    static async Task Press(World world, string row, string verb) =>
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press(row, verb, null, By: world.Actors.Root), Bound)).Refusal);

    static bool Parked(IReadOnlyList<SessionFact> facts, int count = 1) => facts.OfType<PartEnded>().Count(e => e.How == "Parked") >= count;

    [Fact]
    public async Task A_standing_session_opens_with_no_copy_repository_or_ledger_row_serves_only_its_own_tools_in_its_folder_and_runs_a_turn_that_owes_no_commit()
    {
        using var world = new World();
        var session = await world.Begin("stub:say hello");
        await world.Until(session, f => Parked(f), "the first turn settled and the part parked");

        var facts = world.Facts(session);
        var started = facts.OfType<Started>().Single();
        Assert.True(started.Standing);
        Assert.Equal(("", ""), (started.CopyId, started.Repo));
        Assert.DoesNotContain(session.Value, world.Work.WordsOfSessions().Keys);   // D401: no ledger session for it
        Assert.DoesNotContain(world.Work.Open(), o => o.Session == session);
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
        var session = await world.Begin("stub:hold");
        await Say(world, session, "later");
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "word" && r.Id == $"word/{session.Value}/2");
        Assert.Equal(("later", "lines.word.queued"), (row.Title.Authored, row.Detail!.Words!.Key));

        await Press(world, row.Id, "remove");
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => Parked(f), "the turn ended and the part parked");

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<Withdrawn>());
        Assert.Equal([1], facts.OfType<Sending>().Select(w => w.Word));   // the word that opened her part, and no other
        Assert.Single(facts.OfType<PartOpened>());
    }

    [Fact]
    public async Task Stop_the_turn_cancels_it_and_nothing_restarts_until_root_speaks_then_the_kept_words_are_answered_with_theirs()
    {
        using var world = new World();
        var session = await world.Begin("stub:wait");
        await Say(world, session, "kept");   // queued behind the turn
        await Press(world, $"line/{session.Value}", "stop-turn");   // the part has ended when the press returns: nothing after it could have started yet, and nothing is waited for

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<TurnStopped>());
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Equal([1], facts.OfType<Sending>().Select(w => w.Word));   // the kept word is not told, nor anything else after the one that opened her part
        var stopped = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.stopped");
        Assert.Equal(RowState.NeedsYou, stopped.State);

        await Say(world, session, "stub:say back");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the next word's turn");
        facts = world.Facts(session);
        Assert.Equal("back", facts.OfType<TurnEnded>().First().Last);
        Assert.Equal([1, 2, 3], facts.OfType<Delivered>().Select(d => d.Word).Order());
    }

    [Fact]
    public async Task At_a_limit_it_moves_to_another_ready_account_and_goes_on_in_its_conversation_briefed_with_what_it_said()
    {
        using var world = new World(second: true);
        var session = await world.Begin("stub:say ready");
        await world.Until(session, f => Parked(f), "the first turn settled");
        await Say(world, session, "stub:limit");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 3), "the turn after the move");

        var parts = world.Facts(session).OfType<PartOpened>().ToList();
        Assert.Equal("limit", parts[2].Why);
        Assert.NotEqual(parts[1].AccountId, parts[2].AccountId);   // the other account, which was ready
        var prompt = world.Spy.Started.Last().Prompt;
        Assert.Contains("stub:say ready", prompt);   // its own brief
        Assert.Contains("last message of a turn:\nready", prompt);   // and what it said before
        Assert.DoesNotContain("The ask, as written", prompt);   // a session with no ask
        Assert.Equal("ready", world.Facts(session).OfType<TurnEnded>().Last().Last);
    }

    [Fact]
    public async Task A_restart_resumes_it_where_a_turn_was_cut_in_the_same_conversation_told_why()
    {
        using var world = new World();
        var session = await world.Begin("stub:wait");
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the turn running");

        world.Reopen();
        await world.Stand("stub:wait");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the resumed turn");

        var facts = world.Facts(session);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("restart", parts[0].Conversation), (parts[1].Why, parts[1].Conversation));
        Assert.Contains(Session.RestartWords, world.Spy.Started.Last().Prompt);
        Assert.Contains(facts.OfType<PartEnded>(), e => e.How == "Lost");
    }

    [Fact]
    public async Task Her_turn_opens_with_no_ask_of_the_machine_though_it_is_full_because_the_owners_own_words_never_queue()
    {
        using var world = new World();
        await using var busy = await world.Busy();
        var session = await world.Begin("stub:say done");

        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the turn on a full machine");
        Assert.Single(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task Every_message_of_a_turn_is_a_fact_and_a_row_stamped_with_the_tier_that_ran_and_the_turn_ending_adds_no_second_row()
    {
        using var world = new World();
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"),
            """{"vacancyHours":0,"roles":[{"role":"assistant","place":"machine","agent":"stub","account":"any","model":"stub-large","effort":"high"}]}""");
        var session = await world.Begin("stub:twice first|second");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the turn");

        var facts = world.Facts(session);
        var spoke = facts.OfType<Spoke>().ToList();
        Assert.Equal(2, spoke.Count);   // the stub says the rest of its prompt after the second cue, so the second message holds more than its word
        Assert.Equal("first", spoke[0].Text);
        Assert.StartsWith("second", spoke[1].Text);
        foreach (var said in new[] { "first", "second" })   // each message's row names the tier its turn reported, though it was said before the report
            Assert.Equal("stub-large", (await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Authored?.StartsWith(said) == true)).Evidence.Tier);
        var story = StoryRows.Of(session.Value, "T", [.. facts.Select(f => (DateTimeOffset.UnixEpoch, f))], StoryRowsTests.Who);
        Assert.Single(story, r => r.Title.Authored?.StartsWith("second") == true);   // the turn's end repeats its last message: no row for it
    }

    [Fact]
    public void A_standing_session_offers_no_finish_or_stop_and_a_long_conversation_shows_its_newest_messages_and_counts_the_earlier()
    {
        var t = DateTimeOffset.UnixEpoch;
        var facts = new List<(DateTimeOffset, SessionFact)> { (t, new Started("", "", "", "", "stub", "", Standing: true)), (t, new PartOpened(1, "stub", "a", "acc", "c", "start")) };
        facts.AddRange(Enumerable.Range(0, StoryRows.SpokeShown + 5).Select(n => (t.AddSeconds(n), (SessionFact)new Spoke(1, $"m{n}"))));
        var state = SessionState.Of(facts);

        var session = SessionRows.Describe("q", "T", state, storyEarlier: StoryRows.Earlier(facts)).First();
        Assert.False(session.Offers("finish") || session.Offers("stop"));
        Assert.True(session.Offers("stop-turn") && session.Offers("say"));   // a turn runs (its part opened): it can be stopped
        var story = StoryRows.Of("q", "T", facts, StoryRowsTests.Who).Where(r => r.Shape == Shape.SaidAgent).ToList();
        Assert.Equal(StoryRows.SpokeShown, story.Count);
        Assert.Equal("m5", story[0].Title.Authored);
    }

    [Fact]
    public async Task A_standing_sessions_permission_asks_are_judged_at_the_machine_for_its_role_a_rule_for_it_answers_one_for_another_role_does_not_and_root_is_asked_at_the_machine()
    {
        using var world = new World();
        var session = await world.Begin("stub:say hi");
        await world.Until(session, f => Parked(f), "the first turn settled");
        var ask = world.Spy.Started.Last().AskPermission;
        Task<PermissionReply> Ask(string command) => ask(new PermissionAsk("Bash", $$"""{"command":"{{command}}"}"""), Bound);
        await world.Work.Access.SetAsync(new Rule("assistant", Call.Run, "npm test *", "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, Bound);
        await world.Work.Access.SetAsync(new Rule("builder", Call.Run, "git *", "machine", null, Effect.Allow, null, default, ""), world.Actors.Root, Bound);

        Assert.Equal(ReplyKind.AllowOnce, (await Ask("npm test x").WaitAsync(World.Patience)).Kind);   // its role's rule at the machine answers: nobody is asked
        var asking = Ask("git status");   // the builder's rule is not its role's
        var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);
        Assert.Equal("always-machine", card.Form!.Send.Verb);   // put at the machine, not at a repository of no name
        await world.Work.AnswerAsync(new QuestionId(card.Id["question/".Length..]), Outcome.Refused, "no", world.Actors.Root, Bound);
        Assert.Equal(ReplyKind.Deny, (await asking.WaitAsync(World.Patience)).Kind);
    }

    [Fact]
    public void A_message_cut_before_its_turn_reported_a_tier_names_none_not_an_earlier_turns()
    {
        var t = DateTimeOffset.UnixEpoch;
        SessionFact[] facts = [new Started("", "", "", "", "stub", "", Standing: true), new PartOpened(1, "stub", "a", "acc", "c", "start"), new Spoke(1, "whole"), new PartTier(1, "stub-large"),
            new TurnEnded(1, "whole"), new Spoke(1, "cut mid-message"), new PartEnded(1, "Cancelled")];

        var rows = StoryRows.Of("q", "T", [.. facts.Select(f => (t, f))], StoryRowsTests.Who).Where(r => r.Shape == Shape.SaidAgent).ToList();

        Assert.Equal(["stub-large", null], rows.Select(r => r.Evidence.Tier));
    }

    [Fact]
    public async Task Only_a_standing_log_is_stood_and_two_stands_of_one_id_start_one_session()
    {
        using var world = new World();
        new Daoris.Kernel.FactLog<SessionFact>(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), "s-builder", world.Clock).Append(new Started("r", "b", "c", "p", "stub", "main"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => world.Stand("stub:say hi", "s-builder"));   // a builder's log is not resumed as a conversation with no delivery

        await Task.WhenAll(world.Stand("stub:say hi"), world.Stand("stub:say hi"));
        await Say(world, new SessionId("assistant"), "go");
        await world.Until(new SessionId("assistant"), f => Parked(f), "the turn");

        Assert.Single(world.Facts(new SessionId("assistant")).OfType<Started>());
        Assert.Single(world.Facts(new SessionId("assistant")).OfType<PartOpened>());
    }

    [Fact]
    public async Task A_message_over_the_bound_is_cut_in_its_fact_and_row_and_the_whole_is_in_a_file_the_fact_names_relative_to_the_sessions_folder()
    {
        using var world = new World();
        var session = await world.Begin("stub:say " + new string('x', 4_500));
        await world.Until(session, f => f.OfType<Spoke>().Any(), "the message");

        var spoke = world.Facts(session).OfType<Spoke>().Single();
        Assert.Equal(4_000, spoke.Text.Length);
        Assert.False(Path.IsPathRooted(spoke.Rest!));   // no machine path in a fact
        Assert.Equal(4_500, File.ReadAllText(Path.Combine(world.Scratch.Sub("lines-state"), "sessions", spoke.Rest!)).Length);
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Authored?.StartsWith("xxx") == true);
        Assert.EndsWith("…", row.Title.Authored);
    }

    [Fact]
    public async Task A_keyed_word_told_to_a_parked_session_wakes_it_once_and_the_same_key_told_again_says_nothing()
    {
        using var world = new World();
        var session = await world.Begin("stub:say hi");
        await world.Until(session, f => Parked(f), "the first turn settled");

        await world.SessionManager.TellAsync(session, "ended/s-1", "stub:say heard", Bound);
        await world.Until(session, f => Parked(f, 2), "the turn the word woke");
        await world.SessionManager.TellAsync(session, "ended/s-1", "stub:say heard", Bound);   // the same end read again

        var facts = world.Facts(session);
        var said = Assert.Single(facts.OfType<Said>(), s => s.Key == "ended/s-1");
        Assert.Equal(("lines", "heard"), (said.By, facts.OfType<TurnEnded>().Last().Last));
        Assert.Equal(2, facts.OfType<TurnEnded>().Count());
    }

    [Fact]
    public async Task A_standing_session_is_known_once_stood_its_row_is_the_main_one_in_the_catalogues_words_and_a_say_names_the_session_it_is_and_root_s_last_word_is_read()
    {
        using var world = new World();
        Assert.False(world.SessionManager.Knows("assistant"));
        var session = await world.Begin("stub:say hi");
        await world.Until(session, f => Parked(f), "the first turn settled");
        Assert.True(world.SessionManager.Knows("assistant"));
        Assert.Equal((1, "begin"), world.SessionManager.LastWord(session));   // the word that opened her first part

        var said = await world.SessionManager.Rows.PressAsync(new Press($"line/{session.Value}", "say", System.Text.Json.JsonSerializer.SerializeToElement(new { words = "plan\nstub:say ok" }), By: world.Actors.Root), Bound);
        await world.SessionManager.TellAsync(session, "ended/s-1", "stub:say heard", Bound);   // a word of the session's own is no word of root's

        Assert.Equal(($"session/{session.Value}", (2, "plan\nstub:say ok")), (said.Made, world.SessionManager.LastWord(session)));
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}");
        Assert.Equal(("main", "Assistant"), (row.Class, row.Title.Words!.Key));
    }

    [Fact]
    public async Task A_session_that_waited_for_an_account_opens_its_part_when_one_is_ready_and_does_not_wait_out_its_retry()
    {
        using var world = new World();
        world.Accounts.Switch(world.A, false);   // nobody can answer yet
        var session = await world.Begin("stub:say hi");
        Assert.Single(world.Facts(session).OfType<MoveFailed>());

        world.Accounts.Switch(world.A, true);   // the clock has not moved: the retry is not due

        await world.Until(session, f => Parked(f), "the turn once an account was ready");
    }

    [Fact]
    public async Task A_change_folds_the_one_new_fact_and_never_reads_the_whole_log_again()
    {
        using var world = new World();
        var session = await world.Begin("stub:say hello");
        await world.Until(session, f => Parked(f), "the first turn settled");
        File.Delete(Path.Combine(world.Scratch.Sub("lines-state"), "sessions", "assistant.jsonl"));   // what was read stays read: a change reads no log

        await Say(world, session, "stub:say again");
        await world.Until(session, f => Parked(f, 2), "the next turn");

        var facts = world.Facts(session);
        Assert.Equal(["hello", "again"], facts.OfType<Spoke>().Select(s => s.Text));
        Assert.Single(facts.OfType<Started>());
    }

    [Fact]
    public async Task A_standing_session_stands_with_no_part_and_its_first_word_opens_the_first_part_briefed_before_that_word()
    {
        using var world = new World();
        var session = await world.Stand("stub:say hi");
        Assert.Empty(world.Facts(session).OfType<PartOpened>());   // nobody asked: no turn is spent
        Assert.Empty(world.Spy.Started);

        await world.SessionManager.TellAsync(session, "ended/s-1", "a session ended", Bound);   // a told note may be the first word as root's may
        await world.Until(session, f => Parked(f), "the first turn");

        var prompt = Assert.Single(world.Spy.Started).Prompt;
        Assert.True(prompt.IndexOf("stub:say hi", StringComparison.Ordinal) < prompt.IndexOf("a session ended", StringComparison.Ordinal));   // the brief, then the word
        Assert.Equal("hi", Assert.Single(world.Facts(session).OfType<TurnEnded>()).Last);
    }

    [Fact]
    public async Task The_last_word_is_the_newest_she_was_given_never_one_held_for_her_turn_or_one_taken_back()
    {
        using var world = new World();
        var session = await world.Begin("stub:hold");
        await world.Until(session, f => f.OfType<Delivered>().Any(), "the first word given");
        await Say(world, session, "held");   // mid-turn: held, not given
        Assert.Equal((1, "begin"), world.SessionManager.LastWord(session));

        await Press(world, $"word/{session.Value}/2", "remove");
        Assert.Equal((1, "begin"), world.SessionManager.LastWord(session));   // and taken back, never the one she is asked of
    }

    [Fact]
    public async Task A_word_of_Daoris_s_own_waiting_for_her_turn_stands_in_the_catalogues_words_with_no_edit_and_root_may_remove_it()
    {
        using var world = new World();
        var session = await world.Begin("stub:hold");
        await world.Until(session, f => f.OfType<Delivered>().Any(), "the first word given");
        await world.SessionManager.TellAsync(session, "ended/s-1", "A session you opened has ended: ...", Bound);

        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "word" && r.Id == $"word/{session.Value}/2");

        Assert.Equal("lines.story.ended", row.Title.Words!.Key);
        Assert.Null(row.Form);
        Assert.Equal(["remove"], row.Acts.Select(a => a.Verb));
    }

    [Fact]
    public void The_earlier_figure_counts_what_the_story_window_leaves_out_root_s_words_included()
    {
        var t = DateTimeOffset.UnixEpoch;
        var facts = new List<(DateTimeOffset, SessionFact)> { (t, new Started("", "", "", "", "stub", "", Standing: true)) };
        facts.AddRange(Enumerable.Range(1, 3).Select(n => (t, (SessionFact)new Said(n, $"w{n}", Level.Ordinary, "root", null))));
        facts.AddRange(Enumerable.Range(0, StoryRows.SpokeShown + 5).Select(n => (t, (SessionFact)new Spoke(1, $"m{n}"))));

        Assert.Equal(3 + 5, StoryRows.Earlier(facts));
    }

    [Fact]
    public async Task A_word_with_a_place_tells_her_where_root_is_looking_in_one_line_and_the_story_row_wears_the_place_in_the_catalogues_words()
    {
        using var world = new World();
        var session = await world.Stand("stub:say hi");

        await world.SessionManager.SayAsync(session, "set this repository up", Level.Ordinary, world.Actors.Root, Bound, "repository/r");
        await world.Until(session, f => Parked(f), "the first turn");

        var prompt = Assert.Single(world.Spy.Started).Prompt;
        Assert.Contains("Root is looking at repository/r.\nroot says: set this repository up", prompt);
        var said = Assert.Single(world.Facts(session).OfType<Said>());
        var entry = StoryRows.Of("q", "T", [(DateTimeOffset.UnixEpoch, said)], StoryRowsTests.Who).Single();
        Assert.Equal(("lines.story.said-at", "views.place.repository", "r"), (entry.Detail!.Words!.Key, entry.Detail.Words.Parts!["place"].Key, entry.Detail.Words.Parts["place"].Args!["name"]));   // the place's name in the catalogues' words, never its route id
    }

    [Fact]
    public async Task A_say_with_a_place_to_a_builders_session_keeps_none_so_it_is_told_nowhere_and_shown_nowhere()
    {
        using var world = new World();
        var session = await world.Start("Think", "Only think about it.");

        await world.SessionManager.SayAsync(session, "stub:say hi", Level.Ordinary, world.Actors.Root, Bound, "repository/r");

        Assert.All(world.Facts(session).OfType<Said>(), s => Assert.Null(s.Place));
    }

    [Fact]
    public void A_builders_held_reply_has_no_word_row_and_only_a_standing_sessions_ended_word_has_one()
    {
        var t = DateTimeOffset.UnixEpoch;
        List<(DateTimeOffset, SessionFact)> Facts(bool standing, string key) =>
            [(t, new Started("", "", "", "", "stub", "", Standing: standing)), (t, new PartOpened(1, "stub", "a", "acc", "c", "start")), (t, new Said(1, "the part landed", Level.Ordinary, "lines", key))];

        Assert.DoesNotContain(SessionRows.Describe("q", "T", SessionState.Of(Facts(false, SessionState.HeardKey("part", "s-1")))), r => r.Kind == "word");
        Assert.DoesNotContain(SessionRows.Describe("q", "T", SessionState.Of(Facts(false, SessionState.HeardKey("root", "q0")))), r => r.Kind == "word");
        Assert.Single(SessionRows.Describe("q", "T", SessionState.Of(Facts(true, "ended/s-1"))), r => r.Kind == "word");
    }

    [Fact]
    public async Task A_hand_over_pressed_before_her_first_word_opens_the_first_part_on_the_agent_named()
    {
        using var world = new World(second: true);
        var session = await world.Stand("stub:say hi");

        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);
        await Say(world, session, "go");
        await world.Until(session, f => Parked(f), "the first turn");

        var first = world.Facts(session).OfType<PartOpened>().First();
        Assert.Equal("stub-second", first.Agent);
        Assert.Contains(first.AccountId, world.Accounts.Of(TestAgents.StubSecond).Select(a => a.Id.Value));   // an account of the agent named, never the session's own
    }
}
