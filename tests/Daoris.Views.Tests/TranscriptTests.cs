using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

/// <summary>What a person reads: the words on the spine, the work beside them, one line that closes each turn.</summary>
public sealed class TranscriptTests
{
    const string Place = "session/s";
    readonly FakeClock clock = new();
    readonly ViewService views;
    readonly Action<Message> fold;
    int entries, calls, turn;

    public TranscriptTests()
    {
        (views, fold) = SnapshotTests.Watch(clock);
        Send(new Requested("s", "builder", new(), "/work", "Fix the parser", null));
        Say(Entry.Brief, "Fix the parser");
        Send(new Became("s", SessionState.Starting));
        Send(new Opened("s", 1, "builder", new(), null, 7));
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Start(input: 1);
    }

    void Send(SessionFact fact)
    {
        clock.Now = clock.Now.AddSeconds(1);
        fold(fact.ToMessage());
    }

    int Say(string kind, string text, int? offered = null)
    {
        Send(new Entered("s", new(++entries, kind, text, From: kind == Entry.Message ? RuntimeProtocol.Person : null), offered));
        return entries;
    }

    void Start(int input)
    {
        Send(new TurnStarted("s", 1, ++turn, input));
        Send(new Became("s", SessionState.Working));
    }

    void End(string reason = "yielded")
    {
        Send(new TurnEnded("s", 1, turn, new(turn, "p", null, "oak", "high"), reason));
        Send(new Became("s", SessionState.WaitingOnPerson));
    }

    ActId Begin(ActAbout about, string input = "{}", params FileLocation[] files)
    {
        var act = new ActId(1, turn, $"{++calls}");
        Send(new ActIntended("s", act, ActClass.Other, null, input, Catch.Seen) { About = about, Files = files });
        return act;
    }

    void Finish(ActId act, string output = "", ActEnd end = ActEnd.Done) =>
        Send(new ActEnded("s", act, end, new(++entries, Entry.ActResult, output)));

    void Act(Deed does, string subject)
    {
        FileLocation[] files = does is Deed.Read or Deed.Edit ? [new(subject) { Patch = does == Deed.Edit ? "-old\n+new" : null }] : [];
        Finish(Begin(new(does, files.Length == 0 ? subject : null), files: files));
    }

    IReadOnlyList<Row> Rows(OpenRequest? request = null) => views.Open(request ?? new(Place)).Rows;

    // The lines of the conversation in the order the page shows them.
    static Row[] Lines(IReadOnlyList<Row> rows)
    {
        var byId = rows.ToDictionary(r => r.Id);
        return [.. rows.Single(r => r.Kind == "page").Children.Select(id => byId[id])];
    }

    // What a closed group still shows, by its file or command.
    static string[] Standing(IReadOnlyList<Row> rows, Row work) =>
        [.. work.Children.Select(id => rows.Single(r => r.Id == id)).Where(r => !r.Folded).Select(r => r.Did?.Path ?? r.Did?.Code ?? r.Text ?? "")];

    PressReply Inspect(string mode, string path) => views.Inspect(Place, new(path, Mode: mode))!.Reply!;

    [Fact]
    public void A_turn_with_hundreds_of_acts_still_opens_on_its_request_and_its_answer()
    {
        for (var i = 0; i < 300; i++) Act(Deed.Read, $"src/{i}.cs");
        Say(Entry.Said, "Fixed");
        End();
        var rows = Rows();
        Assert.Equal(["Fix the parser", "Fixed"], Lines(rows).Where(r => r.Kind == "entry").Select(r => r.Text));
        Assert.DoesNotContain(rows, r => r.Kind == "earlier");
        Assert.Equal(300, rows.Count(r => r.Kind == "act"));
    }

    [Fact]
    public void An_act_reads_as_one_light_line_and_opens_to_its_whole_input_and_result()
    {
        var input = JsonSerializer.Serialize(new { command = new string('x', 9000) });
        var output = string.Join('\n', Enumerable.Range(0, 900).Select(i => $"step {i}")) + "\nerror: no such rule\n";
        Finish(Begin(new(Deed.Run, "dotnet test\n  --no-build") { Note = "Run the tests" }, input), output, ActEnd.Failed);
        var line = Rows().Single(r => r.Kind == "act");
        Assert.Equal(("act.run", "Run the tests", "dotnet test --no-build", "status.failed", "error: no such rule"),
            (line.Words.Key, line.Text, line.Did!.Code, line.State?.Key, line.Did.Excerpt));
        Assert.InRange(JsonSerializer.Serialize(line, Messages.Json).Length, 1, 1500);
        var detail = Inspect("act", line.Id).Act!;
        Assert.Equal((input, output), (detail.Input, detail.Output));
        Assert.Equal("inspect.missing", Inspect("act", "session/other/act/1/1/1").Refusal?.Words.Key);
    }

