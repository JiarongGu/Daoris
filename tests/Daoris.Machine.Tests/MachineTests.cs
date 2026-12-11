using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Machine.Port;
using Daoris.Testing;
using Xunit;

namespace Daoris.Machine.Tests;

public sealed class MachineTests
{
    static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task A_service_writes_stats_moves_and_deletes_a_file_through_the_machine_and_no_row_holds_its_content()
    {
        await using var rig = await Rig.Open();
        var (machine, content) = (rig.Machine, $"content-{Guid.NewGuid():N}");

        Assert.True((await machine.CreateFolderAsync("/work", rig.Until)).Done);
        Assert.True((await machine.WriteWholeAsync("/work/a.txt", Content(content), rig.Until)).Done);
        var written = (await machine.StatAsync("/work/a.txt", rig.Until)).Entry!;
        Assert.Equal((false, (long)Encoding.UTF8.GetByteCount(content)), (written.Folder, written.Length));
        Assert.True((await machine.MoveAsync("/work/a.txt", "/work/b.txt", rig.Until)).Done);
        Assert.Equal(content, Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse("/work/b.txt")))!));
        Assert.True((await machine.DeleteAsync("/work/b.txt", rig.Until)).Done);
        var gone = await machine.StatAsync("/work/b.txt", rig.Until);
        Assert.True(gone.Done);
        Assert.Null(gone.Entry);

        var record = rig.Record();
        Assert.Contains(record, m => m.Kind == MachineKinds.Write);
        Assert.All(record, m => Assert.DoesNotContain(content, m.Body + m.Text + m.Attrs.ToJson()));
    }

    [Fact]
    public void The_client_reads_the_platforms_faults_by_their_names() =>
        Assert.Equal(Enum.GetNames<FileFaultKind>(), Enum.GetNames<Fault>().Take(Enum.GetNames<FileFaultKind>().Length));

    [Fact]
    public async Task A_done_that_is_not_the_ports_reply_ends_no_call()
    {
        await using var rig = await Rig.Open(serve: false);
        var call = rig.Machine.StatAsync("/a.txt", rig.Until);
        var act = (await rig.Port.Inbox.ReadAsync(Patience.Token)).Message.Message;
        await rig.Forge(new Message(MachineKinds.Done, rig.ServiceBox, act.Subject) { Attrs = act.Attrs });   // the owner may send anything, but no reply
        var other = rig.Other();
        Assert.Same(other, await Task.WhenAny(other, call));
    }

    [Fact]
    public async Task A_reply_the_client_cannot_read_ends_its_call_as_other()
    {
        await using var rig = await Rig.Open(serve: false);
        var calls = new[] { rig.Machine.StatAsync("/a.txt", rig.Until), rig.Machine.StatAsync("/b.txt", rig.Until) };
        foreach (var (kind, body) in new[] { (MachineKinds.Done, "not json"), ("machine.odd@1", "") })
        {
            var act = (await rig.Port.Inbox.ReadAsync(Patience.Token)).Message;
            await rig.Port.SendAsync(new Message(kind, rig.ServiceBox, act.Message.Subject) { ReplyTo = act.Seq, Body = body });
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
            new(0, Effect.Deny, new Match(kind, MachineKinds.Address, [new Test($"msg.{name}", Op.Eq, Value.Of("/work/.env"))]));
        await rig.Policy("guard", Guard(MachineKinds.Write, "path"), Guard(MachineKinds.Move, "target"));
        await rig.Policy("aside", new Condition(0, Effect.Allow, new Match("file.*", Boxes.Of(rig.MachineId), [])));
        var write = new Message(MachineKinds.Write, MachineKinds.Address, "/work/.env") { Attrs = Attrs.None.With("path", "/work/.env") };

        var plain = write with { Subject = "/work/x", Attrs = Attrs.None.With("path", "/work/x") };
        Assert.Equal("Other", await rig.Raw(plain, new Throwing()));   // no stream, and its disposal throws: the port goes on
        var denied = await rig.Machine.WriteWholeAsync("/work/.env", Content("secret"), rig.Until);
        var into = await rig.Machine.MoveAsync("/work/a.txt", "/work/.env", rig.Until);
        var respelled = await rig.Machine.WriteWholeAsync("/work//.env", Content("secret"), rig.Until);   // the same place, a form the rule did not read
        Assert.Equal((Fault.Refused, Fault.Refused, Fault.BadName), (denied.Fault, into.Fault, respelled.Fault));
        Assert.Equal("BadName", await rig.Raw(plain with { Subject = "/work/ok.txt" }, Content("secret")));   // a subject a rule may read, another path acted on
        Assert.Equal("Other", await rig.Raw(write with { To = Boxes.Of(rig.MachineId) }, Content("secret")));   // sent past the address the rule guards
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
        var busy = await rig.Machine.WriteWholeAsync("/a.txt", Content("x"), rig.Until);
        Assert.Equal(Fault.Busy, busy.Fault);
        Assert.Contains("/a.txt", busy.Reason);

        var at = rig.Clock.Now.AddSeconds(30);
        var again = rig.Machine.WriteWholeAsync("/a.txt", Content("x"), rig.Until, notBefore: at);
        await rig.Clock.UntilWaiting(at, Patience.Token);
        Assert.Null(await rig.Files.StatAsync(place));
        rig.Clock.Now = at;
        Assert.True((await again.WaitAsync(Patience.Token)).Done);
        Assert.NotNull(await rig.Files.StatAsync(place));
    }

    /// <summary>The files, refusing the first whole write as held by another program.</summary>
    sealed class BusyOnce(IFiles inner) : IFiles
    {
        int busy = 1;

        public ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) =>
            Interlocked.Exchange(ref busy, 0) == 1 ? throw new FileFault(FileFaultKind.Busy, path, $"'{path}' is held by another program") : inner.WriteWholeAsync(path, content, ct);
        public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default) => inner.ReadAsync(path, ct);
        public Stream OpenRead(FilePath path) => inner.OpenRead(path);
        public ValueTask<Entry?> StatAsync(FilePath path) => inner.StatAsync(path);
        public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => inner.ListAsync(folder);
        public ValueTask CreateFolderAsync(FilePath folder) => inner.CreateFolderAsync(folder);
        public ValueTask MoveAsync(FilePath from, FilePath to) => inner.MoveAsync(from, to);
        public ValueTask DeleteAsync(FilePath path, bool tree = false) => inner.DeleteAsync(path, tree);
        public IWatch Watch(FilePath folder, int most) => inner.Watch(folder, most);
    }

    /// <summary>The kernel on an in-memory record with the fake clock, its one member `owner` holding every act; the principal `machine` reading the
    /// address `machine`, its port over the files unless the test reads its seat itself; and a service allowed `file.*` to `machine`, whose loop hands each
    /// delivery to its client and keeps the rest for the test.</summary>
    sealed class Rig : IAsyncDisposable
    {
        static readonly Charter Charter = new([new("owner")],
            [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("principal.name", Op.Eq, Value.Of("owner"))]))]);

        readonly SqliteStore store = new(":memory:");
        readonly Microkernel kernel;
        readonly Seat owner;
        readonly List<(Seat Seat, Task Loop)> loops = [];
        readonly Channel<Delivery> others = Channel.CreateUnbounded<Delivery>();
        Seat asker = null!;

        Rig(IFiles files)
        {
            Files = files;
            kernel = Microkernel.Open(store, Clock, Charter);
            owner = kernel.Attach(kernel.Member("owner"));
        }

        public FakeClock Clock { get; } = new();
        public IFiles Files { get; }
        public MachineClient Machine { get; private set; } = null!;
        public long MachineId { get; private set; }
        public Seat Port { get; private set; } = null!;
        public string ServiceBox => Boxes.Of(asker.Principal);
        public DateTimeOffset Until => Clock.Now.AddHours(1);

        public static async Task<Rig> Open(IFiles? files = null, bool serve = true)
        {
            var rig = new Rig(files ?? new MemoryFiles());
            rig.MachineId = await rig.Make("machine");
            await rig.Verb(Kinds.AddressBind, JsonSerializer.Serialize(new { name = MachineKinds.Address, holder = Boxes.Of(rig.MachineId) }));
            var service = await rig.Make("service");
            await rig.Policy("service", new Condition(0, Effect.Allow, new Match("file.*", MachineKinds.Address, [])));
            rig.Port = rig.kernel.Attach(rig.MachineId);
            rig.loops.Add((rig.Port, serve ? new MachinePort(rig.Port, rig.Files).RunAsync() : Task.CompletedTask));
            rig.asker = rig.kernel.Attach(service);
            rig.Machine = new MachineClient(rig.asker);
            rig.loops.Add((rig.asker, rig.Serve()));
            return rig;
        }

        async Task Serve()
        {
            await foreach (var d in asker.Inbox.ReadAllAsync())
                if (!await Machine.TakeAsync(d))
                {
                    others.Writer.TryWrite(d);
                    await asker.Done(d);
                }
        }

        /// <summary>Sends an act as the service, past its client, and returns the fault the port answered (none where it was done).</summary>
        public async Task<string?> Raw(Message act, IDisposable attachment)
        {
            var sent = await asker.SendAsync(act with { Request = true, Deadline = Until }, attachment);
            while (true)
            {
                var d = await Other();
                if (d.Message.Message.ReplyTo == sent.Seq) return (d.Message.Message.Attrs[MachineKinds.FaultKind] as Value.Text)?.V;
            }
        }

        /// <summary>The next delivery the client left to the service.</summary>
        public Task<Delivery> Other() => others.Reader.ReadAsync(Patience.Token).AsTask();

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
