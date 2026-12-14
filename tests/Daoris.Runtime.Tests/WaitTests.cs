using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class WaitTests
{
    const string Role = "work.ask.reviewer@1", Direct = "work.ask@1", Answered = "session.answered@1";
    const string Settings = """
        {
          "version": 1,
          "doors": { "ask": { "kind": "act.ask@1", "is": "tool" }, "review": { "kind": "work.ask.reviewer@1", "is": "own" } },
          "queues": { "reviews": "work.ask.reviewer@1" },
          "defaults": { "cast": { "provider": "scripted" } },
          "roles": { "reviewer": { "queues": { "reviews": true }, "cast": { "provider": "second" } } }
        }
        """;

    static Scripted Held(string provider = Rig.Provider) => new(provider, new TaskCompletionSource().Task, handsBack: false);

    static async Task<Stored> Ran(Rig rig, string id, int turn) =>
        (await rig.Until(m => Rig.Written(TurnRan, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == turn))[^1];

    static async Task<long> Ask(Rig rig, Scripted driver, string id, DateTimeOffset deadline, string? session = null)
    {
        await Ran(rig, id, 1);
        const string text = "what changed?";
        var body = session is null ? JsonSerializer.Serialize(new { text, role = "reviewer", deadline }) : JsonSerializer.Serialize(new { text, session, deadline });
        driver.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, "ask", body));
        var outcome = Rig.Body((await rig.Until(Rig.Written(ActOutcome, id)))[^1]);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());
        var question = long.Parse(outcome["result"]!["text"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        return question;
    }

    static long Consumer(Rig rig, string id) => Rig.Body(rig.Record().Last(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();

    [Fact]
    public async Task A_question_already_on_the_role_queue_is_taken_after_the_brief_and_an_empty_reply_never_repeats_the_briefs_text()
    {
        var driver = Held("second");
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var request = rig.Call(Role, "reviewer", "check");
        await rig.Until(m => m.Message.Kind == Role);
        var (id, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, id, 1);
        driver.Current.Report(new Report.Text("from the brief"));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var next = Ran(rig, id, 2);
        Assert.Same(next, await Task.WhenAny(next, request));
        Assert.Equal(["review", "check"], driver.Turns.Select(t => t.Input.Text));
        driver.Current.Report(new Report.TurnEnded("yielded"));
        var answer = (await request).Reply!;
        Assert.Equal((Consumer(rig, id), "work.answer@1", ""), (answer.From, answer.Message.Kind, answer.Message.Body));
        Assert.True(rig.Record().First(Rig.Written(TurnEnded, id)).Seq < (await next).Seq);
    }

    [Fact]
    public async Task The_ask_door_carries_the_target_text_and_deadline_together()
    {
        var driver = Held();
        await using var rig = await Rig.Open(Settings, drivers: driver);
        var (id, _) = await rig.Start("build");
        await Ran(rig, id, 1);
        var door = driver.Starts.Single().Doors["ask"];
        var args = JsonSerializer.SerializeToElement(new { text = "check?", session = id, deadline = rig.Clock.Now + Rig.Ending });
        Assert.True(JsonElement.DeepEquals(args, JsonSerializer.Deserialize<JsonElement>(door.ReadInput(args))));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { text = "check?", role = "r", session = id, deadline = rig.Clock.Now })));
    }

    [Fact]
    public async Task A_roles_first_free_reader_renews_the_take_past_the_deadline_and_its_last_text_waits_for_the_askers_next_turn()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + Rig.Ending);
        var work = (await rig.Until(m => m.Message.Kind == Role))[^1];
        Assert.Equal((Consumer(rig, id), q), (work.From, work.Message.Re));
        await rig.Call(Say, id, "keep building");
        await Ran(rig, id, 2);
        var (review, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, review, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(rig, review, 2);
        Assert.Equal("what changed?", second.Turns.Last().Input.Text);
        for (var i = 0; i < 3; i++)
        {
            rig.Clock.Now += FakeClock.Lease / 2;
            await rig.Call(Context, review);
        }
        second.Current.Report(new Report.Text("draft"));
        second.Current.Report(new Report.Text("a new test"));
        second.Current.Report(new Report.Thought("private"));
        second.Current.Report(new Report.TurnEnded("yielded"));
        var answer = (await rig.Until(Rig.Written(Answered, id)))[^1];
        Assert.Equal(q, answer.Message.Re);
        first.Current.Report(new Report.TurnEnded("yielded"));
        await Ran(rig, id, 3);
        Assert.Equal(["build", "keep building", "a new test"], first.Turns.Select(t => t.Input.Text));
    }

    [Fact]
    public async Task A_say_wins_the_idle_read_and_work_about_that_session_times_out_while_it_is_busy()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("help", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await rig.Until(Rig.Became(target, SessionState.WaitingOnPerson));
        await rig.Call(Say, target, "other work");
        await Ran(rig, target, 2);
        var (id, _) = await rig.Start("build");
        var deadline = rig.Clock.Now + Rig.Ending;
        var q = await Ask(rig, first, id, deadline, target);
        await rig.Advance(Rig.Ending);
        await Ran(rig, id, 2);
        var work = rig.Record().Single(m => m.Message.Kind == Direct);
        Assert.Equal((Consumer(rig, target), deadline, q), (work.Message.About, work.Message.Deadline, work.Message.Re));
        Assert.Equal(Kinds.TimedOut, first.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task The_gate_can_deny_the_work_even_when_the_door_is_allowed()
    {
        var first = Held();
        var settings = Settings.Replace("\"defaults\": {", "\"defaults\": { \"doors\": { \"review\": false },");
        await using var rig = await Rig.Open(settings, drivers: first);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease);
        await Ran(rig, id, 2);
        var record = rig.Record();
        Assert.Equal(q, record.Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Contains(Kinds.Refused, first.Turns.Last().Input.Text);
        Assert.Equal(Consumer(rig, id), record.Single(m => m.Message.Kind == Role).From);
    }

    [Fact]
    public async Task A_parked_target_takes_its_own_question_and_stopping_the_taker_interrupts_the_asker()
    {
        var (first, second) = (Held(), Held("second"));
        await using var rig = await Rig.Open(Settings, null, first, second);
        var (target, _) = await rig.Start("review", role: "reviewer");
        await Ran(rig, target, 1);
        second.Current.Report(new Report.TurnEnded("yielded"));
        await Park(rig, target);
        var (id, _) = await rig.Start("build");
        var q = await Ask(rig, first, id, rig.Clock.Now + FakeClock.Lease, target);
        await Ran(rig, target, 2);
        Assert.Equal("what changed?", second.Turns.Last().Input.Text);
        await rig.Call(Stop, target);
        await Ran(rig, id, 2);
        Assert.Equal(q, rig.Record().Single(Rig.Written(Answered, id)).Message.Re);
        Assert.Equal(Kinds.Interrupted, first.Turns.Last().Input.Text);
    }

    static async Task Park(Rig rig, string id)
    {
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Interrupt, id);
        var timer = Assert.Single(rig.Record(), Rig.Written("runtime.park@1", id).Invoke);
        rig.Clock.Now = timer.Message.Due!.Value;
        await rig.Until(Rig.Written(RunClosed, id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Parking_gives_the_place_to_the_next_session_and_a_message_or_reset_reopens_from_the_mark(bool reset)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), driver, new Scripted("short"));
        var (id, _) = await rig.Start("build");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var (other, _) = await rig.Start("short", new("short"));
        await rig.Until(Rig.Became(other, SessionState.Queued));
        await Park(rig, id);
        await rig.Until(Rig.Became(other, SessionState.Done));
        Assert.True(driver.Disposed.Task.IsCompleted);
        if (reset)
        {
            await rig.Window.SendAsync(new Message("work.reset@1", id) { About = Consumer(rig, id), Due = rig.Clock.Now + Rig.Ending, Body = "ready" });
            await rig.Advance(Rig.Ending);
        }
        else await rig.Call(Say, id, "ready");
        await Ran(rig, id, 2);
        Assert.Equal("mark", driver.Starts.Last().Mark);
        Assert.Equal("ready", driver.Turns.Last().Input.Text);
        Assert.Single(rig.Record(), Rig.Written(Opened, id).Invoke);
    }

    [Fact]
    public async Task An_open_question_is_reissued_from_a_new_consumer_with_only_the_time_left_and_a_timeout_wakes_the_asker_once()
    {
        var driver = Held();
        await using var first = await Rig.Open(Settings, drivers: driver);
        var deadline = first.Clock.Now + FakeClock.Lease;
        var (id, _) = await first.Start("build");
        var q = await Ask(first, driver, id, deadline);
        await first.Until(m => m.Message.Kind == Role);
        await Park(first, id);
        await using var again = await first.Restart(driver);
        await again.Until(m => m.Message.Kind == Role);
        var work = again.Record().Where(m => m.Message.Kind == Role).ToList();
        Assert.Equal(2, work.Select(m => m.From).Distinct().Count());
        Assert.All(work, m => Assert.Equal((q, deadline), (m.Message.Re, m.Message.Deadline)));
        await again.Advance(deadline - again.Clock.Now);
        await Ran(again, id, 2);
        Assert.Equal(["build", Kinds.TimedOut], driver.Turns.Select(t => t.Input.Text));
        await using var last = await again.Restart(new Scripted(Rig.Provider), Rig.Machine());
        await last.Until(Rig.Became(id, SessionState.Done));
        Assert.Equal(2, last.Record().Count(m => m.Message.Kind == Role));
    }
}
