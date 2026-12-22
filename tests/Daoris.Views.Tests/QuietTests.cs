using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

/// <summary>Work has no total time limit. A long silence from a session that is working and waits on nothing
/// shows by itself on its row and its task, and the next real progress clears it.</summary>
public sealed class QuietTests
{
    static readonly Cast cast = new("first", "requested", Account: "day");

    static void Working(Action<SessionFact> send, string session)
    {
        send(new Requested(session, "builder", new(), "/work", "work", cast));
        send(new RunOpened(session, 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        send(new Became(session, SessionState.Working));
    }

    static Row Session(IEnumerable<Row> rows, string id) => rows.Single(r => r.Id == $"session/{id}");

    [Fact]
    public async Task A_silent_working_session_shows_on_the_open_watch_and_clears_on_progress()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        fold(TaskFacts.Open("a"));
        Working(Send, "s");
        fold(new("task.claimed@1", "a") { Body = "s" });
        var progress = clock.Now;
        var working = Session(views.Open(new("home")).Rows, "s");
        Assert.Equal("views.state.Working", working.Detail!.Key);

        // Readings of usage and fill are not progress.
        clock.Now += ViewService.QuietAfter / 2;
        Send(new AccountUsed("s", 1, "day", new("allowed", null, Window: "hour")));
        views.Paint();
        clock.Now = progress + ViewService.QuietAfter - TimeSpan.FromSeconds(1);
        Assert.False(views.Changed.IsCompleted);
        Assert.Null(Session(views.Open(new("home")).Rows, "s").Quiet);

        // No message arrives and nobody refreshes: the open watch is told.
        clock.Now = progress + ViewService.QuietAfter;
        Assert.True(views.Changed.IsCompleted);
        var changed = views.Paint()!.Upsert;
        var quiet = Session(changed, "s");
        var blocker = Assert.Single(changed.Single(row => row.Id == "task/a").Task!.Blockers);
        Assert.Equal(quiet.Id, blocker.Target);
        Assert.Equal(quiet.Detail, blocker.Words);
        Assert.Null(blocker.Next);
        Assert.Equal("views.quiet", quiet.Detail!.Key);
        Assert.Equal(progress, quiet.Quiet);
        Assert.Equal(SessionSection.Active, quiet.Section);
        // The person's usual interventions stay; the silence adds no retry of its own.
        Assert.Equal(working.Acts, quiet.Acts);
        Assert.Contains("stop", quiet.Acts);
        Assert.Null(quiet.Until);

        // It is no failure: it stays quiet however long it lasts, without being stopped or retried.
        clock.Now += TimeSpan.FromDays(2);
        Assert.Equal("views.quiet", Session(views.Open(new("home")).Rows, "s").Detail!.Key);

        clock.Now += TimeSpan.FromMinutes(1);
        var resumed = clock.Now;
        Send(new Streamed("s", "still thinking"));
        await views.Changed;
        var updated = views.Paint()!.Upsert;
        var back = Session(updated, "s");
        Assert.Empty(updated.Single(row => row.Id == "task/a").Task!.Blockers);
        Assert.Equal("views.state.Working", back.Detail!.Key);
        Assert.Null(back.Quiet);

        clock.Now = resumed + ViewService.QuietAfter;
        Assert.Equal(resumed, Session(views.Paint()!.Upsert, "s").Quiet);
    }

    [Fact]
    public void Account_resets_and_silence_wake_the_same_view_in_deadline_order()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        Working(fact => fold(fact.ToMessage()), "s");
        var quiet = clock.Now + ViewService.QuietAfter;
        var first = quiet.AddSeconds(-1);
        var last = quiet.AddSeconds(1);
        views.Accounts([new("first", "HOME", [new("day", true, new(AccountPhase.SignedIn,
            Usage: [new("allowed", first, Window: "hour"), new("allowed", last, Window: "week")]),
            ReadAt: clock.Now, Home: "/day")])]);
        views.Open(new("home"));
        foreach (var at in new[] { first, quiet, last })
        {
            clock.Now = at;
            Assert.Equal(at == quiet ? "session/s" : "accounts", Assert.Single(views.Paint()!.Upsert).Id);
        }
    }

    [Fact]
    public void A_session_waiting_for_a_reason_or_already_ended_never_reads_as_quiet()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Working(Send, "act");
        Send(new ActIntended("act", new(1, 1, "build"), ActClass.Run, null, "dotnet test", Catch.Seen));
        Send(new Became("act", SessionState.Acting));
        Working(Send, "person");
        Send(new Became("person", SessionState.WaitingOnPerson, "question"));
        Working(Send, "limit");
        Send(new TurnEnded("limit", 1, 1, null, "limited"));
        Send(new Waiting("limit", "day", clock.Now.AddHours(3), false, 1, clock.Now.AddHours(3)));
        Send(new Became("limit", SessionState.WaitingOnPerson));
        Working(Send, "stopped");
        Send(new Became("stopped", SessionState.Stopped));
        Working(Send, "quiet");
        views.Open(new("home"));

        clock.Now += ViewService.QuietAfter * 3;
        var rows = views.Paint()!.Upsert;
        Assert.Equal("views.quiet", Session(rows, "quiet").Detail!.Key);
        foreach (var id in new[] { "act", "person", "limit", "stopped" })
        {
            var row = Session(views.Open(new("home")).Rows, id);
            Assert.Null(row.Quiet);
            Assert.NotEqual("views.quiet", row.Detail?.Key);
        }
        Assert.Equal("views.reset", Session(views.Open(new("home")).Rows, "limit").Detail!.Key);
    }

    [Fact]
    public void A_restarted_window_shows_the_silence_from_the_recorded_progress()
    {
        var clock = new FakeClock();
        var record = new List<(long Pos, Kernel.Stored Message)>();
        var progress = clock.Now;
        long pos = 0;
        Working(fact => record.Add((++pos, new(pos, null, progress, fact.ToMessage()))), "s");
        clock.Now += ViewService.QuietAfter + TimeSpan.FromMinutes(5);

        using var views = new ViewService((_, _, through) => record.Where(r => r.Pos <= through), clock);
        foreach (var (at, stored) in record) views.Watch.Row(new(stored, at, 0, 0, null, false, default, false));
        views.Watch.CaughtUp(pos);
        var row = Session(views.Open(new("home")).Rows, "s");
        Assert.Equal("views.quiet", row.Detail!.Key);
        Assert.Equal(progress, row.Quiet);
    }
}
