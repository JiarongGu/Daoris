using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

public sealed class ReadingTests : IAsyncLifetime
{
    const string Settings = """
        {"version":1,"doors":{"hand_back":{"kind":"act.hand_back@1","is":"tool"},"claim":{"kind":"act.claim@1","is":"tool"}},
         "defaults":{"cast":{"provider":"builder"},"doors":{"claim":"allow","hand_back":"allow"}},
         "roles":{"critic":{"instructions":"Read carefully.","cast":{"provider":"first","model":"asked","next":[{"provider":"other"}]}}}}
        """;
    const string Pass = """{"verdict":"pass","findings":"No issues"}""";
    const string Fix = """{"verdict":"fix","findings":"Handle {empty} 输入"}""";
    const string One = """{"checks":[{"name":"design","role":"critic"}]}""";
    const string Two = """{"checks":[{"name":"design","role":"critic","readings":["wide","close"]}]}""";
    readonly CancellationToken until = new CancellationTokenSource(TimeSpan.FromSeconds(25)).Token;
    readonly Scripted builder = new("builder"), first = new("first", model: "observed"), other = new("other", model: "second");
    readonly TaskCompletionSource built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Rig rig = null!;
    Task services = null!;
    string task = "";
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    static readonly TimeSpan Lease = FakeClock.Lease;
    Handle Copies => rig.Copies;

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync()
    {
        if (rig is null) return;
        await rig.Work.DisposeAsync();
        await rig.Delivery.DisposeAsync();
        await services.WaitAsync(until);
        await rig.DisposeAsync();
    }

    async Task<JsonElement> Ask(string name, object input)
    {
        var answer = await rig.Call(Act(name), "caller", JsonSerializer.Serialize(input)).WaitAsync(until);
        var reply = Assert.IsType<Stored>(answer.Reply).Message;
        Assert.True(reply.Kind == Done, reply.Text);
        return JsonElement.Parse(reply.Text!);
    }

    async Task<Read> Take(string kind)
    {
        var read = Assert.IsType<Read>(await Copies.ReadAsync(until));
        Assert.Equal(kind, read.Message.Message.Kind);
        return read;
    }

    async Task Answer(Read take, object value) =>
        Assert.Equal(Verdict.Admitted, (await Copies.Acknowledge(take.Receipt, new(CopiesService.Done, take.Message.Message.Subject)
            { Body = JsonSerializer.Serialize(value, Wire) }).WaitAsync(until)).Verdict);

    async Task<string> LeaseCopy(bool writer, string commit)
    {
        var take = await Take(writer ? CopiesService.Take : CopiesService.Proof);
        var name = "lease-" + take.Message.Seq;
        var folder = "/agent-home/copies/" + name;
        rig.Files.CreateFolder(FilePath.Parse(folder));
        if (!writer) Assert.Equal(commit, JsonElement.Parse(take.Message.Message.Body).GetProperty("commit").GetString());
        await Answer(take, new CopyLease(name, "/work", take.Message.Message.Subject, folder,
            writer ? "change" : null, writer ? "main" : "change", commit));
        return folder;
    }

    async Task Return(string path)
    {
        var take = await Take(CopiesService.Return);
        var id = take.Message.Message.Subject;
        Assert.Equal(path, "/agent-home/copies/" + id);
        await Answer(take, new CopyReturn(id, null, []));
    }

    async Task Pin(string declaration, string commit = "abc") =>
        await Answer(await Take(CopiesService.Candidate), new CandidateSource(commit, "tree", "base", declaration));

    async Task Inspect(string folder, bool clean = true)
    {
        var request = await Take("copies.inspect@1");
        Assert.Equal(folder, "/agent-home/copies/" + request.Message.Message.Subject);
        await Answer(request, new { clean, patch = "diff contents", reason = clean ? null : "changed index" });
    }

