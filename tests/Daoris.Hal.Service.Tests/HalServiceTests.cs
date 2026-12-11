using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Service.Tests;

public sealed class HalServiceTests
{
    static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task A_caller_with_no_inbox_loop_writes_stats_moves_and_deletes_a_file_through_hal_and_no_row_holds_its_content()
    {
        await using var rig = await Rig.Open();
        var (hal, content) = (rig.Hal, $"content-{Guid.NewGuid():N}");

        Assert.True((await hal.CreateFolderAsync("/work", rig.Until)).Done);
        Assert.True((await hal.WriteWholeAsync("/work/a.txt", Content(content), rig.Until)).Done);
        var written = (await hal.StatAsync("/work/a.txt", rig.Until)).Entry!;
        Assert.Equal((false, (long)Encoding.UTF8.GetByteCount(content)), (written.Folder, written.Length));
        Assert.True((await hal.MoveAsync("/work/a.txt", "/work/b.txt", rig.Until)).Done);
        Assert.Equal(content, Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse("/work/b.txt")))!));
        Assert.True((await hal.DeleteAsync("/work/b.txt", rig.Until)).Done);
        var gone = await hal.StatAsync("/work/b.txt", rig.Until);
        Assert.True(gone.Done);
        Assert.Null(gone.Entry);

        var record = rig.Record();
        Assert.Contains(record, m => m.Kind == HalProtocol.Write);
        Assert.All(record, m => Assert.DoesNotContain(content, m.Body + m.Text + m.Attrs.ToJson()));
        Assert.False(rig.CallerInbox.TryRead(out _));   // the kernel answered each call
    }

    [Fact]
    public void The_client_reads_the_platforms_faults_by_their_names() =>
        Assert.Equal(Enum.GetNames<FileFaultKind>(), Enum.GetNames<Fault>().Take(Enum.GetNames<FileFaultKind>().Length));

    [Fact]
    public async Task A_done_that_is_not_the_services_reply_ends_no_call()
    {
        await using var rig = await Rig.Open(serve: false);
        var call = rig.Hal.StatAsync("/a.txt", rig.Until);
        var act = (await rig.HalSeat.Inbox.ReadAsync(Patience.Token)).Message.Message;
        await rig.Forge(new Message(HalProtocol.Done, rig.CallerBox, act.Subject) { Attrs = act.Attrs });   // the owner may send anything, but no reply
        var other = rig.Other();
        Assert.Same(other, await Task.WhenAny(other, call));
    }

    [Fact]
    public async Task A_reply_the_client_cannot_read_ends_its_call_as_other()
    {
        await using var rig = await Rig.Open(serve: false);
        var calls = new[] { rig.Hal.StatAsync("/a.txt", rig.Until), rig.Hal.StatAsync("/b.txt", rig.Until) };
        foreach (var (kind, body) in new[] { (HalProtocol.Done, "not json"), ("hal.odd@1", "") })
        {
            var act = (await rig.HalSeat.Inbox.ReadAsync(Patience.Token)).Message;
            await rig.HalSeat.SendAsync(new Message(kind, rig.CallerBox, act.Message.Subject) { ReplyTo = act.Seq, Body = body });
        }
        Assert.All(await Task.WhenAll(calls).WaitAsync(Patience.Token), r => Assert.Equal(Fault.Other, r.Fault));
    }

    [Fact]
    public async Task An_act_the_gate_denies_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), new byte[] { 1 });
        static Condition Guard(string kind, string name) =>
            new(0, Effect.Deny, new Match(kind, HalProtocol.Address, [new Test($"msg.{name}", Op.Eq, Value.Of("/work/.env"))]));
        await rig.Policy("guard", Guard(HalProtocol.Write, "path"), Guard(HalProtocol.Move, "target"));
        await rig.Policy("aside", new Condition(0, Effect.Allow, new Match("file.*", Boxes.Of(rig.HalId), [])));
        var write = new Message(HalProtocol.Write, HalProtocol.Address, "/work/.env") { Attrs = Attrs.None.With("path", "/work/.env") };

        var plain = write with { Subject = "/work/x", Attrs = Attrs.None.With("path", "/work/x") };
        Assert.Equal("Other", await rig.Raw(plain, new Throwing()));   // no stream, and its disposal throws: the service goes on
        var denied = await rig.Hal.WriteWholeAsync("/work/.env", Content("secret"), rig.Until);
        var into = await rig.Hal.MoveAsync("/work/a.txt", "/work/.env", rig.Until);
        var respelled = await rig.Hal.WriteWholeAsync("/work//.env", Content("secret"), rig.Until);   // the same place, a form the rule did not read
        Assert.Equal((Fault.Refused, Fault.Refused, Fault.BadName), (denied.Fault, into.Fault, respelled.Fault));
        Assert.Equal("BadName", await rig.Raw(plain with { Subject = "/work/ok.txt" }, Content("secret")));   // a subject a rule may read, another path acted on
        Assert.Equal("Other", await rig.Raw(write with { To = Boxes.Of(rig.HalId) }, Content("secret")));   // sent past the address the rule guards
        Assert.Null(await rig.Files.StatAsync(FilePath.Parse("/work/.env")));
    }

    sealed class Throwing : IDisposable
    {
        public void Dispose() => throw new IOException("the disk is full");
    }

    [Fact]
    public async Task A_busy_act_is_sent_again_at_the_time_its_caller_gives()
    {
        await using var rig = await Rig.Open(new BusyOnce(new MemoryFiles()));
        var place = FilePath.Parse("/a.txt");
        var busy = await rig.Hal.WriteWholeAsync("/a.txt", Content("x"), rig.Until);
        Assert.Equal(Fault.Busy, busy.Fault);
        Assert.Contains("/a.txt", busy.Reason);

        var at = rig.Clock.Now.AddSeconds(30);
        var again = rig.Hal.WriteWholeAsync("/a.txt", Content("x"), rig.Until, notBefore: at);
        await rig.Clock.UntilWaiting(at, Patience.Token);
        Assert.Null(await rig.Files.StatAsync(place));
        rig.Clock.Now = at;
        Assert.True((await again.WaitAsync(Patience.Token)).Done);
        Assert.NotNull(await rig.Files.StatAsync(place));
    }

    [Fact]
    public async Task Acts_on_other_paths_run_side_by_side_up_to_the_number_given_and_the_next_is_read_once_one_ends()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held, many: 2);
        var writes = new[] { "/a.txt", "/b.txt", "/c.txt" }.Select(p => rig.Hal.WriteWholeAsync(p, Content(p), rig.Until)).ToList();
        var (one, two) = (await held.Next(), await held.Next());
        var unread = rig.HalSeat.Inbox.WaitToReadAsync(Patience.Token).AsTask();
        Assert.Same(unread, await Task.WhenAny(unread, held.Started.WaitToReadAsync().AsTask()));
        Assert.True(rig.HalSeat.Inbox.TryPeek(out var third));
        Assert.Equal("/c.txt", third.Message.Message.Subject);   // unread while two acts are in flight
        one.LetGo();
        var last = await held.Next();
        Assert.Equal("/c.txt", last.Path.Text);
        two.LetGo();
        last.LetGo();
        Assert.All(await Task.WhenAll(writes).WaitAsync(Patience.Token), r => Assert.True(r.Done));
    }

    [Fact]
    public async Task Acts_on_a_path_and_a_folder_above_it_run_in_the_order_read_and_a_request_s_end_stops_a_tree_delete()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held, many: 3);
        Assert.True((await rig.Hal.CreateFolderAsync("/a", rig.Until)).Done);
        var write = rig.Hal.WriteWholeAsync("/a/x.txt", Content("x"), rig.Until);
        var writing = await held.Next();
        var deadline = rig.Clock.Now.AddSeconds(30);
        var delete = rig.Hal.DeleteAsync("/a", deadline, tree: true);
        Assert.True((await rig.Hal.StatAsync("/b", rig.Until)).Done);   // read after the delete, on another path: done beside the write
        writing.LetGo();
        Assert.True((await write.WaitAsync(Patience.Token)).Done);
        var deleting = await held.Next();
        Assert.Equal(("/a", true, false), (deleting.Path.Text, deleting.Tree, deleting.Beside));
        await rig.Clock.UntilWaiting(deadline, Patience.Token);
        rig.Clock.Now = deadline;
        Assert.Equal(Fault.TimedOut, (await delete.WaitAsync(Patience.Token)).Fault);
        Assert.True(deleting.Token.IsCancellationRequested);
    }

    /// <summary>The files as they are, for a test's wrapper to change the acts it means.</summary>
    class Through(IFiles inner) : IFiles
    {
        public virtual ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => inner.WriteWholeAsync(path, content, ct);
        public virtual ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default) => inner.DeleteAsync(path, tree, ct);
        public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default) => inner.ReadAsync(path, ct);
        public Stream OpenRead(FilePath path) => inner.OpenRead(path);
        public ValueTask<Entry?> StatAsync(FilePath path) => inner.StatAsync(path);
        public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => inner.ListAsync(folder);
        public ValueTask CreateFolderAsync(FilePath folder) => inner.CreateFolderAsync(folder);
        public ValueTask MoveAsync(FilePath from, FilePath to) => inner.MoveAsync(from, to);
        public IWatch Watch(FilePath folder, int most) => inner.Watch(folder, most);
    }

    /// <summary>The files, refusing the first whole write as held by another program.</summary>
    sealed class BusyOnce(IFiles inner) : Through(inner)
    {
        int busy = 1;

        public override ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) =>
            Interlocked.Exchange(ref busy, 0) == 1 ? throw new FileFault(FileFaultKind.Busy, path, $"'{path}' is held by another program") : base.WriteWholeAsync(path, content, ct);
    }

    /// <summary>The files, holding each whole write and delete as it starts until the test lets it go or its token fires.</summary>
    sealed class Held(IFiles inner) : Through(inner)
    {
        readonly Channel<Hold> started = Channel.CreateUnbounded<Hold>();

        public ChannelReader<Hold> Started => started.Reader;

        public Task<Hold> Next() => started.Reader.ReadAsync(Patience.Token).AsTask();

        public override async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
        {
            await Holding(path, false, ct);
            await base.WriteWholeAsync(path, content, ct);
        }

        public override async ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default)
        {
            await Holding(path, tree, ct);
            await base.DeleteAsync(path, tree, ct);
        }

        int open;

        async Task Holding(FilePath path, bool tree, CancellationToken ct)
        {
            var hold = new Hold(path, tree, ct, Interlocked.Increment(ref open) > 1);
            try
            {
                started.Writer.TryWrite(hold);
                await hold.Gone.WaitAsync(ct);
            }
            finally { Interlocked.Decrement(ref open); }
        }
    }

    /// <summary>An act held as it starts, and whether another was held then.</summary>
    sealed record Hold(FilePath Path, bool Tree, CancellationToken Token, bool Beside)
    {
        readonly TaskCompletionSource go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Gone => go.Task;

        public void LetGo() => go.SetResult();
    }

    /// <summary>The kernel on an in-memory record with the fake clock, its one member `owner` holding every act; the principal `hal` reading the address
    /// `hal`, the Hal service over the files carrying out `many` acts at once unless the test reads its seat itself; and a caller allowed `file.*` to
    /// `hal`, which reads no inbox: the kernel answers its calls.</summary>
    sealed class Rig : IAsyncDisposable
    {
        static readonly Charter Charter = new([new("owner")],
            [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("principal.name", Op.Eq, Value.Of("owner"))]))]);

        readonly SqliteStore store = new(":memory:");
        readonly Microkernel kernel;
        readonly Seat owner;
        readonly List<(Seat Seat, Task Loop)> loops = [];
        Seat asker = null!;

        Rig(IFiles files)
        {
            Files = files;
            kernel = Microkernel.Open(store, Clock, Charter);
            owner = kernel.Attach(kernel.Member("owner"));
        }

        public FakeClock Clock { get; } = new();
        public IFiles Files { get; }
        public HalClient Hal { get; private set; } = null!;
        public long HalId { get; private set; }
        public Seat HalSeat { get; private set; } = null!;
        public string CallerBox => Boxes.Of(asker.Principal);
        public ChannelReader<Delivery> CallerInbox => asker.Inbox;
        public DateTimeOffset Until => Clock.Now.AddHours(1);

        public static async Task<Rig> Open(IFiles? files = null, bool serve = true, int many = 1)
        {
            var rig = new Rig(files ?? new MemoryFiles());
            rig.HalId = await rig.Make("hal");
            await rig.Verb(Kinds.AddressBind, JsonSerializer.Serialize(new { name = HalProtocol.Address, holder = Boxes.Of(rig.HalId) }));
            var caller = await rig.Make("caller");
            await rig.Policy("caller", new Condition(0, Effect.Allow, new Match("file.*", HalProtocol.Address, [])));
            rig.HalSeat = rig.kernel.Attach(rig.HalId);
            rig.loops.Add((rig.HalSeat, serve ? new HalService(rig.HalSeat, rig.Files, many).RunAsync() : Task.CompletedTask));
            rig.asker = rig.kernel.Attach(caller);
            rig.Hal = new HalClient(rig.asker);
            rig.loops.Add((rig.asker, Task.CompletedTask));
            return rig;
        }

        /// <summary>Sends an act as the caller, past its client, and returns the fault the service answered (none where it was done).</summary>
        public async Task<string?> Raw(Message act, IDisposable attachment)
        {
            var sent = await asker.SendAsync(act with { Request = true, Deadline = Until }, attachment);
            while (true)
            {
                var d = await Other();
                await asker.Done(d);
                if (d.Message.Message.ReplyTo == sent.Seq) return (d.Message.Message.Attrs[HalProtocol.FaultKind] as Value.Text)?.V;
            }
        }

        /// <summary>The next delivery in the caller's inbox: what no call of its client awaits.</summary>
        public Task<Delivery> Other() => asker.Inbox.ReadAsync(Patience.Token).AsTask();

        /// <summary>Sends as the owner, who holds every act.</summary>
        public Task<Sent> Forge(Message m) => owner.SendAsync(m);

        async Task<long> Make(string name) => (await Verb(Kinds.PrincipalCreate, JsonSerializer.Serialize(new { name }))).Made!.Value;

        async Task<Sent> Verb(string kind, string body)
        {
            var sent = await owner.SendAsync(new Message(kind, Kinds.Kernel, "kernel") { Body = body });
            Assert.Equal(Verdict.Delivered, sent.Verdict);
            return sent;
        }

        public Task Policy(string origin, params Condition[] rules) => Verb(Kinds.ConditionRegister, new JsonObject
        {
            ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]),
        }.ToJsonString());

        /// <summary>Every message the record holds, in its order.</summary>
        public List<Message> Record() => [.. Enumerable.Range(1, (int)store.Load().LastSeq).Select(seq => store.Get(seq)!.Message)];

        public async ValueTask DisposeAsync()
        {
            foreach (var (seat, loop) in loops)
            {
                await seat.DisposeAsync();
                await loop.WaitAsync(Patience.Token);
            }
            await kernel.DisposeAsync();
            store.Dispose();
        }
    }
}
