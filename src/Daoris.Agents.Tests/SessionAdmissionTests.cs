using Daoris.Kernel.Tests;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>An agent session is admitted by the scheduler at the one door (`AgentFleet.StartAsync`), on the machine a test reads and the accounts' own limits; the assistant's turn is not.</summary>
[Trait("Category", "Process")]
public class SessionAdmissionTests
{
    static StartRequest Asked(StartRequest request, string session = "s1", string role = "builder") =>
        request with { For = new Seating(session, "repo", role, TimeSpan.FromMinutes(30)) };

    static Ask Check() => new(Ask.Check, "c", "check", TimeSpan.FromMinutes(15)) { Repo = "repo" };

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
    public async Task A_run_that_ended_on_its_own_teaches_its_cost_and_a_killed_one_teaches_nothing()
    {
        if (!OperatingSystem.IsWindows()) return;   // what a process took is read from its job object
        using var h = new Harness(machine: new TestMachine());
        await h.SignedIn(TestAgents.Stub, "a");
        Dictionary<string, List<Cost>>? Learned() => new FileStore(h.Dir.Sub("costs")).Read<Dictionary<string, List<Cost>>>("costs");

        var (killed, killedFacts) = await h.Start(Asked(h.Request("hi"), role: "killed"));
        await killedFacts.ThroughTurn();
        await killed.CancelAsync();
        Assert.Null(Learned());

        var (done, doneFacts) = await h.Start(Asked(h.Request("hi"), role: "done"));
        await doneFacts.ThroughTurn();
        await done.FinishAsync();
        Assert.Equal(["repo|session|done"], Learned()!.Keys);
    }
}