    async Task<(string Folder, string Session)> Submit(string declaration, bool both = false)
    {
        builder.BeforeTurn = built.Task;
        first.HandBackText = other.HandBackText = () => Pass;
        rig = await Rig.Open(Settings, null, both ? [builder, first, other] : [builder, first]).WaitAsync(until);
        await rig.Window.DeclareAndJoinAsync("board", ["task.*", "delivery.*"], false, until);
        await Copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 10, Lease, until: until);
        var work = await WorkService.OpenAsync(rig.Work, Lease, rig.Clock, until);
        var delivery = await DeliveryService.OpenAsync(rig.Delivery, Lease, rig.Clock, until);
        services = Task.WhenAll(work.RunAsync(), delivery.RunAsync());
        task = (await Ask("open", new { repository = "lib", workspace = "tools", folder = "/work",
            branch = "main", title = "Repair", brief = "Keep the inputs", role = "maker" })).GetProperty("id").GetString()!;
        var claim = Ask("claim", new { task });
        var folder = await LeaseCopy(true, "base");
        var maker = (await claim).GetProperty("holder").GetString()!;
        await rig.Ran(maker, 1).WaitAsync(until);
        await Ask("status", new { task, status = "done" });
        built.SetResult();
        await Pin(declaration);
        return (folder, maker);
    }

    async Task<string> ReadProof(string commit = "abc", bool clean = true)
    {
        var folder = await LeaseCopy(false, commit);
        await Inspect(folder);
        await Inspect(folder, clean);
        await Return(folder);
        return folder;
    }

    async Task<JsonElement> Settled(string outcome)
    {
        var seen = await rig.Until(Rig.Written("delivery.finished@1", task)).WaitAsync(until);
        Assert.Equal(outcome, seen[^1].Message.Body);
        if (outcome == "readyToLand") await rig.Until(Rig.Written("task.returned@1", task)).WaitAsync(until);
        return await Ask("status", new { task });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_scopes_use_distinct_proofs_and_the_families_and_tiers_that_actually_ran(bool both)
    {
        var maker = await Submit(Two, both);
        var wide = await ReadProof();
        var close = await ReadProof();
        await Return(maker.Folder);
        var board = await Settled("readyToLand");
        var checks = board.GetProperty("requirements");
        Assert.Equal(["wide", "close"], checks.EnumerateArray().Select(r => r.GetProperty("check").GetProperty("scope").GetString()));
        var sessions = new HashSet<string> { maker.Session };
        foreach (var (i, start) in first.Starts.Concat(other.Starts).Index())
        {
            Assert.True(sessions.Add(start.Session));
            Assert.Equal(i == 0 ? wide : close, start.Folder);
            Assert.Equal(["hand_back"], start.Doors.Keys);
            var review = checks[i].GetProperty("review");
            Assert.Equal(start.Session, review.GetProperty("session").GetString());
            Assert.Equal(i == 0 || !both ? "observed" : "second", review.GetProperty("model").GetString());
            Assert.Equal("high", review.GetProperty("effort").GetString());
            Assert.Equal("pass", review.GetProperty("verdict").GetString());
            Assert.Equal(i == 1 && !both, review.GetProperty("fallback").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(review.GetProperty("patch").GetString()));
        }
        Assert.Equal(3, sessions.Count);
        Assert.NotEqual(wide, close);
        Assert.Contains("wide", first.Turns.First().Input.Text);
        Assert.Contains("diff contents", first.Turns.First().Input.Text);
        Assert.Contains("close", (both ? other : first).Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_fix_keeps_the_copy_and_a_new_commit_even_with_the_same_tree_owes_fresh_readings()
    {
        var maker = await Submit(One);
        first.HandBackText = () => Fix;
        var fixedWork = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        builder.BeforeTurn = fixedWork.Task;
        await ReadProof();
        var fix = (await rig.Until(m => m.Message.Kind == Requested && m.Message.Subject != maker.Session &&
            SessionFact.Read(m.Message) is SessionFact.Requested { Role: "maker" }).WaitAsync(until))[^1];
        var start = Assert.IsType<SessionFact.Requested>(SessionFact.Read(fix.Message));
        Assert.Equal(maker.Folder, start.Folder);
        Assert.Contains("Handle {empty} 输入", start.Brief);
        Assert.Contains(first.Starts.Single().Session, start.Brief);
        await rig.Ran(start.Session, 1).WaitAsync(until);
        await rig.Until(m => m.Message.Kind == "task.claimed@1" && m.Message.Body == start.Session).WaitAsync(until);
        await Ask("status", new { task, status = "done" });
        fixedWork.SetResult();
        await Pin(One, "def");
        first.HandBackText = () => Pass;
        await ReadProof("def");
        await Return(maker.Folder);
        await rig.Until(Rig.Written("task.returned@1", task)).WaitAsync(until);
        Assert.Equal(2, first.Starts.Count);
        Assert.Equal("readyToLand", (await Ask("status", new { task })).GetProperty("delivery").GetString());
    }

    [Fact]
    public async Task A_dirty_pass_is_discarded_and_a_missing_verdict_has_only_three_more_asks()
    {
        await Submit(One);
        await ReadProof(clean: false);
        first.HandBackText = () => "looks good";
        for (var i = 0; i < 3; i++) await ReadProof();
        var result = await Settled("blocked");
        Assert.Equal("notRun", result.GetProperty("requirements")[0].GetProperty("state").GetString());
        Assert.Equal(4, first.Starts.Select(s => s.Folder).Distinct().Count());
    }

    [Fact]
    public async Task Stop_reaches_the_reader_and_waits_for_its_exit_before_returning_the_proof()
    {
        await Submit(One);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.BeforeTurn = held.Task;
        var folder = await LeaseCopy(false, "abc");
        await Inspect(folder);
        var request = (await rig.Until(m => m.Message.Kind == Requested &&
            SessionFact.Read(m.Message) is SessionFact.Requested { Role: "critic" }).WaitAsync(until))[^1];
        await rig.Ran(request.Message.Subject, 1).WaitAsync(until);
        await Ask("stop", new { task });
        await first.Interrupted.WaitAsync(until);
        await Return(folder);
        var board = await Settled("stopped");
        Assert.Equal("ready", board.GetProperty("status").GetString());
        Assert.Equal("notRun", board.GetProperty("requirements")[0].GetProperty("state").GetString());
    }
}
