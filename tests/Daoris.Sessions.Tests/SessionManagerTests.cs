using System.Reflection;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;

namespace Daoris.Sessions.Tests;

[Trait("Category", "Process")]
public class SessionManagerTests
{
    static CancellationToken Bound => World.Bound;

    /// <summary>A session's state from its facts, after its start.</summary>
    static SessionState Of(params SessionFact[] facts) =>
        SessionState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (SessionFact)new Started("r", "base", "c", "p", "stub", "main"))));

    [Fact]
    public void A_session_root_stopped_is_drawn_stopped_and_one_Daoris_gave_up_on_is_drawn_failed_and_a_retry_for_want_of_an_account_has_its_own_words()
    {
        var by = (Func<string?, Words>)(id => new Words(id == "root-1" ? "actor.root" : "actor.job"));
        Assert.Equal(RowState.Stopped, SessionRows.Describe("q", "T", Of(new Stopped("stopped", null, Actor: "root-1")), who: by).First().State);
        Assert.Equal(RowState.Failed, SessionRows.Describe("q", "T", Of(new Stopped("gave up", null, Actor: "job-1")), who: by).First().State);

        var waiting = Of(new MoveFailed("no account of claude-code is ready to start", "claude-code"), new Waits("place"));
        var row = SessionRows.Describe("q", "T", waiting).First();
        Assert.Equal(("lines.waits.retry.account", "claude-code"), (row.WaitsOn!.Words!.Key, row.WaitsOn.Words.Args!["agent"]));   // the exception's English is not a sentence of the window
        Assert.Equal("lines.waits.retry", SessionRows.Describe("q", "T", Of(new MoveFailed("disk full"), new Waits("place"))).First().WaitsOn!.Words!.Key);
    }

    [Fact]
    public async Task A_session_builds_with_the_agent_the_builder_row_casts_and_with_the_default_builder_where_no_row_covers_it()
    {
        using var world = new World();
        world.SignInSecond();
        var plain = await world.SessionManager.StartAsync(await world.Session("Add a", "stub:say done"), World.Id, Bound);
        world.BuilderCast = new Seat("builder", "machine", "stub-second", "any");
        var cast = await world.SessionManager.StartAsync(await world.Session("Add b", "stub:say done"), World.Id, Bound);

        Assert.Equal("stub", world.Facts(plain).OfType<Started>().Single().Agent);
        Assert.Equal(("stub-second", "stub-second"), (world.Facts(cast).OfType<Started>().Single().Agent, world.Facts(cast).OfType<PartOpened>().First().Agent));
    }

    [Fact]
    public async Task A_ledger_session_that_exited_is_not_started_no_session_or_copy_is_made_for_it_and_starting_it_is_done_at_once_writing_no_second_exit()
    {
        using var world = new World();
        var session = await world.Session("Add b", "stub:wait");
        await world.Work.ExitAsync(session, null, "not wanted", world.Actors.Root, Bound);

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.SessionManager.StartAsync(session, World.Id, Bound));
        Assert.Empty(Directory.Exists(world.Scratch.Sub("root")) ? Directory.GetFileSystemEntries(world.Scratch.Sub("root"), "*", SearchOption.AllDirectories) : []);   // no session, and no copy was made for it
        await world.SessionManager.StartPart(session, World.Id).WaitAsync(World.Patience);   // no wait is set by the clock, which never moves here
        Assert.Empty(world.Logged);   // a second exit would be refused and logged
        await Assert.ThrowsAsync<WorkRefusedException>(() => world.Work.ExitAsync(session, null, "another", world.Actors.Root, Bound));   // the first exit stands
    }

    [Fact]
    public async Task A_session_whose_first_part_cannot_open_for_want_of_an_account_is_not_exited_and_its_builder_opens_once_an_account_is_ready_while_an_exited_ones_timer_opens_nothing()
    {
        using var world = new World();
        world.Accounts.Switch(world.A, false);   // no account is ready at their start
        var session = await world.Session("Add b", "stub:wait");
        var gone = await world.Session("Add c", "stub:wait");
        await world.SessionManager.StartPart(session, World.Id).WaitAsync(World.Patience);
        await world.SessionManager.StartPart(gone, World.Id).WaitAsync(World.Patience);
        await world.Work.ExitAsync(gone, null, "not wanted", world.Actors.Root, Bound);

        Assert.Contains((session, World.Id), world.Work.Open());   // given up by nobody: the session's own timer is the one retry
        world.Accounts.Switch(world.A, true);
        world.Clock.Now += Session.Backoff(1);   // both saved timers come due
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the builder opens");
        Assert.DoesNotContain(world.Facts(gone), f => f is PartOpened);   // the session whose ledger session exited, woken the same way, opens nothing
    }

    [Fact]
    public async Task A_restarted_home_does_not_resume_the_log_of_a_session_that_exited_while_it_resumes_one_still_open()
    {
        using var world = new World();
        var gone = await world.Start("Add b", "stub:hold");   // the first turn is held until `release` exists
        var kept = await world.Start("Add c", "stub:hold");
        await world.Work.ExitAsync(gone, null, "not wanted", world.Actors.Root, Bound);   // the ledger says it is over; the session's log does not yet

        world.Reopen();
        await world.Until(kept, f => f.OfType<PartOpened>().Count() == 2, "the open session's part opened again");   // resumed: its lost part ended first
        Assert.DoesNotContain(world.Facts(gone), f => f is PartEnded);   // never resumed: nothing was written to its log
    }

    [Fact]
    public async Task A_stopped_session_that_never_committed_has_no_landing_returns_its_own_copy_and_declines_its_ledger_session_with_the_reason()
    {
        using var world = new World();
        var ledger = await world.Session("Never mind", "stub:wait");
        var session = await world.SessionManager.StartAsync(ledger, World.Id, Bound);
        await world.SessionManager.StopAsync(session, "not wanted any more", world.Actors.Root, Bound);

        await World.RowWhere(world.WorkRows("ask"), r => r.State == RowState.Done);   // every session of the said is over
        await world.Until(session, _ => world.Copies.Held().Count == 0, "the copy returned, by the session");
        using var ledgerFile = new FileStream(Path.Combine(world.Scratch.Sub("work"), "ledger.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Assert.Contains($"\"by\":\"{world.Actors.Root.Id}\"", new StreamReader(ledgerFile).ReadToEnd().Split('\n').Single(l => l.Contains("\"exited\"")));   // the exit is by whoever pressed the stop
    }

    [Fact]
    public async Task A_session_takes_its_copy_again_after_a_restart_and_returns_it_itself_at_its_exit_with_no_landing_log_to_return_it()
    {
        using var world = new World();
        var session = await world.Start("Add w", "stub:wait");
        world.Reopen();
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part after the restart, on the copy taken again");

        await world.SessionManager.StopAsync(session, "not wanted any more", world.Actors.Root, Bound);

        await world.Until(session, _ => world.Copies.Held().Count == 0, "the copy returned, by the session");
    }

    [Fact]
    public async Task A_start_that_failed_after_its_copy_was_taken_is_started_again_on_that_copy_so_a_retry_takes_no_second_slot()
    {
        using var world = new World();
        var ledger = await world.Session("Add w", "stub:wait");
        world.Copies.FailNextHead = true;   // the fault between the take and the first fact
        await Assert.ThrowsAsync<IOException>(() => world.SessionManager.StartAsync(ledger, World.Id, Bound));
        using var bound = new CancellationTokenSource(World.Patience);   // a second slot would never come

        var session = await world.SessionManager.StartAsync(ledger, World.Id, bound.Token);

        Assert.Equal(ledger.Value, session.Value);
        await world.SessionManager.StopAsync(session, "not wanted any more", world.Actors.Root, Bound);
        world.Machine.Disk = 1;   // no new slot is made now
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), bound.Token);   // the one copy was the session's, and went back once
    }

    [Fact]
    public async Task A_turns_last_message_is_its_last_whole_one_past_its_bound_in_a_file_only_the_builder_is_told_and_a_turn_that_says_nothing_has_none()
    {
        using var world = new World();
        var session = await world.Start("Talk", "stub:twice first|second");
        await world.Until(session, f => f.OfType<Requested>().Any(), "two commitless turns");
        Assert.Equal("second", world.Facts(session).OfType<TurnEnded>().First().Last.Trim());   // a call between two messages ends the first

        await world.SessionManager.SayAsync(session, "stub:say " + new string('y', 5_000), Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<TurnEnded>().Count() == 3, "the long message's turn");
        var turn = world.Facts(session).OfType<TurnEnded>().Last();
        Assert.Equal((4_000, 5_000), (turn.Last.Length, File.ReadAllText(turn.Rest!).Length));
        var output = await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "output" && r.Title.Authored?.Length > 4_000);
        Assert.Equal((new string('y', 4_000) + "…", true), (output.Title.Authored, Brief.Of(SessionState.Of(world.Facts(session).Select(f => (world.Clock.Now, f))), World.Told, 100_000).Contains(turn.Rest!)));   // no row names the file

        await world.SessionManager.SayAsync(session, "stub:quiet", Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<TurnEnded>().Count() == 4, "a turn that says nothing");
        Assert.Equal("", world.Facts(session).OfType<TurnEnded>().Last().Last);   // never the last message of the turn before
    }

    [Fact]
    public void Each_trigger_comes_to_one_decision_a_pure_function_of_the_facts()
    {
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start");
        SessionFact[] ended() => [new TurnEnded(1, "")];

        Assert.IsType<Decision.Hold>(Decider.Decide(Of(open, new Closed("tip")), Trigger.TurnEnded));
        Assert.IsType<Decision.Hold>(Decider.Decide(Of(open, new Stopped("why")), Trigger.WordKept));
        Assert.IsType<Decision.Wait>(Decider.Decide(Of(open, new Said(1, "w", Level.Ordinary, "root", null)), Trigger.WordKept));   // a turn runs
        Assert.IsType<Decision.Resume>(Decider.Decide(Of([open, .. ended(), new Said(1, "w", Level.Ordinary, "root", null)]), Trigger.WordKept));
        Assert.IsType<Decision.Interrupt>(Decider.Decide(Of(open, new Said(1, "w", Level.Now, "root", null)), Trigger.WordKept));
        Assert.IsType<Decision.Resume>(Decider.Decide(Of([open, new Said(1, "w", Level.Ordinary, "root", null), .. ended()]), Trigger.TurnEnded));   // words go before a nudge
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, .. ended(), new Submitted("c")]), Trigger.TurnEnded));   // a commit: the landing no longer waits on the build
        Assert.IsType<Decision.Nudge>(Decider.Decide(Of([open, .. ended()]), Trigger.TurnEnded));
        Assert.Equal(new Decision.Ask(), Decider.Decide(Of([open, .. ended(), .. ended()]), Trigger.TurnEnded));
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, .. ended(), .. ended(), new Requested("stall"), .. ended()]), Trigger.TurnEnded));   // asked once for the streak
        SessionFact[] red(string about) => [new Said(1, "red", Level.Ordinary, "delivery", "red:1", Commit: about), new Sending(1), new Delivered(1), .. ended()];
        Assert.IsType<Decision.Nudge>(Decider.Decide(Of([open, new Submitted("c1"), .. red("c1")]), Trigger.TurnEnded));   // a red said: the landing waits on the build again
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, new Submitted("c1"), new Submitted("c2"), .. red("c1")]), Trigger.TurnEnded));   // a stale red marks nothing of the next candidate
    }

    [Fact]
    public void A_word_has_two_receipts_a_sending_without_delivered_is_uncertain_shown_and_never_said_again_unasked()
    {
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start");
        var said = new Said(1, "w", Level.Ordinary, "root", null);

        var sent = Of(open, new TurnEnded(1, ""), said, new Sending(1));   // the process ended between Sending and Delivered
        Assert.Empty(sent.Pending);
        Assert.Single(sent.Uncertain);
        Assert.IsNotType<Decision.Resume>(Decider.Decide(sent with { Running = false }, Trigger.TurnEnded));   // the uncertain word is not among what goes
        var row = SessionRows.Describe("q", "T", sent with { Running = false }).First();
        Assert.Equal((RowState.NeedsYou, "lines.waits.uncertain"), (row.State, row.WaitsOn!.Words!.Key));
        Assert.Equal("q", row.Subject);   // the key a landing and a question about the session name, so the window joins them by it

        Assert.Single(Of(open, said, new Sending(1), new Unsent(1)).Pending);   // saying it failed: held for the next turn's end
        Assert.Empty(Of(open, said, new Sending(1), new Delivered(1)).Uncertain);

        var (live, over) = (SessionRows.Describe("q", "T", Of()).First(), SessionRows.Describe("q", "T", Of(new Stopped("done with it"))).First());   // a live session states the form it takes words in
        Assert.Equal(("say", "words", true, false), (live.Form!.Send.Verb, live.Form.Field, live.Offers("say") && live.Offers("stop"), live.Acts.Any(a => a.Verb == "say")));   // the send is the form's, the window draws the other acts where it likes
        Assert.Equal((null, false), (over.Form, over.Offers("say")));
    }

    [Fact]
    public void What_is_told_at_one_turn_and_in_a_first_prompt_never_passes_the_limit_and_a_brief_is_bounded_by_weight_cutting_the_oldest_turns_first_and_saying_so()
    {
        WordView Word(int id, int length) => new(id, new string('w', length), Level.Ordinary, "root", null, Phase.Held);
        var spilled = new List<string>();
        var (text, told) = Brief.Told([Word(1, 20_000), Word(2, 20_000), Word(3, 10)], 28_000, whole => { spilled.Add(whole); return "word.txt"; }, by => by);
        Assert.StartsWith("root says: w", Brief.Told([Word(1, 5)], 28_000, _ => "", by => by).Text);   // every speaker is tagged alike; Daoris's own notes are not
        Assert.Equal("go on", Brief.Told([new WordView(1, "go on", Level.Ordinary, "lines", null, Phase.Held)], 28_000, _ => "", by => by).Text);
        Assert.Equal([1], told);   // the rest stay held for the next turn's end
        Assert.True(text.Length < Brief.FileAbove);
        var (alone, one) = Brief.Told([Word(1, 100_000)], 28_000, whole => { spilled.Add(whole); return "word.txt"; }, by => by);
        Assert.Equal([1], one);
        Assert.True(alone.Length < Brief.FileAbove);
        Assert.Contains("word.txt", alone);
        Assert.Equal(100_000 + "root says: ".Length, Assert.Single(spilled).Length);

        var words = new SessionWords(new string('t', 5_000), new string('b', 100_000), new string('a', 100_000));
        var started = new Started("r", "base", "c", "p", "stub", "main");
        var state = SessionState.Of([(DateTimeOffset.UnixEpoch, (SessionFact)started)]);
        var prompt = Brief.Prompt(Brief.Standing("q", words.Title), Brief.Of(state, words, 40_000), _ => "brief.md");
        Assert.True(prompt.Length < Brief.PromptLimit);
        Assert.Contains("characters left out", Brief.Of(state, words, 40_000));

        state = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new TurnEnded(1, "OLDEST " + new string('x', 200)), new TurnEnded(1, "MIDDLE " + new string('x', 200)), new TurnEnded(1, "NEWEST " + new string('x', 200)));
        var whole = Brief.Of(state, World.Told, 100_000);
        Assert.StartsWith("This brief is not your memory", whole);
        Assert.Contains("The ask, as written:\nA\n", whole);
        Assert.DoesNotContain("left out", whole);
        var bound = Brief.Weight(whole) - 100;
        var cut = Brief.Of(state, World.Told, bound);
        Assert.True(Brief.Weight(cut) <= bound);
        Assert.DoesNotContain("OLDEST", cut);
        Assert.Contains("NEWEST", cut);
        Assert.Contains("1 earlier turn was left out", cut);

        Assert.Equal(4 * 3 + 1, Brief.Weight("道衍の한a"));   // a Han, kana or Hangul character weighs 3
        var long_ = Brief.Prompt("standing", new string('x', Brief.FileAbove), brief => "brief.md");
        Assert.Contains("brief.md", long_);
        Assert.True(long_.Length < Brief.PromptLimit);
    }

    [Fact]
    public void Every_catalogue_key_the_unit_emits_is_in_both_languages()
    {
        var assembly = typeof(SessionManager).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(SessionManager).Assembly.GetType("Daoris.Sessions.SessionManagerWords")!.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, catalogue.Keys.Order());
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
            Assert.False(string.IsNullOrWhiteSpace(texts["en"]), key);
        }
    }
}