    [Fact]
    public void A_change_shows_its_size_on_the_line_and_its_patch_when_opened()
    {
        FileLocation file = new("src/a.cs", 4) { Patch = "@@ -1,2 +1,3 @@\n kept\n-old\n+new\n+more" };
        Finish(Begin(new(Deed.Edit), files: [file, new("src/b.cs") { Patch = "+b" }]));
        var line = Rows().Single(r => r.Kind == "act");
        Assert.Equal(("src/a.cs", 4, 2, new Delta(3, 1)), (line.Did!.Path, line.Did.Line, line.Did.Files, line.Delta));
        Assert.Equal([file.Patch, "+b"], Inspect("act", line.Id).Act!.Files.Select(f => f.Patch));
    }

    [Fact]
    public void A_door_reads_by_its_own_name_and_the_words_it_was_given()
    {
        var act = new ActId(1, turn, "helper");
        Send(new ActIntended("s", act, ActClass.Door, Session.HelperStart, """{"brief":"Check the grammar","model":"oak"}""", Catch.Decided));
        Send(new Requested("child", "reader", new(), "/work", "Check the grammar", null, new("s", act)));
        var line = Rows().Single(r => r.Kind == "act");
        Assert.Equal(("door.helper", "Check the grammar", "child"), (line.Words.Key, line.Text, line.Did!.Child));
        // The helper is still at work. Its line runs until the answer comes back.
        Assert.Null(line.Ended);
        Send(new ActEnded("s", act, ActEnd.Done, new(++entries, Entry.Answer, "passed", Act: act)));
        Assert.NotNull(Rows().Single(r => r.Kind == "act").Ended);
    }

    [Fact]
    public void Work_between_words_is_one_counted_line_where_changes_and_whatever_is_running_stand()
    {
        Act(Deed.Read, "a.cs");
        var rows = Rows();
        var work = Lines(rows).Single(r => r.Kind == "work");
        Assert.Null(work.Counts);
        Assert.Equal(["a.cs"], Standing(rows, work));

        Act(Deed.Read, "b.cs");
        Act(Deed.Read, "a.cs");
        Act(Deed.Edit, "c.cs");
        var slow = Begin(new(Deed.Run, "slow"));
        Act(Deed.Search, "rule");
        rows = Rows();
        Assert.Equal(work.Id, Lines(rows).Single(r => r.Kind == "work").Id);
        work = Lines(rows).Single(r => r.Kind == "work");
        // The change, the command still running and the latest act stand. Two files were read, one of them twice.
        Assert.Equal(["c.cs", "slow", "rule"], Standing(rows, work));
        Assert.Equal(("did.read", "2"), (Assert.Single(work.Counts!).Key, work.Counts![0].Args!["number"]));

        Finish(slow, "exit 1", ActEnd.Failed);
        Say(Entry.Said, "Found it");
        rows = Rows();
        work = Lines(rows).Single(r => r.Kind == "work");
        Assert.Equal(["c.cs"], Standing(rows, work));
        Assert.Equal(["did.read", "did.searched.one", "did.ran.one"], work.Counts!.Select(c => c.Key));
        Assert.Equal("did.failed.one", work.Trouble?.Key);

        // Words end a stretch of work. What comes after them is another line.
        Act(Deed.Read, "d.cs");
        Assert.Equal(["entry", "work", "entry", "work", "turn"], Lines(Rows()).Select(r => r.Kind));
    }

