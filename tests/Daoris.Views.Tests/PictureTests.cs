using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

/// <summary>The window hears what changed on its screen and nothing else. One sequence joins
/// moves and changes, so a page that holds a step needs only what came after it.</summary>
public sealed class PictureTests
{
    readonly FakeClock clock = new();
    readonly ViewService views;
    readonly Action<Message> fold;

    public PictureTests()
    {
        (views, fold) = SnapshotTests.Watch(clock);
        foreach (var session in new[] { "a", "b" })
        {
            Send(new Requested(session, "builder", new(), "work", "brief " + session, null));
            // A brief stands below what is said until a turn takes it. These places start from a line already in its order.
            Send(new Entered(session, new(1, Entry.Said, "brief " + session)));
        }
        fold(TaskFacts.Open("t"));
    }

    void Send(SessionFact fact) => fold(fact.ToMessage());
    static long Bytes<T>(T message) => JsonSerializer.SerializeToUtf8Bytes(message, Messages.Json).Length;

    // The page's own rule: apply each step in order and trust nothing else.
    static void Apply(Dictionary<string, Row> page, IEnumerable<Row> rows, IEnumerable<string> gone)
    {
        foreach (var row in rows) page[row.Id] = row;
        foreach (var id in gone) page.Remove(id);
    }

    [Fact]
    public void Text_streaming_elsewhere_changes_nothing_on_this_screen()
    {
        views.Open(new("session/a"));
        for (var i = 0; i < 4; i++)
        {
            Send(new Streamed(i % 2 == 0 ? "b" : "a", "word "));
            Send(new Used("b", 1, 1, new(1, 5, i)));
            if (views.Paint() is not { } change) continue;
            // Only this conversation's text moves. The sidebar keeps its order and its rows.
            Assert.All(change.Upsert, row => Assert.True(row.Kind is "stream" or "page", row.Id));
        }
        views.Open(new("home"));
        Send(new Streamed("b", "more"));
        Assert.False(views.Changed.IsCompleted);
    }

    [Fact]
    public void A_long_stream_keeps_the_time_beside_its_session_current()
    {
        views.Open(new("home"));
        clock.Now += TimeSpan.FromSeconds(20);
        Send(new Streamed("b", "still"));
        Assert.Null(views.Paint());
        clock.Now += TimeSpan.FromSeconds(20);
        Send(new Streamed("b", " writing"));
        var row = Assert.Single(views.Paint()!.Upsert);
        Assert.Equal(("session/b", clock.Now), (row.Id, row.At));
    }

