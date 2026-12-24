using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

// First failures, seen before the change (block 77).
public sealed class OversightProbe
{
    static readonly Cast cast = new("first", "requested", Account: "day");

    static void Working(Action<SessionFact> send, string session, Parent? parent = null)
    {
        send(new Requested(session, "builder", new(), "/work", "work", cast, parent));
        send(new RunOpened(session, 1, cast, null, Opening.Cold, Seeding.Native, [], null, 0));
        send(new Became(session, SessionState.Working));
    }

    static Row Session(IEnumerable<Row> rows, string id) => rows.Single(r => r.Id == $"session/{id}");

    [Fact]
    public void A_program_that_never_returns_shows_somewhere()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Working(Send, "s");
        Send(new ActIntended("s", new(1, 1, "build"), ActClass.Run, null, "dotnet test", Catch.Seen));
        Send(new Became("s", SessionState.Acting));
        views.Open(new("home"));
        clock.Now += TimeSpan.FromHours(6);
        Assert.NotNull(Session(views.Open(new("home")).Rows, "s").Quiet);
    }

    [Fact]
    public void A_session_waiting_for_its_helper_does_not_ask_the_person()
    {
        var (views, fold) = SnapshotTests.Watch(new FakeClock());
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Working(Send, "s");
        Send(new ActIntended("s", new(1, 1, "help"), ActClass.Door, RuntimeProtocol.HelperDoor, "{}", Catch.Decided));
        Working(Send, "h", new("s", new(1, 1, "help")));
        Send(new TurnEnded("s", 1, 1, new(1, "first", null, "m", null), "yielded"));
        Send(new Became("s", SessionState.WaitingOnPerson));
        var row = Session(views.Open(new("home")).Rows, "s");
        Assert.NotEqual(SessionSection.NeedsYou, row.Section);
    }

    [Fact]
    public void A_message_sent_to_a_silent_agent_does_not_hide_its_silence()
    {
        var clock = new FakeClock();
        var (views, fold) = SnapshotTests.Watch(clock);
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Working(Send, "s");
        views.Open(new("home"));
        clock.Now += TimeSpan.FromMinutes(30);
        Send(new Entered("s", new(3, Entry.Message, "Are you there?", From: RuntimeProtocol.Person)));
        Assert.NotNull(Session(views.Open(new("home")).Rows, "s").Quiet);
    }
}
