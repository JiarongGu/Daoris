using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    public async Task A_fault_comes_back_as_the_platforms_kind()
    {
        await using var rig = await Rig.Open();
        var moved = await rig.Machine.MoveAsync("/missing.txt", "/moved.txt", rig.Until);
        Assert.Equal(Fault.NotFound, moved.Fault);
        Assert.Contains("/missing.txt", moved.Reason);
    }

    [Fact]
    public async Task An_act_the_gate_denies_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
        await rig.Policy("guard", new Condition(0, Effect.Deny, new Match(MachineKinds.Write, MachineKinds.Address,
            [new Test("msg.path", Op.Eq, Value.Of("/work/.env"))])));

        var denied = await rig.Machine.WriteWholeAsync("/work/.env", Content("secret"), rig.Until);
        var respelled = await rig.Machine.WriteWholeAsync("/work//.env", Content("secret"), rig.Until);   // the same place, a form the rule did not read
        Assert.Equal((Fault.Refused, Fault.BadName), (denied.Fault, respelled.Fault));
        Assert.Null(await rig.Files.StatAsync(FilePath.Parse("/work/.env")));
    }

    [Fact]
    public async Task A_busy_act_is_sent_again_at_the_time_its_caller_gives()
    {
        await using var rig = await Rig.Open(new BusyOnce(new MemoryFiles()));
        var place = FilePath.Parse("/a.txt");
        Assert.Equal(Fault.Busy, (await rig.Machine.WriteWholeAsync("/a.txt", Content("x"), rig.Until)).Fault);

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
    /// address `machine`, its port over the files; and a service allowed `file.*` to `machine`, whose loop hands each delivery to its client.</summary>
    sealed class Rig : IAsyncDisposable
    {
        static readonly Charter Charter = new([new("owner")],
            [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("principal.name", Op.Eq, Value.Of("owner"))]))]);

        readonly SqliteStore store = new(":memory:");
        readonly Microkernel kernel;
        readonly Seat owner;
        readonly List<(Seat Seat, Task Loop)> loops = [];

        Rig(IFiles files)
        {
            Files = files;
            kernel = Microkernel.Open(store, Clock, Charter);
            owner = kernel.Attach(kernel.Member("owner"));
        }

        public FakeClock Clock { get; } = new();
        public IFiles Files { get; }
        public Machine Machine { get; private set; } = null!;
        public DateTimeOffset Until => Clock.Now.AddHours(1);

        public static async Task<Rig> Open(IFiles? files = null)
        {
            var rig = new Rig(files ?? new MemoryFiles());
            var machine = await rig.Make("machine");
            await rig.Verb(Kinds.AddressBind, JsonSerializer.Serialize(new { name = MachineKinds.Address, holder = Boxes.Of(machine) }));
            var service = await rig.Make("service");
            await rig.Policy("service", new Condition(0, Effect.Allow, new Match("file.*", MachineKinds.Address, [])));
            var port = rig.kernel.Attach(machine);
            rig.loops.Add((port, new MachinePort(port, rig.Files).RunAsync()));
            var asker = rig.kernel.Attach(service);
            rig.Machine = new Machine(asker);
            rig.loops.Add((asker, Serve(asker, rig.Machine)));
            return rig;
        }

        static async Task Serve(Seat seat, Machine machine)
        {
            await foreach (var d in seat.Inbox.ReadAllAsync())
                if (!machine.Take(d)) await seat.Done(d);
        }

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
