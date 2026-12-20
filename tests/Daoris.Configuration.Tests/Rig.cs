using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Hal;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using Xunit.Sdk;

namespace Daoris.Configuration.Tests;

/// <summary>The kernel on an in-memory record with the fake clock and the fixed charter. Hal and configuration run on the
/// platform's stand-ins. The tests make the runtime's calls and answer at the window.</summary>
sealed class Rig : IAsyncDisposable
{
    public const string Home = "/agent-home";

    readonly Channel<WindowAsk> offered = Channel.CreateUnbounded<WindowAsk>();
    WindowAsks? asks;

    readonly List<Task> runs = [];
    HashSet<string?> started = [];

    readonly bool ownsStore;

    Rig(MemoryFiles files, Held? store, Charter charter)
    {
        (Store, ownsStore) = (store ?? new Held(), store is null);
        (Files, Platform) = (files, new Platform(files));
        Kernel = Microkernel.Open(Store, Clock, charter, FakeClock.Retry, FakeClock.Lease);
        var members = Host.Wiring.Core.Attach(Kernel);
        Hal = members[HalService.Member.Name];
        Config = members[Services.Config];
        Runtime = members[Services.Runtime];
        Window = members[Services.Window];
    }

    public FakeClock Clock { get; } = new();
    public Held Store { get; }
    public MemoryFiles Files { get; }

    /// <summary>The files as the Hal service reaches them.</summary>
    public Platform Platform { get; }
    public Microkernel Kernel { get; }
    public Handle Hal { get; }
    public Handle Config { get; }
    public Handle Runtime { get; }

    /// <summary>The window's entry, where root comes in.</summary>
    public Handle Window { get; private set; }

    /// <summary>The runtime watches what configuration tells while it runs. The window takes asks unless left out.</summary>
    public static async Task<Rig> Open(MemoryFiles? files = null, bool window = true, TimeSpan? lease = null, Held? store = null, Charter? charter = null,
        IAccountCatalog? accounts = null)
    {
        var rig = new Rig(files ?? new MemoryFiles(), store, charter ?? Host.Wiring.Core.Charter);
        rig.runs.Add((await HalService.OpenAsync(rig.Hal, rig.Platform, new FakeProcesses(rig.Files), new FakeLoad(rig.Files, rig.Clock), 1, FakeClock.Lease, rig.Clock)).RunAsync());
        try
        {
            var service = await ConfigurationService.OpenAsync(rig.Config, Host.Wiring.Core, Home, FakeClock.Lease, rig.Clock, accounts: accounts);
            rig.runs.Add(service.RunAsync());
        }
        catch
        {
            await rig.DisposeAsync();
            throw;
        }
        rig.started = [.. rig.Set()];
        await rig.Runtime.SendAdmittedAsync(new Message(Kinds.GroupCreate, Watching)
        {
            Body = JsonSerializer.Serialize(new { name = Watching, kinds = new[] { ConfigurationService.Changed, ConfigurationService.Rejected }, watches = true }),
        });
        await rig.Runtime.SendAdmittedAsync(new Message(Kinds.GroupJoin, Watching) { Body = JsonSerializer.Serialize(new { group = Watching, consumer = rig.Runtime.Consumer }) });
        if (window) rig.ReadWindow(await WindowAsks.OpenAsync(rig.Window, PressSeat.Desktop, lease ?? FakeClock.Lease, rig.Clock));
        return rig;
    }

    public void ReadWindow(WindowAsks reader, Action<Read>? other = null)
    {
        asks = reader;
        runs.Add(asks.TakeCardsAsync(ask => offered.Writer.TryWrite(ask), other ?? (_ => { })));
    }

    /// <summary>The window's entry goes, holding what it took, and comes back: a new handle on its consumer, still in its group.</summary>
    public async Task WindowComesBack()
    {
        await Window.DisposeAsync();
        Window = Kernel.Attach(Window.Consumer);
        ReadWindow(await WindowAsks.OpenAsync(Window, PressSeat.Desktop, FakeClock.Lease, Clock));
    }

    /// <summary>The next ask configuration puts to the window, as the window's group takes it.</summary>
    public ValueTask<WindowAsk> Asked() => offered.Reader.ReadAsync(Patience.Token);

    public Task CloseWindow(Task closed, string reason) => asks!.CloseAsync(closed, reason);

