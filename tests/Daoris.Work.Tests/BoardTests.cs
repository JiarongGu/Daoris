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
    readonly Record store = new();
    readonly CancellationToken until = Patience.Token;
    Microkernel bus = null!;
    Handle copies = null!, runtime = null!, window = null!, work = null!;
    Task serving = null!;
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    const string Brief = "Preserve {words}\n原文";

    sealed class Record : CommitStore
    {
        sealed class Busy : Exception;
        internal bool RollBackTake;
        internal bool FaultReturn;
        public override bool IsTransient(Exception failure) => failure is Busy || base.IsTransient(failure);
        public override void Commit(Changes changes)
        {
            if (FaultReturn && changes.Messages.Any(m => m.Message.Kind == CopiesService.Return))
            {
                FaultReturn = false;
                throw new InvalidOperationException("return not committed");
            }
            if (RollBackTake && changes.Messages.Any(m => m.Message.Kind == CopiesService.Take))
            {
                RollBackTake = false;
                throw new Busy();
            }
            base.Commit(changes);
        }
    }

    public async Task InitializeAsync()
    {
        var charter = Wiring.Core.Charter;
        bus = Microkernel.Open(store, clock, charter with
        {
            Rules = charter.Rules.Add(new(0, Effect.Allow, new("act.*", [])))
                .Add(new(0, Effect.Deny, new(CopiesService.Return, [new("msg.subject", Op.Eq, Value.Of("paused")),
                    new("now", Op.Gt, Value.Of(clock.Now.ToUnixTimeMilliseconds()))])) { Expires = clock.Now + FakeClock.Retry * 2 }),
        }, FakeClock.Retry, FakeClock.Lease);
        var members = Wiring.Core.Attach(bus);
        window = members[Services.Window];
        runtime = members[Services.Runtime];
        copies = members[CopiesService.Member.Name];
        await copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 1, FakeClock.Lease, until: until);
        await runtime.DeclareAndJoinAsync("runtime", [Start], 1, FakeClock.Lease, until: until);
        await StartWork(members["work"]);
    }

    async Task StartWork(Handle handle)
    {
        work = handle;
        serving = (await WorkService.OpenAsync(work, FakeClock.Lease, clock, until)).RunAsync();
    }

    async Task Detach()
    {
        await work.DisposeAsync();
        await serving.WaitAsync(until);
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
            if (name != "status") Assert.Throws<JsonException>(() => RunDoor.Of(name, declaration).ReadInput(JsonElement.Parse("{}")));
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
        await using (var agent = await Agent("12"))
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

    async Task<Handle> Agent(string id)
    {
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("writer", Attrs.None.With("session", id)));
        return bus.Attach(child.Made!.Value);
    }

    [Fact]
    public async Task The_writer_can_find_its_task_from_the_brief_alone_but_cannot_finish_a_replacement_claim()
    {
        var task = await Open();
        var id = await Staff(task, "one");
        await using var first = await Agent(id);
        Assert.Equal(task, (await Ask("status", new { }, from: first)).GetProperty("id").GetString());
        await Ask("note", new { text = "progress" }, from: first);
        await runtime.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());
        await Unheld(task, "ready");
        var replacement = await Staff(task, "one", reuse: true);
        await Ask("status", new { task, status = "done" }, from: first, refused: true);
        await using var second = await Agent(replacement);
        var done = await Ask("status", new { status = "done" }, from: second);
        Assert.Equal($"session:{id}", done.GetProperty("notes")[0].GetProperty("author").GetString());
    }

    [Fact]
    public async Task A_note_admitted_during_the_claim_keeps_its_task_and_author_when_Work_replays_the_close_first()
    {
        var task = await Open();
        var id = await Staff(task, "one");
        await using var writer = await Agent(id);
        await Ask("status", new { status = "done" }, from: writer);
        await Detach();
        var input = new { text = Brief };
        await writer.SendAdmittedAsync(new(Act("note"), "caller")
        {
            Request = true, Key = "last", Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(input),
        }).WaitAsync(until);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        await Returned("one");
        var saved = await Ask("note", input, "last", writer);
        Assert.Equal(task, saved.GetProperty("id").GetString());
        var note = Assert.Single(saved.GetProperty("notes").EnumerateArray());
        Assert.Equal(($"session:{id}", Brief), (note.GetProperty("author").GetString(), note.GetProperty("text").GetString()));
        await Ask("note", input, from: writer, refused: true);
    }

    [Fact]
    public async Task Stop_and_close_release_their_holders_while_another_claim_waits_for_Copies()
    {
        var first = await Open();
        var stopped = await Staff(first, "one");
        var second = await Open();
        var closed = await Staff(second, "two");
        await window.DeclareAndJoinAsync("releases", ["task.released@1"], fromStart: true, until);
        var claim = Ask("claim", new { task = await Open() }, refused: true);
        var waiting = await Take(copies, CopiesService.Take);
        await runtime.SendAdmittedAsync(new SessionFact.Became(stopped, SessionState.Stopped).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed(closed).ToMessage());
        foreach (var task in new[] { first, second })
            Assert.Equal(task, (await Take(window, "task.released@1")).Message.Message.Subject);
        await Answer(copies, waiting, new("copies.refused@1", "busy") { Text = "budget" });
        await claim;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_denied_or_faulted_retry_still_returns_the_copy_without_a_restart(bool fault)
    {
        var task = await Open();
        var lease = fault ? "one" : "paused";
        var id = await Staff(task, lease);
        await Ask("status", new { task, status = "done" });
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        var back = await Take(copies, CopiesService.Return);
        clock.Now += FakeClock.Retry;
        if (fault) store.FaultReturn = true;
        await Answer(copies, back, new("copies.refused@1", lease) { Text = "lost" });
        var waiting = clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), until);
        Assert.Same(waiting, await Task.WhenAny(serving, waiting).WaitAsync(until));
        await Unheld(task, "returning");
        clock.Now += FakeClock.Retry;
        await Returned(lease);
        await Unheld(task, "done");
    }

    [Fact]
    public async Task A_return_interrupted_by_shutdown_is_still_owed_after_replay_without_a_holder()
    {
        var task = await Open();
        var id = await Staff(task, "one");
        await Ask("status", new { task, status = "done" });
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        var waiting = await Take(copies, CopiesService.Return);
        await Detach();
        await Answer(copies, waiting, new("copies.refused@1", "one") { Text = "lost" });
        await StartWork(bus.Attach(work.Consumer));
        var again = await Take(copies, CopiesService.Return);
        await Answer(copies, again, new("copies.refused@1", "one") { Text = "lost again" });
        await Unheld(task, "returning");
        clock.Now += FakeClock.Retry;
        await Returned("one");
        await Unheld(task, "done");
    }

    [Fact]
    public async Task A_rolled_back_take_is_retried_and_the_same_reader_accepts_the_next_edit()
    {
        var task = await Open();
        store.RollBackTake = true;
        var staffing = Staff(task, "one");
        var due = clock.Now + TimeSpan.FromMilliseconds(100);
        var waiting = clock.UntilWaiting(due, until);
        Assert.Same(waiting, await Task.WhenAny(serving, waiting).WaitAsync(until));
        clock.Now = due;
        var id = await staffing;
        Assert.Equal(id, (await Ask("note", new { task, text = Brief })).GetProperty("holder").GetString());
    }

    Task<Answer> Claim(string task) => window.CallAsync(new(Act("claim"), "caller")
    {
        Request = true, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(new { task }),
    }).WaitAsync(until);

    [Fact]
    public async Task A_take_committed_while_detached_leaves_the_task_owing_its_unused_copy_even_after_kernel_restart()
    {
        var task = await Open();
        var claim = Claim(task);
        var take = await Take(copies, CopiesService.Take);
        await Detach();
        Assert.Equal(Kinds.Interrupted, (await claim).Word);
        await HandOff(take, "unused");
        await Close();
        await InitializeAsync();
        await Unheld(task, "returning");
        await Returned("unused");
        await Unheld(task, "ready");
    }

    [Fact]
    public async Task A_committed_start_owns_its_task_even_if_Work_loses_the_answer_before_recording_the_claim()
    {
        var task = await Open();
        var ask = Claim(task);
        var start = await OfferCopy("one");
        await Detach();
        Assert.Equal(Kinds.Interrupted, (await ask).Word);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("writer", "maker", new(), "/agent-home/copies/one", Brief, null)
            { Lease = "one" }.ToMessage());
        await Answer(runtime, start, new(Started, "writer") { Attrs = Attrs.None.With("session", "writer") });
        await StartWork(bus.Attach(work.Consumer));
        Assert.Equal("writer", (await Ask("status", new { task })).GetProperty("holder").GetString());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("writer").ToMessage());
        await Unheld(task, "ready");
        await Close();
        await InitializeAsync();
        await Staff(task, "one", reuse: true);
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
        await HandOff(await Take(copies, CopiesService.Take), lease);
        return await StartIn(lease);
    }

    async Task HandOff(Read take, string lease)
    {
        var request = JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!;
        Assert.Equal(("/work", "line"), (request.Repository, request.Branch));
        Assert.True(branches.Add(request.Task), "A returned branch still exists");
        var copy = new CopyLease(lease, "/work", request.Task, $"/agent-home/copies/{lease}", $"daoris/{request.Task}", "line", "tip");
        await Answer(copies, take, new("copies.done@1", request.Task) { Body = JsonSerializer.Serialize(copy, Wire) });
    }

    async Task<Read> StartIn(string lease)
    {
        var start = await Take(runtime, Start);
        var m = start.Message.Message;
        Assert.Equal(Brief, m.Body);
        Assert.Equal([$"/agent-home/copies/{lease}", "maker", "lib", lease],
            new[] { "folder", "role", "repository", "lease" }.Select(k => (m.Attrs[k] as Value.Text)?.V));
        return start;
    }

    async Task<string> Staff(string task, string lease, bool competing = false, bool reuse = false)
    {
        var staffing = Ask("claim", new { task });
        var start = reuse ? await StartIn(lease) : await OfferCopy(lease);
        var other = competing ? Ask("claim", new { task }, refused: true) : null;
        var id = $"s-{start.Message.Seq}";
        await runtime.SendAdmittedAsync(new SessionFact.Requested(id, "maker", new(), $"/agent-home/copies/{lease}", Brief, null)
            { Lease = lease }.ToMessage());
        await Answer(runtime, start, new(Started, id) { Attrs = Attrs.None.With("session", id) });
        Assert.Equal(id, (await staffing).GetProperty("holder").GetString());
        if (other is not null) await other;
        return id;
    }

    async Task Unheld(string task, string status)
    {
        var query = Ask("status", new { task });
        if (status == "ready")
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(until);
            var unexpected = copies.ReadAsync(stop.Token);
            await Task.WhenAny(query, unexpected).WaitAsync(until);
            stop.Cancel();
            Assert.Null(await unexpected);
        }
        var state = await query;
        Assert.Null(state.GetProperty("holder").GetString());
        Assert.Equal(status, state.GetProperty("status").GetString());
    }

    async Task Returned(string lease)
    {
        var back = await Take(copies, CopiesService.Return);
        await AcceptReturn(back, lease);
    }

    async Task AcceptReturn(Read back, string lease)
    {
        Assert.Equal(lease, JsonElement.Parse(back.Message.Message.Body).GetProperty("id").GetString());
        await Answer(copies, back, new("copies.done@1", lease)
            { Body = JsonSerializer.Serialize(new CopyReturn(lease, null, ["ignored"], "pending"), Wire) });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task The_claim_ends_with_the_root_but_only_a_successful_finish_returns_the_copy_after_helpers(bool fail, bool finish)
    {
        var task = await Open();
        var id = await Staff(task, "one", competing: true);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("child", "maker", new(), "/agent-home/copies/one", "help", null,
            new(id, new(1, 1, "helper"))).ToMessage());
        if (finish) await Ask("status", new { task, status = "done" });
        Assert.Equal(id, (await Ask("status", new { task })).GetProperty("holder").GetString());
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, "report", fail ? "failed" : null).ToMessage());
        await Unheld(task, finish && !fail ? "returning" : "ready");
        await Ask("claim", new { task }, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("child").ToMessage());
        if (finish && !fail)
        {
            await Returned("one");
            await Unheld(task, "done");
            await Ask("claim", new { task }, refused: true);
        }
        else await Staff(task, "one", reuse: true);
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
        var owed = await Take(copies, CopiesService.Return);
        await Answer(copies, owed, new("copies.refused@1", "unused") { Text = "lost" });
        await second;
        await Unheld(task, "returning");
        await Staff(await Open(), "other");
        clock.Now += FakeClock.Retry;
        var retry = await Take(copies, CopiesService.Return);
        await Detach();
        await Answer(copies, retry, new("copies.refused@1", "unused") { Text = "lost again" });
        await StartWork(bus.Attach(work.Consumer));
        await Returned("unused");
        await Unheld(task, "ready");
        await Staff(task, "replacement");
    }

    [Fact]
    public async Task Abandoning_an_idle_task_returns_its_retained_copy_and_the_board_stays_readable_during_return()
    {
        var task = await Open();
        var id = await Staff(task, "one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        await Unheld(task, "ready");
        var retry = Ask("claim", new { task }, refused: true);
        await Answer(runtime, await StartIn("one"), new(Refused, task) { Text = "busy" });
        await retry;
        await Ask("status", new { task, status = "abandoned" });
        var back = await Take(copies, CopiesService.Return);
        await window.SendAdmittedAsync(new("copies.done@1", "one") { About = work.Consumer, Re = back.Message.Seq });
        await Unheld(task, "returning");
        await AcceptReturn(back, "one");
        await Unheld(task, "abandoned");
    }
}
