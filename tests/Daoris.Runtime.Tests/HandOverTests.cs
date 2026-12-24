using System.Text;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>The person hands a session's unfinished work to the next cast its role allows (note 41).</summary>
public sealed class HandOverTests
{
    readonly Scripted builder = Held(), other = Held("second");

    [Fact]
    public async Task The_next_maker_continues_the_same_session_with_the_persons_reply_after_the_old_run_has_closed()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        var waiting = await rig.Yield(id, builder.Current, "which colour?");
        await rig.SayAndRun(id, "the blue one", 2);
        var busy = await rig.Call(Move, id);
        Assert.Contains("a turn of it is running", busy.Reply!.Message.Text);
        await rig.Yield(id, builder.Current, "noted, blue", waiting);

        var answer = await rig.Call(Move, id);

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var moved = await Decision(rig, id, Moved);
        var body = Rig.Body(moved);
        Assert.Equal(("scripted", "second", true), (body["from"]!["provider"]!.ToString(), body["to"]!["provider"]!.ToString(), body["byPerson"]!.GetValue<bool>()));
        var started = (await rig.Until(Rig.Written(TurnStarted, id), moved.Seq))[^1];
        await rig.Ran(id, 3);
        var start = Assert.Single(other.Starts);
        Assert.Equal(["build", "which colour?", "the blue one", "noted, blue"], start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        var first = builder.Starts.Single();
        Assert.Equal((first.Session, first.Folder, first.Own), (start.Session, start.Folder, start.Own));
        Assert.Equal(first.Doors.Keys, start.Doors.Keys);
        var record = rig.Record();
        var closed = record.Single(Rig.Written(RunClosed, id));
        var opening = record.Last(Rig.Written(RunOpened, id));
        Assert.True(moved.Seq < closed.Seq && closed.Seq < opening.Seq && opening.Seq < started.Seq);
        Assert.Equal(2, builder.Turns.Count);
    }

