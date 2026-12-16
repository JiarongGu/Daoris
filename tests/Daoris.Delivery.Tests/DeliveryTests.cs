using System.Text;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Delivery.Tests;

public sealed class DeliveryTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly SqliteStore store = new(":memory:");
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(20));
    CancellationToken Until => bound.Token;
    Microkernel kernel = null!;
    Handle copies = null!, work = null!, observe = null!, delivery = null!;
    FakeProcesses programs = null!;
    FakeLoad load = null!;
    Task serving = null!, others = null!;
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    static readonly TimeSpan Lease = FakeClock.Lease;
    const string One = """{"checks":[{"name":"test","run":"verify","minutes":1}]}""";
    readonly TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task InitializeAsync()
    {
        kernel = Microkernel.Open(store, clock, new([.. new[] { "hal", "admission", "copies", "work", "delivery", "observer" }
            .Select(name => Attrs.None.With("service", name))], [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, Lease);
        Handle Member(int i) => kernel.Attach(kernel.Members[i]);
        programs = new(files) { Clock = clock };
        load = new(files, clock);
        var hal = await HalService.OpenAsync(Member(0), files, programs, load, 4, Lease, clock, Until);
        var platform = hal.RunAsync();
        var admission = await AdmissionService.OpenAsync(Member(1), "/agent-home", Lease, clock, Until,
            (_, why) => { if (why is not null) waiting.TrySetResult(); });
        others = Task.WhenAll(platform, admission.RunAsync());
        copies = Member(2);
        await copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 10, Lease, until: Until);
        work = Member(3);
        observe = Member(5);
        await observe.DeclareAndJoinAsync("outcomes", ["delivery.check@1", "delivery.finished@1"], false, Until);
        await Start(Member(4));
    }

    async Task Start(Handle handle)
    {
        delivery = handle;
        serving = (await DeliveryService.OpenAsync(handle, Lease, clock, Until)).RunAsync();
    }

    async Task Close()
    {
        await kernel.DisposeAsync().AsTask().WaitAsync(Until);
        await Task.WhenAll(serving, others).WaitAsync(Until);
    }

    public async Task DisposeAsync()
    {
        await Close();
        store.Dispose();
        bound.Dispose();
    }

    async Task Submit(long claim, string task = "1")
    {
        var answer = await work.CallAsync(new("delivery.prove@1", task)
        {
            Request = true, Key = $"submit/{claim}", Re = claim, Deadline = clock.Now + Lease,
            Body = JsonSerializer.Serialize(new { repository = "lib", folder = "/work", branch = $"daoris/{task}", line = "release", session = "builder" }),
        }, cancel: Until);
        Assert.Equal("delivery.accepted@1", answer.Reply?.Message.Kind);
    }

    async Task<Read> Take(string kind)
    {
        var take = Assert.IsType<Read>(await copies.ReadAsync(Until));
        Assert.Equal(kind, take.Message.Message.Kind);
        return take;
    }

    async Task Answer(Read take, object value) =>
        Assert.Equal(Verdict.Admitted, (await copies.Acknowledge(take.Receipt, new(CopiesService.Done, take.Message.Message.Subject)
            { Body = JsonSerializer.Serialize(value, Wire) }).WaitAsync(Until)).Verdict);

    async Task Pin(string? declaration = One, string commit = "abc")
    {
        var take = await Take("copies.candidate@1");
        var ask = JsonElement.Parse(take.Message.Message.Body);
        Assert.Equal(("daoris/1", "release"), (ask.GetProperty("branch").GetString(), ask.GetProperty("line").GetString()));
        await Answer(take, new { commit, tree = "tree", head = "line-tip", declaration });
    }

    async Task<string> Proof(string commit = "abc")
    {
        var take = await Take(CopiesService.Proof);
        var ask = JsonElement.Parse(take.Message.Message.Body);
        Assert.Equal(commit, ask.GetProperty("commit").GetString());
        var id = $"proof-{take.Message.Seq}";
        var path = "/agent-home/copies/" + id;
        files.CreateFolder(FilePath.Parse(path));
        await Answer(take, new CopyLease(id, "/work", take.Message.Message.Subject, path, null, "daoris/1", commit));
        return path;
    }

    async Task<string> Return()
    {
        var back = await Take(CopiesService.Return);
        var id = back.Message.Message.Subject;
        await Answer(back, new CopyReturn(id, null, [], "pending"));
        return "/agent-home/copies/" + id;
    }

    async Task<Message> Fact(string? state = null)
    {
        while (true)
        {
            var next = observe.ReadAsync(Until);
            if (await Task.WhenAny(next, serving).WaitAsync(Until) == serving) await serving;
            var message = Assert.IsType<Read>(await next).Message.Message;
            if (message.Kind == "delivery.finished@1")
            {
                Assert.Null(state);
                return message;
            }
            if (JsonElement.Parse(message.Body).GetProperty("state").GetString() == state) return message;
        }
    }

    [Fact]
    public async Task A_held_requirement_does_not_order_the_others_and_the_builder_gets_both_pipes()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fast = new TaskCompletionSource<ProgramIo>(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("slow", async (io, killed) =>
        {
            slow.SetResult(io);
            await hold.Task.WaitAsync(killed);
            return 0;
        });
        programs.Register("verify", async (io, killed) =>
        {
            fast.SetResult(io);
            await io.Output.WriteAsync(Encoding.UTF8.GetBytes("first\n" + new string('x', 100000)), killed);
            await io.Error.WriteAsync("last error"u8.ToArray(), killed);
            return 9;
        });
        await Submit(11);
        await Pin("""{"checks":[{"name":"one","run":"slow"},{"name":"two","run":"verify \"two words\""},{"name":"review","role":"reader"}]}""");
        var paths = new[] { await Proof(), await Proof() };
        var running = await slow.Task.WaitAsync(Until);
        var done = await fast.Task.WaitAsync(Until);
        Assert.Equal(["two words"], done.Arguments);
        Assert.Equal(paths.Order(), new[] { running.WorkingFolder.Text, done.WorkingFolder.Text }.Order());
        var failure = JsonElement.Parse((await Fact("failed")).Body);
        Assert.Equal("two", failure.GetProperty("check").GetProperty("name").GetString());
        Assert.Equal("tree", failure.GetProperty("tree").GetString());
        Assert.Contains("first", failure.GetProperty("output").GetString());
        Assert.Contains("last error", failure.GetProperty("output").GetString());
        Assert.Equal(done.WorkingFolder.Text, await Return());
        hold.SetResult();
        Assert.Equal(running.WorkingFolder.Text, await Return());
        var finish = await Fact();
        Assert.Equal("fix", finish.Body);
        Assert.Contains("two", finish.Text);
        Assert.Contains("last error", finish.Text);
    }

    [Fact]
    public async Task A_restart_keeps_the_result_and_owes_only_the_return_then_a_changed_command_needs_new_evidence()
    {
        programs.Register("verify", (_, _) => Task.FromResult(1));
        await Submit(11);
        await Pin();
        var path = await Proof();
        var back = await Take(CopiesService.Return);
        await delivery.DisposeAsync();
        await serving.WaitAsync(Until);
        await Answer(back, new CopyReturn(back.Message.Message.Subject, null, []));
        await Start(kernel.Attach(delivery.Consumer));
        Assert.Equal("fix", (await Fact()).Body);
        await Submit(12);
        await Pin(One);
        Assert.Equal("fix", (await Fact()).Body);
        await Submit(13);
        await Pin(One.Replace("verify", "verify fixed"));
        Assert.NotEqual(path, await Proof());
        await Return();
        Assert.Equal("abandoned", (await Fact()).Body);
        Assert.Equal(2, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == HalProtocol.Start));
    }

    [Fact]
    public async Task A_queued_program_gets_its_whole_grant_and_only_a_success_teaches_its_own_cost()
    {
        load.MemoryAvailable = 0;
        using var blocker = await AdmissionService.AskAsync(work, new("program", "other", "lib", "busy"), clock.Now + Lease, Until);
        await blocker.Granted.WaitAsync(Until);
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (io, killed) =>
        {
            io.Commit(1234);
            io.Busy(TimeSpan.FromSeconds(1));
            running.SetResult();
            await finish.Task.WaitAsync(killed);
            return 0;
        });
        await Submit(11);
        await Pin();
        await Proof();
        await waiting.Task.WaitAsync(Until);
        clock.Now += TimeSpan.FromSeconds(50);
        blocker.Dispose();
        await running.Task.WaitAsync(Until);
        clock.Now += TimeSpan.FromSeconds(20);
        finish.SetResult();
        await Return();
        Assert.Equal("readyToLand", (await Fact()).Body);
        using var barrier = await AdmissionService.AskAsync(work, new("program", "later", "lib", "next"), clock.Now + Lease, Until);
        await barrier.FirstLook.WaitAsync(Until);
        var costs = await files.ReadAsync(FilePath.Parse("/agent-home/admission/costs.json"), Until);
        var sample = Assert.Single(JsonSerializer.Deserialize<Dictionary<string, Cost[]>>(costs!)!["program/test"]);
        Assert.Equal(new Cost(1234, 0.05), sample);
    }

    [Fact]
    public async Task A_timeout_ends_the_group_and_keeps_partial_diagnostics()
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (io, killed) =>
        {
            await io.Error.WriteAsync("started\n"u8.ToArray(), killed);
            running.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(killed);
            return 0;
        });
        await Submit(11);
        await Pin();
        await Proof();
        await running.Task.WaitAsync(Until);
        clock.Now += TimeSpan.FromMinutes(1);
        var failed = await Fact("failed");
        Assert.Contains("started", failed.Body);
        await Return();
        Assert.Equal("fix", (await Fact()).Body);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task A_refused_proof_retries_and_stop_withdraws_its_replacement_while_a_second_task_can_enter()
    {
        await Submit(11);
        await Pin();
        var lost = await Take(CopiesService.Proof);
        await copies.Acknowledge(lost.Receipt, new(CopiesService.Refused, "1") { Text = "budget" });
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        clock.Now += FakeClock.Retry;
        var pending = await Take(CopiesService.Proof);
        Assert.NotEqual(lost.Message.Message.Key, pending.Message.Message.Key);
        await Submit(12, "2");
        var second = await Take("copies.candidate@1");
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        var withdrawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = pending.Ended.Register(() => withdrawn.TrySetResult());
        await withdrawn.Task.WaitAsync(Until);
        Assert.Contains("stop", (await Fact("notRun")).Body, StringComparison.OrdinalIgnoreCase);
        await Answer(second, new { commit = "def", tree = "new", head = "tip", declaration = "{}" });
        Assert.Equal("readyToLand", (await Fact()).Body);
    }

    [Fact]
    public async Task Invalid_input_or_an_unlaunchable_program_never_passes()
    {
        await Submit(11);
        await Pin("{");
        Assert.Equal("blocked", (await Fact()).Body);
        await Submit(12);
        await Pin();
        await Proof();
        var skipped = await Fact("notRun");
        Assert.Contains("verify", skipped.Body);
        Assert.Contains("NotFound", skipped.Body);
        await Return();
        Assert.Equal("blocked", (await Fact()).Body);
    }
}