    /// <summary>The person's answer to an ask: `once`, `refuse` or `always` (at a scope, by its name), with their sentence where given.</summary>
    public Task<Sent> Answer(WindowAsk asked, string answer, string? scope = null, string? text = null) =>
        asks!.AnswerAsync(asked.Message.Seq, asked.Version, answer, scope, text).WaitAsync(Patience.Token);

    const string Watching = "told";

    /// <summary>The next of what configuration tells while it runs, a change in force or a rejection, as the watching group reads it.</summary>
    public async Task<Message> Told() => (await Runtime.ReadAsync().WaitAsync(Patience.Token) ?? throw new XunitException("the runtime's reads ended")).Message.Message;

    /// <summary>How many sets configuration holds rules under beyond those its start registered: one for each profile a live session carries.</summary>
    public int Sets() => Set().Except(started).Count();

    IEnumerable<string?> Set() => Store.Load().Conditions.Where(c => c.SetBy == Config.Consumer).Select(c => c.Origin).Distinct();

    /// <summary>Daoris's home holding its settings folder and each file given by its name under the home.</summary>
    public static async Task<MemoryFiles> Holding(params IEnumerable<(string Name, byte[] Content)> settings)
    {
        var files = new MemoryFiles();
        await files.CreateFolderAsync(FilePath.Parse(Home) / Scope.Folder);
        foreach (var (name, content) in settings) await Put(files, name, content);
        return files;
    }

    /// <summary>A person's edit on disk while configuration runs: the file by its name under the home written whole, its folder made first, or deleted
    /// where no text is given.</summary>
    public async Task Edit(string name, string? text)
    {
        if (text is null) await Files.DeleteAsync(FilePath.Parse(Home) / name);
        else await Put(Files, name, Encoding.UTF8.GetBytes(text));
    }

    /// <summary>The SHA-256 of a text's UTF-8 bytes, in lower-case hex, as configuration hashes a file.</summary>
    public static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    static async Task Put(MemoryFiles files, string name, byte[] content)
    {
        await files.CreateFolderAsync((FilePath.Parse(Home) / name).Parent!.Value);
        await files.WriteWholeAsync(FilePath.Parse(Home) / name, content);
    }

    /// <summary>A request of the runtime's, its attributes written `name=value` apart by spaces (one with no value left out, `attempt` a number), its
    /// subject its session, and its body as given.</summary>
    Message Request(string kind, string attrs, string body = "")
    {
        var named = attrs.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(a => a.Split('=', 2)).Where(a => a[1].Length > 0).ToList();
        return new Message(kind, named.FirstOrDefault(a => a[0] == "session")?[1] ?? kind)
        {
            Request = true, Deadline = Clock.Now.AddHours(1), Body = body,
            Attrs = named.Aggregate(Attrs.None, (all, a) => a[0] == "attempt" ? all.With(a[0], int.Parse(a[1], CultureInfo.InvariantCulture)) : all.With(a[0], a[1])),
        };
    }

    /// <summary>The runtime's call, and configuration's reply; the kernel's word instead fails the test, saying what it was.</summary>
    public async Task<Message> Served(string kind, string attrs, string body = "")
    {
        var answer = await Runtime.CallAsync(Request(kind, attrs, body)).WaitAsync(Patience.Token);
        return answer.Reply?.Message ?? throw new XunitException($"{kind} was answered {answer.Word}: {answer.Reason}");
    }

    /// <summary>Queue the withdrawal as the take commits, before the kernel can wake configuration.</summary>
    public Task<Answer> Withdrawn(string kind, string attrs) => Withdrawn(Request(kind, attrs));

    public async Task<Answer> Withdrawn(Message request)
    {
        Task<Sent>? withdrawing = null;
        var taken = Store.Committed(c => c.Taken.Any(t => t.Taker == Config.Consumer), changes =>
        {
            var seq = changes.Taken.First(t => t.Taker == Config.Consumer).Seq;
            withdrawing = Runtime.SendAsync(new Message(Kinds.Withdraw, "kernel") { Body = JsonSerializer.Serialize(new { seq }) });
        });
        var call = Runtime.CallAsync(request).WaitAsync(Patience.Token);
        var changes = await taken;
        await withdrawing!.WaitAsync(Patience.Token);
        var answer = await call;
        Assert.Contains(changes.Taken, t => t.Taker == Config.Consumer && t.Seq == answer.Seq);
        return answer;
    }