    [Fact]
    public void A_conversation_at_rest_keeps_its_time_until_something_is_said_or_goes_wrong()
    {
        DateTimeOffset Time() => views.Open(new("home")).Rows.Single(r => r.Id == "session/a").At;
        bool Moves(SessionFact fact)
        {
            clock.Now += TimeSpan.FromHours(1);
            Send(fact);
            return Time() == clock.Now;
        }
        void Turn(int number)
        {
            Send(new TurnStarted("a", 1, number, number));
            Send(new Became("a", SessionState.Working));
        }
        Send(new RunOpened("a", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Turn(1);
        ActId late = new(1, 1, "late"), helper = new(1, 1, "helper");
        Send(new ActIntended("a", late, ActClass.Read, null, "read", Catch.Seen));
        Send(new ActIntended("a", helper, ActClass.Door, Session.HelperStart, """{"brief":"count the stalls"}""", Catch.Decided));
        Assert.True(Moves(new TurnEnded("a", 1, 1, null, "yielded")));
        Assert.True(Moves(new Became("a", SessionState.WaitingOnPerson)));
        var rested = clock.Now;
        Assert.False(Moves(new Filled("a", 1, new(1, 50, 100, "m"))));
        // Daoris closed with the program still there. All that opening it again writes is that the program is gone.
        Assert.False(Moves(new RunClosed("a", 1, "lost", RunCause.Lost)));
        Assert.False(Moves(new ActEnded("a", late, ActEnd.Done, new(2, Entry.ActResult, "ok"))));
        Assert.Equal(rested, Time());

        // What a helper gives back ends the act that started it. It can wait here for a limit to lift before a turn takes it up.
        Assert.True(Moves(new ActEnded("a", helper, ActEnd.Done, new(3, Entry.Answer, "twelve"))));
        Assert.True(Moves(new Entered("a", new(4, Entry.Message, "and this?", From: RuntimeProtocol.Person))));
        Turn(4);
        // The same end in the middle of a turn cuts it, and the work goes on.
        Assert.True(Moves(new TurnEnded("a", 1, 4, null, "cut")));
        Assert.True(Moves(new RunClosed("a", 1, "lost", RunCause.Lost)));
        Assert.True(Moves(new Became("a", SessionState.Stopped, "no account can take it")));
        // Words that wait in a stopped conversation are still the person's to change, and a colleague it asked can still answer.
        Assert.True(Moves(new Entered("a", new(5, Entry.Message, "then this", From: RuntimeProtocol.Person))));
        Assert.True(Moves(new Revised("a", 5, "then that")));
        Assert.True(Moves(new Answered("a", 40, "done", new(6, Entry.Answer, "The hall is free."))));
        Assert.True(Moves(new Closed("a", Failed: "the folder is gone")));
    }

    [Fact]
    public void The_list_follows_turns_and_messages_and_holds_still_through_the_work_inside_a_turn()
    {
        string[] Order() => [.. views.Open(new("home")).Rows.Single(r => r.Id == "sessions").Children];
        Assert.Equal(["task/t", "session/b", "session/a"], Order());
        Send(new RunOpened("a", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("a", 1, 1, 1));
        Assert.Equal(["session/a", "task/t", "session/b"], Order());
        var act = new ActId(1, 1, "read");
        Send(new ActIntended("b", act, ActClass.Other, null, "read", Catch.Seen));
        Send(new Became("b", SessionState.Acting));
        Send(new ActEnded("b", act, ActEnd.Done, new(2, Entry.ActResult, "ok")));
        Send(new Entered("b", new(3, Entry.Said, "found it")));
        Assert.Equal(["session/a", "task/t", "session/b"], Order());
        Send(new Entered("b", new(4, Entry.Message, "and this?", From: RuntimeProtocol.Person)));
        Assert.Equal(["session/b", "session/a", "task/t"], Order());
    }

    [Fact]
    public void A_move_brings_only_what_the_page_does_not_hold_and_leaves_the_same_picture_as_a_whole_open()
    {
        var page = new Dictionary<string, Row>();
        var home = views.Open(new("home"));
        Apply(page, home.Rows, []);
        Send(new Entered("b", new(2, Entry.Said, "new words")));
        // The change is lost on the way. The next move still covers it.
        var lost = views.Paint()!;
        Assert.True(lost.Seq > home.Seq);
        var moved = views.Open(new("session/a"), held: home.Seq);
        Assert.Equal(home.Seq, moved.Since);
        Assert.Contains(moved.Rows, row => row.Id == "session/b" && row.Latest == "new words");
        Assert.DoesNotContain(moved.Rows, row => row.Id == "session/a");
        Apply(page, moved.Rows, moved.Gone!);
        Assert.DoesNotContain("board", page.Keys);
        // Home already holds the whole task. Leaving does not trade it for its title.
        Assert.NotNull(page["task/t"].Task);
        var back = views.Open(new("home"), held: moved.Seq);
        Apply(page, back.Rows, back.Gone!);
        Assert.DoesNotContain(back.Rows, row => row.Kind is "task" or "session");
        Assert.True(Bytes(back) * 3 < Bytes(home));
        var whole = views.Open(new("home"));
        Assert.Null(whole.Since);
        Assert.Equal(whole.Rows.Select(r => r.Id).Order(), page.Keys.Order());
        Assert.All(whole.Rows, row => Assert.Equal(JsonSerializer.Serialize(row, Messages.Json), JsonSerializer.Serialize(page[row.Id], Messages.Json)));
    }

    [Fact]
    public void A_page_too_far_behind_or_ahead_of_this_watch_gets_the_whole_place()
    {
        var request = new OpenRequest("session/a", Tail: 1);
        var first = views.Open(request);
        Assert.Null(views.Open(request, held: first.Seq + 1).Since);
        // Each entry pushes the one before it out of the tail. Only so many of those are remembered.
        long middle = 0;
        for (var n = 2; n < 1500; n++)
        {
            Send(new Entered("a", new(n, Entry.Said, "line")));
            var change = views.Paint()!;
            if (n == 1000) middle = change.Seq;
        }
        Assert.Null(views.Open(request, held: first.Seq).Since);
        var near = views.Open(request, held: middle);
        Assert.Equal((middle, 499), (near.Since, near.Gone!.Count));
        Assert.Contains("session/a/entry/1000", near.Gone);
    }

    [Fact]
    public void Projects_follow_the_conversation_and_only_home_loads_the_map()
    {
        views.Open(new("session/a"));
        fold(new(ConfigurationService.Changed, "settings") { Body = """{"repositories":[{"name":"app","folder":"/work/app","line":"main"}]}""" });
        var added = Assert.Single(views.Paint()!.Upsert, row => row.Kind == "repository");
        Assert.Equal("/work/app", added.Repository?.Folder);
        Assert.Null(added.Dependencies);
        var home = views.Open(new("home"));
        Assert.NotNull(Assert.Single(home.Rows, row => row.Id == added.Id).Dependencies);
        var request = views.Open(new("task/t"), held: home.Seq);
        Assert.Null(Assert.Single(request.Rows, row => row.Id == added.Id).Dependencies);
        fold(new(ConfigurationService.Changed, "settings") { Body = """{"repositories":[]}""" });
        Assert.Contains(added.Id, views.Paint()!.Remove);
    }

    [Fact]
    public void Another_page_of_evidence_or_a_longer_tail_is_new_even_when_nothing_was_recorded()
    {
        fold(new(ConfigurationService.Loaded, "settings") { Body = """{"repositories":[{"name":"app","folder":"/work/app","line":"main"}]}""" });
        for (var n = 2; n < 5; n++) Send(new Entered("a", new(n, Entry.Said, "line " + n)));
        var home = views.Open(new("home"));
        var turned = views.Open(new("home", Pages: new Dictionary<string, int> { ["map/app"] = 1 }), held: home.Seq);
        Assert.Contains(turned.Rows, row => row.Id == "map/app");
        var same = views.Open(new("home", Pages: new Dictionary<string, int> { ["map/app"] = 1 }), held: turned.Seq);
        Assert.Equal((turned.Seq, 0, 0), (same.Seq, same.Rows.Count, same.Gone!.Count));
        var tail = views.Open(new("session/a", Tail: 1), held: same.Seq);
        var longer = views.Open(new("session/a", Tail: 2), held: tail.Seq);
        Assert.Equal(["place/session/a/earlier", "session/a/entry/3", "session/a/entry/4"], longer.Rows.Single(row => row.Kind == "page").Children);
        Assert.Equal(["line 3"], longer.Rows.Where(row => row.Kind == "entry").Select(row => row.Text));
    }

    [Fact]
    public void A_task_seen_only_by_its_title_arrives_whole_when_a_place_shows_it()
    {
        var session = views.Open(new("session/a"));
        Assert.Null(session.Rows.Single(r => r.Id == "task/t").Task);
        var home = views.Open(new("home"), held: session.Seq);
        Assert.NotNull(home.Rows.Single(r => r.Id == "task/t").Task);
    }

    [Fact]
    public void Returning_to_a_conversation_does_not_read_the_record_again()
    {
        var reads = new List<string>();
        var record = new List<(long Pos, Stored Message)>();
        var service = new ViewService((id, _, through) => { reads.Add(id); return record.Where(r => r.Pos <= through); }, clock);
        service.Watch.CaughtUp(0);
        long pos = 0;
        void Fold(SessionFact fact)
        {
            var stored = new Stored(++pos, null, clock.Now, fact.ToMessage());
            record.Add((pos, stored));
            service.Watch.Row(new(stored, pos, 0, 0, null, false, default, false));
        }
        foreach (var id in new[] { "a", "b" }) Fold(new Requested(id, "builder", new(), "work", id, null));
        service.Open(new("session/a"));
        service.Open(new("session/b"));
        Fold(new Entered("a", new(1, Entry.Brief, "while away")));
        Fold(new Streamed("a", "and typing"));
        var back = service.Open(new("session/a")).Rows;
        Assert.Equal(["a", "b"], reads);
        Assert.Contains(back, row => row.Text == "while away");
        Assert.Equal("and typing", back.Single(row => row.Kind == "stream").Text);
    }
}