    [Fact]
    public async Task The_next_maker_takes_over_the_place_while_another_session_waits_for_room()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        rig.Load.MemoryAvailable = 0;
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        var (waiting, _) = await rig.Start("later", until: SessionState.Queued);

        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);

        await rig.Ran(id, 2).WaitAsync(TimeSpan.FromSeconds(15));
        var record = rig.Record();
        Assert.Equal([Rig.Provider, "second"], record.Where(m => Rig.Written(Admission.AdmissionService.Ask, id)(m))
            .Select(m => ((Value.Text)m.Message.Attrs["key"]!).V));
        Assert.DoesNotContain(record, Rig.Written(RunOpened, waiting).Invoke);
    }

    [Theory]
    [InlineData(null, "names no other cast")]
    [InlineData("""{"provider":"second","account":"off"}""", "second/model-that-ran is not ready: no account ready")]
    [InlineData("""{"provider":"scripted"}""", "is the cast already working")]
    public async Task Without_a_ready_cast_the_hand_over_is_refused_with_why_and_the_session_goes_on(string? next, string why)
    {
        var settings = next is null ? Accounts : Next(next).Replace("\"name\": \"spare\"", "\"name\": \"spare\", \"enabled\": false");
        await using var rig = await Rig.Open(settings, null, builder, other);
        var id = await rig.Running(cast: new(Rig.Provider, Account: "day"));
        await rig.Yield(id, builder.Current, "done for now");

        var refused = await rig.Call(Move, id);

        Assert.Equal(Refused, refused.Reply?.Message.Kind);
        Assert.True(refused.Reply!.Message.Text!.Contains(why), refused.Reply.Message.Text);
        Assert.Contains("goes on as it was", refused.Reply.Message.Text);
        Assert.Equal(Value.Of(next is null ? "none" : "unavailable"), refused.Reply.Message.Attrs["move"]);
        await rig.SayAndRun(id, "carry on", 2);
        Assert.Equal("carry on", builder.Turns.Last().Input.Text);
        Assert.Empty(other.Starts);
        Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
    }

    [Fact]
    public async Task A_parked_session_whose_run_has_ended_hands_over_from_its_record()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await Park(rig, id);

        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);

        Assert.Equal(2, Rig.Body(await rig.Ran(id, 2))["run"]!.GetValue<int>());
        Assert.Equal(["build", "drafted"], Assert.Single(other.Starts).Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        Assert.Single(builder.Starts);
    }

    // The same maker goes on from what its own program remembers. The next one has to read everything, all of it from the one long turn, and opens what it
    // needs from its folder where its role lets it read files.
    [Theory, ClassData(typeof(Both))]
    public async Task The_next_maker_has_the_newest_files_before_it_and_the_same_one_is_not_made_to_start_again(bool reads)
    {
        var first = new Scripted(Rig.Provider, new TaskCompletionSource().Task, resumes: true, handsBack: false);
        var settings = JsonNode.Parse(reads ? Rig.Machine() : Rig.Machine(false, (ActClass.Read, "false")))!;
        settings["defaults"]!["cast"]!["next"] = new JsonArray(new JsonObject { ["provider"] = "second" });
        await using var rig = await Rig.Open(settings.ToJsonString(), null, first, other);
        var id = await rig.Running();
        await rig.Files.CreateFolderAsync(FilePath.Parse(first.Starts.Single().Folder));
        static string File(int n) => $"File {n}: " + new string('x', 2_000);
        for (var n = 1; n <= 3; n++)
        {
            first.Current.Report(new Report.ActProposed(new(1, 1, $"{n}"), ActClass.Run, null, $"cat {n}.md"));
            first.Current.Report(new Report.ActDone(new(1, 1, $"{n}"), File(n), 24_000));
        }
        await rig.Yield(id, first.Current, "read");
        await Park(rig, id);
        await rig.SayAndRun(id, "go on", 2);
        Assert.Equal((2, 0), (first.Starts.Count, first.Starts.Last().Window.Length));
        await rig.Yield(id, first.Current, "gone on", rig.Record()[^1].Seq);

        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);
        await rig.Ran(id, 3);
        var start = Assert.Single(other.Starts);
        var files = start.Window.Where(e => e.Kind == Entry.ActResult).ToArray();
        Assert.Equal(File(3), files[2].Text);
        for (var n = 1; n <= 2; n++)
            if (reads) Assert.Equal(File(n), Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(start.Folder) / files[n - 1].Whole!.Place))!));
            else Assert.Equal(File(n), files[n - 1].Text);
        Assert.Equal(["read", "go on", "gone on"], start.Window.Where(e => e.Kind is Entry.Said or Entry.Message).Select(e => e.Text));
    }

    // Whoever reads a context is told of one agent at a time. Its maker's count outlives its program. Between two agents, neither the size nor the count
    // of the one that left stands beside the point where the one that comes will make room.
    [Fact]
    public async Task The_context_keeps_the_last_count_after_the_program_and_tells_a_handover_by_the_agent_that_comes()
    {
        TaskCompletionSource opening = new(TaskCreationOptions.RunContinuationsAsynchronously), ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new Scripted("second", new TaskCompletionSource().Task, handsBack: false, opened: (_, _) => opening.SetResult()) { BeforeReady = ready.Task };
        await using var rig = await Rig.Open(Next("""{"provider":"second","model":"model-asked"}"""), null, builder, second);
        var id = await rig.Running();
        async Task<string> Told()
        {
            var view = Rig.Body((await rig.Call(Context, id)).Reply!);
            return $"counted {view["live"]?["tokens"]?.ToString() ?? "none"} of {view["window"]}, {view["limit"]} for the work, room made at {view["compactAt"]}";
        }
        builder.Current.Fill(9_000, 200_000);
        await rig.Yield(id, builder.Current, "drafted");
        await Park(rig, id);
        var parked = await Told();

        await rig.Call(Move, id);
        await opening.Task.WaitAsync(Patience.Token);
        var between = await Told();
        ready.SetResult();
        await rig.Ran(id, 2);

        Assert.Equal(["counted 9000 of 200000, 195904 for the work, room made at 156723", "counted none of 16000, 11904 for the work, room made at 9523"], [parked, between]);
    }

    [Fact]
    public async Task A_waiting_session_can_change_after_restart_without_a_live_consumer()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await Park(rig, id);
        await using var again = await rig.Restart();
        var moved = await again.Call(Move, id).WaitAsync(TimeSpan.FromSeconds(6));
        Assert.True(moved.Reply!.Message.Kind == CarriedOut, moved.Reply.Message.Text);
        await again.Ran(id, 2);
        Assert.Equal(id, Assert.Single(other.Starts).Session);
    }

    const string Second = """{"provider":"second"}""", First = """{"provider":"scripted"}""";
    static readonly Policy NoRetry = new(Rig.Ending, Retries: 0);

    static string Off(string settings, string account) => settings.Replace($"\"name\": \"{account}\"", $"\"name\": \"{account}\", \"enabled\": false");

    static string Name(Stored moved, string end) => Rig.Body(moved)[end]!["account"] is { } account
        ? $"{Rig.Body(moved)[end]!["provider"]}/{account}" : Rig.Body(moved)[end]!["provider"]!.ToString();

    static void Die(Scripted driver, string why = "crashed") => driver.Current.Report(new Report.RunEnded(why, 1));

    [Fact]
    public async Task A_cast_whose_driver_keeps_dying_hands_its_unfinished_turn_to_the_next_cast_and_never_gets_it_back()
    {
        await using var rig = await Rig.Open(Off(Next($"{Second},{First}"), "spare"), NoRetry, builder, other);
        var id = await rig.Running();
        builder.Current.Text("half of it");
        Die(builder);

        var moved = await Decision(rig, id, Moved);

        Assert.Equal(("scripted/day", "second/night", "its run ended: crashed"), (Name(moved, "from"), Name(moved, "to"), Rig.Body(moved)["failed"]!.ToString()));
        await rig.Ran(id, 2);
        Assert.Equal(["build", "half of it"], Assert.Single(other.Starts).Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);

        Die(other, "crashed too");

        Assert.Contains("crashed too", (await rig.Until(Rig.Became(id, SessionState.Stopped), moved.Seq))[^1].Message.Body);
        Assert.Single(builder.Starts);
        Assert.Single(other.Starts);
    }

    [Theory]
    [InlineData(null, null, "spare")]
    [InlineData("day", null, null)]
    [InlineData("day", """["account","agent"]""", "night")]
    [InlineData(null, """["wait"]""", null)]
    [InlineData(null, """["account","stop"]""", "spare")]
    public async Task Work_leaves_a_failed_cast_only_for_one_its_pin_and_role_allow(string? pin, string? onLimit, string? account)
    {
        var settings = onLimit is null ? Accounts : Next(Second).Replace("\"defaults\": {", $"\"defaults\": {{ \"onLimit\": {onLimit},");
        await using var rig = await Rig.Open(settings, NoRetry, builder, other);
        var id = await rig.Running(cast: pin is null ? null : new(Rig.Provider, Account: pin));
        Die(builder);

        if (account is not null) Assert.EndsWith($"/{account}", Name(await Decision(rig, id, Moved), "to"));
        else
        {
            await rig.Until(Rig.Became(id, SessionState.Stopped));
            Assert.Empty(other.Starts);
        }
    }

    [Theory]
    [InlineData(Outage.Passing)]
    [InlineData(Outage.Lasting)]
    [InlineData(null)]
    public async Task A_turn_the_provider_could_not_serve_goes_on_with_the_next_cast_and_one_it_refused_waits(Outage? outage)
    {
        await using var rig = await Rig.Open(Off(Next(Second), "spare"), null, builder, other);
        var id = await rig.Running();

        builder.Current.Report(Report.TurnEnded.ProviderFailure(1, "why", outage));

        if (outage is not null)
        {
            Assert.Equal("why", Rig.Body(await Decision(rig, id, Moved))["failed"]!.ToString());
            await rig.Ran(id, 2);
            Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        }
        else
        {
            await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
            Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
        }
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_conversation_whose_account_is_gone_goes_on_with_the_next_cast_or_keeps_the_message_until_it_is_back(bool listed)
    {
        var settings = listed ? Next(Second) : Accounts;
        await using var rig = await Rig.Open(settings, null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await using var away = await rig.Restart(machine: Off(Off(settings, "day"), "spare"));

        await away.Call(Say, id, "the blue one");

        if (listed)
        {
            await away.Ran(id, 2);
            Assert.Equal(["build", "drafted"], Assert.Single(other.Starts).Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
            Assert.Equal("the blue one", Assert.Single(other.Turns).Input.Text);
            return;
        }
        Assert.Contains("no account ready", (await away.Until(Rig.Became(id, SessionState.Stopped)))[^1].Message.Body);
        await using var back = await away.Restart(machine: settings);
        Assert.Equal(CarriedOut, (await back.Call(Resume, id)).Reply?.Message.Kind);
        await back.Ran(id, 2);
        Assert.Equal("the blue one", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_run_that_dies_while_nothing_is_asked_of_it_is_opened_again_by_the_next_message()
    {
        await using var rig = await Rig.Open(Accounts, NoRetry, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        Die(builder);
        await rig.Until(Rig.Written(RunClosed, id));

        await rig.SayAndRun(id, "the blue one", 2);

        Assert.Equal(2, builder.Starts.Count);
        Assert.Equal("the blue one", builder.Turns.Last().Input.Text);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(Moved, id)(m) || Rig.Written(Closed, id)(m));
    }

    [Fact]
    public void A_new_cast_that_cannot_be_prepared_returns_the_work_to_the_cast_it_left()
    {
        Cast from = new("scripted", "asked", "day"), to = new("second", "asked");
        var s = Rig.Fold(new Session("s") { Role = "builder", Consumer = 7 },
            new SessionFact.Moved("s", from, to, LimitStep.Agent, false, []) { ByPerson = true });

        var step = Machine.On(s, null, new Input.Unprepared("second needs sign-in"));

        var back = Assert.IsType<SessionFact.Moved>(Assert.Single(step.Written));
        Assert.Equal((to, from, "second needs sign-in", false), (back.From, back.To, back.Back, back.ByPerson));
        Assert.Equal(from, Assert.IsType<Do.Prepare>(Assert.Single(step.Then)).Asked);
        var unserved = Machine.On(s, null, new Input.Unserved(new(to, Configuration.Obstacle.Driver, "has no driver here")));
        var kept = Assert.IsType<SessionFact.Moved>(Assert.Single(unserved.Written));
        Assert.Equal((from, to), (kept.To, kept.Unfit?.Cast));
        var again = Machine.On(Rig.Fold(s, back), null, new Input.Unprepared("day needs sign-in"));
        Assert.Contains(again.Written, f => f is SessionFact.Became { State: SessionState.Failed });
    }

    [Fact]
    public void Work_back_with_its_first_cast_gives_its_place_up_only_to_wait_out_a_limit()
    {
        Cast from = new("scripted", "asked", "day"), to = new("second", "asked");
        var s = Rig.Fold(new Session("s") { Role = "builder", Consumer = 7 },
            new SessionFact.Moved("s", from, to, LimitStep.Agent, false, []),
            new SessionFact.Moved("s", to, from, LimitStep.Agent, false, []) { Back = "second needs sign-in" });
        var opened = new SessionFact.Opened("s", 1, "builder", new("w"), from, 7);

        Assert.IsType<Do.Admit>(Assert.Single(Machine.On(s, null, new Input.Prepared(opened)).Then));
        var spent = Machine.On(s, null, new Input.Prepared(opened, Spent: new("s", "day", null, true, 1, default)));

        Assert.Contains(spent.Then, a => a is Do.Leave);
        Assert.DoesNotContain(spent.Then, a => a is Do.Admit);
    }

    [Theory]
    [InlineData(SessionState.Working, true, "a turn of it is running: interrupt it first")]
    [InlineData(SessionState.Starting, false, "it is not waiting for you")]
    [InlineData(SessionState.Stopped, false, "it is stopped")]
    [InlineData(SessionState.WaitingOnPerson, false, null)]
    public void Only_a_session_waiting_for_the_person_can_be_handed_over(SessionState state, bool turning, string? why)
    {
        var run = new SessionFact.RunOpened("s", 1, new("scripted"), null, Opening.Cold, Seeding.Native, [], 100, 0);
        var s = new Session("s") { State = state, Turning = turning, Resident = true, Runs = [run] };
        Assert.Equal(why, Machine.Refusal(s, new Verb.Move()));
    }
}
