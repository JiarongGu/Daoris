using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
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
/// the platform's stand-ins, configuration over Daoris's home in them, whose machine settings cast the scripted provider, and the runtime with the drivers
/// given. The window watches what the runtime writes, the acts and the consumers' ends, and reads the asks configuration puts to it.</summary>
sealed class Rig : IAsyncDisposable
{
    public const string Provider = "scripted";

    /// <summary>How long a stop waits for its interrupted turn to end: the retry span, so no test holds a number of its own.</summary>
    public static readonly TimeSpan Ending = FakeClock.Retry;
    public const string Home = "/daoris";
    const string Watching = "window.watch", Asks = "window.asks";

    static readonly Charter Charter = new([.. Services.Charter.Members, Attrs.None.With(Services.Attr, "window")],
        [.. Services.Charter.Rules, new Condition(0, Effect.Allow, new Match("*", [new Test($"consumer.{Services.Attr}", Op.Eq, Value.Of("window"))]))]);

    readonly List<Task> runs = [];
    readonly CancellationTokenSource stopping = new();
    Task running = Task.CompletedTask;
    readonly List<Read> watched = [];
    readonly FakeClock clock = new();
    readonly Recorded store = new(new SqliteStore(":memory:"));
    readonly Microkernel kernel;
    readonly Handle hal, config, runtime;

    Rig()
    {
        kernel = Microkernel.Open(store, clock, Charter, FakeClock.Retry, FakeClock.Lease);
        (hal, config, runtime, Window) = (kernel.Attach(kernel.Members[0]), kernel.Attach(kernel.Members[1]), kernel.Attach(kernel.Members[2]),
            kernel.Attach(kernel.Members[3]));
    }

    /// <summary>The stand-in for the window's entry, which starts sessions and watches.</summary>
    public Handle Window { get; }

    public long Runtime => runtime.Consumer;

    public FakeClock Clock => clock;

    /// <summary>The platform's files, Daoris's home among them.</summary>
    public MemoryFiles Files { get; } = new();

    /// <summary>A message of the window's, once the kernel has taken it: what fell due before it is decided by then.</summary>
    public Task Tick() => Window.SendAdmittedAsync(new Message("window.tick@1", "work"));

    /// <summary>The rig, its members started, the runtime with the drivers given (the scripted driver of the settings' provider where none is) under the
    /// policy given; then the window joins its watching group and its group of asks.</summary>
    public static Task<Rig> Open(Policy? policy = null, params IDriver[] drivers) => Open(Machine(), policy, drivers);

