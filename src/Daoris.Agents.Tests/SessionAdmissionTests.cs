using Daoris.Kernel.Tests;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>An agent session is admitted by the scheduler at the one door (`AgentFleet.Admit`, then the start given its place), on the machine a test reads; the assistant's turn is not.</summary>
[Trait("Category", "Process")]
public class SessionAdmissionTests
{
    static Seating Seat(string session = "s1", string role = "builder") => new(session, "repo", role, TimeSpan.FromMinutes(30));

    static Ask Held() => new(Ask.Session, "held", "held", TimeSpan.FromMinutes(15)) { Repo = "repo" };   // a session held: what a session is judged against

    /// <summary>A start admitted first: its ticket granted, then the start given the place.</summary>
    static async Task<(Run Run, FactReader Facts)> Admitted(Harness h, StartRequest request, Seating seat)
    {
        var place = await h.Fleet.Admit(request, seat)!.GrantedAsync(new CancellationTokenSource(Harness.Guard).Token);
        return await h.Start(request with { Admitted = place });
    }

    [Fact]
    public async Task The_assistants_turn_is_never_queued_whatever_the_machine_reads_and_whatever_is_held()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        await using var held = await h.Scheduler!.TakeAsync(Held(), CancellationToken.None);

        var (run, _) = await h.Start(h.Request("hi")).WaitAsync(Harness.Guard);   // not admitted first: not asked
        Assert.NotEmpty(run.Conversation);
    }

    [Fact]
    public async Task A_session_teaches_its_memory_at_a_cancel_or_a_finish_and_a_failed_run_teaches_nothing()
    {
        if (!OperatingSystem.IsWindows()) return;   // what a process took is read from its job object
        using var h = new Harness(machine: new TestMachine());
        await h.SignedIn(TestAgents.Stub, "a");
        Dictionary<string, List<Cost>>? Learned() => new FileStore(h.Dir.Sub("costs")).Read<Dictionary<string, List<Cost>>>("costs");

        var (cancelled, cancelledFacts) = await Admitted(h, h.Request("hi"), Seat(role: "cancelled"));
        await cancelledFacts.ThroughTurn();
        await cancelled.CancelAsync();   // a session's normal end is a cancel (landing, stop): it teaches its memory
        Assert.Equal(["repo|session|cancelled/stub"], Learned()!.Keys);

        var (done, doneFacts) = await Admitted(h, h.Request("hi"), Seat(role: "done"));
        await doneFacts.ThroughTurn();
        await done.FinishAsync();
        Assert.Equal(["repo|session|cancelled/stub", "repo|session|done/stub"], Learned()!.Keys.Order());

        var (_, failedFacts) = await Admitted(h, h.Request("stub:refuse"), Seat(role: "failed"));
        await failedFacts.ThroughEnd();
        Assert.Equal(["repo|session|cancelled/stub", "repo|session|done/stub"], Learned()!.Keys.Order());   // an agent that failed took what a failure takes
    }

    [Fact]
    public async Task A_sessions_own_end_grants_the_waiting_ticket_and_a_start_refused_for_what_it_asks_is_refused_before_it_queues()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        var (first, _) = await Admitted(h, h.Request("hi"), Seat("s1"));   // nothing held: admitted whatever the reading
        var second = h.Fleet.Admit(h.Request("hi"), Seat("s2"))!;
        Assert.Null(second.Place);   // a session is held: the next waits on the reading
        Assert.Equal(MachineWords.WaitsMemory, h.Scheduler!.Wait(Ask.Session, "s2")!.Value.Why.Key);
        await first.CancelAsync();
        await using var given = await second.GrantedAsync(new CancellationTokenSource(Harness.Guard).Token);

        Assert.Throws<ArgumentException>(() => h.Fleet.Admit(h.Request("hi", model: "no-such-model"), Seat("s3")));
        Assert.Null(h.Scheduler.Wait(Ask.Session, "s3"));
    }

    [Fact]
    public async Task A_say_to_a_run_whose_agent_has_exited_ends_the_run_and_gives_its_place_back()
    {
        using var h = new Harness(machine: new TestMachine { Memory = 1 });
        await h.SignedIn(TestAgents.Stub, "a");
        var (run, facts) = await Admitted(h, h.Request("stub:gone"), Seat());   // nothing held: admitted whatever the reading
        var next = h.Scheduler!.TakeAsync(Held() with { Holder = "next" }, CancellationToken.None);   // a session is held while it lives: the next waits on the reading
        Assert.IsType<TurnEnded>((await facts.ThroughTurn()).Last());   // its turn ended, then its agent exited
        await run.SayAsync("are you there", CancellationToken.None);   // the say reads the exit: no watch of a rest between turns
        Assert.IsType<Ended>((await facts.ThroughEnd()).Last());
        await using var given = await next.WaitAsync(Harness.Guard);
    }

    [Fact]
    public async Task An_inquiry_whose_agent_exits_right_after_it_answers_reads_its_answer()
    {
        using var h = new Harness();
        await h.SignedIn(TestAgents.Stub, "a");
        for (var tries = 0; tries < 3; tries++)   // the exit and the inquiry's finish race: each ask is one chance for the exit to win
            Assert.Equal(Outcome.Pass, (await Inquiries.AskAsync(h.Fleet, new Inquiry(TestAgents.Stub, null, h.Dir.Path, "stub:gone", TimeSpan.FromMinutes(1)), CancellationToken.None)
                .WaitAsync(Harness.Guard)).Outcome);   // a one-shot run is finished by its asker: no exit watch ends it first
    }

    [Fact]
    public async Task A_reader_whose_agent_has_no_account_open_is_refused_at_once()
    {
        using var h = new Harness(machine: new TestMachine());
        var account = await h.SignedIn(TestAgents.Stub, "a");
        h.Accounts.Record(account, new Limited(h.Clock.Now, null, h.Clock.Now + TimeSpan.FromHours(2), "limit"));
        var refused = await Inquiries.AskAsync(h.Fleet, new Inquiry(TestAgents.Stub, null, h.Dir.Path, "stub:say ok", TimeSpan.FromMinutes(10), For: Seat("r1", "reader")), CancellationToken.None)
            .WaitAsync(Harness.Guard);
        Assert.Equal(Outcome.Refused, refused.Outcome);   // the vacancy or root is asked without delay
        Assert.Null(h.Scheduler!.Wait(Ask.Session, "r1"));
    }
}
