using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit.Sdk;

namespace Daoris.Runtime.Tests;

delegate Task<Action<Read>> ReadHistory(Handle window);

/// <summary>The kernel on an in-memory record with the fake clock and the fixed charter. Hal and configuration run on the
/// platform's stand-ins. The window watches the runtime, acts and consumers' ends and takes configuration's asks.</summary>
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
    public const string Home = "/agent-home";

    readonly List<Task> runs = [];
    readonly CancellationTokenSource stopping = new();
    Task running = Task.CompletedTask;
    bool dropped;
    sealed record Seen(Stored Message, WindowAsk? Ask = null, Read? Other = null);
    readonly Channel<Seen> incoming = Channel.CreateUnbounded<Seen>();
    readonly List<Seen> watched = [];
    WindowAsks asks = null!;
    readonly FakeClock clock;
    DateTimeOffset woken;
    readonly Policy policy;
    readonly IDriver[] drivers;
    public Recorded Store { get; }
    readonly Microkernel kernel;
    readonly Handle hal, config, admission;
    Handle runtime;
    ProviderAccounts? accounts;
    event Action<IReadOnlyList<ProviderReading>>? Accounted;

    Rig(Recorded store, FakeClock clock, MemoryFiles files, Policy? policy, IDriver[] drivers)
    {
        this.clock = clock;
        woken = clock.Now;
        this.policy = policy ?? new(Ending);
        this.drivers = drivers.Length > 0 ? drivers : [new Scripted(Provider)];
        Store = store;
        Files = files;
        Load = new(clock);
        Processes = new(Files);
        var charter = Host.Wiring.Core.Charter;
        if (store.Deny is { } kind) charter = charter with { Rules = charter.Rules.Add(new(0, Effect.Deny, new(kind, [.. store.DenyWhen]))) };
        kernel = Microkernel.Open(Store, clock, charter, FakeClock.Retry, DirectLease);
        var members = Host.Wiring.Core.Attach(kernel);
        hal = members[HalService.Member.Name];
        admission = members[AdmissionService.Member.Name];
        config = members[Services.Config];
        runtime = members[Services.Runtime];
        Work = members["work"];
        Copies = members["copies"];
        Delivery = members["delivery"];
        Records = members["records"];
        Plugins = members["plugins"];
        Window = members[Services.Window];
    }

    /// <summary>The window's entry, which starts sessions and watches.</summary>
    public Handle Window { get; }
    public Handle Work { get; }
    public Handle Copies { get; }
    public Handle Delivery { get; }
    public Handle Records { get; }
    public Handle Plugins { get; }
    public Handle Attach(long consumer) => kernel.Attach(consumer);

    public long Runtime => runtime.Consumer;
    public Handle HalHandle => hal;
    public Handle RuntimeHandle => runtime;
    public RuntimeService Service { get; private set; } = null!;
    public Func<(long Consumer, CancellationToken Until), Task>? Attached { get; set; }

    /// <summary>The driver reads the account again, as when the person refreshes it.</summary>
    public async Task ReadAccount(string name, string provider = Provider)
    {
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Done(IReadOnlyList<ProviderReading> all)
        {
            if (all.Single(p => p.Provider == provider).Accounts.Single(a => a.Name == name) is { ReadAt: not null, Operation: null }) read.TrySetResult();
        }
        Accounted += Done;
        try
        {
            if (!accounts!.Book.Press("refresh", $"read-{Guid.NewGuid()}", provider, name, null)) throw new XunitException($"{name} cannot be read");
            await read.Task.WaitAsync(Patience.Token);
        }
        finally { Accounted -= Done; }
    }

    /// <summary>What a start waits for to know its folder, where a test makes one answer late as a site that has to come up does.</summary>
    public Func<string, CancellationToken, Task<string?>>? Finding { get; set; }

    /// <summary>What a look at a folder waits for on the disk itself, where a test puts one on a share that sleeps. Hal's one place for files is held meanwhile.</summary>
    public Func<string, Task>? Waking { get; set; }

    sealed class Disk(Rig rig) : FilesThrough(rig.Files)
    {
        public override async ValueTask<Daoris.Hal.Entry?> StatAsync(FilePath path)
        {
            if (rig.Waking?.Invoke(path.Text) is { } awake) await awake;
            return await base.StatAsync(path);
        }
    }

    public ValueTask DropRuntime() => runtime.DisposeAsync();
    public Task RuntimeEnded => running.WaitAsync(Patience.Token);
    public async Task<RuntimeService.RestartRequired> ExpectRestart()
    {
        var failure = await Xunit.Assert.ThrowsAsync<RuntimeService.RestartRequired>(() => RuntimeEnded.WaitAsync(TimeSpan.FromSeconds(10)));
        running = Task.CompletedTask;
        return failure;
    }
    public Task<Sent> Return(Take take, TimeSpan? delay = null) => runtime.GiveBack(take.Receipt, clock.Now + (delay ?? FakeClock.Lease));
    public ValueTask DropConfiguration() => config.DisposeAsync();

    public FakeClock Clock => clock;
    public TimeSpan Park => policy.Park;
    public TimeSpan Backoff => policy.Backoff;

    public async Task PastLease(string id, TimeSpan lease)
    {
        for (var i = 0; i < 3; i++)
        {
            clock.Now += lease / 2;
            if (running.IsCompleted) await Window.SendAdmittedAsync(new Message("tick", id)).WaitAsync(Patience.Token);
            else await Call(RuntimeProtocol.Context, id);
        }
    }

    public async Task Advance(TimeSpan span, Task? before = null)
    {
        var due = clock.Now + span;
        var waiting = clock.UntilWaiting(due, Patience.Token);
        if (before is not null && await Task.WhenAny(waiting, before).WaitAsync(Patience.Token) != waiting)
            throw new XunitException("the operation ended before backoff");
        await waiting;
        clock.Now = due;
    }

    /// <summary>The machine sleeps until then and wakes. No timer counts that time, so nothing runs at a time in between. The kernel reads the clock
    /// for the message sent, serves what is due and has done so when this returns.</summary>
    public async Task SleepUntil(DateTimeOffset at)
    {
        clock.Sleep(at - clock.Now);
        woken = at;
        await Window.SendAdmittedAsync(new Message("tick", "clock")).WaitAsync(Patience.Token);
    }

    /// <summary>The platform's files, Daoris's home among them.</summary>
    public MemoryFiles Files { get; }
    public FakeLoad Load { get; }
    public FakeProcesses Processes { get; }

    /// <summary>What the person's own programs are started with, as Hal reads it for each start.</summary>
    public IReadOnlyDictionary<string, string> Person { get; set; } = new Dictionary<string, string>();

    /// <summary>The rig, its members started, the runtime with the drivers given (the scripted driver of the settings' provider where none is) under the
    /// policy given. The window takes asks before recovery. A restarted test waits for this run's rows alone.</summary>
    public static Task<Rig> Open(Policy? policy = null, params IDriver[] drivers) => Open(Machine(), policy, drivers);

    /// <summary>The rig, as <see cref="Open(Policy?, IDriver[])"/>, its machine settings the text given.</summary>
    public static Task<Rig> Open(string machine, Policy? policy = null, params IDriver[] drivers) => Open(new Recorded(), machine, policy, drivers);

    /// <summary>The rig, as <see cref="Open(string, Policy?, IDriver[])"/>, with each repository given registered in a settings file of its own, as a person's
    /// registration is.</summary>
    public static Task<Rig> Open(string machine, Repository[] registered, Policy? policy, params IDriver[] drivers) =>
        new Rig(new Recorded(), new(), new MemoryFiles(), policy, drivers) { Registered = registered }.StartAsync(machine);

    Repository[] Registered { get; init; } = [];

    public async Task<Rig> Restart(IDriver? driver = null, string? machine = null, TimeSpan? runtimeLease = null,
        Func<(long Consumer, CancellationToken Until), Task>? attached = null,
        bool quit = false, ReadHistory? history = null, IDriver[]? installed = null)
    {
        await CloseAsync(quit).WaitAsync(Patience.Token);
        dropped = true;
        var next = new Rig(Store, clock, Files, policy, installed ?? (driver is null ? drivers : [driver])) { Attached = attached, Person = Person };
        next.Load.MemoryAvailable = Load.MemoryAvailable;
        return await next.StartAsync(machine, runtimeLease: runtimeLease, history: history).WaitAsync(Patience.Token);
    }

    /// <summary>The next start of a machine that lost its power once this many commits were on the disk. What was in memory is gone, and so is what came later.</summary>
    public async Task<Rig> Lost(int commits, params IDriver[] installed)
    {
        var record = new Recorded();
        foreach (var changes in Store.Commits.Take(commits)) record.Commit(changes);
        return await new Rig(record, new() { Now = clock.Now }, Files, policy, installed).StartAsync(null).WaitAsync(Patience.Token);
    }

    internal static Task<Rig> Open(Recorded store, string machine, Policy? policy, IDriver[] drivers, Action<Rig>? opening = null, FakeClock? clock = null,
        TimeSpan? runtimeLease = null, ReadHistory? history = null) =>
        new Rig(store, clock ?? new(), new MemoryFiles(), policy, drivers).StartAsync(machine, opening, runtimeLease, history);

    public static readonly string[] History = ["session.*", "context.*", "run.*", "turn.*", "act.*", "work.*", "plugin.*", Kinds.ConsumerEnded];

    public static async Task<long> Replay(Handle window, IEnumerable<string> kinds, Action<Read> row)
    {
        var through = await window.DeclareAndJoinAsync("history", kinds, fromStart: true).WaitAsync(Patience.Token);
        while (await window.ReadThroughAsync("history", through).WaitAsync(Patience.Token) is { } read) row(read);
        return through;
    }

    async Task<Rig> StartAsync(string? machine, Action<Rig>? opening = null, TimeSpan? runtimeLease = null, ReadHistory? history = null)
    {
        if (machine is not null)
        {
            var settings = FilePath.Parse(Home) / Scope.Machine.File(grants: false);
            await Files.CreateFolderAsync(settings.Parent!.Value);
            await Files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(machine));
        }
        foreach (var repository in Registered)
        {
            // A registered folder is a repository: it holds the declaration Configuration reads from it.
            await Files.CreateFolderAsync(FilePath.Parse(repository.Folder));
            await Files.WriteWholeAsync(FilePath.Parse(repository.Folder) / "daoris.json", "{}"u8.ToArray());
            var file = FilePath.Parse(Home) / Scope.Repository(repository.Name).File(grants: false);
            await Files.CreateFolderAsync(file.Parent!.Value);
            await Files.WriteWholeAsync(file, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                { version = 1, repositoryFolder = repository.Folder, mainLine = repository.Line, workspace = repository.Workspace },
                new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull })));
        }
        using var claim = await ClaimRuntime(runtimeLease);
        if (drivers.Any(d => d.Accounts is not null)) accounts = claim.ConnectAccounts(readings => Accounted?.Invoke(readings), stopping.Token);
        runs.Add((await HalService.OpenAsync(hal, new Disk(this), Processes, Load, 1, FakeClock.Lease, clock, person: () => Person)).RunAsync());
        runs.Add((await ConfigurationService.OpenAsync(config, Host.Wiring.Core, Home, QueueLease, clock, Store.Folders ?? StringComparer.Ordinal,
            StringComparer.FromComparison(Processes.VariableNames), path => path, accounts: accounts)).RunAsync());
        runs.Add((await AdmissionService.OpenAsync(admission, Home, FakeClock.Lease, clock, Patience.Token)).RunAsync());
        asks = await WindowAsks.OpenAsync(Window, PressSeat.Desktop, FakeClock.Lease, clock);
        Action<Read>? observe = null;
        if (history is null) await Replay(Window, History, _ => { });
        else observe = await history(Window);
        runs.Add(asks.TakeCardsAsync(ask => incoming.Writer.TryWrite(new(ask.Message, ask)), read =>
        {
            observe?.Invoke(read);
            incoming.Writer.TryWrite(new(read.Message, Other: read));
        }));
        opening?.Invoke(this);
        await RunRuntime(claim);
        return this;
    }

    public async Task RestartRuntime(TimeSpan? runtimeLease = null, Action<Recorded>? beforeReplay = null)
    {
        await RuntimeEnded;
        Store.Writing = null;
        Store.Taken = null;
        beforeReplay?.Invoke(Store);
        runtime = kernel.Attach(Runtime);
        using var claim = await ClaimRuntime(runtimeLease);
        await RunRuntime(claim);
    }

    Task<RuntimeService.Claim> ClaimRuntime(TimeSpan? runtimeLease)
    {
        async ValueTask<Handle> Attach(long consumer, CancellationToken until)
        {
            var agent = kernel.Attach(consumer);
            try { if (Attached is { } attached) await attached((consumer, until)).WaitAsync(Patience.Token); }
            catch { await agent.DisposeAsync(); throw; }
            return agent;
        }
        return RuntimeService.ClaimAsync(runtime, Home, Attach, drivers, policy, new(runtimeLease ?? FakeClock.Lease, QueueLease, DirectLease), clock,
            StringComparer.FromComparison(Processes.VariableNames));
    }

    async Task RunRuntime(RuntimeService.Claim claim)
    {
        IPaths paths = new MemoryPaths(Store.Folders);
        Service = await claim.OpenAsync(paths.Folder, paths.FolderComparer, paths.ReportedFile,
            otherCopies: (_, folder, _, until) => Finding?.Invoke(folder, until) ?? Task.FromResult<string?>(null));
        running = Service.RunAsync(stopping.Token);
    }

    /// <summary>The machine's settings: the scripted provider cast, and each of its classes declared own on its kind, its cell as
    /// given (`allow`, `ask`, or `false`, refused); restricted, the harness is. The other built-in doors are refused, so a run
    /// offers `hand_back` alone, as the recorded provider tapes do.</summary>
    public static string Machine(bool restricted = false, params (ActClass Class, string Cell)[] doors) => new JsonObject
    {
        ["version"] = 1,
        ["roles"] = new JsonObject { ["builder"] = new JsonObject() },
        ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", (JsonNode?)new JsonObject { ["kind"] = RuntimeProtocol.Own(d.Class), ["is"] = "own" })))
        {
            [Session.HandBack] = new JsonObject { ["kind"] = RuntimeProtocol.HandBack, ["is"] = "tool" },
        },
        ["defaults"] = new JsonObject
        {
            ["harness"] = restricted ? "restricted" : "full",
            ["cast"] = new JsonObject { ["provider"] = Provider },
            ["doors"] = new JsonObject(doors.Select(d => KeyValuePair.Create($"{d.Class}", d.Cell == "false" ? JsonValue.Create(false) : (JsonNode?)JsonValue.Create(d.Cell))))
            {
                ["status"] = false, ["reassign"] = false, [Session.Ask] = false, [Session.HelperStart] = false,
            },
        },
    }.ToJsonString();

    /// <summary>The window starts a session of a builder in a workspace, with the brief and the cast where one is given, and in a repository and a room both
    /// where asked, a place configuration refuses: the session's id and reply, optionally after a state change.</summary>
    public async Task<(string Id, Stored Answer)> Start(string brief, Cast? cast = null, bool both = false, string role = "builder",
        string? folder = null, SessionState? until = null)
    {
        var answer = await Window.CallAsync(Starting(brief, cast, both, role, folder)).WaitAsync(Patience.Token);
        var reply = answer.Reply ?? throw new XunitException($"the start was answered {answer.Word}: {answer.Reason}");
        var id = (reply.Message.Attrs["session"] as Value.Text)?.V ?? throw new XunitException($"the start's answer {reply.Message.Kind} names no session");
        if (until is { } state) await Until(Became(id, state));
        return (id, reply);
    }

    public async Task<string> Running(string brief = "build", Cast? cast = null, string role = "builder")
    {
        var (id, _) = await Start(brief, cast, role: role);
        await Ran(id, 1);
        return id;
    }

    /// <summary>The window's request of the kind about the subject, with the body given, and its answer or the kernel's word.</summary>
    public Task<Answer> Call(string kind, string subject = "work", string body = "") =>
        Window.CallAsync(new Message(kind, subject) { Request = true, Deadline = clock.Now.AddHours(1), Body = body }).WaitAsync(Patience.Token);

    /// <summary>The window's request that the session goes on with the cast named.</summary>
    public Task<Answer> MoveTo(string id, Cast to)
    {
        var attrs = Attrs.None;
        foreach (var (name, value) in new[] { ("provider", to.Provider), ("model", to.Model), ("effort", to.Effort), ("account", to.Account) })
            if (value is not null) attrs = attrs.With(name, value);
        return Window.CallAsync(new Message(RuntimeProtocol.Move, id) { Request = true, Deadline = clock.Now.AddHours(1), Attrs = attrs }).WaitAsync(Patience.Token);
    }

    /// <summary>Another session's question as an agent on duty reads it.</summary>
    public static string From(string id, string question) => $"[from session:{id}, which gets the last words of this turn as your answer]\n{question}";

    public async Task<Entry> Input(string id, int turn, Scripted driver)
    {
        await Ran(id, turn);
        return driver.Turns.Last().Input;
    }

    public async Task WithdrawStop(string id)
    {
        Store.FailOnce(c => c.Messages.Any(Became(id, SessionState.Stopped)), new Recorded.Busy());
        using var cancel = new CancellationTokenSource();
        var stop = Window.CallAsync(new Message(RuntimeProtocol.Stop, id) { Request = true, Deadline = Clock.Now + Ending }, cancel: cancel.Token);
        await Clock.UntilWaiting(Clock.Now + Backoff, Patience.Token).WaitAsync(TimeSpan.FromSeconds(10));
        cancel.Cancel();
        if ((await stop.WaitAsync(Patience.Token)).Word != Kinds.Ended) throw new XunitException("stop committed before withdrawal");
        Clock.Now += Backoff;
    }

    public Message Starting(string brief, Cast? cast = null, bool both = false, string role = "builder", string? folder = null)
    {
        folder ??= Store.NextFolder();
        var attrs = Attrs.None.With("role", role).With("workspace", "w").With("folder", folder);
        if (cast?.Provider is { } provider) attrs = attrs.With("provider", provider);
        if (cast?.Model is { } model) attrs = attrs.With("model", model);
        if (cast?.Effort is { } effort) attrs = attrs.With("effort", effort);
        if (cast?.Account is { } account) attrs = attrs.With("account", account);
        if (both) attrs = attrs.With("repository", "r").With("room", "m");
        return new Message(RuntimeProtocol.Start, "work") { Request = true, Deadline = clock.Now.AddHours(1), Attrs = attrs, Body = brief };
    }

    /// <summary>What the window's watch has read, in its order, up to and with the first the test waits for, read on until it comes. A request answered
    /// before the watch reaches it is no read of the watch's: the record holds it.</summary>
    public async Task<List<Stored>> Until(Func<Stored, bool> waited, long after = 0) =>
        [.. watched.Take(1 + await ReadUntil(r => r.Message.Seq > after && waited(r.Message))).Select(r => r.Message)];

    public async Task<Stored> SayAndRun(string id, string text, int turn)
    {
        await Call(RuntimeProtocol.Say, id, text);
        return await Ran(id, turn);
    }

    public async Task<long> Yield(string id, Scripted.Run run, string? said = null, long after = 0)
    {
        if (said is not null) run.Text(said);
        run.End("yielded");
        return (await Until(Became(id, SessionState.WaitingOnPerson), after))[^1].Seq;
    }

    public async Task<Stored> Ran(string id, int turn)
    {
        var next = (await Until(m => Written(RuntimeProtocol.Closed, id)(m) || Written(RuntimeProtocol.TurnRan, id)(m) && Body(m)["turn"]!.GetValue<int>() == turn))[^1];
        return next.Message.Kind == RuntimeProtocol.TurnRan ? next : throw new XunitException(next.Message.Body);
    }

    async Task<int> ReadUntil(Predicate<Seen> waited)
    {
        int at;
        while ((at = watched.FindIndex(waited)) < 0)
        {
            // The kernel sets its timer by the time it last read. Where a test moved the clock in between, that timer is due only after the time the
            // test stopped at, and nothing else wakes the kernel. A message sent after the move does: the kernel reads the clock again for it, serves what
            // is due and sets its timer anew. One for each move is enough, and without a moved clock there is nothing to wake it for.
            if (clock.Now is var now && now != woken)
            {
                woken = now;
                _ = Window.SendAsync(new Message("tick", "clock"));
            }
            watched.Add(await incoming.Reader.ReadAsync(Patience.Token));
        }
        return at;
    }

    public async Task<WindowAsk> Asked(long after = 0) =>
        watched[await ReadUntil(r => r.Ask is not null && r.Message.Seq > after)].Ask!;

    /// <summary>Other requests the test takes through the window's handle, such as a door it holds open.</summary>
    public async Task<Read> Asked(string kind, long after = 0) =>
        watched[await ReadUntil(r => r.Other is { Request: true } && r.Message.Seq > after && r.Message.Message.Kind == kind)].Other!;

    public async Task<Read> Build(Scripted driver, string id)
    {
        var kind = RuntimeProtocol.Act("build");
        await Window.DeclareAndJoinAsync("build", [kind], 1, FakeClock.Lease);
        await Until(Written(RuntimeProtocol.TurnRan, id));
        driver.Current.Report(new Report.ActProposed(new(1, 1, "a"), ActClass.Door, "build", "build it"));
        return await Asked(kind: kind);
    }

    public async Task FinishBuildAndDrop(Read door, string crash = RuntimeProtocol.Done)
    {
        Store.Wrote = m => { if (m.Message.Kind == crash) _ = DropRuntime(); };
        await Window.Acknowledge(door.Receipt, new Message(RuntimeProtocol.Done, door.Message.Message.Subject) { Text = "built" });
        await RuntimeEnded;
        Store.Wrote = null;
    }

    public Task<Sent> Answer(WindowAsk asked, string answer, string? scope = null) =>
        asks.AnswerAsync(asked.Message.Seq, asked.Version, answer, scope).WaitAsync(Patience.Token);

    /// <summary>A message of the kind about the session.</summary>
    public static Func<Stored, bool> Written(string kind, string session) => m => m.Message.Kind == kind && m.Message.Subject == session;

    /// <summary>The session's state changed to the one given.</summary>
    public static Func<Stored, bool> Became(string session, SessionState state) => m => Written(RuntimeProtocol.Became, session)(m) && StateOf(m) == state;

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

    async Task CloseAsync(bool quit)
    {
        if (accounts is not null) await accounts.DisposeAsync();
        if (quit)
        {
            await asks.CloseAsync(Stop());
            await config.DisposeAsync();
            await admission.DisposeAsync();
            await hal.DisposeAsync();
            await Task.WhenAll(runs).WaitAsync(Patience.Token);
        }
        await kernel.DisposeAsync();
        if (!quit) await Task.WhenAll([running, .. runs]).WaitAsync(Patience.Token);
        await runtime.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (!dropped)
        {
            await CloseAsync(quit: true).WaitAsync(Patience.Token);
            Store.Dispose();
        }
        stopping.Dispose();
    }

    public sealed class Recorded : CommitStore
    {
        public StringComparer Folders { get; init; } = new MemoryPaths().FolderComparer;
        int copies;
        public string NextFolder() => Interlocked.Increment(ref copies) switch { 1 => "/work/w", var n => $"/work/copy-{n}" };

        public sealed class Busy : Exception;
        public override bool IsTransient(Exception failure) => failure is Busy || base.IsTransient(failure);

        public string? Deny { get; init; }
        public Test[] DenyWhen { get; init; } = [];
        public Action<Take>? Taken { get; set; }
        public Action<Stored>? Wrote { get; set; }
        public ConcurrentQueue<Changes> Commits { get; } = new();

        public override void Commit(Changes changes)
        {
            base.Commit(changes);
            Commits.Enqueue(changes);
            foreach (var take in changes.Taken) Taken?.Invoke(take);
            foreach (var message in changes.Messages) Wrote?.Invoke(message);
        }
    }
}
