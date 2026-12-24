using System.Text;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Host.Tests;

/// <summary>A whole host over a home of the test's own: its record on the disk, its files, programs and clock in memory. xunit runs the tests
/// of one class one after another and classes side by side, so each subject here is a class, named as its file is.</summary>
public abstract partial class HostFixture() : WindowFixture(20, "/work"), IAsyncLifetime
{
    private protected static readonly object Draft = new { repository = "lib", folder = "/work", branch = "next", title = "Repair", brief = "原文", role = "builder" };

    /// <summary>A system that folds case and separates names as the test machine does.</summary>
    private protected sealed class FoldingPaths : IPaths
    {
        public StringComparer FolderComparer => StringComparer.OrdinalIgnoreCase;
        public string Portable(string text) => text.Replace(Path.DirectorySeparatorChar, '/');
        public FilePath FromSystem(string text) => FilePath.Parse(Portable(text));
        public string ToSystem(FilePath path) => path.Text.Replace('/', Path.DirectorySeparatorChar);
    }

    readonly Scratch scratch = new("host-");
    private protected readonly FakeClock clock = new();
    private protected readonly FakeClock fileClock = new();
    private protected MemoryFiles files = null!;
    private protected Scripted driver = new("scripted", new TaskCompletionSource().Task, Scripted.Deaf, probe: true);
    private protected readonly Channel<HostWindow> windows = Channel.CreateUnbounded<HostWindow>();
    private protected readonly Channel<Stored> writes = Channel.CreateUnbounded<Stored>();
    private protected readonly List<RestartRequired> faults = [];
    private protected TaskCompletionSource? replay;
    private protected TaskCompletionSource folding = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private protected readonly Policy policy = new(FakeClock.Retry);
    private protected long? recovering;
    private protected bool claimed, early, quitOnLeave;
    private protected Action<Message>? committed;
    private protected Answer? recovered;
    private protected CancellationTokenSource quit = new();
    private protected Task running = Task.CompletedTask;
    private protected Home home = null!;
    private protected HostRuntime host = null!;
    private protected FakeProcesses programs = null!;
    private protected FakeLoad load = null!;
    private protected int failures;
    private protected bool failAnswer;