    [Fact]
    public void A_long_rewrite_stands_by_its_latest_changes_and_counts_them_all()
    {
        for (var i = 0; i < 40; i++) Act(Deed.Edit, $"{i}.cs");
        Say(Entry.Said, "Done");
        var rows = Rows();
        var work = Lines(rows).Single(r => r.Kind == "work");
        var standing = Standing(rows, work);
        Assert.InRange(standing.Length, 1, 10);
        Assert.Equal("39.cs", standing[^1]);
        Assert.Equal(("did.changed", "40", new Delta(40, 40)), (Assert.Single(work.Counts!).Key, work.Counts![0].Args!["number"], work.Delta));
    }

    [Fact]
    public void The_live_line_stays_below_the_work_and_closes_the_turn_in_the_same_place()
    {
        Say(Entry.Said, "Looking");
        var live = Lines(Rows())[^1];
        Assert.Equal(("turn", null), (live.Kind, live.Ended));
        Act(Deed.Read, "a.cs");
        Assert.Equal(live.Id, Lines(Rows())[^1].Id);
        End();
        var closed = Lines(Rows())[^1];
        Assert.Equal((live.Id, live.Since, "status.yielded"), (closed.Id, closed.Since, closed.State?.Key));
        Assert.True(closed.Ended > closed.Since);

        // The next turn has its own line from the moment it is asked for, under the message it will take.
        var next = Say(Entry.Message, "And the lexer");
        Send(new Became("s", SessionState.Starting));
        Assert.Equal(["And the lexer", null], Lines(Rows())[^2..].Select(r => r.Text));
        var waiting = Lines(Rows())[^1];
        Assert.NotEqual(live.Id, waiting.Id);
        Start(next);
        Assert.Equal(waiting.Id, Lines(Rows())[^1].Id);
        // Opening is not part of the turn's own time.
        Assert.True(Lines(Rows())[^1].Since > waiting.Since);
    }

    [Fact]
    public void A_message_waits_below_the_live_line_and_reads_where_the_agent_took_it()
    {
        Act(Deed.Read, "a.cs");
        var steer = Say(Entry.Message, "Use the new rules", offered: turn);
        Act(Deed.Read, "b.cs");
        Assert.Equal(["turn", "entry"], Lines(Rows())[^2..].Select(r => r.Kind));
        Send(new Taken("s", steer));
        Act(Deed.Read, "c.cs");
        var lines = Lines(Rows());
        Assert.Equal(["entry", "work", "entry", "work", "turn"], lines.Select(r => r.Kind));
        Assert.Equal("Use the new rules", lines[2].Text);
        Assert.Equal(2, lines[1].Children.Count);

        var queued = Say(Entry.Message, "Then stop");
        End();
        Assert.Equal(["turn", "entry"], Lines(Rows())[^2..].Select(r => r.Kind));
        Start(queued);
        Assert.Equal(["Then stop", null], Lines(Rows())[^2..].Select(r => r.Text));
    }

    [Fact]
    public void How_a_turn_was_launched_measured_and_instructed_opens_under_its_line()
    {
        Say(Entry.Instructions, "Be careful");
        Send(new AccountUsed("s", 1, "day", new("ok")));
        End();
        Send(new RunClosed("s", 1, "parked", RunCause.Runtime));
        var rows = Rows();
        var line = Lines(rows).Single(r => r.Kind == "turn");
        Assert.Equal(["attempt", "entry", "limit", "run"], line.Children.Select(id => rows.Single(r => r.Id == id).Kind).Order());
        Assert.Equal(["entry", "turn"], Lines(rows).Select(r => r.Kind));
    }

