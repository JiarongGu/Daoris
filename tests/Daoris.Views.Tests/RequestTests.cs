using System.Text.Json;
using Daoris.Configuration;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.SessionFact;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

/// <summary>A request as the person who asked for it reads it: who has it, whom it was handed to, what was decided and what
/// waits for an answer, without opening one agent's conversation after another.</summary>
public sealed class RequestTests
{
    static readonly Attrs Person = Attrs.None.With("author", RuntimeProtocol.Person).With("seat", "desktop");
    static readonly Cast Tern = new("codex", "tern"), Heron = new("claude", "heron");
    const long Claim = 7;

    static Message Asked(string id = "a", string title = "Tide notice", object[]? materials = null, string? parent = null, string? author = null)
    {
        var opened = Open(id, parent, repository: "", brief: "Write the tide notice.", title: title);
        var body = System.Text.Json.Nodes.JsonNode.Parse(opened.Body)!.AsObject();
        if (materials is not null) body["materials"] = JsonSerializer.SerializeToNode(materials);
        return opened with { Body = body.ToJsonString(), Attrs = author is null ? Person : Attrs.None.With("author", author) };
    }

    // The order Work and the runtime write: the start is requested with its task, the claim follows, then the attempt names its cast.
    static void Start(Action<Message> fold, string session, Cast cast, string task = "a", bool reader = false)
    {
        if (!reader) fold(new("task.staffing@1", task) { Re = Claim });
        fold(new Requested(session, reader ? "reader" : "writer", new(), "/room", "composed", null)
            { Task = task, Lease = "room", ReadOnly = reader }.ToMessage());
        if (!reader) fold(new("task.claimed@1", task) { Body = session });
        fold(new Opened(session, 1, reader ? "reader" : "writer", new(), null, 1) { Resolved = cast }.ToMessage());
        fold(new Became(session, SessionState.Working).ToMessage());
    }

    static void Stops(Action<Message> fold, string session, string text, int entry)
    {
        fold(new Entered(session, new(entry, Entry.Said, text)).ToMessage());
        fold(new Became(session, SessionState.WaitingOnPerson).ToMessage());
    }

    static void HandsBack(Action<Message> fold, string session, string text, string task = "a") =>
        fold(Checking(Claim, id: task, text: text) with { Body = session });

    static Message Read(string session, Cast ran, string verdict, string findings = "", string task = "a") =>
        new(DeliveryProtocol.ReadBack, task)
        {
            Re = Claim,
            Body = JsonSerializer.Serialize(new ReadReport(session, JsonSerializer.Serialize(new { verdict, findings }), null,
                new("settings", false, 1, 1, HandedBack: true, Exit: 0, Provider: ran.Provider, Model: ran.Model, Family: ran.Provider)),
                JsonSerializerOptions.Web),
        };

    static void Settles(Action<Message> fold, string task = "a")
    {
        fold(new("task.returning@1", task) { Body = "done" });
        fold(new("task.returned@1", task));
    }

    static Row Request(ViewService views, string id = "a") => views.Open(new($"task/{id}")).Rows.Single(r => r.Id == $"task/{id}");
    static IReadOnlyList<string> List(ViewService views, string id) =>
        views.Open(new("home")).Rows.SingleOrDefault(r => r.Id == id)?.Children ?? [];

    // The lines of a request in their order, whatever their kind.
    static Row[] Story(ViewService views, string id = "a", int? tail = null)
    {
        var rows = views.Open(new($"task/{id}", tail)).Rows.ToDictionary(r => r.Id);
        return [.. rows[$"place/task/{id}"].Children.Select(child => rows[child])];
    }
    static string Line(Row row) => string.Join(" ", new[]
    {
        row.Step?.Who is { } who ? who.Args?.GetValueOrDefault("name") ?? who.Key : null, row.Words.Key, row.Text,
    }.OfType<string>());