    public async Task InitializeAsync()
    {
        files = new(fileClock);
        programs = new(files) { Clock = clock };
        load = new(clock);
        home = Home.Resolve(new MemoryPlatform(files, programs, new FoldingPaths()) { Load = load }, scratch.Path);   // SQLite's: everything else is in memory
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.CreateFolderAsync(settings.Parent!.Value);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes("""
            { "version": 1, "doors": { "resume": { "kind": "kernel.take.resume", "is": "own" },
              "send": { "kind": "act.send@1", "is": "tool" },
              "edit": { "kind": "act.own.write@1", "is": "own" } },
              "roles": { "limited": { "harness": "restricted" }, "preview": {
                "askSeconds": 45, "doors": { "send": "ask" } } },
              "defaults": { "cast": { "provider": "scripted" }, "doors": { "resume": "ask", "edit": "ask" } } }
            """));
        await files.CreateFolderAsync(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), "{}"u8.ToArray());
        var lib = home.Path / Scope.Repository("lib").File(false);
        await files.CreateFolderAsync(lib.Parent!.Value);
        await files.WriteWholeAsync(lib, """{"version":1,"repositoryFolder":"/work","mainLine":"next"}"""u8.ToArray());
        programs.Register("git", programs.HashObject);
        programs.Register("probe", (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(bound.Token));
        host = WithDriver(policy.Backoff);
    }

    private protected HostRuntime WithDriver(TimeSpan lease, params Scripted[] others) => WithDriver(lease, new Extensions(home), others);

    private protected HostRuntime WithDriver(TimeSpan lease, Extensions installed, params Scripted[] others) =>
        new(home, [new Drives([driver, .. others])], policy, new(lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { Extensions = installed, OpenStore = path => new Record(this, path), Watch = watch => watch with { Row = read =>
            {
                if (read.Message.Message.Kind == Opened && replay is { Task.IsCompleted: false } held)
                {
                    folding.TrySetResult();
                    held.Task.Wait(bound.Token);
                }
                watch.Row(read);
            } } };

    private protected Task<HostWindow> Interactive(Scripted? scripted = null)
    {
        driver = scripted ?? new("scripted", new TaskCompletionSource().Task, Scripted.Deaf, restrictable: false);
        host = WithDriver(FakeClock.Lease);
        return Open();
    }

    private protected async Task<(HostWindow Window, string Id, string Row)> InteractiveSession()
    {
        var window = await Interactive();
        var id = await StartSession(window);
        await Written(TurnRan);
        var row = "session/" + id;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
        return (window, id, row);
    }

    private protected sealed class Record(HostFixture test, string path) : IStore
    {
        readonly SqliteStore store = new(path);
        public void Commit(Changes changes)
        {
            if (test.failAnswer && changes.Messages.Any(m => m.Message.Kind == ConfigurationService.Answer))
            {
                test.failAnswer = false;
                throw new IOException("busy");
            }
            if (test.failures > 0 && changes.Messages.Any(m => m.Message.Kind == ConfigurationService.Prepare))
            {
                test.failures--;
                throw new IOException("busy");
            }
            store.Commit(changes);
            foreach (var row in changes.Messages) test.committed?.Invoke(row.Message);
            if (test.recovering is not null && test.replay is { Task.IsCompleted: false } &&
                changes.Messages.Any(m => m.Message.Kind is "lease.open@1" or ConfigurationService.Loaded))
            {
                if (!test.claimed) test.early = true;
                test.clock.Now += test.policy.Backoff * 0.45;
            }
            if (test.quitOnLeave && changes.Messages.Any(m => m.Message.Kind == Kinds.GroupLeave && m.Message.Subject == Requests))
                test.quit.Cancel();
            if (changes.Taken.Any(t => t.Seq == test.recovering)) test.claimed = true;
            if (test.recovering is long seq && changes.Closed.TryGetValue(seq, out var end)) test.recovered = end;
            foreach (var message in changes.Messages) test.writes.Writer.TryWrite(message);
        }
        public Answer? Ending(long seq) => store.Ending(seq);
        public bool IsTransient(Exception e) => store.IsTransient(e);
        public Loaded Load() => store.Load();
        public Sent? Find(string key) => key == "lost" ? throw new IOException("record unavailable") : store.Find(key);
        public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through)
        {
            var rows = store.Broadcasts(after, through);
            if (test.recovering is not null)
            {
                if (!test.claimed) test.early = true;
                test.clock.Now += TimeSpan.FromMilliseconds(3 * rows.Count);
            }
            return rows;
        }
        public Stored? Get(long seq) => store.Get(seq);
        public IRequestHistory History => store.History;
        public IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through) =>
            store.Broadcasts(subject, links, through);
        public void Dispose() { store.Dispose(); Assert.Equal(0, test.programs.Alive); }
    }

    private protected async Task<HostWindow> Open(bool waitForReady = true)
    {
        quit.Dispose();
        quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        running = host.RunAsync(PressSeat.Desktop, w => windows.Writer.TryWrite(w), faults.Add, quit.Token);
        var window = await Next(windows, quit.Token);
        if (waitForReady) await window.Ready.WaitAsync(bound.Token);
        return window;
    }

    /// <summary>What the running host gives next. One that fell gives nothing more, so the reason it fell ends the wait and not the test's bound.</summary>
    async Task<T> Next<T>(Channel<T> from, CancellationToken until)
    {
        var given = from.Reader.WaitToReadAsync(until).AsTask();
        if (await Task.WhenAny(given, running) == running) await running;
        await given;
        return await from.Reader.ReadAsync(until);
    }

    private protected async Task Quit()
    {
        quit.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public async Task DisposeAsync()
    {
        replay?.TrySetResult();
        try
        {
            await Quit();
            Directory.Delete(home.Folder, recursive: true);   // A host that quit holds nothing here.
        }
        finally
        {
            quit.Dispose();
            bound.Dispose();
            scratch.Dispose();
        }
    }

    private protected async Task<Stored> Written(string kind)
    {
        while (true)
        {
            var row = await Next(writes, bound.Token);
            if (row.Message.Kind == kind) return row;
        }
    }

    private protected Message Request(string kind, string subject) => new(kind, subject)
        { Request = true, Key = Guid.NewGuid().ToString(), Deadline = clock.Now + FakeClock.Lease };

    private protected async Task<string> StartSession(HostWindow window, string folder = "/work")
    {
        var start = Request(Start, "work") with { Body = "build", Attrs = Attrs.None.With("role", "builder").With("folder", folder) };
        return (await window.CallAsync(start).WaitAsync(bound.Token)).Reply!.Message.Subject;
    }

    private protected AccountReport report = new(AccountPhase.SignedIn, "Day", ["asked"]);

    private protected static string Homes(string folder) => $$$"""[{"name":"day","env":{"HOME":"/agent-home/{{{folder}}}"}}]""";

    private protected static string Machine(string folder) => $$$$"""
        {"version":1,"accounts":{"scripted":{{{{Homes(folder)}}}}},
         "defaults":{"cast":{"provider":"scripted","model":"asked","account":"day"}}}
        """;

    private protected async Task<(Message Question, Answer Original)> InterruptQuestion()
    {
        var window = await Open();
        var id = await StartSession(window);
        var consumer = Assert.IsType<SessionFact.Opened>(SessionFact.Read((await Written(Opened)).Message)).Consumer;
        await Written(TurnRan);
        driver.Current.End("yielded");
        await Written(TurnEnded);
        var question = Request(WorkAsk, id) with { Body = "check", About = consumer };
        var pending = window.CallAsync(question);
        await Written(TurnRan);
        await Quit();
        return (question, await pending.WaitAsync(bound.Token));
    }

    private protected async Task ConfigureTerminal(string rule)
    {
        programs.Register("tool", Behaviour.Run);
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), Encoding.UTF8.GetBytes($$$"""
            {"version":1,"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted"},"doors":{"run":"{{{rule}}}"}} }
            """));
    }

    // As the page gives a file: in parts, each a press of its own.
    private protected async Task<KeptFile> Give(HostWindow window, string name, byte[] content)
    {
        var (upload, half) = (Guid.NewGuid().ToString(), content.Length / 2);
        object Part(int from, int to) => new { upload, name, offset = from, total = content.Length, data = Convert.ToBase64String(content[from..to]) };
        var first = await Press(window, "attachments", "keep", Part(0, half));
        Assert.Equal((null, null), (first.Refusal, first.Kept));
        return (await Press(window, "attachments", "keep", Part(half, content.Length))).Kept!;
    }

    // Each driver step is followed by a fact the window shows, so a predicate on the drivers is read at each change.
    private protected Task Until(HostWindow window, Func<bool> seen) => Observe(window, rows => seen() ? rows : null);
}
