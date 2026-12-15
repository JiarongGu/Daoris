using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit.Sdk;

namespace Daoris.Runtime.Tests;

/// <summary>The kernel on an in-memory record with the fake clock, opened with the fixed charter and, after its members, a stand-in for the window's entry (the
/// surface, not built), whose messages pass as a member's do; the members attached in the charter's order, as the surface attaches them: the Hal service over
/// the platform's stand-ins, configuration over Daoris's home in them, whose default settings cast the scripted provider, and the runtime with the drivers
/// given. The window watches what the runtime writes, the acts and the consumers' ends, and reads the asks configuration puts to it.</summary>
sealed class Rig : IAsyncDisposable
{
    public const string Provider = "scripted";
    public const string Accounts = """
        {
          "scripted": [{ "name": "day", "env": { "WORK_HOME": "/day" } }, { "name": "spare", "env": { "WORK_HOME": "/spare" } }],
          "second": [{ "name": "off", "enabled": false, "env": {} }, { "name": "night", "env": { "OTHER_HOME": "/night" } }]
        }
        """;

    /// <summary>How long an interrupt waits for its turn to end: the retry span, so no test holds a number of its own.</summary>
    public static readonly TimeSpan Ending = FakeClock.Retry;
    public static readonly TimeSpan QueueLease = FakeClock.Lease / 4, DirectLease = FakeClock.Lease / 2;
    public const string Home = "/daoris";
    const string Watching = "window.watch", Asks = "window.asks";

    static readonly Charter Charter = new([.. Services.Charter.Members, Attrs.None.With(Services.Attr, "window").With("session", "window")],
        [.. Services.Charter.Rules, new Condition(0, Effect.Allow, new Match("*", [new Test($"consumer.{Services.Attr}", Op.Eq, Value.Of("window"))]))]);

    readonly List<Task> runs = [];
    readonly CancellationTokenSource stopping = new();
    Task running = Task.CompletedTask;
    bool dropped;
    readonly List<Read> watched = [];
    readonly FakeClock clock;
    readonly Policy policy;
    readonly IDriver[] drivers;
    public Recorded Store { get; }
    readonly Microkernel kernel;
    readonly Handle hal, config;
    Handle runtime;

    Rig(Recorded store, FakeClock clock, MemoryFiles files, Policy? policy, IDriver[] drivers)
    {
        this.clock = clock;
        this.policy = policy ?? new(4, Ending);
        this.drivers = drivers.Length > 0 ? drivers : [new Scripted(Provider)];
        Store = store;
        Files = files;
        Processes = new(Files);
        var charter = store.Deny is { } kind ? Charter with { Rules = Charter.Rules.Add(new(0, Effect.Deny, new(kind, [.. store.DenyWhen]))) } : Charter;
        kernel = Microkernel.Open(Store, clock, charter, FakeClock.Retry, DirectLease);
        (hal, config, runtime, Window) = (kernel.Attach(kernel.Members[0]), kernel.Attach(kernel.Members[1]), kernel.Attach(kernel.Members[2]),
            kernel.Attach(kernel.Members[3]));
    }

    /// <summary>The stand-in for the window's entry, which starts sessions and watches.</summary>
    public Handle Window { get; }

    public long Runtime => runtime.Consumer;
    public RuntimeService Service { get; private set; } = null!;
    public Action<long>? Attached { get; set; }

    public ValueTask DropRuntime() => runtime.DisposeAsync();
    public Task RuntimeEnded => running.WaitAsync(Patience.Token);
    public Task<Sent> Return(Take take, TimeSpan? delay = null) => runtime.GiveBack(take.Receipt, clock.Now + (delay ?? FakeClock.Lease));
    public ValueTask DropConfiguration() => config.DisposeAsync();

    public FakeClock Clock => clock;
    public TimeSpan Park => policy.Park;

    public async Task PastLease(string id, TimeSpan lease)
    {
        for (var i = 0; i < 3; i++)
        {
            clock.Now += lease / 2;
            if (running.IsCompleted) await Window.SendAdmittedAsync(new Message("tick", id)).WaitAsync(Patience.Token);
            else await Call(RuntimeService.Context, id);
        }
    }

    public async Task Advance(TimeSpan span)
    {
        var due = clock.Now + span;
        await clock.UntilWaiting(due, Patience.Token);
        clock.Now = due;
    }

    /// <summary>The platform's files, Daoris's home among them.</summary>
    public MemoryFiles Files { get; }
    public FakeProcesses Processes { get; }

    /// <summary>The rig, its members started, the runtime with the drivers given (the scripted driver of the settings' provider where none is) under the
    /// policy given; then the window joins its watching group and its group of asks.</summary>
    public static Task<Rig> Open(Policy? policy = null, params IDriver[] drivers) => Open(Machine(), policy, drivers);

    /// <summary>The rig, as <see cref="Open(Policy?, IDriver[])"/>, its machine settings the text given.</summary>
    public static Task<Rig> Open(string machine, Policy? policy = null, params IDriver[] drivers) => Open(new Recorded(), machine, policy, drivers);

