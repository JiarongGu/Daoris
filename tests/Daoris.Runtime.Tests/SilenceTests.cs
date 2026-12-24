using Daoris.Configuration;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>What the runtime puts on record when a session owes a sign of life (note 77).</summary>
public sealed class SilenceTests
{
    // A test's passes end before the first renewal of any lease. No other wait has these spans, so each names the watch's own.
    static readonly Policy Watch = new(Rig.Ending)
    {
        Silence = TimeSpan.FromSeconds(107), Look = TimeSpan.FromSeconds(13), SilenceAtWork = TimeSpan.FromSeconds(3 * 107),
    };

    /// <summary>One whole pass: the watch waits for the next only when it has done with this one.</summary>
    static async Task Pass(Rig rig, int passes = 1)
    {
        for (; passes > 0; passes--)
        {
            await rig.Advance(Watch.Silence);
            await rig.Clock.UntilWaiting(rig.Clock.Now + Watch.Silence, Patience.Token);
        }
    }

    static SessionFact.Silent[] Silences(Rig rig, string id) =>
        [.. rig.Record().Where(m => Rig.Written(Silent, id)(m)).Select(m => (SessionFact.Silent)SessionFact.Read(m.Message))];

    [Fact]
    public async Task A_silence_goes_on_record_once_and_only_the_sessions_own_sign_ends_it()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, midTurn: true);
        await using var rig = await Rig.Open(Watch, driver);
        var id = await rig.Running();
        var began = rig.Clock.Now;

        await Pass(rig);
        await rig.Call(Say, id, "are you there?");
        await rig.Until(Rig.Written(Taken, id));
        await Pass(rig, 3);

        // Words sent to it are no sign of its own, and a silence already told is not told again.
        Assert.Equal(began, Assert.Single(Silences(rig, id)).Since);
        // It is told and nothing else: the run and its turn go on (D45).
        Assert.False(driver.Interrupted.IsCompleted);
        Assert.DoesNotContain(rig.Record(), m => Rig.Written(TurnEnded, id)(m) || Rig.Written(Closed, id)(m));

        var spoke = rig.Clock.Now;
        driver.Current.Text("still here");
        await rig.Until(m => Rig.Written(Entered, id)(m) && m.Message.Body.Contains("still here"));
        await Pass(rig, 2);
        Assert.Equal([began, spoke], Silences(rig, id).Select(s => s.Since));
    }

    /// <summary>What a program does at a site is not in the reading, so its rest there is no news.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Programs_at_work_put_a_silence_off_but_not_for_ever(bool works, bool there)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, probe: true)
        {
            Accounts = new("WORK_HOME", (_, _, _, _) => Task.FromResult(new AccountReport(AccountPhase.SignedIn))) { SiteHome = "~/.work" },
        };
        var settings = System.Text.Json.Nodes.JsonNode.Parse(Rig.Machine())!;
        if (there) settings["accounts"] = System.Text.Json.Nodes.JsonNode.Parse($$"""{ "scripted": [{ "name": "day", "site": "{{FakeSites.Garden}}", "env": {} }] }""");
        await using var rig = await Rig.Open(settings.ToJsonString(), Watch, drivers: driver);
        if (there) rig.Processes.Sites = new();
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        var program = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("probe", async (io, killed) =>
        {
            program.SetResult(io);
            await Task.Delay(Timeout.Infinite, killed);
            return 0;
        });
        var id = await rig.Running();
        var began = rig.Clock.Now;
        var io = await program.Task.WaitAsync(Patience.Token);

        for (var passes = 0; Silences(rig, id).Length == 0; passes++)
        {
            Assert.InRange(passes, 0, 8);
            await rig.Advance(Watch.Silence);
            // It waits for the second reading once it has the first.
            await rig.Clock.UntilWaiting(rig.Clock.Now + Watch.Look, Patience.Token);
            if (works) io.Busy(Watch.Look);
            rig.Clock.Now += Watch.Look;
            await rig.Clock.UntilWaiting(rig.Clock.Now + Watch.Silence, Patience.Token);
        }

        var silence = Assert.Single(Silences(rig, id));
        Assert.Equal((1, there ? null : works, began), (silence.Programs!.Value, silence.Busy, silence.Since));
        Assert.Equal(works, rig.Clock.Now - began >= Watch.SilenceAtWork);
    }

    [Fact]
    public async Task A_run_with_no_program_left_has_lost_its_executor()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, probe: true);
        await using var rig = await Rig.Open(Watch, driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, _) => Task.FromResult(0));
        var id = await rig.Running();

        await rig.Advance(Watch.Silence);
        await rig.Advance(Watch.Look);
        await rig.Until(Rig.Written(Silent, id));

        Assert.Equal(0, Assert.Single(Silences(rig, id)).Programs);
    }

    [Fact]
    public async Task An_act_waiting_for_the_person_is_no_silence_and_counts_from_their_answer()
    {
        var driver = new Scripted(Rig.Provider, breaks: Scripted.Unfinished, handsBack: false, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), Watch, driver);
        var (id, _) = await rig.Start("build it");
        var ask = await rig.Asked();
        // The runtime reads the card before this later request, so every pass after it knows.
        await rig.Call(Context, id);

        await Pass(rig, 2);
        Assert.Empty(Silences(rig, id));

        var answered = rig.Clock.Now;
        await rig.Answer(ask, "once");
        await driver.Unsettled.Task.WaitAsync(Patience.Token);
        await rig.Call(Context, id);
        await Pass(rig);
        // The act was allowed and never came back. Nothing on record marked its start but the person's answer.
        Assert.Equal(answered, Assert.Single(Silences(rig, id)).Since);
    }

    [Fact]
    public async Task Time_the_machine_slept_through_is_nobodys_silence()
    {
        await using var rig = await Rig.Open(Watch, new Scripted(Rig.Provider, new TaskCompletionSource().Task));
        var id = await rig.Running();
        var began = rig.Clock.Now;
        await rig.Clock.UntilWaiting(began + Watch.Silence, Patience.Token);

        rig.Clock.Sleep(FakeClock.Lease / 2);
        await Pass(rig);
        Assert.Empty(Silences(rig, id));

        // Awake again it is given its whole time, and the last sign it gave is still the one told.
        await Pass(rig);
        Assert.Equal(began, Assert.Single(Silences(rig, id)).Since);
    }
}