    /// <summary>How the gate judges an act its maker sends: its verdict (`Admitted`, `Denied`), or where it is held, the text of the answer configuration gave
    /// its one ask, once the maker reads its end.</summary>
    public async Task<string> Judged(Handle maker, Message act)
    {
        var sent = await maker.SendAsync(act);
        if (sent.Verdict != Verdict.Held) return sent.Verdict.ToString();
        await maker.ReadAsync().WaitAsync(Patience.Token);
        var ask = Record().Single(m => m.Message.Kind == Kinds.Ask && m.Message.Re == sent.Seq);
        return Store.Ending(ask.Seq)!.Reply!.Message.Text ?? "";
    }

    /// <summary>The consumers configuration opened, in their order.</summary>
    public List<Consumer> Opened() => [.. Store.Load().Consumers.Where(c => c.Parent == Config.Consumer).OrderBy(c => c.Id)];

    /// <summary>Every message the record holds, in its order.</summary>
    public List<Stored> Record() => [.. Enumerable.Range(1, (int)Store.Load().LastSeq).Select(seq => Store.Get(seq)!)];

    public async ValueTask DisposeAsync()
    {
        await Runtime.DisposeAsync();
        if (asks is null) await Window.DisposeAsync();
        else await asks.CloseAsync(Task.CompletedTask);
        await Config.DisposeAsync();
        await Hal.DisposeAsync();
        await Task.WhenAll(runs).WaitAsync(Patience.Token);
        await Kernel.DisposeAsync();
        if (ownsStore) Store.Dispose();
    }

    /// <summary>Observe one commit before its readers wake, or refuse one as a full disk would.</summary>
    public sealed class Held : CommitStore
    {
        Func<Changes, bool>? refusing;
        Action<Changes>? observe;

        public Task<Changes> Committed(Func<Changes, bool> pick, Action<Changes>? during = null)
        {
            var reached = new TaskCompletionSource<Changes>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref observe, changes =>
            {
                if (!pick(changes)) return;
                observe = null;
                try { during?.Invoke(changes); reached.SetResult(changes); }
                catch (Exception error) { reached.SetException(error); }
            });
            return reached.Task.WaitAsync(Patience.Token);
        }

        public void Refuse(Func<Changes, bool> pick) => Volatile.Write(ref refusing, pick);

        public Task Failing(string kind)
        {
            var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Refuse(c => c.Messages.Any(m => m.Message.Kind == kind) && failed.TrySetResult());
            return failed.Task.WaitAsync(Patience.Token);
        }

        public override void Commit(Changes changes)
        {
            if (Volatile.Read(ref refusing) is { } refuse && refuse(changes) && Interlocked.CompareExchange(ref refusing, null, refuse) == refuse)
                throw new IOException("the disk is full");
            base.Commit(changes);
            Volatile.Read(ref observe)?.Invoke(changes);
        }
    }
}

/// <summary>The stand-in's files as the Hal service reaches them, the test making the next read fail, of any file or of the one named, as a file an editor
/// holds while it saves does.</summary>
sealed class Platform(MemoryFiles inner) : IFiles
{
    public const string Held = "is held by another program";

    string? failing;
    int remaining;

    public void FailNextRead(string name = "") => FailReads(name, 1);

    /// <summary>The next <paramref name="times"/> reads of the named file fail: a write's reload and the watch's read of the same save, say.</summary>
    public void FailReads(string name, int times)
    {
        Volatile.Write(ref remaining, times);
        Volatile.Write(ref failing, name);
    }

    public IWatch Watch(FilePath folder, int most) => inner.Watch(folder, most);

    public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default) =>
        Volatile.Read(ref failing) is { } name && path.Text.EndsWith(name, StringComparison.Ordinal) && Interlocked.Decrement(ref remaining) >= 0
            ? throw new FileFault(FileFaultKind.Busy, path, $"'{path}' {Held}") : inner.ReadAsync(path, ct);

    public Stream OpenRead(FilePath path) => inner.OpenRead(path);
    public IDisposable? TryHold(FilePath path, ReadOnlyMemory<byte> content) => inner.TryHold(path, content);
    public ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => inner.WriteWholeAsync(path, content, ct);
    public Func<FilePath, Task>? BeforeStat { get; set; }
    public async ValueTask<Entry?> StatAsync(FilePath path)
    {
        if (BeforeStat is { } check) await check(path);
        return await inner.StatAsync(path);
    }
    public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => inner.ListAsync(folder);
    public ValueTask CreateFolderAsync(FilePath folder) => inner.CreateFolderAsync(folder);
    public ValueTask MoveAsync(FilePath from, FilePath to) => inner.MoveAsync(from, to);
    public ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null) => inner.DeleteAsync(path, tree, ct, identity);
}