    public async Task<Rig> Restart(IDriver? driver = null, string? machine = null, TimeSpan? runtimeLease = null, Action<long>? attached = null)
    {
        await kernel.DisposeAsync().AsTask().WaitAsync(Patience.Token);
        await Task.WhenAll([running, .. runs]).WaitAsync(Patience.Token);
        dropped = true;
        var next = new Rig(Store, clock, Files, policy, driver is null ? drivers : [driver]) { Attached = attached };
        return await next.StartAsync(machine, runtimeLease: runtimeLease).WaitAsync(Patience.Token);
    }

    internal static Task<Rig> Open(Recorded store, string machine, Policy? policy, IDriver[] drivers, Action<Rig>? opening = null, FakeClock? clock = null) =>
        new Rig(store, clock ?? new(), new MemoryFiles(), policy, drivers).StartAsync(machine, opening);

    async Task<Rig> StartAsync(string? machine, Action<Rig>? opening = null, TimeSpan? runtimeLease = null)
    {
        if (machine is not null)
        {
            var settings = FilePath.Parse(Home) / Scope.Machine.File(grants: false);
            await Files.CreateFolderAsync(settings.Parent!.Value);
            await Files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(machine));
        }
        runs.Add((await HalService.OpenAsync(hal, Files, Processes, 1, FakeClock.Lease, clock)).RunAsync());
        runs.Add((await ConfigurationService.OpenAsync(config, Home, QueueLease, clock)).RunAsync());
        opening?.Invoke(this);
        await RunRuntime(runtimeLease);
        await Window.DeclareAndJoinAsync(Watching, ["session.*", "context.*", "run.*", "turn.*", "act.*", "work.*", Kinds.ConsumerEnded], fromStart: false);
        await Window.DeclareAndJoinAsync(Asks, [ConfigurationService.Ask], 1, FakeClock.Lease);
        return this;
    }

    public async Task RestartRuntime()
    {
        await RuntimeEnded;
        Store.Writing = null;
        Store.Taken = null;
        runtime = kernel.Attach(Runtime);
        await RunRuntime();
    }

    async Task RunRuntime(TimeSpan? runtimeLease = null)
    {
        Handle Attach(long consumer)
        {
            var agent = kernel.Attach(consumer);
            Attached?.Invoke(consumer);
            return agent;
        }
        Service = await RuntimeService.OpenAsync(runtime, Home, Attach, drivers, policy, new(runtimeLease ?? FakeClock.Lease, QueueLease, DirectLease), clock,
            place => $"/work/{place.Workspace}");
        running = Service.RunAsync(stopping.Token);
    }

    /// <summary>The machine's settings: the scripted provider cast, and each of its classes declared own on its kind, its cell as
    /// given (`allow`, `ask`, or `false`, refused); restricted, the harness is.</summary>
    public static string Machine(bool restricted = false, params (ActClass Class, string Cell)[] doors) => new JsonObject
    {
        ["version"] = 1,
        ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", (JsonNode?)new JsonObject { ["kind"] = RuntimeService.Own(d.Class), ["is"] = "own" })))
        {
            [Session.HandBack] = new JsonObject { ["kind"] = RuntimeService.HandBack, ["is"] = "tool" },
        },
        ["defaults"] = new JsonObject
        {
            ["harness"] = restricted ? "restricted" : "full",
            ["cast"] = new JsonObject { ["provider"] = Provider },
            ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", d.Cell == "false" ? JsonValue.Create(false) : (JsonNode?)JsonValue.Create(d.Cell)))),
        },
    }.ToJsonString();

    /// <summary>The window starts a session of a builder in a workspace, with the brief and the cast where one is given, and in a repository and a room both
    /// where asked, a place configuration refuses: the session's id, and the answer as the record holds it.</summary>
    public async Task<(string Id, Stored Answer)> Start(string brief, Cast? cast = null, bool both = false, string role = "builder")
    {
        var answer = await Window.CallAsync(Starting(brief, cast, both, role)).WaitAsync(Patience.Token);
        var reply = answer.Reply ?? throw new XunitException($"the start was answered {answer.Word}: {answer.Reason}");
        return ((reply.Message.Attrs["session"] as Value.Text)?.V ?? throw new XunitException($"the start's answer {reply.Message.Kind} names no session"), reply);
    }

    /// <summary>The window's request of the kind about the subject, with the body given, and its answer or the kernel's word.</summary>
    public Task<Answer> Call(string kind, string subject = "work", string body = "") =>
        Window.CallAsync(new Message(kind, subject) { Request = true, Deadline = clock.Now.AddHours(1), Body = body }).WaitAsync(Patience.Token);

    public Message Starting(string brief, Cast? cast = null, bool both = false, string role = "builder")
    {
        var attrs = Attrs.None.With("role", role).With("workspace", "w");
        if (cast?.Provider is { } provider) attrs = attrs.With("provider", provider);
        if (cast?.Model is { } model) attrs = attrs.With("model", model);
        if (both) attrs = attrs.With("repository", "r").With("room", "m");
        return new Message(RuntimeService.Start, "work") { Request = true, Deadline = clock.Now.AddHours(1), Attrs = attrs, Body = brief };
    }

    /// <summary>What the window's watch has read, in its order, up to and with the first the test waits for, read on until it comes. A request answered
    /// before the watch reaches it is no read of the watch's: the record holds it.</summary>
    public async Task<List<Stored>> Until(Func<Stored, bool> waited) =>
        [.. watched.Take(1 + await ReadUntil(r => waited(r.Message))).Select(r => r.Message)];

    public async Task<Stored> Ran(string id, int turn)
    {
        var next = (await Until(m => Written(RuntimeService.Closed, id)(m) || Written(RuntimeService.TurnRan, id)(m) && Body(m)["turn"]!.GetValue<int>() == turn))[^1];
        return next.Message.Kind == RuntimeService.TurnRan ? next : throw new XunitException(next.Message.Body);
    }

    async Task<int> ReadUntil(Predicate<Read> waited)
    {
        int at;
        while ((at = watched.FindIndex(waited)) < 0)
            watched.Add(await Window.ReadAsync().WaitAsync(Patience.Token) ?? throw new XunitException("the window's reads ended"));
        return at;
    }

    /// <summary>The next request the window took after the given seq.</summary>
    public async Task<Read> Asked(long after = 0, string kind = ConfigurationService.Ask) =>
        watched[await ReadUntil(r => r.Request && r.Message.Seq > after && r.Message.Message.Kind == kind)];

    public async Task<Read> Build(Scripted driver, string id)
    {
        var kind = RuntimeService.Act("build");
        await Window.DeclareAndJoinAsync("build", [kind], 1, FakeClock.Lease);
        await Until(Written(RuntimeService.TurnRan, id));
        driver.Current.Report(new Report.ActProposed(new(1, 1, "a"), ActClass.Door, "build", "build it"));
        return await Asked(kind: kind);
    }

    public async Task FinishBuildAndDrop(Read door, string crash = RuntimeService.Done)
    {
        Store.Wrote = m => { if (m.Message.Kind == crash) _ = DropRuntime(); };
        await Window.Acknowledge(door.Receipt, new Message(RuntimeService.Done, door.Message.Message.Subject) { Text = "built" });
        await RuntimeEnded;
        Store.Wrote = null;
    }

    /// <summary>The person's answer to an ask: `once` or `refuse`.</summary>
    public Task<Sent> Answer(Read asked, string answer) =>
        Window.Acknowledge(asked.Receipt, new Message(ConfigurationService.Answer, "window") { Attrs = Attrs.None.With("answer", answer) });

    /// <summary>A message of the kind about the session.</summary>
    public static Func<Stored, bool> Written(string kind, string session) => m => m.Message.Kind == kind && m.Message.Subject == session;

    /// <summary>The session's state changed to the one given.</summary>
    public static Func<Stored, bool> Became(string session, SessionState state) => m => Written(RuntimeService.Became, session)(m) && StateOf(m) == state;

    public static Session Fold(Session session, params SessionFact[] facts) =>
        facts.Aggregate(session, (s, f) => Session.Fold(s, f));

    public static JsonNode Body(Stored m) => JsonNode.Parse(m.Message.Body)!;

    /// <summary>The state a `session.state` fact tells.</summary>
    static SessionState StateOf(Stored m) => Enum.Parse<SessionState>(Body(m)["state"]!.GetValue<string>(), ignoreCase: true);

    /// <summary>Every message the record holds, in its order.</summary>
    public List<Stored> Record() => [.. Enumerable.Range(1, (int)Store.Load().LastSeq).Select(seq => Store.Get(seq)!)];

    public void RequestStop() => stopping.Cancel();

    /// <summary>The runtime stopped as the surface stops it, before its handle goes, and its run ended.</summary>
    public Task Stop()
    {
        RequestStop();
        return RuntimeEnded;
    }

    public async ValueTask DisposeAsync()
    {
        await Stop();
        stopping.Dispose();
        await Window.DisposeAsync();
        await runtime.DisposeAsync();
        await config.DisposeAsync();
        await hal.DisposeAsync();
        await Task.WhenAll(runs).WaitAsync(Patience.Token);
        if (dropped) return;
        await kernel.DisposeAsync();
        Store.Dispose();
    }

    public sealed class Recorded : CommitStore
    {
        public string? Deny { get; init; }
        public Test[] DenyWhen { get; init; } = [];
        public Action<Changes>? Writing { get; set; }
        public Action<Take>? Taken { get; set; }
        public Action<Stored>? Wrote { get; set; }
        public ConcurrentQueue<Changes> Commits { get; } = new();

        public override void Commit(Changes changes)
        {
            Writing?.Invoke(changes);
            base.Commit(changes);
            Commits.Enqueue(changes);
            foreach (var take in changes.Taken) Taken?.Invoke(take);
            foreach (var message in changes.Messages) Wrote?.Invoke(message);
        }
    }
}
