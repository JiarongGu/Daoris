using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Kernel.Tests;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

public sealed class BoardTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly SqliteStore store = new(":memory:");
    readonly CancellationToken until = Patience.Token;
    Microkernel bus = null!;
    Handle copies = null!, runtime = null!, window = null!;
    Task serving = null!;
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    const string Brief = "Preserve {words}\n原文";

    public async Task InitializeAsync()
    {
        var charter = Wiring.Core.Charter;
        bus = Microkernel.Open(store, clock, charter with
        {
            Rules = charter.Rules.Add(new(0, Effect.Allow, new("act.*", []))),
        }, FakeClock.Retry, FakeClock.Lease);
        var members = Wiring.Core.Attach(bus);
        window = members[Services.Window];
        runtime = members[Services.Runtime];
        copies = members[CopiesService.Member.Name];
        await copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 1, FakeClock.Lease, until: until);
        await runtime.DeclareAndJoinAsync("runtime", [Start], 1, FakeClock.Lease, until: until);
        serving = (await WorkService.OpenAsync(members["work"], FakeClock.Lease, clock, until)).RunAsync();
    }

    async Task Close()
    {
        await bus.DisposeAsync().AsTask().WaitAsync(until);
        await serving.WaitAsync(until);
    }

    public async Task DisposeAsync()
    {
        await Close();
        store.Dispose();
    }

    async Task<JsonElement> Ask(string name, object args, string? key = null, Handle? from = null, bool refused = false)
    {
        var answer = await (from ?? window).CallAsync(new(Act(name), "caller")
        {
            Request = true, Key = key, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(args),
            Attrs = Attrs.None.With("from", "forged"),
        }).WaitAsync(until);
        var reply = Assert.IsType<Stored>(answer.Reply).Message;
        if (refused)
        {
            Assert.NotEqual(Done, reply.Kind);
            Assert.False(string.IsNullOrWhiteSpace(reply.Text));
            return default;
        }
        Assert.True(reply.Kind == Done, reply.Text);
        return JsonElement.Parse(reply.Text!);
    }

    async Task<string> Open(string title = "Repair", string repository = "lib", string? key = null) =>
        (await Ask("open", new { repository, folder = "/work", branch = "line", title, brief = Brief, role = "maker" }, key))
            .GetProperty("id").GetString()!;

    [Fact]
    public async Task The_checked_doors_reject_missing_or_forged_fields_and_empty_words()
    {
        foreach (var (name, declaration) in WorkService.Doors)
        {
            Assert.Contains(Act(name), WorkService.Member.Served);
            Assert.False(string.IsNullOrWhiteSpace(declaration.Description));
            Assert.Throws<JsonException>(() => RunDoor.Of(name, declaration).ReadInput(JsonElement.Parse("{}")));
        }
        await Ask("open", new { title = "alone" }, refused: true);
        await Ask("note", new { task = "absent", text = "unknown" }, refused: true);
        var task = await Open();
        await Ask("note", new { task, text = "false", author = "person" }, refused: true);
        await Ask("note", new { task, text = "  " }, refused: true);
        await Ask("status", new { task, status = "done" }, refused: true);
        Assert.Empty((await Ask("status", new { task })).GetProperty("notes").EnumerateArray());
    }

    [Fact]
    public async Task The_repository_board_replays_keyed_edits_by_change_order_even_at_one_instant()
    {
        var task = await Open(key: "first");
        Assert.Equal(task, await Open(key: "first"));
        var second = await Open();
        await Open(repository: "other");
        await Ask("note", new { task, text = Brief }, "note");
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("writer", Attrs.None.With("session", "12")));
        await using (var agent = bus.Attach(child.Made!.Value))
            await Ask("note", new { task, text = "later" }, from: agent);
        await Close();
        await InitializeAsync();
        await Ask("note", new { task, text = Brief }, "note");
        var board = await Ask("board", new { repository = "lib" });
        Assert.Equal([task, second], board.EnumerateArray().Select(t => t.GetProperty("id").GetString()));
        Assert.Equal("ready", board[0].GetProperty("status").GetString());
        Assert.Equal([("session:12", "later"), ("person", Brief)], board[0].GetProperty("notes").EnumerateArray()
            .Select(n => (n.GetProperty("author").GetString(), n.GetProperty("text").GetString())));
    }

    async Task<Read> Take(Handle handle, string kind)
    {
        var read = Assert.IsType<Read>(await handle.ReadAsync(until));
        Assert.Equal(kind, read.Message.Message.Kind);
        return read;
    }

    async Task Answer(Handle handle, Read read, Message reply) =>
        Assert.Equal(Verdict.Admitted, (await handle.Acknowledge(read.Receipt, reply).WaitAsync(until)).Verdict);

    readonly HashSet<string> branches = [];
    async Task<Read> OfferCopy(string lease)
    {
        var take = await Take(copies, CopiesService.Take);
        var request = JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!;
        Assert.Equal(("/work", "line"), (request.Repository, request.Branch));
        Assert.True(branches.Add(request.Task), "A returned branch still exists");
        var copy = new CopyLease(lease, "/work", request.Task, $"/work/{lease}", $"daoris/{request.Task}", "line", "tip");
        await Answer(copies, take, new("copies.done@1", request.Task) { Body = JsonSerializer.Serialize(copy, Wire) });
        var start = await Take(runtime, Start);
        var m = start.Message.Message;
        Assert.Equal(Brief, m.Body);
        Assert.Equal([copy.Path, "maker", "lib", lease],
            new[] { "folder", "role", "repository", "lease" }.Select(k => (m.Attrs[k] as Value.Text)?.V));
        return start;
    }

    async Task<string> Staff(string task, string lease, bool competing = false)
    {
        var staffing = Ask("claim", new { task });
        var start = await OfferCopy(lease);
        var other = competing ? Ask("claim", new { task }, refused: true) : null;
        var id = $"s-{lease}";
        await runtime.SendAdmittedAsync(new SessionFact.Requested(id, "maker", new(), $"/work/{lease}", Brief, null)
            { Lease = lease }.ToMessage());
        await Answer(runtime, start, new(Started, id) { Attrs = Attrs.None.With("session", id) });
        Assert.Equal(id, (await staffing).GetProperty("holder").GetString());
        if (other is not null) await other;
        return id;
    }

    async Task Returned(string lease)
    {
        var back = await Take(copies, CopiesService.Return);
        Assert.Equal(lease, JsonElement.Parse(back.Message.Message.Body).GetProperty("id").GetString());
        await Answer(copies, back, new("copies.done@1", lease)
            { Body = JsonSerializer.Serialize(new CopyReturn(lease, null, ["ignored"], "pending"), Wire) });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task A_claim_survives_a_status_change_until_the_last_writer_ends(bool fail, bool finish)
    {
        var task = await Open();
        var id = await Staff(task, "one", competing: true);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("child", "maker", new(), "/work/one", "help", null,
            new(id, new(1, 1, "helper"))).ToMessage());
        if (finish) await Ask("status", new { task, status = "done" });
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, "report", fail ? "failed" : null).ToMessage());
        Assert.Equal(id, (await Ask("status", new { task })).GetProperty("holder").GetString());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("child").ToMessage());
        await Returned("one");
        var state = await Ask("status", new { task });
        Assert.Null(state.GetProperty("holder").GetString());
        Assert.Equal(finish && !fail ? "done" : "ready", state.GetProperty("status").GetString());
        if (finish && !fail) await Ask("claim", new { task }, refused: true);
        else await Staff(task, "two");
    }

    [Fact]
    public async Task Refused_take_and_start_leave_no_claim_and_only_the_successful_take_needs_return()
    {
        var task = await Open();
        var first = Ask("claim", new { task }, refused: true);
        await Answer(copies, await Take(copies, CopiesService.Take), new("copies.refused@1", task) { Text = "budget" });
        await first;
        var second = Ask("claim", new { task }, refused: true);
        await Answer(runtime, await OfferCopy("unused"), new(Refused, task) { Text = "busy" });
        await Returned("unused");
        await second;
        Assert.Equal("ready", (await Ask("status", new { task })).GetProperty("status").GetString());
    }
}
