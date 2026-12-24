using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class StreamTests
{
    readonly FakeClock clock = new();
    readonly ViewService views;
    readonly Action<Message> fold;

    readonly SnapshotMsg before;

    public StreamTests()
    {
        (views, fold) = SnapshotTests.Watch(clock);
        Send(new Requested("s", "builder", new(), "work", "brief", null));
        Send(new Entered("s", new(1, Entry.Brief, "brief")));
        before = views.Open(new("session/s"));
    }

    void Send(SessionFact fact) => fold(fact.ToMessage());

    [Fact]
    public void A_queued_header_tracks_the_live_measure_even_when_no_new_fact_arrives()
    {
        views.Room("s", new("memory", 3L << 20, 5L << 20, "12"));
        var waiting = Change(new Became("s", SessionState.Queued)).Upsert.Single(r => r.Kind == "session");
        Assert.Equal("views.room.memory", waiting.Detail?.Key);
        Assert.Equal("12", waiting.Detail?.Args!["behind"]);
        Assert.Equal("3", waiting.Detail?.Args!["available"]);
        views.Room("s", new("processors", 0.5, 1, "9"));
        var changed = Assert.Single(views.Paint()!.Upsert);
        Assert.True(changed.Version > waiting.Version);
        Assert.Equal("views.room.processors", changed.Detail?.Key);
        Assert.Equal("9", changed.Detail?.Args!["behind"]);
        var started = Change(new Became("s", SessionState.Starting)).Upsert.Single(r => r.Kind == "session");
        Assert.True(started.Version > changed.Version);
        Assert.Equal("views.state.Starting", started.Detail?.Key);
    }

    ChangeMsg Change(SessionFact fact)
    {
        Send(fact);
        return Assert.IsType<ChangeMsg>(views.Paint());
    }

    [Fact]
    public void Only_the_person_gets_the_persons_label_in_context()
    {
        var entry = new ContextEntry(2, Entry.Message, "hello", 2, null);
        Assert.Throws<System.Text.Json.JsonException>(() => entry.Words);
        Assert.Equal("views.entry.message", (entry with { Author = "person" }).Words.Key);
    }

    [Fact]
    public void A_message_keeps_its_sender_in_the_queue_transcript_and_context()
    {
        fold(new Message(Runtime.Protocol.RuntimeProtocol.Entered, "s")
        {
            Body = """{"session":"s","entry":{"n":2,"kind":"message","text":"hello","from":"service:work"}}""",
        });
        var rows = views.Open(new("session/s")).Rows;
        var entry = rows.Single(r => r.Text == "hello" && r.Kind == "entry");
        var pending = Assert.Single(rows.Single(r => r.Kind == "session").Queue!, input => input.Text == "hello");
        var context = ContextReply.Read("""{"entries":[],"waiting":[{"n":2,"source":"message","author":"service:work","text":"hello"}]}""");
        foreach (var words in new[] { entry.Words, pending.Author, context.Waiting.Single().Words })
        {
            Assert.Equal("views.entry.service", words.Key);
            Assert.Equal("work", words.Args!["name"]);
        }
    }

    [Fact]
    public void A_carried_summary_keeps_the_ranges_it_replaced()
    {
        var context = ContextReply.Read("""
            {"entries":[{"n":9,"source":"summary","text":"Leaves.","standsFor":[{"first":3,"last":4},{"first":7,"last":7}]}],"waiting":[]}
            """);
        var entry = JsonSerializer.SerializeToElement(Assert.Single(context.Entries), Messages.Json);
        Assert.Equal([3, 7], entry.GetProperty("standsFor").EnumerateArray().Select(span => span.GetProperty("first").GetInt32()));
    }

    [Fact]
    public void Context_says_where_each_part_came_from_and_who_was_given_how_much()
    {
        var context = ContextReply.Read("""
            {"fill":40,"limit":100,"window":120,"windowSource":"measured","cast":{"provider":"a"},"ran":{"model":"m","effort":"high"},"live":{"tokens":52,"window":120,"model":"m","categories":[{"name":"Tools","tokens":19,"deferred":true}]},"waiting":[],
             "entries":[{"n":1,"source":"instructions","text":"Water.\n\nFrom earlier work.","own":"Water.","sizeSource":"provider"},{"n":2,"source":"brief","text":"Grow","sizeSource":"provider and estimate"},
              {"n":3,"source":"message","author":"person","text":"Now"},{"n":4,"source":"continue","text":"continue"},
              {"n":5,"source":"continue","handed":true,"text":"continue\n\nLeft: prune"}],
             "runs":[{"session":"s","run":1,"cast":{"provider":"a"},"how":"cold","seeding":"native","window":[{"first":1,"last":3}],"fill":4},
              {"session":"s","run":2,"cast":{"provider":"a"},"expects":{"model":"m[big]","effort":"high"},"how":"warm","seeding":"native","window":[{"first":1,"last":4}],"sent":[{"first":4,"last":4}],"fill":4}],
             "compactions":[{"session":"s","turn":2,"step":"heads","why":{"fill":1,"next":1,"threshold":1},"dropped":[{"first":2,"last":3}]}]}
            """);
        Assert.Equal([ContextPart.Setting, ContextPart.Request, ContextPart.Person, ContextPart.Runtime, ContextPart.Handover],
            context.Entries.Select(e => e.Part));
        Assert.Equal("Water.", context.Entries[0].Own);
        using var wire = JsonDocument.Parse(JsonSerializer.Serialize(context, Messages.Json));
        Assert.Equal(["provider", "provider and estimate", "estimate"], wire.RootElement.GetProperty("entries")
            .EnumerateArray().Take(3).Select(e => e.GetProperty("sizeSource").GetString()));
        Assert.Equal(52, context.Measured);
        Assert.Equal((120, WindowSource.Measured, new Cast("a"), new Tier("m", "high"), new Tier("m[big]", "high")),
            (context.Window, context.WindowSource, context.Cast, context.Ran, context.Expects));
        Assert.Equal(new Report.ContextCategory("Tools", 19, Deferred: true), Assert.Single(context.Categories!.Value));
        Assert.Equal([(true, 3, 3), (false, 4, 1)], context.Runs.Select(r => (r.Whole, r.Entries, r.Sent)));
        Assert.Equal(("context.cut.heads", 2), (context.Cuts[0].Step.Key, context.Cuts[0].Entries));
    }

    [Fact]
    public void Each_agent_of_a_conversation_shows_what_it_had_of_the_setup_its_maker_s_program_already_had()
    {
        Brought notes = new(SetupPart.Mcp, SetupFrom.Personal, "notes", "/home/.claude.json", BroughtState.Failed, "no such program");
        Brought[] brought = [new(SetupPart.Instructions, SetupFrom.Project, "CLAUDE.md", "/work/CLAUDE.md"), notes];
        var opened = new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0) { Brought = [.. brought] };
        // As the runtime tells its context: the record itself, in the words every fact is written in.
        var context = ContextReply.Read($$"""{"entries":[],"waiting":[],"runs":[{{opened.ToMessage().Body}},{"session":"s","run":2,"cast":{"provider":"a"},"how":"cold","seeding":"native","fill":4}]}""");
        Assert.Equal(brought, context.Runs[0].Brought);
        Assert.Empty(context.Runs[1].Brought);
    }

    [Fact]
    public void The_list_distinguishes_a_warm_wait_from_a_parked_one_without_losing_the_turn_or_offers()
    {
        Change(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        var start = Change(new TurnStarted("s", 1, 1, 1));
        Assert.Equal("views.noReport", start.Upsert.Single(r => r.Kind == "turn").Detail?.Key);
        Change(new Entered("s", new(2, Entry.Message, "first", From: RuntimeProtocol.Person), 1));
        Change(new Entered("s", new(3, Entry.Message, "second", From: RuntimeProtocol.Person), 1));
        Change(new Taken("s", 2));
        Change(new TurnEnded("s", 1, 1, null, "cut"));
        var idle = Change(new Became("s", SessionState.WaitingOnPerson));
        var warm = idle.Upsert.Single(r => r.Kind == "session");
        var parked = Change(new RunClosed("s", 1, "parked", RunCause.Runtime));
        var cold = parked.Upsert.Single(r => r.Kind == "session");
        Assert.Equal(warm.Detail, cold.Detail);
        Assert.NotNull(warm.Evidence.Opening);
        Assert.Null(cold.Evidence.Opening);
        var transcript = views.Open(new("session/s")).Rows;
        Assert.Single(transcript, r => r.Evidence.Opening?.Run == 1);
        Assert.Equal(["status.steered", "status.unconfirmed"], transcript.Where(r => r.Evidence.OfferedTo == 1).Select(r => r.State?.Key));
    }

    [Theory]
    [InlineData(Entry.Continue, SessionState.Stopped)]
    [InlineData(Entry.Reset, SessionState.Stopped)]
    [InlineData(Entry.Question, SessionState.WaitingOnPerson)]
    public void Dropping_an_undelivered_input_clears_only_its_queue_mark(string kind, SessionState state)
    {
        var queued = Change(new Entered("s", new(2, kind, "pending"))).Upsert.Single(r => r.Text == "pending");
        Assert.Equal("status.queued", queued.State?.Key);
        var change = Change(new Became("s", state));
        Assert.Null(Assert.Single(change.Upsert, r => r.Id == queued.Id).State);
        Assert.Equal("status.queued", views.Open(new("session/s")).Rows.Single(r => r is { Kind: "entry", Text: "brief" }).State?.Key);
    }

    [Fact]
    public void Completed_text_keeps_its_place_ahead_of_an_intervening_message()
    {
        var stream = Change(new Streamed("s", "draft")).Upsert.Single(r => r.Kind == "stream");
        clock.Now = clock.Now.AddSeconds(1);
        var message = Change(new Entered("s", new(2, Entry.Message, "also", From: RuntimeProtocol.Person)));
        var done = Change(new Entered("s", new(3, Entry.Said, "finished")));
        var text = done.Upsert.Single(r => r.Text == "finished");
        var order = message.Upsert.Single(r => r.Kind == "page").Children;
        Assert.Equal(order.Select(id => id == stream.Id ? text.Id : id), done.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(stream.Since, text.Since);
    }

    [Fact]
    public void A_new_launch_never_inherits_the_previous_runs_exit_wait()
    {
        Change(new RunWaiting("s", 1));
        var opening = Change(new RunOpening("s", 2, 1, "next"));
        Assert.Null(opening.Upsert.Single(r => r.Evidence.Run == 2).Wait);
        Assert.NotNull(views.Open(new("session/s")).Rows.Single(r => r.Evidence.Run == 1).Wait);
        var opened = Change(new RunOpened("s", 2, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Assert.Null(opened.Upsert.Single(r => r.Evidence.Run == 1).Wait);
        Assert.DoesNotContain(views.Open(new("session/s")).Rows, r => r.Wait is not null);
    }

    [Fact]
    public void A_stop_nobody_asked_for_says_what_brings_the_conversation_back_and_only_a_failure_is_marked_as_one()
    {
        var unfit = new Unfit(new("orchard", "m"), Obstacle.Driver, "has no driver here");
        (string?, string?, Signal?, string?) Told(Became fact)
        {
            var row = Change(fact).Upsert.Single(r => r.Kind == "session");
            Assert.Equal(fact.Why, row.Evidence.Why);
            return (row.Detail?.Key, row.Detail?.Args?["provider"], row.Signal, row.Evidence.Reason?.Key);
        }
        Assert.Equal(("views.state.Stopped", null, Signal.Rest, null), Told(new("s", SessionState.Stopped)));
        Assert.Equal(("views.stopped.driver", "orchard", Signal.Rest, "views.needDriver"),
            Told(new("s", SessionState.Stopped, "orchard/m has no driver here") { Unfit = unfit }));
        Assert.Equal(("views.state.Failed", null, Signal.Fail, "views.needDriver"),
            Told(new("s", SessionState.Failed, "orchard/m has no driver here") { Unfit = unfit }));
        Assert.Equal(("views.state.Failed", null, Signal.Fail, null), Told(new("s", SessionState.Failed, "the maker's own words")));
    }

    [Fact]
    public void A_retained_wake_is_evidence_only_while_the_session_is_moving()
    {
        Change(new Waiting("s", "day", null, true, 1, clock.Now));
        foreach (var state in new[] { SessionState.Starting, SessionState.Queued, SessionState.Stopping })
        {
            var header = Change(new Became("s", state)).Upsert.Single(r => r.Kind == "session");
            Assert.NotNull(header.Evidence.Waiting);
            Assert.Null(header.Wait);
            Assert.Null(header.Until);
            Assert.Equal($"views.state.{state}", header.Detail?.Key);
        }
    }

    [Fact]
    public void An_exit_wait_hides_the_limit_timer_until_settlement_and_a_move_clears_it()
    {
        var reset = clock.Now.AddMinutes(10);
        var retry = reset.AddSeconds(5);
        var move = new Moved("s", new("p", Account: "day"), new("p", Account: "night"), LimitStep.Account, false, ["day"]);
        var limit = Change(new Waiting("s", "day", reset, false, 1, retry) { OnReset = move });
        var waiting = limit.Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(move.To, waiting.Evidence.Move?.To);
        Assert.Equal((reset, retry), (waiting.Evidence.Waiting!.Until, waiting.Until));
        var idle = Change(new Became("s", SessionState.WaitingOnPerson)).Upsert.Single(r => r.Kind == "session");
        Assert.Equal(waiting.Wait, idle.Detail);
        var closing = Change(new RunWaiting("s", 1));
        var header = closing.Upsert.Single(r => r.Kind == "session");
        Assert.Equal("state.waiting-for-exit", header.Detail?.Key);
        Assert.Equal(header.Detail, closing.Upsert.Single(r => r.Kind == "run").Wait);
        Assert.Null(header.Until);
        clock.Now = retry;
        var closed = Change(new RunClosed("s", 1, "lost", RunCause.Lost));
        Assert.Equal(retry, closed.Upsert.Single(r => r.Kind == "session").Until);
        var run = closed.Upsert.Single(r => r.Kind == "run");
        Assert.Equal((1, retry, null), (run.Evidence.Run, run.At, run.Wait));
        var moved = Change(move);
        Assert.Null(moved.Upsert.Single(r => r.Kind == "session").Wait);
        Assert.Equal(move.To, moved.Upsert.Single(r => r.Kind == "limit").Evidence.Move!.To);
    }

    [Fact]
    public void A_reply_in_a_conversation_can_be_unread_without_being_a_decision()
    {
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new Entered("s", new(2, Entry.Said, "Guide and checklist are ready.")));
        Send(new TurnEnded("s", 1, 1, null, "yielded"));
        Send(new Became("s", SessionState.WaitingOnPerson));
        var home = views.Open(new("home")).Rows;
        var talk = home.Single(r => r.Id == "session/s");
        Assert.Null(talk.Question);
        Assert.Equal(SessionSection.Earlier, talk.Section);
        Assert.Equal("Guide and checklist are ready.", talk.Latest);
        Assert.True(talk.Navigation!.Unread);
        Assert.Contains("send", talk.Acts);
        Assert.DoesNotContain(talk.Id, home.Single(r => r.Id == "attention").Children);
    }

    [Fact]
    public void A_parked_conversation_still_offers_a_move()
    {
        Send(new RunOpened("s", 1, new("claude", "opus"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        Send(new Became("s", SessionState.WaitingOnPerson));
        var closed = Change(new RunClosed("s", 1, "parked", RunCause.Runtime));
        Assert.Contains(closed.Upsert, row => row.Id == "session/s" && row.Acts.Contains("move"));
    }

    [Fact]
    public void A_move_names_who_initiated_it_and_the_models_that_ran()
    {
        Cast claude = new("claude", "opus"), codex = new("codex", "gpt");
        Send(new RunOpened("s", 1, claude, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        var asked = Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { ByPerson = true }).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal("views.limit.handover", asked.Words.Key);
        Assert.Equal(("views.move.opening", "claude · claude-opus-5-5", "codex · gpt"),
            (asked.Detail?.Key, asked.Detail?.Args?["from"], asked.Detail?.Args?["to"]));
        Send(new RunOpened("s", 2, codex, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 2, 2, 1));
        var ran = Change(new TurnRan("s", 2, 2, new(2, "codex", null, "gpt-5.5", null))).Upsert.Single(r => r.Id == asked.Id);
        Assert.Equal(("views.move.ran", "claude · claude-opus-5-5", "codex · gpt-5.5"),
            (ran.Detail?.Key, ran.Detail?.Args?["from"], ran.Detail?.Args?["to"]));
        var later = Change(new TurnEnded("s", 2, 2, new(2, "codex", null, "gpt-6", null), "yielded"));
        Assert.DoesNotContain(later.Upsert, r => r.Id == asked.Id);

        var limit = Change(new Moved("s", codex, claude, LimitStep.Agent, false, [])).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.limit.move", "views.move.opening"), (limit.Words.Key, limit.Detail?.Key));
        var handed = Change(new Moved("s", codex, claude, LimitStep.Agent, false, []) { ByAgent = true })
            .Upsert.Single(r => r.Kind == "limit");
        Assert.Equal("views.limit.agent", handed.Words.Key);
        var back = Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { Back = "no account" })
            .Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(handed.Id, back.Id);
        Assert.Equal(("views.limit.back", "views.move.back", "no account", "codex · gpt"),
            (back.Words.Key, back.Detail?.Key, back.Detail?.Args?["why"], back.Detail?.Args?["to"]));
    }

    [Fact]
    public void A_change_of_effort_alone_is_told_by_the_effort()
    {
        Cast high = new("claude", "opus", "high", "day"), low = high with { Effort = "low" }, own = high with { Effort = null };
        Send(new RunOpened("s", 1, high, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        var asked = Change(new Moved("s", high, low, LimitStep.Agent, false, []) { ByPerson = true }).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.move.opening", "claude · claude-opus-5-5 · high", "claude · claude-opus-5-5 · low"), Said(asked.Detail));
        Assert.Equal((high, low), (asked.Evidence.Move!.From, asked.Evidence.Move.To));
        Assert.Equal(("views.relay.opening", "claude · claude-opus-5-5 · high", "claude · claude-opus-5-5 · low"),
            Said(Change(new Became("s", SessionState.Starting)).Upsert.Single(r => r.Kind == "session").Detail));
        Send(new RunOpened("s", 2, low, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 2, 2, 1));
        var ran = Change(new TurnEnded("s", 2, 2, new(2, "claude", null, "claude-opus-5-5", "low"), "yielded")).Upsert.Single(r => r.Id == asked.Id);
        Assert.Equal(("views.move.ran", "claude · claude-opus-5-5 · high", "claude · claude-opus-5-5 · low"), Said(ran.Detail));
        // A model left to its own effort has none to name.
        var free = Change(new Moved("s", low, own, LimitStep.Agent, false, []) { ByPerson = true }).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.move.opening", "claude · claude-opus-5-5 · low", "claude · claude-opus-5-5"), Said(free.Detail));
        var back = Change(new Moved("s", own, low, LimitStep.Agent, false, []) { Back = "no account" }).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.move.back", "claude · claude-opus-5-5", "claude · claude-opus-5-5 · low"), Said(back.Detail));
    }

    [Fact]
    public void An_effort_the_run_took_in_place_is_told_at_once_and_nobody_is_waited_for()
    {
        Cast high = new("claude", "opus", "high", "day"), low = high with { Effort = "low" };
        Send(new RunOpened("s", 1, high, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        var rested = Change(new Became("s", SessionState.WaitingOnPerson)).Upsert.Single(r => r.Kind == "session");

        var rows = Change(new Moved("s", high, low, LimitStep.Agent, true, []) { ByPerson = true, InPlace = true }).Upsert;

        var told = rows.Single(r => r.Kind == "limit");
        Assert.Equal(("views.move.ran", "claude · claude-opus-5-5 · high", "claude · claude-opus-5-5 · low"), Said(told.Detail));
        Assert.Equal(told.Detail, Assert.Single(rows.Single(r => r.Id == "place/session/s").Relays!).Detail);
        var talk = rows.Single(r => r.Kind == "session");
        Assert.Equal((rested.Detail?.Key, low, low), (talk.Detail?.Key, talk.Evidence.Resolved, talk.Evidence.Opening?.Cast));
        // The page reads the choice of an account from the run also after its program is gone.
        var run = rows.Single(r => r.Kind == "run").Evidence.Opening!;
        Assert.Equal((low, true), (run.Cast, run.Pinned));
        Assert.Equal("views.state.Working", Change(new Became("s", SessionState.Working)).Upsert.Single(r => r.Kind == "session").Detail?.Key);

        // It did take over, so going back is a line of its own.
        var back = Change(new Moved("s", low, high, LimitStep.Agent, true, []) { Back = "too much" }).Upsert.Single(r => r.Kind == "limit");
        Assert.NotEqual(told.Id, back.Id);
        Assert.Equal(("views.move.back", "claude · claude-opus-5-5 · low", "claude · claude-opus-5-5 · high"), Said(back.Detail));
    }

    [Fact]
    public void One_that_failed_after_its_effort_was_changed_in_place_gives_the_work_back_to_the_model_before_it()
    {
        Cast claude = new("claude", "opus"), codex = new("codex", "gpt"), low = codex with { Effort = "low" };
        Send(new RunOpened("s", 1, claude, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", null), "yielded"));
        var asked = Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { ByPerson = true }).Upsert.Single(r => r.Kind == "limit");
        Send(new RunOpened("s", 2, codex, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new Moved("s", codex, low, LimitStep.Agent, false, []) { ByPerson = true, InPlace = true });
        // The model named is still the one whose first turn everybody waits for.
        var ran = Change(new TurnRan("s", 2, 2, new(2, "codex", null, "gpt-5-codex", "low"))).Upsert.Single(r => r.Id == asked.Id);
        Assert.Equal(("views.move.ran", "claude · claude-opus-5-5", "codex · gpt-5-codex"), Said(ran.Detail));

        var back = Change(new Moved("s", low, claude, LimitStep.Agent, false, []) { Back = "no access" }).Upsert.Single(r => r.Kind == "limit");

        Assert.Equal(("views.move.back", "codex · gpt-5-codex", "claude · claude-opus-5-5"), Said(back.Detail));
    }

    static (string?, string?, string?) Said(Words? words) => (words?.Key, words?.Args?["from"], words?.Args?["to"]);

    [Fact]
    public void A_stopped_conversation_offers_a_move_beside_its_resume()
    {
        Send(new RunOpened("s", 1, new("orchard", "m"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, null, "yielded"));
        Send(new RunClosed("s", 1, "parked", RunCause.Runtime));
        var row = Change(new Became("s", SessionState.Stopped, "orchard has no driver here")).Upsert.Single(r => r.Kind == "session");
        Assert.Equal(["resume", "move", "split"], row.Acts);
    }

    [Fact]
    public void While_a_move_opens_the_conversation_says_whom_it_waits_for()
    {
        Cast claude = new("claude", "opus"), codex = new("codex", "gpt");
        Send(new RunOpened("s", 1, claude, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        Row Talk(SessionFact fact) => Change(fact).Upsert.Single(r => r.Kind == "session");
        Send(new Moved("s", claude, codex, LimitStep.Agent, false, []) { ByPerson = true });
        // The next model is asked. It is not at work yet.
        var asked = Talk(new Became("s", SessionState.Starting));
        Assert.Equal(("views.relay.opening", "codex · gpt"), (asked.Detail?.Key, asked.Detail?.Args?["to"]));
        var back = Talk(new Moved("s", codex, claude, LimitStep.Agent, false, []) { Back = "no account" });
        Assert.Equal(("views.relay.returning", "codex · gpt", "claude · claude-opus-5-5"), (back.Detail?.Key, back.Detail?.Args?["from"], back.Detail?.Args?["to"]));
        Assert.Equal("views.state.Working", Talk(new Became("s", SessionState.Working)).Detail?.Key);
        // Once it has worked again, a later start waits for nobody in particular.
        Send(new TurnRan("s", 2, 2, new(2, "claude", null, "claude-opus-5-5", null)));
        Assert.Equal("views.state.Starting", Talk(new Became("s", SessionState.Starting)).Detail?.Key);
    }

    [Fact]
    public void A_page_lists_every_move_even_where_it_has_not_read_back_to_its_line()
    {
        Cast claude = new("claude", "opus"), codex = new("codex", "gpt");
        Row Page(IEnumerable<Row> rows) => rows.Single(r => r.Id == "place/session/s");
        Assert.Null(Page(before.Rows).Relays);
        Send(new RunOpened("s", 1, claude, null, Opening.Cold, Seeding.Native, [], 100, 0));
        var asked = Assert.Single(Page(Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { Failed = "overloaded" }).Upsert).Relays!);
        Assert.Equal(("views.limit.failed", "views.move.opening", "overloaded"), (asked.Words.Key, asked.Detail.Key, asked.Failed));
        // One that came back is the same move, told as it ended.
        var back = Assert.Single(Page(Change(new Moved("s", codex, claude, LimitStep.Agent, false, []) { Back = "no account" }).Upsert).Relays!);
        Assert.Equal((asked.Line, "views.move.back", "codex · gpt", "claude · opus"), (back.Line, back.Detail.Key, back.Detail.Args!["from"], back.Detail.Args["to"]));
        Send(new Moved("s", claude, codex, LimitStep.Agent, false, []) { ByPerson = true });
        for (var n = 2; n < 6; n++) Send(new Entered("s", new(n, Entry.Said, $"line {n}")));
        var page = views.Open(new("session/s", Tail: 2)).Rows;
        Assert.DoesNotContain(page, r => r.Kind == "limit");
        Assert.Equal(["views.limit.back", "views.limit.handover"], Page(page).Relays!.Select(r => r.Words.Key));
        // Nothing new about them leaves the page as it was.
        Assert.DoesNotContain(Change(new Became("s", SessionState.Working)).Upsert, r => r.Id == "place/session/s");
    }

    [Fact]
    public void Routing_a_question_advances_its_act_to_the_sent_record()
    {
        var act = new ActId(1, 1, "ask");
        const string input = """{"role":"reviewer","text":"check","deadline":"2030-01-01T00:00:00Z"}""";
        Send(new ActIntended("s", act, ActClass.Door, Session.Ask, input, Catch.Decided));
        var ended = Change(new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "queued"), Question: 42));
        var prior = Assert.Single(ended.Upsert, r => r.Kind == "act");
        var routed = Change(new QuestionSent("s", 42, "question/42"));
        var row = Assert.Single(routed.Upsert, r => r.Id == prior.Id);
        Assert.True(row.Version > prior.Version);
        var header = routed.Upsert.Single(r => r.Kind == "session");
        Assert.Equal((header.Version, header.Evidence.Seq), (row.Version, row.Evidence.Seq));
        Assert.Equal((prior.Words, prior.Text, prior.Did), (row.Words, row.Text, row.Did));
    }

    [Fact]
    public void Advice_returned_between_turns_is_the_agents_next_input_and_does_not_call_the_person_back()
    {
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        var act = new ActId(1, 1, "call");
        Send(new ActIntended("s", act, ActClass.Door, Session.Ask, """{"role":"guide","text":"Which room?"}""", Catch.Decided));
        Send(new Requested("child", "guide", new(), "work", "Which room?", null, new("s", act)) { Colleague = true });
        Send(new TurnEnded("s", 1, 1, null, "yielded"));
        Send(new Became("s", SessionState.WaitingOnPerson));
        Send(new Closed("child", "West."));
        var back = Change(new ActEnded("s", act, ActEnd.Done, new(2, Entry.Answer, "Answer to child\nWest.", Act: act)));
        var header = back.Upsert.Single(r => r.Id == "session/s");
        Assert.Equal((SessionSection.Active, Signal.Live, "views.state.Working"), (header.Section, header.Signal, header.Detail?.Key));
    }

    [Fact]
    public void A_helper_changes_both_sessions_and_its_answer_keeps_the_start_result_apart_from_a_later_cutoff()
    {
        var act = new ActId(1, 1, "call");
        var intent = new ActIntended("s", act, ActClass.Door, Session.HelperStart, "review", Catch.Decided);
        Change(intent);
        var start = Change(new Requested("child", "reviewer", new(), "work", "review", null, new("s", act)));
        Assert.Equal(2, start.Upsert.Count(r => r.Kind == "session"));
        Assert.Equal("child", start.Upsert.Single(r => r.Kind == "act").Did!.Child);
        Change(new Closed("child", "passed"));
        Change(new ActEnded("s", act, ActEnd.Done, new(3, Entry.Answer, "passed", Act: act)));
        var later = act with { Turn = 2 };
        Change(intent with { Act = later, Door = null, Caught = Catch.Seen, Class = ActClass.Other });
        Change(new CutOff("s", later, new(4, Entry.CutOff, "check")));
        var rows = views.Open(new("session/s")).Rows;
        var acts = rows.Where(r => r.Kind == "act").ToList();
        string? Result(Row line) => views.Inspect("session/s", new(line.Id, Mode: "act"))!.Reply!.Act!.Output;
        Assert.Equal(["child", "check"], acts.Select(Result));
        Assert.Single(rows, r => r.Text == "passed");
        Assert.Equal("views.unknown", acts[1].Detail?.Key);
        Assert.Empty(acts[1].Acts);
    }

    [Fact]
    public void An_act_that_was_never_let_begin_does_not_read_as_one_of_unknown_effect()
    {
        var act = new ActId(1, 1, "call");
        Change(new ActIntended("s", act, ActClass.Door, "plugin.mail.send", "the list", Catch.Decided));
        Change(new CutOff("s", act, new(3, Entry.CutOff, Machine.UnstartedNote)) { Unstarted = true });
        var row = Assert.Single(views.Open(new("session/s")).Rows, r => r.Kind == "act");
        Assert.NotNull(row.Ended);
        Assert.NotEqual("views.unknown", row.Detail?.Key);
        Assert.NotEqual("status.cutoff", row.State?.Key);
    }

    [Fact]
    public void Messages_between_paints_keep_their_individual_versions_and_record_order()
    {
        Send(new Entered("s", new(2, Entry.Message, "two", From: RuntimeProtocol.Person)));
        Send(new Requested("other", "reader", new(), "work", "other", null));
        Send(new Entered("s", new(3, Entry.Message, "three", From: RuntimeProtocol.Person)));
        var change = views.Paint()!;
        var again = views.Open(new(before.Place));
        var entries = before.Rows.Concat(change.Upsert).Where(r => r.Kind == "entry").ToArray();
        Assert.Equal(["brief", "two", "three"], entries.Select(r => r.Text));
        Assert.Equal(entries.Select(r => r.Id), change.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(again.Rows.Where(r => r.Kind == "entry").Select(r => r.Version), entries.Select(r => r.Version));
        Assert.Equal(again.Rows.Single(r => r.Id == "session/other").Version, change.Upsert.Single(r => r.Id == "session/other").Version);
    }
}

public sealed class ReplayTests
{
    [Fact]
    public async Task The_cut_is_exact_and_a_burst_of_fragments_becomes_one_replacement_per_paint()
    {
        var until = Patience.Token;
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var runtime = kernel.Attach(kernel.Members[2]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var views = new ViewService(store.Broadcasts);
        async Task<long> Send(SessionFact fact) => (await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(until)).Seq;
        async Task Receive(long seq)
        {
            var read = await window.ReadAsync(until);
            Assert.Equal(seq, read!.Message.Seq);
            views.Watch.Row(read);
        }

        await Send(new Requested("s", "builder", new(), "work", "brief", null));
        await runtime.SendAdmittedAsync(new("unwatched@1", "s")).WaitAsync(until);
        var through = store.Load().LastPos;
        var cut = await window.DeclareAndJoinAsync("history", views.Watch.Kinds, fromStart: true, until).WaitAsync(until);
        var live = await Send(new Streamed("s", "first"));
        while (await window.ReadThroughAsync("history", cut).WaitAsync(until) is { } rowAtCut) views.Watch.Row(rowAtCut);
        views.Watch.CaughtUp(cut);
        Assert.Equal(through, await views.Ready.WaitAsync(until));
        var opened = views.Open(new("session/s"));
        await Receive(live);
        Assert.DoesNotContain(opened.Rows, r => r.Kind == "stream");
        var first = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal(opened.Seq + 1, first.Seq);
        var row = Assert.Single(first.Upsert, r => r.Kind == "stream");
        Assert.Equal("first", row.Text);
        var parts = Enumerable.Range(1, 100).Select(i => $" {i}").ToArray();
        var expected = new List<long>();
        foreach (var part in parts) expected.Add(await Send(new Streamed("s", part)));
        foreach (var seq in expected) await Receive(seq);
        var burst = Assert.IsType<ChangeMsg>(views.Paint());
        var next = Assert.Single(burst.Upsert, r => r.Id == row.Id);
        Assert.Equal(("first" + string.Concat(parts), expected[^1]), (next.Text, next.Evidence.Seq));
        Assert.True(next.Version > row.Version);
        Assert.DoesNotContain(burst.Upsert, r => r.Kind is "page" or "shell" or "list");
        Assert.Null(views.Paint());

        var complete = await Send(new Entered("s", new(2, Entry.Said, "corrected")));
        await Receive(complete);
        var end = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal((first.Seq + 1, burst.Seq + 1), (burst.Seq, end.Seq));
        Assert.Equal(row.Id, Assert.Single(end.Remove));
        Assert.Single(end.Upsert, r => r.Text == "corrected");
        Assert.Equal("first", row.Text);
    }
}