    [Fact]
    public void A_stopped_reader_leaves_no_live_reading_and_a_late_verdict_finishes_the_same_line()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        HandsBack(fold, "42", "Low tide at 05:40.");
        Start(fold, "51", Heron, reader: true);
        fold(new Became("51", SessionState.Stopped).ToMessage());
        var stopped = Story(views)[^1];
        Assert.Equal(("views.story.unread", Signal.Rest), (stopped.Words.Key, stopped.Signal));
        fold(Read("51", Heron, "pass"));
        var line = Assert.Single(Story(views), row => row.Step?.Target == "session/51");
        Assert.Equal((stopped.Id, "views.story.pass", Signal.Ok), (line.Id, line.Words.Key, line.Signal));
    }

    static void Notes(Action<Message> fold, string action, string text = "", string task = "a") =>
        fold(new("task.noted@1", task) { Body = JsonSerializer.Serialize(new { author = "person", text, action = action.Length == 0 ? null : action }) });

    // Which version the request shows, whether it is being read, and why it is not the one to go by.
    static (string? Text, int? Number, bool? Reading, string? Overtaken) Shown(ViewService views, string id = "a") =>
        Request(views, id).Task!.Result is { } r ? (r.Text, r.Number, r.Reading, r.Overtaken?.Key) : default;

    static (string, Signal?) Reading(ViewService views, string session) =>
        Assert.Single(Story(views), row => row.Step?.Target == "session/" + session) is var line ? (line.Words.Key, line.Signal) : default;

    // The incident: the person moved the hour while the third version was read. It stood as the result with nothing said until the fourth came back,
    // and its reader, stopped for the change, was told as one that failed.
    [Fact]
    public void A_version_the_request_has_moved_past_says_so_at_once_and_the_reader_stopped_for_it_has_not_failed()
    {
        const string changed = "views.result.changed", overtaken = "views.story.overtaken";
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        HandsBack(fold, "42", "Low tide at two.");
        Start(fold, "51", Heron, reader: true);
        Assert.Equal(("Low tide at two.", 1, true, null), Shown(views));

        Notes(fold, "redirect", "It is half past three.");
        Assert.Equal(("Low tide at two.", 1, false, changed), Shown(views));
        Assert.Equal((overtaken, Signal.Rest), Reading(views, "51"));
        fold(new("task.staffing@1", "a") { Re = Claim });
        fold(new Became("51", SessionState.Stopped).ToMessage());
        fold(new Closed("51", Failed: "The run was stopped.").ToMessage());
        Assert.Equal((overtaken, Signal.Rest), Reading(views, "51"));
        Start(fold, "42b", Tern);
        Assert.Equal(("Low tide at two.", 1, false, changed), Shown(views));

        HandsBack(fold, "42b", "Low tide at half past three.");
        Start(fold, "52", Heron, reader: true);
        Assert.Equal(("Low tide at half past three.", 2, true, null), Shown(views));
        fold(Read("52", Heron, "pass"));
        Settles(fold);
        Assert.Equal(("Low tide at half past three.", 2, false, null), Shown(views));
        Assert.Equal((overtaken, Signal.Rest), Reading(views, "51"));
        Assert.Equal([1, 2], Story(views).Select(row => row.Step?.Draft).OfType<int>());
    }

    [Fact]
    public void An_approved_version_stays_on_show_while_a_change_of_it_is_written_and_can_be_taken_back()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        HandsBack(fold, "42", "Low tide at two.");
        fold(Read("51", Heron, "pass"));
        Settles(fold);
        Assert.Equal(("Low tide at two.", 1, false, null), Shown(views));
        Notes(fold, "redirect", "It is half past three.");
        Assert.Equal(("Low tide at two.", 1, false, "views.result.changed"), Shown(views));
        Start(fold, "42b", Tern);
        Assert.Equal(("Low tide at two.", 1, false, "views.result.changed"), Shown(views));

        // Nobody is at the change any more, so nothing newer is on its way.
        Notes(fold, "stop");
        fold(new("task.released@1", "a"));
        Assert.Equal(("Low tide at two.", 1, false, "views.result.behind"), Shown(views));
        Assert.Contains("accept", Request(views).Acts);
        Notes(fold, "accept");
        Settles(fold);
        Assert.Equal(("Low tide at two.", 1, false, null), Shown(views));
        // What the person says after taking it is a change again.
        Notes(fold, "redirect", "Half past four, then.");
        Assert.Equal("views.result.changed", Shown(views).Overtaken);
    }

    [Fact]
    public void A_version_its_reader_sent_back_is_one_being_revised_until_nobody_is_at_it()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        HandsBack(fold, "42", "Low tide at two.");
        fold(Read("51", Heron, "fix", "It names no harbour."));
        Assert.Null(Shown(views).Overtaken);
        Start(fold, "42b", Tern);
        Assert.Equal(("Low tide at two.", 1, false, "views.result.revising"), Shown(views));
        fold(new("task.released@1", "a") { Text = "The provider ended." });
        Assert.Equal(("Low tide at two.", 1, false, null), Shown(views));
    }

    [Fact]
    public void Words_added_while_it_is_read_leave_the_version_as_it_is_and_only_the_first_reading_is_overtaken()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        HandsBack(fold, "42", "Low tide at two.");
        Start(fold, "51", Heron, reader: true);
        Notes(fold, "", "Name the harbour too.");
        fold(Checking(Claim + 1) with { Body = "42" });
        Start(fold, "52", Heron, reader: true);
        fold(new Became("51", SessionState.Stopped).ToMessage());
        Assert.Equal(("Low tide at two.", 1, true, null), Shown(views));
        Assert.Equal(("views.story.overtaken", Signal.Rest), Reading(views, "51"));
        Assert.Equal(("views.story.reading", Signal.Live), Reading(views, "52"));
        // This one was cut off with the request as it stood, which is a failure.
        fold(new Closed("52", Failed: "The provider ended.").ToMessage());
        Assert.Equal(("views.story.unread", Signal.Fail), Reading(views, "52"));
    }

    [Fact]
    public void A_parts_answer_and_a_projects_submission_stay_on_show_the_same_way()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        fold(Asked("b", parent: "a"));
        Start(fold, "61", Tern, "b");
        HandsBack(fold, "61", "The north harbour.", "b");
        Settles(fold, "b");
        Assert.True(Request(views, "b").Task!.Result!.Answered);
        Notes(fold, "redirect", "The south one.", "b");
        Start(fold, "62", Tern, "b");
        Assert.False(Request(views, "b").Task!.Result!.Answered is true);
        Assert.Equal(("The north harbour.", 1, false, "views.result.changed"), Shown(views, "b"));

        fold(Open("c"));
        Start(fold, "71", Tern, "c");
        HandsBack(fold, "71", "Changed the table.", "c");
        Notes(fold, "redirect", "And the chart.", "c");
        Assert.Equal(("Changed the table.", 1, false, "views.result.changed"), Shown(views, "c"));
        Start(fold, "72", Tern, "c");
        Assert.Equal(("Changed the table.", 1, false, "views.result.changed"), Shown(views, "c"));
    }

    // A correction that came back to where it was changes nothing.
    [Fact]
    public void A_version_is_behind_a_corrected_message_only_while_the_correction_stands()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        fold(new Entered("42", new(2, Entry.Message, "The north one", From: RuntimeProtocol.Person)).ToMessage());
        HandsBack(fold, "42", "North harbour, at two.");
        fold(new Revised("42", 2, "The south one").ToMessage());
        Assert.Equal("views.result.behind", Shown(views).Overtaken);
        fold(new Revised("42", 2, "The north one").ToMessage());
        Assert.Null(Shown(views).Overtaken);
    }

    [Fact]
    public void The_handover_line_identifies_the_writer_who_is_letting_go()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        fold(new("task.noted@1", "a") { Body = """{"author":"session:42","text":"","action":"reassign","to":{"role":"editor"}}""" });
        var line = Assert.Single(Story(views), row => row.Words.Key == "views.story.reassign");
        Assert.Equal("session/42", line.Step!.Target);
    }

    [Fact]
    public void A_request_tells_who_did_what_and_what_was_decided_without_opening_a_conversation()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked(materials: [new { name = "tide.csv", text = "low 05:40" }]));
        Start(fold, "42", Tern);
        Stops(fold, "42", "Which harbour?", 1);
        fold(new Entered("42", new(2, Entry.Message, "The north one", From: RuntimeProtocol.Person)).ToMessage());
        fold(new Became("42", SessionState.Working).ToMessage());
        HandsBack(fold, "42", "Low tide at 05:40.");
        Start(fold, "51", Heron, reader: true);
        fold(Read("51", Heron, "fix", "It names no harbour."));
        Start(fold, "42b", Tern);
        HandsBack(fold, "42b", "North harbour: low tide at 05:40.");
        Start(fold, "52", Heron, reader: true);
        fold(Read("52", Heron, "pass"));
        Settles(fold);

        var story = Story(views);
        Assert.Equal([
            "views.entry.message views.story.asked Write the tide notice.",
            "codex · tern views.story.started",
            "codex · tern views.story.asks Which harbour?",
            "views.entry.message views.story.answered The north one",
            "codex · tern views.story.result Low tide at 05:40.",
            "claude · heron views.story.fix It names no harbour.",
            "codex · tern views.story.continued",
            "codex · tern views.story.result North harbour: low tide at 05:40.",
            "claude · heron views.story.pass",
        ], story.Select(Line));
        Assert.Equal("tide.csv", Assert.Single(story[0].Step!.Materials!).Name);
        // Each agent's line leads to the conversation it happened in.
        Assert.Equal(["session/42", "session/42", "session/51", "session/42b", "session/52"],
            new[] { 1, 4, 5, 6, 8 }.Select(i => story[i].Step!.Target));
        Assert.Equal((Signal.Person, Signal.Fail, Signal.Ok), (story[3].Signal, story[5].Signal, story[8].Signal));
        // The question was answered, so nothing here asks for the person any more.
        Assert.DoesNotContain(story, row => row.Signal == Signal.You);
    }

    [Fact]
    public void Words_changed_or_taken_back_while_they_waited_read_so_on_the_request_and_among_its_files()
    {
        KeptFile sheet = new("tide.xlsx", "attachments/1/tide.xlsx", 9), route = new("route.pdf", "attachments/2/route.pdf", 7);
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        fold(new Entered("42", new(2, Entry.Message, "The north one", From: RuntimeProtocol.Person) { Files = [sheet] }).ToMessage());
        fold(new Entered("42", new(3, Entry.Message, "Bring the drone", From: RuntimeProtocol.Person) { Files = [route] }).ToMessage());
        var before = Story(views);
        fold(new Revised("42", 2, "The south one").ToMessage());
        fold(new Unsaid("42", 3).ToMessage());

        var row = Request(views).Task!;
        Assert.Equal((1, "The south one", sheet.Name), (row.NoteCount, Assert.Single(row.Notes).Text, Assert.Single(row.Materials).Name));
        var story = Story(views);
        Assert.Equal(["views.entry.message views.story.said The south one", "views.entry.message views.story.unsaid Bring the drone"], story[^2..].Select(Line));
        // Each is told again in its own line, and a view that is open paints it anew.
        Assert.Equal(before.Select(r => r.Id), story.Select(r => r.Id));
        Assert.All(before[^2..].Zip(story[^2..]), pair => Assert.True(pair.Second.Version > pair.First.Version));
        views.Open(new("session/42"));
        Assert.Equal([sheet.Name], views.Inspect("session/42", new("", Mode: "materials"))!.Reply!.Index!.Materials!.Select(m => m.Name));
    }

    [Fact]
    public void What_a_lost_writer_may_have_done_stands_on_the_request_until_the_record_says_what_became_of_it()
    {
        var (views, fold) = SnapshotTests.Watch();
        ActId Act(string id) => new(1, 1, id);
        void Intends(string id, string input) =>
            fold(new ActIntended("42", Act(id), ActClass.Door, "plugin.mail.send", input, Catch.Decided).ToMessage());
        fold(Asked());
        Start(fold, "42", Tern);
        Intends("1", "the list");
        fold(new ActEnded("42", Act("1"), ActEnd.Done, new(1, Entry.ActResult, "Sent.")).ToMessage());
        Intends("2", "the mayor");
        fold(new CutOff("42", Act("2"), new(2, Entry.CutOff, Machine.UnstartedNote)) { Unstarted = true }.ToMessage());
        Intends("3", "the press");
        // Under way is no reason to alarm anyone.
        Assert.DoesNotContain(Story(views), row => row.Words.Key == "views.story.unproven");

        fold(new Closed("42", Failed: "The run was lost.").ToMessage());
        Start(fold, "42b", Tern);
        var open = Assert.Single(Story(views), row => row.Words.Key == "views.story.unproven");
        Assert.Contains("the press", open.Text);
        Assert.Equal(("session/42", Signal.Fail), (open.Step!.Target, open.Signal));

        fold(new ActEnded("42", Act("3"), ActEnd.Done, new(3, Entry.ActResult, "Sent.")).ToMessage());
        var known = Assert.Single(Story(views), row => row.Id == open.Id);
        Assert.Equal(("views.story.proven", open.Text, Signal.Ok), (known.Words.Key, known.Text, known.Signal));
        Start(fold, "42c", Tern);
        Assert.DoesNotContain(Story(views), row => row.Words.Key == "views.story.unproven");
    }

    [Fact]
    public void A_hand_over_names_both_agents_why_and_the_note_and_keeps_who_did_the_earlier_work()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        var act = new ActId(1, 1, "over");
        fold(new ActIntended("42", act, ActClass.Door, RuntimeProtocol.HandOverDoor, """{"text":"The harbour is confirmed."}""", Catch.Decided).ToMessage());
        fold(new ActEnded("42", act, ActEnd.Done, new(1, Entry.ActResult, "ok")).ToMessage());
        fold(new Moved("42", Tern, Heron, LimitStep.Agent, false, []) { ByAgent = true }.ToMessage());

        var story = Story(views);
        var handed = story[^1];
        Assert.Equal(("views.story.agent", "The harbour is confirmed."), (handed.Words.Key, handed.Text));
        Assert.Equal(("codex · tern", "claude · heron"), (handed.Detail!.Args!["from"], handed.Detail.Args["to"]));
        Assert.Equal(Signal.Move, handed.Signal);
        // The work before the hand-over stays under the name that did it, and the request names who has it now.
        Assert.Equal("codex · tern views.story.started", Line(story[1]));
        Assert.Equal("claude · heron", Request(views).Detail!.Args!["who"]);
        Assert.Equal("claude · heron", views.Open(new("home")).Rows.Single(r => r.Id == "session/42").Who);

        // The transcript tells the same hand-over in the same words.
        var told = views.Open(new("session/42")).Rows.Single(r => r.Evidence.Move is not null);
        Assert.Equal((handed.Detail.Key, handed.Detail.Args["from"], handed.Detail.Args["to"]),
            (told.Detail!.Key, told.Detail.Args!["from"], told.Detail.Args["to"]));
    }

    [Fact]
    public void One_sentence_says_who_has_the_request_and_what_it_waits_for()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        (string, string?, Signal?, SessionSection?) Now()
        {
            var row = Request(views);
            return (row.Detail!.Key, row.Detail.Args?.GetValueOrDefault("who"), row.Signal, row.Section);
        }
        Assert.Equal(("views.now.unstarted", null, Signal.Rest, SessionSection.Active), Now());
        fold(new("task.staffing@1", "a") { Re = Claim });
        Assert.Equal(("views.now.starting", null, Signal.Live, SessionSection.Active), Now());
        Start(fold, "42", Tern);
        Assert.Equal(("views.now.working", "codex · tern", Signal.Live, SessionSection.Active), Now());
        Stops(fold, "42", "Which harbour?", 1);
        Assert.Equal(("views.now.asks", "codex · tern", Signal.You, SessionSection.NeedsYou), Now());
        fold(new Became("42", SessionState.Working).ToMessage());
        views.Card("42", true);
        Assert.Equal(("views.now.permission", "codex · tern", Signal.You, SessionSection.NeedsYou), Now());
        views.Card("42", false);
        HandsBack(fold, "42", "Low tide at 05:40.");
        Assert.Equal(("views.now.checking", null, Signal.Live, SessionSection.Active), Now());
        Start(fold, "51", Heron, reader: true);
        Assert.Equal(("views.now.reading", "claude · heron", Signal.Live, SessionSection.Active), Now());
        fold(Read("51", Heron, "fix", "It names no harbour."));
        fold(new("task.status@1", "a") { Body = "person" });
        Assert.Equal(("views.now.changes", "claude · heron", Signal.You, SessionSection.NeedsYou), Now());
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"Name the north one","action":"redirect"}""" });
        Start(fold, "42b", Tern);
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"","action":"pause"}""" });
        Assert.Equal(("views.now.paused", null, Signal.Rest, SessionSection.Active), Now());
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"","action":"resume"}""" });
        HandsBack(fold, "42b", "North harbour: low tide at 05:40.");
        Start(fold, "52", Heron, reader: true);
        fold(Read("52", Heron, "pass"));
        Settles(fold);
        Assert.Equal(("views.now.done", null, Signal.Ok, SessionSection.Earlier), Now());
    }

    [Fact]
    public void A_start_that_was_refused_waits_for_the_person_with_the_reason()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        fold(new("task.staffing@1", "a") { Re = Claim });
        var next = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 3; i++)
        {
            next += TimeSpan.FromMinutes(1);
            fold(new("task.retrying@1", "a") { Re = 2 + i, Text = "No account is signed in.", Attrs = Attrs.None.With("next", next.ToString("O")) });
            var listed = views.Open(new("settings")).Rows.Single(r => r.Id == "task/a");
            Assert.Null(listed.Task);
            Assert.Equal(next, listed.RetryAt);
        }
        for (var i = 0; i < 3; i++)
            fold(new("task.noted@1", "a") { Body = """{"author":"service:work","text":"No account is signed in.","action":"staffing"}""" });
        var row = Request(views);
        Assert.Equal(("views.now.cannotStart", "No account is signed in."), (row.Detail!.Key, row.Detail.Args!["why"]));
        Assert.Equal(SessionSection.NeedsYou, row.Section);
        Assert.Contains("task/a", List(views, "attention"));
        var again = Assert.Single(row.Task!.Blockers);
        Assert.Equal(("tasks.wait.retry", "No account is signed in.", next), (again.Words.Key, again.Text, again.Next));
        // Work tries again by itself. Three refusals for one reason are one line, not three.
        Assert.Equal("views.shell views.story.unstarted No account is signed in.", Line(Assert.Single(Story(views)[1..])));
        Start(fold, "42", Tern);
        Assert.Empty(List(views, "attention"));
        Assert.Empty(Request(views).Task!.Blockers);
        Assert.Null(Request(views).RetryAt);
    }

    [Fact]
    public void A_reply_to_one_offer_does_not_clear_the_other_offers_retry()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        fold(new("task.offered@1", "a") { Body = "42", Text = "A" });
        fold(new("task.offered@1", "a") { Body = "42", Text = "B" });
        fold(new("task.retrying@1", "a") { Re = 7, Text = "First failed" });
        fold(new("task.cleared@1", "a") { Re = 8 });
        Assert.Equal("First failed", Assert.Single(Request(views).Task!.Blockers).Text);
        fold(new("task.cleared@1", "a") { Re = 9 });
        Assert.Empty(Request(views).Task!.Blockers);
    }

    [Fact]
    public void One_request_is_one_entry_and_holds_its_conversations_in_order()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        fold(new Requested("7", "builder", new(), "/garden", "Plant bulbs", null).ToMessage());
        Start(fold, "42", Tern);
        var act = new ActId(1, 1, "help");
        fold(new ActIntended("42", act, ActClass.Door, RuntimeProtocol.HelperDoor, "help", Catch.Decided).ToMessage());
        fold(new Requested("43", "scout", new(), "/room", "help", null, new("42", act)).ToMessage());
        HandsBack(fold, "42", "Low tide at 05:40.");
        Start(fold, "51", Heron, reader: true);
        Assert.Equal(["task/a", "session/7"], List(views, "sessions"));
        Assert.Equal(["session/42", "session/43", "session/51"], Request(views).Sessions);
        Assert.Equal("task/a", views.Open(new("session/43")).Rows.Single(r => r.Id == "session/43").Within);

        // A direct conversation the person then points at a request belongs to that request from there on.
        fold(new Entered("7", new(1, Entry.Message, "Bulbs are in", From: RuntimeProtocol.Person)).ToMessage());
        Assert.Equal(["session/7", "task/a"], List(views, "sessions"));
        fold(Asked("b", "Bulb labels"));
        fold(new("task.staffing@1", "b") { Re = Claim });
        fold(new("task.claimed@1", "b") { Body = "7" });
        Assert.Equal(["task/b", "task/a"], List(views, "sessions"));
        Assert.Equal(["session/7"], Request(views, "b").Sessions);
    }

    [Fact]
    public void A_part_that_waits_for_the_person_brings_its_whole_request_forward_and_comes_back_to_it()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        fold(Asked("part", "Harbour names", parent: "a", author: "session:42"));
        fold(new("task.waiting@1", "a") { Body = """["part"]""" });
        fold(new Became("42", SessionState.WaitingOnPerson).ToMessage());
        Assert.Equal("views.now.parts", Request(views).Detail!.Key);
        Assert.Empty(List(views, "attention"));
        var handed = Story(views)[^1];
        Assert.Equal(("codex · tern views.story.gave Harbour names", "task/part"), (Line(handed), handed.Step!.Target));

        Start(fold, "60", Heron, "part");
        Stops(fold, "60", "Old or new names?", 1);
        var lead = Request(views);
        Assert.Equal(("views.now.asks", "claude · heron"), (lead.Detail!.Key, lead.Detail.Args!["who"]));
        Assert.Equal(SessionSection.NeedsYou, lead.Section);
        Assert.Equal(["session/42", "session/60"], lead.Sessions);
        Assert.Equal(["session/60"], List(views, "attention"));
        // The part is inside its request, never a second entry beside it.
        Assert.Equal(["task/a"], List(views, "sessions"));
        // Its own page tells who handed it out, in the same story shape.
        Assert.Equal("codex · tern views.story.asked Write the tide notice.", Line(Story(views, "part")[0]));

        fold(new Became("60", SessionState.Working).ToMessage());
        HandsBack(fold, "60", "North, South", "part");
        Settles(fold, "part");
        var back = Story(views)[^1];
        Assert.Equal(("claude · heron views.story.returned Harbour names", "task/part"), (Line(back), back.Step!.Target));
        Assert.Equal(new("task/part", "60"), back.Returned);
    }

    [Fact]
    public void Everything_waiting_for_the_person_is_one_list_in_every_place_the_oldest_wait_first()
    {
        var clock = new Daoris.Testing.FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        fold(Asked());
        Start(fold, "42", Tern);
        fold(Asked("b", "Bulb labels"));
        Start(fold, "43", Tern, "b");
        fold(new Requested("7", "builder", new(), "/garden", "Plant bulbs", null).ToMessage());
        fold(new Became("7", SessionState.Working).ToMessage());
        void Later() => clock.Now += TimeSpan.FromMinutes(1);
        Later();
        Stops(fold, "7", "Which bed?", 1);
        Later();
        HandsBack(fold, "43", "Tulip", "b");
        Start(fold, "51", Heron, "b", reader: true);
        fold(Read("51", Heron, "fix", "No dates.", "b"));
        fold(new("task.status@1", "b") { Body = "person" });
        Later();
        Stops(fold, "42", "Which harbour?", 1);
        string[] expected = ["session/7", "task/b", "session/42"];
        foreach (var place in new[] { "home", "settings", "session/42", "task/a" })
            Assert.Equal(expected, views.Open(new(place)).Rows.Single(r => r.Id == "attention").Children);
        var asking = views.Open(new("home")).Rows.Single(r => r.Id == "session/42");
        Assert.Equal(("Which harbour?", "codex · tern", "Tide notice"), (asking.Question, asking.Who, asking.Text));

        // A live card is shown as itself. Its conversation is not also listed as a question.
        views.Card("42", true);
        Assert.Equal(["session/7", "task/b"], List(views, "attention"));
        views.Card("42", false);
        fold(new Entered("42", new(2, Entry.Message, "North", From: RuntimeProtocol.Person)).ToMessage());
        fold(new Became("42", SessionState.Working).ToMessage());
        Assert.Equal(["session/7", "task/b"], List(views, "attention"));
        Assert.Null(views.Open(new("home")).Rows.Single(r => r.Id == "session/42").Question);
    }

    [Fact]
    public void Words_on_a_request_answer_the_agent_that_waits_and_otherwise_change_the_request()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        Assert.Equal(new Talk("task/a", "redirect"), Request(views).Task!.Talk);
        fold(new RunOpened("42", 1, Tern, null, Opening.Cold, Seeding.Native, [], null, 0).ToMessage());
        Stops(fold, "42", "Which harbour?", 1);
        Assert.Equal(new Talk("session/42", "send"), Request(views).Task!.Talk);
        HandsBack(fold, "42", "Low tide at 05:40.");
        Start(fold, "51", Heron, reader: true);
        fold(Read("51", Heron, "pass"));
        Settles(fold);
        // A finished request still takes a change, and starts again from it.
        Assert.Equal(new Talk("task/a", "redirect"), Request(views).Task!.Talk);
        fold(Open("site", title: "Fix the page"));
        fold(new("task.status@1", "site") { Body = "abandoned" });
        Assert.Null(Request(views, "site").Task!.Talk);
    }

    [Fact]
    public void A_new_result_or_question_is_unread_until_seen_and_the_persons_own_stop_is_not_news()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        EntryNavigation Kept() => Request(views).Navigation!;
        void Press(string verb, long version = 1)
        {
            var edit = views.Navigation(new("task/a", version, verb, null, verb + version));
            Assert.NotNull(edit);
            fold(edit);
        }
        Assert.False(Kept().Unread);
        Stops(fold, "42", "Which harbour?", 1);
        Assert.True(Kept().Unread);
        Press("seen", Kept().Position);
        Assert.False(Kept().Unread);
        fold(new Entered("42", new(2, Entry.Message, "North", From: RuntimeProtocol.Person)).ToMessage());
        fold(new Became("42", SessionState.Working).ToMessage());
        HandsBack(fold, "42", "Low tide at 05:40.");
        Start(fold, "51", Heron, reader: true);
        Assert.False(Kept().Unread);
        fold(Read("51", Heron, "pass"));
        Settles(fold);
        Assert.True(Kept().Unread);
        Press("pin");
        Press("seen", Kept().Position);
        Assert.Equal((false, true), (Kept().Unread, Kept().Pinned));
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"Add high tide","action":"redirect"}""" });
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"","action":"stop"}""" });
        Assert.False(Kept().Unread);
        // A part has no entry of its own in the list, so nothing there to pin or to mark.
        fold(Asked("part", "Harbour names", parent: "a", author: "session:42"));
        Assert.Null(views.Navigation(new("task/part", 1, "pin", null, "pin part")));
    }

    [Fact]
    public void The_window_comes_back_to_the_request_it_was_on()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        fold(Asked("b", "Bulb labels"));
        fold(views.Navigation(new("task/a", 1, "select", null, "visit"))!);
        var back = views.Open(new("workspace"));
        Assert.Equal("task/a", back.Place);
        Assert.Equal("Write the tide notice.", back.Rows.Single(r => r.Id == "task/a").Task!.Brief);
        // The rest of the list comes along light: a title, a mark and a sentence.
        var other = back.Rows.Single(r => r.Id == "task/b");
        Assert.Equal(("Bulb labels", "views.now.unstarted", null), (other.Text, other.Detail!.Key, other.Task));
        Assert.Null(views.Navigation(new("task/unknown", 1, "select", null, "lost")));
        Assert.Throws<ArgumentException>(() => views.Open(new("task/unknown")));
    }

    [Fact]
    public void A_permission_decision_is_a_line_of_its_request_and_a_lapsed_one_stays_to_be_found()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        Start(fold, "42", Tern);
        views.Open(new("task/a"));
        fold(new(ConfigurationService.Ask, "42") { Re = 91, Body = """
            {"kind":"act.publish@1","subject":"42","session":"42","doors":["publish"],"once":true,"refuse":true,"held":12}
            """ });
        fold(new(Kinds.RequestClosed, "42") { Re = 7, Body = "expired" });
        // The open page takes the line as it happens.
        var update = views.Paint()!.Upsert;
        var receipt = update.Single(r => r.Kind == "receipt");
        Assert.Equal(receipt.Id, update.Single(r => r.Id == "place/task/a").Children[^1]);
        Assert.Equal("views.ended", receipt.Receipt!.Outcome.Key);
        fold(new Entered("42", new(1, Entry.Message, "Carry on", From: RuntimeProtocol.Person)).ToMessage());
        Assert.Equal(["views.story.asked", "views.story.started", "views.ended", "views.story.said"], Story(views).Select(r => r.Words.Key));
        // It belongs to this request alone.
        fold(Asked("b", "Bulb labels"));
        Assert.DoesNotContain(Story(views, "b"), r => r.Kind == "receipt");
    }

    [Fact]
    public void Checks_and_landing_of_a_repository_change_are_two_lines_however_many_checks_ran()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open(title: "Fix the page") with { Attrs = Person });
        Start(fold, "42", Tern);
        fold(Checking(Claim));
        object review = new { name = "review", role = "reviewer", minutes = 5 };
        fold(Pin("one", checks: [Run, review]));
        Assert.Equal(("views.now.checks", "0", "2"),
            (Request(views).Detail!.Key, Request(views).Detail!.Args!["passed"], Request(views).Detail!.Args!["total"]));
        fold(Result("one", "passed"));
        var checks = Story(views)[^1];
        Assert.Equal(("views.story.checks", "1", "2"), (checks.Words.Key, checks.Words.Args!["passed"], checks.Words.Args["total"]));
        fold(new("delivery.finished@1", "a") { Re = Claim, Body = "blocked", Text = "The main line is protected." });
        var story = Story(views);
        Assert.Equal(["views.story.asked", "views.story.started", "views.story.submitted", "views.story.checks", "views.story.blocked"],
            story.Select(r => r.Words.Key));
        Assert.Equal(("The main line is protected.", Signal.Fail), (story[^1].Text, story[^1].Signal));
    }

    // A request nobody can take further alone is never shown as one nobody began: the list says what stands in the way, and the page the whole of it.
    [Fact]
    public void A_change_that_could_not_be_delivered_waits_for_the_person_with_its_reason_until_they_send_it_on_or_stop_it()
    {
        const string Reason = "unit did not pass in 3 attempts.\nAttempt 3 at c-one\nerror on line 4";
        var (views, fold) = SnapshotTests.Watch();
        (string, string?, Signal?, SessionSection?) Now() =>
            (Request(views).Detail!.Key, Request(views).Detail!.Args?.GetValueOrDefault("why"), Request(views).Signal, Request(views).Section);
        void Noted(string action) => fold(new("task.noted@1", "a") { Body = JsonSerializer.Serialize(new { author = "person", text = "", action }) });
        fold(Open(title: "Fix the page") with { Attrs = Person });
        Start(fold, "42", Tern);
        fold(Checking(Claim));
        fold(Pin("one", checks: [Run]));
        fold(new("delivery.finished@1", "a") { Re = Claim, Body = "fix", Text = "an earlier failure" });
        Start(fold, "43", Tern);
        fold(Checking(Claim));
        fold(Pin("one", checks: [Run]));
        fold(new("delivery.finished@1", "a") { Re = Claim, Body = "blocked", Text = Reason });
        fold(new("task.status@1", "a") { Body = "person" });
        (string, string?, Signal?, SessionSection?) stuck = ("views.now.undelivered", "unit did not pass in 3 attempts.", Signal.You, SessionSection.NeedsYou);
        Assert.Equal(stuck, Now());
        var task = Request(views);
        Assert.Equal(("tasks.wait.person", Reason), (Assert.Single(task.Task!.Blockers).Words.Key, task.Task.Blockers[0].Text));
        Assert.Superset(new HashSet<string> { "claim", "abandon", "redirect", "pause", "stop" }, task.Acts.ToHashSet());
        Noted("pause");
        Assert.Equal(("views.now.paused", null, Signal.Rest, SessionSection.Active), Now());
        Noted("resume");
        Assert.Equal(stuck, Now());
        // The person has dealt with it, so it asks for nothing more, and it can still be sent on.
        Noted("stop");
        Assert.Equal(("views.now.stopped", null, Signal.Rest, SessionSection.Earlier), Now());
        Assert.Contains("claim", Request(views).Acts);
    }

    [Fact]
    public void A_request_whose_writer_the_person_stopped_reads_as_stopped()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open(title: "Fix the page") with { Attrs = Person });
        Start(fold, "42", Tern);
        fold(new("task.noted@1", "a") { Body = """{"author":"person","text":"","action":"stop"}""" });
        fold(new Became("42", SessionState.Stopped).ToMessage());
        fold(new("task.released@1", "a"));
        Assert.Equal(("views.now.stopped", Signal.Rest, SessionSection.Earlier), (Request(views).Detail!.Key, Request(views).Signal, Request(views).Section!.Value));
    }

    // A line of Home is about something still open. What the person has settled is told where the work is.
    [Fact]
    public void Home_keeps_a_permission_that_ran_out_and_lets_go_of_one_the_person_settled()
    {
        var (views, fold) = SnapshotTests.Watch();
        Row[] Left() => [.. views.Open(new("home")).Rows.Where(r => r.Receipt is not null)];
        Assert.Equal("home.hint", views.Open(new("home")).Rows.Single(r => r.Id == "place/home").Detail!.Key);
        fold(Asked());
        Start(fold, "42", Tern);
        fold(SnapshotTests.Card(7, "42").Message);
        fold(SnapshotTests.End(7, attrs: Attrs.None.With("answer", "once").With("author", "person")));
        Assert.Equal("views.pending", Assert.Single(Left()).Receipt!.Outcome.Key);
        fold(SnapshotTests.End(107, attrs: Attrs.None.With("answer", "once").With("verdict", "Admitted")));
        Assert.Empty(Left());
        Assert.Contains(Story(views), r => r.Receipt?.Outcome.Key == "views.allowedOnce");
        fold(SnapshotTests.Card(10, "42").Message);
        fold(SnapshotTests.End(10, Kinds.TimedOut));
        Assert.Equal((10L, "views.timedOut", Kinds.TimedOut), (Assert.Single(Left()).Receipt!.Card.Seq, Left()[0].Receipt!.Outcome.Key, Left()[0].Receipt!.Word));
        Assert.Null(views.Open(new("home")).Rows.Single(r => r.Id == "place/home").Detail);
    }

    [Fact]
    public void A_long_story_opens_at_its_end_and_older_lines_stay_one_press_away()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Asked());
        for (var i = 0; i < 8; i++)
            fold(new("task.noted@1", "a") { Body = JsonSerializer.Serialize(new { author = "person", text = $"note {i}" }) });
        var latest = Story(views, tail: 3);
        Assert.Equal(("earlier", "6"), (latest[0].Kind, latest[0].Words.Args!["number"]));
        Assert.Equal(["note 5", "note 6", "note 7"], latest[1..].Select(r => r.Text));
        Assert.Equal(9, Story(views, tail: 9).Length);
    }

    [Fact]
    public void With_no_account_to_run_on_the_window_says_so_until_one_can()
    {
        var (views, fold) = SnapshotTests.Watch();
        Row? Notice() => views.Open(new("home")).Rows.SingleOrDefault(r => r.Kind == "notice");
        // Before the first readings arrive the window knows nothing, and says nothing.
        Assert.Null(Notice());
        void Reads(params AccountPhase[] phases) =>
            views.Accounts([new("codex", null, [.. phases.Select((phase, i) => new AccountReading($"account {i}", true, new(phase)))])]);
        // An account that is still being read may yet be ready.
        Reads(AccountPhase.SignedOut, AccountPhase.Unchecked);
        Assert.Null(Notice());
        Reads(AccountPhase.SignedOut, AccountPhase.Expired);
        Assert.Equal("views.signIn", Notice()!.Words.Key);
        // A limit ends by itself, and each request says so. Signing in would not help.
        Reads(AccountPhase.SignedOut, AccountPhase.Limited);
        Assert.Null(Notice());
        Reads(AccountPhase.SignedIn, AccountPhase.SignedOut);
        Assert.Null(Notice());
    }
}