/// <summary>Where a session stands, from its facts alone.</summary>
public sealed class StandingTests
{
    static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    static readonly ActId Act = new(1, 1, "a");
    static readonly SessionFact[] Turn =
    [
        new SessionFact.Requested("s", "builder", new("w"), "/work", "build", null),
        new SessionFact.Opened("s", 1, "builder", new("w"), null, 7),
        new SessionFact.Entered("s", new(1, Entry.Instructions, "")), new SessionFact.Entered("s", new(2, Entry.Brief, "build")),
        new SessionFact.Became("s", SessionState.Starting),
        new SessionFact.RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [new(1, 2)], 100, 0),
        new SessionFact.TurnStarted("s", 1, 1, 2), new SessionFact.Became("s", SessionState.Working),
    ];
    static readonly SessionFact Yields = new SessionFact.TurnEnded("s", 1, 1, new(1, "p", null, null, null), "yielded");
    static readonly SessionFact Idle = new SessionFact.Became("s", SessionState.WaitingOnPerson);

    // One fact a minute, so each time tells which fact it came from.
    static Session Fold(params SessionFact[] facts) => facts.Index().Aggregate((Session?)null,
        (s, f) => Session.Fold(s, f.Item, f.Index + 1, Start.AddMinutes(f.Index + 1)))!;

    static SessionFact.ActIntended Door(string door, string input) => new("s", Act, ActClass.Door, door, input, Catch.Decided);

    public static TheoryData<string, Stand, bool> Waits => new()
    {
        { "starting", Stand.Progressing, true }, { "room", Stand.Resource, false }, { "turn", Stand.Progressing, true },
        { "act", Stand.Progressing, true }, { "door", Stand.Progressing, true }, { "limit", Stand.Resource, true },
        { "reply", Stand.Person, false }, { "next", Stand.Progressing, true }, { "question", Stand.Colleague, true },
        { "helper", Stand.Colleague, false }, { "exit", Stand.Progressing, true }, { "done", Stand.Ended, false },
    };

    [Theory, MemberData(nameof(Waits))]
    public void Each_wait_has_its_own_name_and_only_some_owe_a_sign_of_life(string name, Stand stand, bool owes)
    {
        var later = Start.AddDays(1);
        SessionFact[] more = name switch
        {
            "act" => [new SessionFact.ActIntended("s", Act, ActClass.Run, null, "test", Catch.Decided)],
            "door" => [Door("build", "{}")],
            "limit" => [Yields, new SessionFact.Waiting("s", "day", null, true, 1, later), Idle],
            "reply" => [Yields, Idle],
            "next" => [Yields, Idle, new SessionFact.Entered("s", new(3, Entry.Message, "go on", From: Person))],
            "question" => [Door(Session.Ask, $$"""{"text":"which?","session":"9","deadline":"{{later:O}}"}"""),
                new SessionFact.ActEnded("s", Act, ActEnd.Done, new(3, Entry.ActResult, "13"), Question: 13), Yields, Idle],
            "helper" => [Door(Session.HelperStart, """{"brief":"read"}"""),
                new SessionFact.Requested("9", "reader", new("w"), "/work", "read", null, new("s", Act)), Yields, Idle],
            "exit" => [new SessionFact.Became("s", SessionState.Stopping)],
            "done" => [Yields, new SessionFact.Closed("s", "built"), new SessionFact.Became("s", SessionState.Done)],
            _ => [],
        };
        var session = name switch
        {
            "starting" => Fold(Turn[0]),
            "room" => Fold([.. Turn[..5], new SessionFact.Became("s", SessionState.Queued)]),
            _ => Fold([.. Turn, .. more]),
        };

        var standing = Standing.Of(session);

        Assert.Equal(stand, standing.Is);
        Assert.Equal(name, standing.Reason);
        Assert.Equal(name is "question" or "helper" ? "session/9" : name is "limit" ? "day" : name is "door" ? "build" : name is "act" ? "Run" : null, standing.On);
        var owed = Standing.Owed(session, new());
        Assert.Equal(owes, owed.HasValue);
        // A wait with an end owes its waking from then. Every other sign is owed from the last fact.
        if (owes) Assert.Equal(name is "limit" or "question" ? later : session.Vitals.Sign > standing.Since ? session.Vitals.Sign : standing.Since, owed);
        // A held act is the person's, whatever it is. Nothing else changes for a card.
        var asked = Standing.Of(session, Start);
        Assert.Equal(standing.Is == Stand.Progressing ? Stand.Person : stand, asked.Is);
    }

    [Fact]
    public void A_silence_holds_only_for_what_came_before_it()
    {
        var working = Fold(Turn);
        var told = new SessionFact.Silent("s", working.Vitals.Sign, working.Vitals.Seq) { Programs = 2 };
        Session After(Session s, SessionFact fact) => Session.Fold(s, fact, s.Vitals.Seq + 10, Start.AddHours(1));

        var silent = After(working, told);
        Assert.Equal((Stand.Unresponsive, "turn"), (Standing.Of(silent).Is, Standing.Of(silent).Reason));
        Assert.Null(Standing.Owed(silent, new()));
        Assert.Equal(Stand.Unresponsive, Standing.Of(After(silent, new SessionFact.Entered("s", new(3, Entry.Message, "there?", From: Person), 1))).Is);
        Assert.Equal(Stand.Lost, Standing.Of(After(working, told with { Programs = 0 })).Is);
        // It spoke before the silence reached the record.
        var spoke = After(working, new SessionFact.Streamed("s", "still"));
        Assert.Equal(Stand.Progressing, Standing.Of(After(spoke, told)).Is);
        Assert.Equal(Stand.Progressing, Standing.Of(After(silent, new SessionFact.Streamed("s", "still"))).Is);
    }
}
