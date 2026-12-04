using Daoris.Kernel.Tests;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>An agent session is admitted by the scheduler at the one door (`AgentFleet.StartAsync`), on the machine a test reads and the accounts' own limits; the assistant's turn is not.</summary>
[Trait("Category", "Process")]
public class SessionAdmissionTests
{
    static StartRequest Asked(StartRequest request, string session = "s1", string role = "builder") =>
        request with { For = new Seating(session, "repo", role, TimeSpan.FromMinutes(30), WaitsForMaker: true) };

    static Ask Check() => new(Ask.Session, "held", "held", TimeSpan.FromMinutes(15)) { Repo = "repo" };   // a session held: what a session is judged against

    [Fact]
    public async Task A_session_waits_while_the_machine_has_no_room_and_starts_when_what_held_it_is_given_back()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        var held = await h.Scheduler!.TakeAsync(Check(), CancellationToken.None);   // nothing of Daoris's held: admitted whatever the reading

        var starting = h.Start(Asked(h.Request("hi")));
        Assert.False(starting.IsCompleted);
        Assert.Equal(MachineWords.WaitsMemory, h.Scheduler.Wait(Ask.Session, "s1")!.Value.Why.Key);

        await held.DisposeAsync();
        var (run, _) = await starting.WaitAsync(Harness.Guard);
        Assert.NotEmpty(run.Conversation);
        Assert.Null(h.Scheduler.Wait(Ask.Session, "s1"));
    }

    [Fact]
    public async Task A_session_waits_while_every_account_of_its_agent_is_at_its_limit_until_its_reset_and_then_starts()
    {
        using var h = new Harness(machine: new TestMachine());
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var resets = h.Clock.Now + TimeSpan.FromHours(2);
        h.Accounts.Record(account, new Limited(h.Clock.Now, null, resets, "you've hit your limit"));

        var starting = h.Start(Asked(h.Request("hi")));
        Assert.False(starting.IsCompleted);
        var wait = h.Scheduler!.Wait(Ask.Session, "s1")!.Value;
        Assert.Equal((MachineWords.WaitsMaker, resets), (wait.Why.Key, wait.Until));

        h.Clock.Now = resets + TimeSpan.FromSeconds(1);
        h.Scheduler.Look();
        var (run, _) = await starting.WaitAsync(Harness.Guard);
        Assert.Equal(account, run.Account);
    }

    [Fact]
    public async Task The_assistants_turn_is_never_queued_whatever_the_machine_reads_and_whatever_is_held()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        await using var held = await h.Scheduler!.TakeAsync(Check(), CancellationToken.None);

        var (run, _) = await h.Start(h.Request("hi")).WaitAsync(Harness.Guard);   // no seating: not asked
        Assert.NotEmpty(run.Conversation);
    }

    [Fact]
    public async Task A_session_teaches_its_memory_at_a_cancel_or_a_finish_and_a_failed_run_teaches_nothing()
    {
        if (!OperatingSystem.IsWindows()) return;   // what a process took is read from its job object
        using var h = new Harness(machine: new TestMachine());
        await h.SignedIn(TestAgents.Stub, "a");
        Dictionary<string, List<Cost>>? Learned() => new FileStore(h.Dir.Sub("costs")).Read<Dictionary<string, List<Cost>>>("costs");

        var (cancelled, cancelledFacts) = await h.Start(Asked(h.Request("hi"), role: "cancelled"));
        await cancelledFacts.ThroughTurn();
        await cancelled.CancelAsync();   // a session's normal end is a cancel (landing, stop): it teaches its memory
        Assert.Equal(["repo|session|cancelled/stub"], Learned()!.Keys);

        var (done, doneFacts) = await h.Start(Asked(h.Request("hi"), role: "done"));
        await doneFacts.ThroughTurn();
        await done.FinishAsync();
        Assert.Equal(["repo|session|cancelled/stub", "repo|session|done/stub"], Learned()!.Keys.Order());

        var (_, failedFacts) = await h.Start(Asked(h.Request("stub:refuse"), role: "failed"));   // last: a failed end puts its account in its back-off, which the next start would wait out
        await failedFacts.ThroughEnd();
        Assert.Equal(["repo|session|cancelled/stub", "repo|session|done/stub"], Learned()!.Keys.Order());   // an agent that failed took what a failure takes
    }

    [Fact]
    public async Task A_sessions_own_end_gives_its_place_to_the_waiting_start_and_a_failed_open_gives_it_back()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        var (first, firstFacts) = await h.Start(Asked(h.Request("hi"), "s1"));   // nothing held: admitted whatever the reading
        var second = h.Start(Asked(h.Request("hi"), "s2"));
        Assert.False(second.IsCompleted);   // a session is held: the next waits on the reading
        await first.CancelAsync();
        await second.WaitAsync(Harness.Guard);

        await Assert.ThrowsAsync<ArgumentException>(() => h.Start(Asked(h.Request("hi", model: "no-such-model"), "s3")));   // refused before the wait
        Assert.Null(h.Scheduler!.Wait(Ask.Session, "s3"));
    }

    [Fact]
    public async Task An_idle_session_whose_agent_exits_ends_its_run_and_gives_its_place_back_when_the_exit_is_seen()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        var (_, facts) = await h.Start(Asked(h.Request("stub:gone")));   // nothing held: admitted whatever the reading
        var next = h.Scheduler!.TakeAsync(Check() with { Holder = "next" }, CancellationToken.None);   // a session is held while it lives: the next waits on the reading
        Assert.IsType<TurnEnded>((await facts.ThroughTurn()).Last());   // its turn ended, then its agent exited
        Assert.IsType<Ended>((await facts.ThroughEnd()).Last());   // seen at once: no say, no cancel
        await using var given = await next.WaitAsync(Harness.Guard);
    }

    [Fact]
    public async Task A_reader_on_a_loaded_machine_is_admitted_squeezed_and_one_whose_accounts_are_all_limited_is_refused_at_once()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        var account = await h.SignedIn(TestAgents.Stub, "a");
        await using var held = await h.Scheduler!.TakeAsync(Check(), CancellationToken.None);
        var reader = new Seating("r1", "repo", "reader", TimeSpan.FromMinutes(10));
        var reading = Inquiries.AskAsync(h.Fleet, new Inquiry(TestAgents.Stub, null, h.Dir.Path, "stub:say ok", TimeSpan.FromMinutes(10), For: reader), CancellationToken.None);
        Assert.False(reading.IsCompleted);
        h.Clock.Now += TimeSpan.FromMinutes(11);   // past its own span: squeezed in, and its run has its minutes from the grant
        h.Scheduler.Look();
        Assert.Equal(Outcome.Pass, (await reading.WaitAsync(Harness.Guard)).Outcome);

        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now + TimeSpan.FromHours(2), "limit"));
        var refused = await Inquiries.AskAsync(h.Fleet, new Inquiry(TestAgents.Stub, null, h.Dir.Path, "stub:say ok", TimeSpan.FromMinutes(10), For: reader with { Session = "r2" }), CancellationToken.None)
            .WaitAsync(Harness.Guard);
        Assert.Equal(Outcome.Refused, refused.Outcome);   // as before: the vacancy or root is asked without delay
    }

    [Fact]
    public async Task A_resume_on_the_account_its_conversation_lives_in_never_waits_for_a_maker()
    {
        using var h = new Harness(machine: new TestMachine());
        var account = await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await h.Start(h.Request("hi"));
        await facts.ThroughTurn();
        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now + TimeSpan.FromHours(2), "limit"));
        var resumed = h.Start(Asked(h.Request("again", resume: run.Conversation)));
        await resumed.WaitAsync(Harness.Guard);   // the conversation can go on nowhere else: it starts, and the limit ends it as it did
    }
}
