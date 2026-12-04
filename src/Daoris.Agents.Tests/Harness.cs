using Daoris.Kernel.Tests;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>Skipped unless DAORIS_REAL_AGENTS is set: it starts an agent under the machine's own sign-in.</summary>
sealed class RealFactAttribute : FactAttribute
{
    public RealFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DAORIS_REAL_AGENTS") is not "1") Skip = "set DAORIS_REAL_AGENTS=1 to start a real agent";
    }
}

/// <summary>A fleet over the stub agent, with accounts in a scratch folder.</summary>
sealed class Harness : IDisposable
{
    public static readonly TimeSpan Guard = TimeSpan.FromSeconds(60);

    public readonly Scratch Dir = new();
    public readonly FakeClock Clock = new();
    public readonly Accounts Accounts;
    public readonly AgentFleet Fleet;
    /// <summary>The scheduler over the machine a test gave, whose makers are the accounts; none where no machine was given.</summary>
    public readonly Scheduler? Scheduler;
    readonly List<Run> runs = [];

    public static readonly string Stub = Path.Combine(AppContext.BaseDirectory, "Daoris.Agents.Stub" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    public Harness(TimeSpan? readTimeout = null, Func<AccountId, ApiEndpoint?>? endpointOf = null, Func<AgentFleetOptions, AgentFleetOptions>? with = null, TestMachine? machine = null)
    {
        Accounts = new Accounts(new FileStore(Dir.Sub("store")), Clock, TestAgents.All);
        if (machine is not null) Scheduler = new Scheduler(machine, Clock, new FileStore(Dir.Sub("costs")), new MakerLimits(Accounts));
        var held = new HeldProcesses(Dir.Sub("records"));
        Fleet = new AgentFleet(Accounts, held, Clock, (with ?? (o => o))(new AgentFleetOptions
        {
            Toolchain = TestAgents.Pointing(Dir.Sub("toolchain-home"), Stub, "stub", "stub-quiet", "stub-replay"),
            Zone = TimeZoneInfo.Utc,
            EndpointOf = endpointOf ?? (_ => new ApiEndpoint("https://api.test", "m", "sk-sekret-1")),
            ReadTimeout = readTimeout ?? Guard,
            OpenTimeout = Guard,
            StatusWait = TimeSpan.FromSeconds(1),
            QuietEnd = QuietEnd,
            QuietPoll = TimeSpan.FromMilliseconds(20),
            Scheduler = Scheduler,
        }));
    }

    /// <summary>How long the fake clock must move for a quiet turn to be taken as ended.</summary>
    public static readonly TimeSpan QuietEnd = TimeSpan.FromMinutes(1);

    public string Home(string name) => Dir.Sub(name);

    public async Task<AccountId> SignedIn(AgentId agent, string name)
    {
        var id = Accounts.Add(agent, name, Home(name));
        Assert.True(await Fleet.SignInAsync(id, CancellationToken.None));
        return id;
    }

    public StartRequest Request(string prompt, AgentId? agent = null, AccountId? account = null, string? model = null, string? resume = null,
        Func<PermissionAsk, CancellationToken, Task<PermissionVerdict>>? ask = null) =>
        new(agent ?? TestAgents.Stub, account, Dir.Path, prompt, model, null, resume, [], ask ?? ((_, _) => Task.FromResult(PermissionVerdict.Deny("not asked for"))));

    public async Task<(Run Run, FactReader Facts)> Start(StartRequest request)
    {
        var run = await Fleet.StartAsync(request, CancellationToken.None).WaitAsync(Guard);   // a start that waits for good fails the test instead of hanging it
        lock (runs) runs.Add(run);
        return (run, new FactReader(run));
    }

    public void Dispose()
    {
        foreach (var run in runs) run.CancelAsync().Wait(Guard);
        Fleet.Dispose();
        Scheduler?.Dispose();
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
