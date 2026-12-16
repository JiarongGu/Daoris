using Daoris.Kernel.Tests;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>Skipped unless DAORIS_REAL_AGENTS is set: it starts an agent under the machine's own sign-in.</summary>
sealed class RealFactAttribute : FactAttribute
{
    public RealFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DAORIS_REAL_AGENTS") is not "1") Skip = "set DAORIS_REAL_AGENTS=1 to start a real agent";
    }
}

/// <summary>A fleet over the stub agent, with accounts in a scratch folder. The stub runs in memory (design 52's testing project); `real` starts it as the
/// process it is, through the system layer, for what only a real process shows.</summary>
sealed class Harness : IAsyncDisposable
{
    public static readonly TimeSpan Guard = Patience.Span;

    public readonly Scratch Dir = new();
    public readonly FakeClock Clock = new();
    public readonly Accounts Accounts;
    public readonly AgentFleet Fleet;
    /// <summary>The scheduler over the machine a test gave; an unloaded machine where none was given.</summary>
    public readonly Scheduler Scheduler;
    /// <summary>The processes the fleet starts: the stub in memory, or for real.</summary>
    public readonly IProcesses Processes;
    readonly List<Run> runs = [];

    public static string Stub => StubAgent.Executable;

    /// <summary>The fleet's deadlines are its own, on <see cref="Clock"/>: one ends only where a test moves the clock past it.</summary>
    public Harness(Func<AgentFleetOptions, AgentFleetOptions>? with = null, TestMachine? machine = null, Func<string, IReadOnlyList<AgentAdapter>>? adapters = null, bool real = false)
    {
        Accounts = new Accounts(new FileStore(Dir.Sub("store")), Clock, adapters?.Invoke(Dir.Path) ?? TestAgents.All, TestAgents.Protection);
        Scheduler = new Scheduler(machine ?? new TestMachine(), Clock, new FileStore(Dir.Sub("costs")));
        Processes = real ? new HeldProcesses(Dir.Sub("records")) : StubAgent.InMemory();
        Fleet = new AgentFleet(Accounts, Processes, Clock, (with ?? (o => o))(new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Dir.Sub("toolchain-home"), Stub, "stub", "stub-second", "stub-replay", "stub-codex", AgentId.CodexAcp.Value, "gemini-cli"),
            Scratch = Dir.Sub("launch"),
            Zone = TimeZoneInfo.Utc,
            StatusWait = TimeSpan.FromSeconds(1),
            Scheduler = Scheduler,
        }));
    }

    public string Home(string name) => Dir.Sub(name);

    public async Task<AccountId> SignedIn(AgentId agent, string name)
    {
        var id = Accounts.Add(agent, Home(name));
        Assert.True(await Fleet.SignInAsync(id, CancellationToken.None));
        return id;
    }

    public StartRequest Request(string prompt, AgentId? agent = null, AccountId? account = null, string? model = null, string? resume = null,
        Func<PermissionAsk, CancellationToken, Task<PermissionReply>>? ask = null) =>
        new(agent ?? TestAgents.Stub, account, Dir.Path, prompt, model, null, resume, [], ask ?? ((_, _) => Task.FromResult(PermissionReply.Deny("not asked for"))));

    public async Task<(Run Run, FactReader Facts)> Start(StartRequest request)
    {
        var run = await Fleet.StartAsync(request, CancellationToken.None);
        lock (runs) runs.Add(run);
        return (run, new FactReader(run));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var run in runs)
        {
            using var bound = new CancellationTokenSource(Guard);
            var stopping = run.CancelAsync();
            var due = Clock.Now + ProcessTransport.StopGrace;
            var armed = Clock.UntilWaiting(due, bound.Token);
            if (await Task.WhenAny(stopping, armed) == armed)
            {
                await armed;
                Clock.Now = due;
            }
            bound.Cancel();
            await stopping.WaitAsync(Guard);
        }
        Fleet.Dispose();
        Scheduler.Dispose();
        Dir.Dispose();
    }
}

/// <summary>Reads a run's facts a stretch at a time; a stretch that never ends fails the test instead of hanging it.</summary>
sealed class FactReader(Run run)
{
    readonly IAsyncEnumerator<RunFact> facts = run.Facts.GetAsyncEnumerator();

    public async Task<List<RunFact>> Until(Func<RunFact, bool> stop)
    {
        var read = new List<RunFact>();
        while (await facts.MoveNextAsync().AsTask().WaitAsync(Harness.Guard))
        {
            read.Add(facts.Current);
            if (stop(facts.Current)) break;
        }
        return read;
    }

    public Task<List<RunFact>> ThroughTurn() => Until(f => f is TurnEnded or Ended);
    public Task<List<RunFact>> ThroughEnd() => Until(f => f is Ended);
}