    [Fact]
    public void A_process_that_dies_under_a_turn_is_told_and_one_lost_at_rest_is_not()
    {
        Send(new TurnEnded("s", 1, turn, null, "cut"));
        Send(new RunClosed("s", 1, "exit", RunCause.Death) { Exit = 3 });
        var rows = Rows();
        Assert.Equal(["entry", "turn", "run"], Lines(rows).Select(r => r.Kind));
        Assert.DoesNotContain(rows.Single(r => r.Kind == "turn").Children, id => id == Lines(rows)[^1].Id);

        Send(new RunOpened("s", 2, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Start(Say(Entry.Continue, "continue"));
        End();
        Send(new RunClosed("s", 2, "lost", RunCause.Lost));
        Assert.Equal("turn", Lines(Rows())[^1].Kind);
    }

    [Fact]
    public void A_finished_text_names_the_draft_it_took_over_from()
    {
        Send(new Streamed("s", "Fou"));
        var draft = Rows().Single(r => r.Kind == "stream");
        Say(Entry.Said, "Found");
        var text = Rows().Single(r => r.Text == "Found");
        Assert.Equal((draft.Id, draft.Since, Voice.Agent), (text.Was, text.Since, text.Voice));
        Assert.Equal(Voice.Person, Rows().First(r => r.Kind == "entry").Voice);
        // The words travel once.
        var wire = JsonSerializer.Serialize(text, Messages.Json);
        Assert.Equal(wire.IndexOf("Found", StringComparison.Ordinal), wire.LastIndexOf("Found", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_line_keeps_the_name_of_whoever_said_it_when_the_work_changes_hands()
    {
        Say(Entry.Said, "Looking");
        Assert.Equal("p", Rows().Single(r => r.Text == "Looking").Who);
        // The report names what ran. It belongs to everything that voice already said.
        End();
        Assert.Equal("p · oak", Rows().Single(r => r.Text == "Looking").Who);
        Send(new Moved("s", new("p", "oak"), new("q", "elm"), LimitStep.Agent, false, []) { ByPerson = true });
        Start(Say(Entry.Message, "Go on"));
        Act(Deed.Read, "a.cs");
        Say(Entry.Said, "Taken over");
        var lines = Lines(Rows());
        Assert.Equal(("p · oak", "q · elm", "q · elm"), (lines.Single(r => r.Text == "Looking").Who,
            lines.Single(r => r.Kind == "work").Who, lines.Single(r => r.Text == "Taken over").Who));
        Assert.Null(lines.Single(r => r.Text == "Go on").Who);
    }

    [Fact]
    public void Find_reaches_the_whole_session_and_says_whether_the_words_are_on_the_line_or_inside_it()
    {
        Finish(Begin(new(Deed.Run, "make")), "the Lexer failed at rule 7");
        Say(Entry.Said, "I will fix the lexer next.");
        for (var i = 0; i < 60; i++) Say(Entry.Said, $"filler {i}");
        Assert.DoesNotContain(Rows(new(Place, Tail: 5)), r => r.Kind == "work");
        var found = Inspect("find", "lexer").Found!;
        Assert.Equal(2, found.Total);
        Assert.Equal([("the ", "Lexer", true), ("I will fix the ", "lexer", false)], found.Places.Select(p => (p.Before, p.Match, p.Inside)));
        Assert.Contains(Rows(new(Place, Tail: 5, Anchor: found.Places[0].Row)), r => r.Id == found.Places[0].Row);
        Assert.Equal(0, Inspect("find", "nowhere").Found!.Total);
    }

    [Fact]
    public void Finding_nothing_in_particular_lists_what_the_person_asked()
    {
        Say(Entry.Said, "Fixed");
        End();
        Start(Say(Entry.Message, "Now the lexer"));
        Rows();
        Assert.Equal(["Fix the parser", "Now the lexer"], Inspect("find", " ").Found!.Places.Select(p => p.After));
        for (var i = 0; i < 9; i++) Say(Entry.Said, $"step {i}");
        // A tail that starts inside a turn still says what that turn was asked.
        Assert.Equal("Now the lexer", Rows(new(Place, Tail: 3)).Single(r => r.Kind == "earlier").Text);
    }

    [Fact]
    public void What_came_since_the_last_visit_is_marked_and_the_mark_holds_while_it_is_read()
    {
        Say(Entry.Said, "Fixed");
        End();
        var seen = Rows().Single(r => r.Id == Place);
        fold(views.Navigation(new(Place, seen.Navigation!.Position, "seen", null, "a"))!);
        Assert.DoesNotContain(Rows(), r => r.Kind == "new");
        views.Open(new("home"));
        Start(Say(Entry.Message, "Now the lexer"));
        Say(Entry.Said, "Lexer fixed");
        End();
        var kinds = Lines(Rows()).Select(r => r.Kind).ToList();
        Assert.Equal(["entry", "entry", "turn", "entry", "new", "entry", "turn"], kinds);
        fold(views.Navigation(new(Place, Rows().Single(r => r.Id == Place).Navigation!.Position, "seen", null, "b"))!);
        Assert.Equal(kinds, Lines(Rows()).Select(r => r.Kind));
        views.Open(new("home"));
        Assert.DoesNotContain(Rows(), r => r.Kind == "new");
    }
}