    /// <summary>The rig, as <see cref="Open(Policy?, IDriver[])"/>, its machine settings the text given.</summary>
    public static async Task<Rig> Open(string machine, Policy? policy = null, params IDriver[] drivers)
    {
        var rig = new Rig();
        var settings = FilePath.Parse(Home) / Scope.Machine.File(grants: false);
        await rig.Files.CreateFolderAsync(settings.Parent!.Value);
        await rig.Files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(machine));
        rig.runs.Add((await HalService.OpenAsync(rig.hal, rig.Files, new FakeProcesses(rig.Files), 1, FakeClock.Lease, rig.clock)).RunAsync());
        rig.runs.Add((await ConfigurationService.OpenAsync(rig.config, Home, FakeClock.Lease, rig.clock)).RunAsync());
        rig.running = (await RuntimeService.OpenAsync(rig.runtime, Home, rig.kernel.Attach, drivers.Length > 0 ? drivers : [new Scripted(Provider)],
            policy ?? new(4, Ending), FakeClock.Lease, rig.clock)).RunAsync(rig.stopping.Token);
        await rig.Window.SendAdmittedAsync(new Message(Kinds.GroupCreate, Watching)
        {
            Body = JsonSerializer.Serialize(new { name = Watching, kinds = new[] { "session.*", "context.*", "run.*", "turn.*", "act.*", Kinds.ConsumerEnded }, watches = true }),
        });
        await rig.Window.SendAdmittedAsync(new Message(Kinds.GroupJoin, Watching) { Body = JsonSerializer.Serialize(new { group = Watching, consumer = rig.Window.Consumer }) });
        await rig.Window.DeclareAndJoinAsync(Asks, [ConfigurationService.Ask], 1, FakeClock.Lease);
        return rig;
    }

    /// <summary>The machine's settings: the scripted provider cast, and each of the provider's own act classes given declared a door on its kind, its cell as
    /// given (`allow`, `ask`, or `false`, refused); restricted, the harness is.</summary>
    public static string Machine(bool restricted = false, params (ActClass Class, string Cell)[] doors) => new JsonObject
    {
        ["version"] = 1,
        ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", (JsonNode?)new JsonObject { ["kind"] = RuntimeService.Own(d.Class), ["is"] = "tool" }))),
        ["defaults"] = new JsonObject
        {
            ["harness"] = restricted ? "restricted" : "full",
            ["cast"] = new JsonObject { ["provider"] = Provider },
            ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", d.Cell == "false" ? JsonValue.Create(false) : (JsonNode?)JsonValue.Create(d.Cell)))),
        },
    }.ToJsonString();

    /// <summary>The window starts a session of a builder in a workspace, with the brief and the cast where one is given, and in a repository and a room both
    /// where asked, a place configuration refuses: the session's id, and the answer as the record holds it.</summary>
    public async Task<(string Id, Stored Answer)> Start(string brief, Cast? cast = null, bool both = false)
    {
        var answer = await Window.CallAsync(Starting(brief, cast, both)).WaitAsync(Patience.Token);
        var reply = answer.Reply ?? throw new XunitException($"the start was answered {answer.Word}: {answer.Reason}");
        return ((reply.Message.Attrs["session"] as Value.Text)?.V ?? throw new XunitException($"the start's answer {reply.Message.Kind} names no session"), reply);
    }

    /// <summary>The window's start, withdrawn once the runtime has taken it and before it answers: the take's commit is held while the withdrawal is asked,
    /// so it is stepped first.</summary>
    public async Task<Answer> Withdrawn(string brief)
    {
        var taken = store.Hold(c => c.Taken.Any(t => t.Taker == runtime.Consumer));
        var call = Window.CallAsync(Starting(brief, null, false)).WaitAsync(Patience.Token);
        if (await Task.WhenAny(taken, call) != taken) throw new XunitException($"the start was answered {(await call).Word} before the runtime took it");
        var seq = (await taken).Taken.First(t => t.Taker == runtime.Consumer).Seq;
        var withdrawing = Window.SendAsync(new Message(Kinds.Withdraw, "kernel") { Body = JsonSerializer.Serialize(new { seq }) });
        store.Go();
        await withdrawing;
        return await call;
    }

    /// <summary>The window's request of the kind about the subject, with the body given, and its answer or the kernel's word.</summary>
    public Task<Answer> Call(string kind, string subject = "work", string body = "") =>
        Window.CallAsync(new Message(kind, subject) { Request = true, Deadline = clock.Now.AddHours(1), Body = body }).WaitAsync(Patience.Token);

    Message Starting(string brief, Cast? cast, bool both)
    {
        var attrs = Attrs.None.With("role", "builder").With("workspace", "w");
        if (cast?.Provider is { } provider) attrs = attrs.With("provider", provider);
        if (cast?.Model is { } model) attrs = attrs.With("model", model);
        if (both) attrs = attrs.With("repository", "r").With("room", "m");
        return new Message(RuntimeService.Start, "work") { Request = true, Deadline = clock.Now.AddHours(1), Attrs = attrs, Body = brief };
    }

    /// <summary>What the window's watch has read, in its order, up to and with the first the test waits for, read on until it comes. A request answered
    /// before the watch reaches it is no read of the watch's: the record holds it.</summary>
    public async Task<List<Stored>> Until(Func<Stored, bool> waited) =>
        [.. watched.Take(1 + await ReadUntil(r => waited(r.Message))).Select(r => r.Message)];

    async Task<int> ReadUntil(Func<Read, bool> waited)
    {
        int at;
        while ((at = watched.FindIndex(r => waited(r))) < 0)
            watched.Add(await Window.ReadAsync().WaitAsync(Patience.Token) ?? throw new XunitException("the window's reads ended"));
        return at;
    }

    /// <summary>The next request the window took after the given seq.</summary>
    public async Task<Read> Asked(long after = 0, string kind = ConfigurationService.Ask) =>
        watched[await ReadUntil(r => r.Request && r.Message.Seq > after && r.Message.Message.Kind == kind)];

    /// <summary>The person's answer to an ask: `once` or `refuse`.</summary>
    public Task<Sent> Answer(Read asked, string answer) =>
        Window.Acknowledge(asked.Receipt, new Message(ConfigurationService.Answer, "window") { Attrs = Attrs.None.With("answer", answer) });

    /// <summary>A message of the kind about the session.</summary>
    public static Func<Stored, bool> Written(string kind, string session) => m => m.Message.Kind == kind && m.Message.Subject == session;

    /// <summary>The session's state changed to the one given.</summary>
    public static Func<Stored, bool> Became(string session, SessionState state) => m => Written(RuntimeService.Became, session)(m) && StateOf(m) == state;

    public static JsonNode Body(Stored m) => JsonNode.Parse(m.Message.Body)!;

    /// <summary>The state a `session.state` fact tells.</summary>
    public static SessionState StateOf(Stored m) => Enum.Parse<SessionState>(Body(m)["state"]!.GetValue<string>(), ignoreCase: true);

    /// <summary>Every message the record holds, in its order.</summary>
    public List<Stored> Record() => [.. Enumerable.Range(1, (int)store.Load().LastSeq).Select(seq => store.Get(seq)!)];

    /// <summary>Every decision the record took, in its order.</summary>
    public IReadOnlyCollection<DecisionRow> Decisions => store.Decisions;

    /// <summary>The runtime stopped as the surface stops it, before its handle goes, and its run ended.</summary>
    public async Task Stop()
    {
        await stopping.CancelAsync();
        await running.WaitAsync(Patience.Token);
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
        await kernel.DisposeAsync();
        store.Dispose();
    }

    /// <summary>The record, keeping each decision as it commits, and holding the first commit the one hold picks until the test lets it go, as a slow disk
    /// would (what is asked meanwhile is stepped after it).</summary>
    sealed class Recorded(IStore inner) : IStore
    {
        readonly TaskCompletionSource<Changes> reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly TaskCompletionSource go = new();
        Func<Changes, bool>? which;

        public ConcurrentQueue<DecisionRow> Decisions { get; } = new();

        public Task<Changes> Hold(Func<Changes, bool> pick)
        {
            Volatile.Write(ref which, pick);
            return reached.Task.WaitAsync(Patience.Token);
        }

        public void Go() => go.TrySetResult();

        public void Commit(Changes changes)
        {
            if (Volatile.Read(ref which) is { } pick && pick(changes) && reached.TrySetResult(changes)) go.Task.Wait(Patience.Span);
            inner.Commit(changes);
            foreach (var decision in changes.Decisions) Decisions.Enqueue(decision);
        }

        public Loaded Load() => inner.Load();
        public Stored? Get(long seq) => inner.Get(seq);
        public void Dispose() => inner.Dispose();
    }
}
