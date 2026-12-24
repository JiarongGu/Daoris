using System.Text;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Kernel.Tests;
using Daoris.Testing;
using Xunit;

namespace Daoris.Delivery.Tests;

public sealed class DeliveryTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    MemoryFiles files = new();
    readonly Record store = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(20));
    CancellationToken Until => bound.Token;
    Microkernel kernel = null!;
    Handle copies = null!, work = null!, observe = null!, delivery = null!, platform = null!;
    FakeProcesses programs = null!;
    FakeLoad load = null!;
    Task serving = null!, others = null!;
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    static readonly TimeSpan Lease = FakeClock.Lease;
    const string One = """{"checks":[{"name":"test","run":"verify","minutes":1}]}""";
    static readonly Dictionary<string, string> Person = new() { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile", ["LOCALAPPDATA"] = "/profile/local" };
    const string Review = """{"checks":[{"name":"design","role":"lead","readings":["wide"]}]}""";
    const string Pass = """{"verdict":"pass","findings":""}""";

    sealed class Record : CommitStore
    {
        sealed class Busy : Exception;
        internal Predicate<Message>? RollBack;
        internal readonly TaskCompletionSource Lost = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool IsTransient(Exception failure) => failure is Busy || base.IsTransient(failure);
        public override void Commit(Changes changes)
        {
            if (RollBack is { } fail && changes.Messages.Any(row => fail(row.Message)))
            {
                RollBack = null;
                Lost.SetResult();
                throw new Busy();
            }
            base.Commit(changes);
        }
    }

    public Task InitializeAsync() => Open();

    async Task Open(params Condition[] rules)
    {
        kernel = Microkernel.Open(store, clock, new([.. new[] { "hal", "admission", "copies", "work", "delivery", "observer" }
            .Select(name => Attrs.None.With("service", name))], [new(0, Effect.Allow, new("*", [])), .. rules]), FakeClock.Retry, Lease);
        Handle Member(int i) => kernel.Attach(kernel.Members[i]);
        programs = new(files) { Clock = clock };
        load = new(clock);
        platform = Member(0);
        var hal = await HalService.OpenAsync(platform, files, programs, load, 4, Lease, clock, Until, person: () => Person);
        var servingHal = hal.RunAsync();
        var admission = await AdmissionService.OpenAsync(Member(1), "/agent-home", Lease, clock, Until);
        others = Task.WhenAll(servingHal, admission.RunAsync());
        copies = Member(2);
        await copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 10, Lease, until: Until);
        work = Member(3);
        observe = Member(5);
        await observe.DeclareAndJoinAsync("outcomes", ["delivery.check@1", "delivery.finished@1"], false, Until);
        await Start(Member(4));
    }

    async Task Start(Handle handle, Func<string, string?>? nativeSite = null)
    {
        delivery = handle;
        serving = (await DeliveryService.OpenAsync(handle, Lease, clock, Until, nativeSite)).RunAsync();
    }

    async Task Detach()
    {
        await delivery.DisposeAsync();
        await serving.WaitAsync(Until);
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

    Message Request(long claim, string task, string session = "builder") => new("delivery.prove@1", task)
    {
        Request = true, Key = $"submit/{claim}", Re = claim, Deadline = clock.Now + Lease,
        Body = JsonSerializer.Serialize(new { repository = "lib", folder = "/work", branch = $"daoris/{task}", line = "release", session, lease = "held-" + task }),
    };

    async Task Submit(long claim, string task = "1", bool refused = false, string session = "builder")
    {
        var answer = await work.CallAsync(Request(claim, task, session), cancel: Until);
        Assert.Equal(refused ? "delivery.refused@1" : "delivery.accepted@1", answer.Reply?.Message.Kind);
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

    const string Auto = """{"delivery":{"land":"ship \"two words\""}}""";

    JsonElement Last(string kind) => JsonElement.Parse(store.Get(store.Broadcasts(0, long.MaxValue)
        .Last(row => row.Kind == kind).Seq)!.Message.Body);

    [Fact]
    public async Task A_landing_request_cannot_substitute_a_new_tip_for_the_displayed_candidate()
    {
        var request = Request(11, "1");
        await work.CallAsync(request with { Body = request.Body.Replace("{", "{\"expected\":\"shown\",") }, cancel: Until);
        await Pin("{}", "other");
        var answer = await Fact();
        Assert.Equal("blocked", answer.Body);
        Assert.Contains("other", answer.Text);
        Assert.Equal(JsonValueKind.Null, Last(DeliveryProtocol.Landing).GetProperty("tree").ValueKind);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Prepare);
    }

    [Fact]
    public async Task Only_a_named_task_checkout_can_be_submitted()
    {
        var request = Request(11, "1");
        var answer = await work.CallAsync(request with { Body = request.Body.Replace("held-1", "") }, cancel: Until);
        Assert.Equal(DeliveryService.Refused, answer.Reply?.Message.Kind);
    }

    [Fact]
    public async Task An_explicit_opt_out_stops_after_the_proofs()
    {
        await Submit(11);
        await Pin("""{"delivery":{"autoLand":false,"land":"ship"}}""");
        await work.DeclareAndJoinAsync("pin", [DeliveryProtocol.Pinned], true, Until);
        var pin = JsonElement.Parse((await work.ReadAsync(Until))!.Message.Message.Body);
        Assert.Equal("disabled", pin.GetProperty("hold").GetString());
        Assert.Equal("ship", pin.GetProperty("land").GetString());
        await Ready();
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind is CopiesService.Prepare or HalProtocol.Start);
    }

    // A landing request carries the commit the person saw; only a press sends one.
    Task Press(long claim, string seen = "abc")
    {
        var request = Request(claim, "1");
        return work.CallAsync(request with { Body = request.Body.Replace("{", $"{{\"expected\":\"{seen}\",") }, cancel: Until);
    }

    [Theory]
    [InlineData(true, """{"delivery":{"autoLand":false,"land":"ship"}}""")]
    [InlineData(false, """{"delivery":{"autoLand":true,"land":"ship"}}""")]
    public async Task A_press_lands_with_automatic_landing_off_and_none_is_needed_with_it_on(bool pressed, string declaration)
    {
        files.CreateFolder(FilePath.Parse("/work"));
        programs.Register("ship", (_, _) => Task.FromResult(0));
        if (pressed) await Press(11);
        else await Submit(11);
        await work.DeclareAndJoinAsync("pin", [DeliveryProtocol.Pinned], true, Until);
        await Pin(declaration);
        // A pressed candidate waits on nothing, so its pin names no hold.
        Assert.Equal(JsonValueKind.Null, JsonElement.Parse((await work.ReadAsync(Until))!.Message.Message.Body).GetProperty("hold").ValueKind);
        await Prepared();
        await Pin(declaration);
        var prove = await Take(CopiesService.Landed);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
        await Answer(prove, new LandResult("landed", "abc", "abc", "tree", []));
        Assert.Equal("landed", (await Fact()).Body);
    }

    [Fact]
    public async Task A_press_cannot_land_without_a_landing_command_and_returns_to_ready_with_the_hold()
    {
        await Press(11);
        await work.DeclareAndJoinAsync("pin", [DeliveryProtocol.Pinned], true, Until);
        await Pin("""{"delivery":{"autoLand":false}}""");
        Assert.Equal("missing", JsonElement.Parse((await work.ReadAsync(Until))!.Message.Message.Body).GetProperty("hold").GetString());
        await Ready();
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind is CopiesService.Prepare or HalProtocol.Start);
    }

    // A press does not override a failed check. A fix's own submission carries no expected
    // commit (Work sets it only on a press), so that one stops at ready again.
    [Fact]
    public async Task A_check_that_fails_after_a_press_goes_to_a_fix_and_lands_nothing()
    {
        programs.Register("verify", (_, _) => Task.FromResult(1));
        await Press(11);
        await Pin(One.Replace("{\"checks\"", "{\"delivery\":{\"land\":\"ship\",\"autoLand\":false},\"checks\""));
        await Proof();
        await Return();
        Assert.Equal("fix", (await Fact()).Body);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Prepare);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_task_tip_that_moves_during_checks_cannot_be_ready_even_if_the_line_disables_landing(bool changedLine)
    {
        programs.Register("verify", (_, _) => Task.FromResult(0));
        var disabled = One.Replace("{\"checks\"", "{\"delivery\":{\"land\":\"ship\",\"autoLand\":false},\"checks\"");
        await copies.DeclareAndJoinAsync("watch", [DeliveryProtocol.Finished], false, Until);
        await Submit(11);
        await Pin(changedLine ? Auto : disabled);
        if (changedLine)
        {
            await Prepared("moved", "new");
            await Answer(await Take(CopiesService.Candidate), new CandidateSource("abc", "tree", "new", disabled));
        }
        await Proof();
        await Return();
        await Answer(await Take(CopiesService.Candidate), new CandidateSource("later", "untested", changedLine ? "new" : "line-tip", disabled));
        var outcome = await Fact();
        Assert.Equal("stale", outcome.Body);
        Assert.Contains("later", outcome.Text);
        Assert.DoesNotContain("untested", Last(DeliveryProtocol.Landing).ToString());
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Landed);
    }

    [Fact]
    public async Task A_check_runs_with_the_persons_profile_folders()
    {
        IReadOnlyDictionary<string, string>? environment = null;
        string? folder = null;
        programs.Register("verify", (io, _) => { (environment, folder) = (io.Environment, io.WorkingFolder.Text); return Task.FromResult(0); });
        await StartProof();
        await Return();
        Assert.All(Person, variable => Assert.Equal(variable.Value, environment![variable.Key]));
        // Its Git may open the proof copy it runs in.
        Assert.Equal(("1", "safe.directory", folder), (environment!["GIT_CONFIG_COUNT"], environment["GIT_CONFIG_KEY_0"], environment["GIT_CONFIG_VALUE_0"]));
    }

    [Fact]
    public async Task An_enabled_landing_marks_the_candidate_stale_when_preparation_detects_a_changed_task_tip()
    {
        await Submit(11);
        await Pin(Auto);
        await Prepared("moved");
        await Pin(Auto, "later");
        Assert.Equal("stale", (await Fact()).Body);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
    }

    // A press holds through the moved line: it lands once the merged tree is ready.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Disabling_landing_on_a_moved_destination_rechecks_without_a_merge_unless_a_person_pressed(bool pressed)
    {
        var checkedIn = new List<string>();
        var shipped = false;
        programs.Register("verify", (io, _) => { checkedIn.Add(io.WorkingFolder.Text); return Task.FromResult(0); });
        programs.Register("other", (_, _) => { shipped = true; return Task.FromResult(0); });
        var moved = pressed ? One.Replace("{\"checks\"", "{\"delivery\":{\"land\":\"other\",\"autoLand\":false},\"checks\"")
            : """{"delivery":{"autoLand":false,"land":"other"}}""";
        if (pressed) await Press(11);
        else await Submit(11);
        await Pin(Auto);
        await Prepared("moved", "new");
        await Answer(await Take(CopiesService.Candidate), new CandidateSource("abc", "tree", "new", moved));
        if (pressed)
        {
            files.CreateFolder(FilePath.Parse("/work"));
            await Prepared(head: "new", commit: "merged", tree: "merged-tree");
            var proof = await Proof("merged");
            await Return();
            await Answer(await Take(CopiesService.Candidate), new CandidateSource("merged", "merged-tree", "new", moved));
            await Take(CopiesService.Landed);
            Assert.Equal([proof], checkedIn);
            Assert.True(shipped);
            return;
        }
        await work.DeclareAndJoinAsync("pins", [DeliveryProtocol.Pinned], true, Until);
        await work.ReadAsync(Until);
        var pin = JsonElement.Parse((await work.ReadAsync(Until))!.Message.Message.Body);
        Assert.False(pin.GetProperty("merged").GetBoolean());
        Assert.Equal("other", pin.GetProperty("land").GetString());
        await Ready(head: "new");
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Prepare);
    }

    async Task Ready(string commit = "abc", string tree = "tree", string head = "line-tip")
    {
        await Answer(await Take(CopiesService.Candidate), new CandidateSource(commit, tree, head, null));
        Assert.Equal("readyToLand", (await Fact()).Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_while_detached_withdraws_preparation_but_keeps_the_landing_proof(bool proving)
    {
        files.CreateFolder(FilePath.Parse("/work"));
        programs.Register("ship", (_, _) => Task.FromResult(0));
        await Submit(11);
        await Pin(Auto);
        if (proving)
        {
            await Prepared();
            await Pin(Auto);
        }
        var call = await Take(proving ? CopiesService.Landed : CopiesService.Prepare);
        await Detach();
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        if (proving) await Answer(call, new LandResult("landed", "abc", "abc", "tree", []));
        await Start(kernel.Attach(delivery.Consumer));
        if (!proving)
        {
            await SettlePreparation();
            Assert.True(call.Ended.IsCancellationRequested);
        }
        Assert.Equal(proving ? "landed" : "stopped", (await Fact()).Body);
        Assert.Equal(proving ? 1 : 0, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == HalProtocol.Start));
    }

    [Theory]
    [InlineData("landed")]
    [InlineData("notLanded")]
    [InlineData("unknown")]
    public async Task Stopping_a_running_command_still_reports_what_reached_the_line(string state)
    {
        files.CreateFolder(FilePath.Parse("/work"));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("ship", async (_, killed) =>
        {
            started.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(killed);
            return 0;
        });
        await LaunchLanding();
        await started.Task.WaitAsync(Until);
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        var witness = await BeforeFinish(CopiesService.Landed);
        Assert.Equal(0, programs.Alive);
        await Answer(witness, new LandResult(state, "actual", "abc", "tree", []));
        Assert.Equal(state == "landed" ? "landed" : "stopped", (await Fact()).Body);
        var last = store.Broadcasts(0, long.MaxValue).Last(m => m.Kind == DeliveryProtocol.Landing);
        Assert.Equal(state, JsonElement.Parse(store.Get(last.Seq)!.Message.Body).GetProperty("state").GetString());
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Return);
    }
    async Task LaunchLanding()
    {
        await Submit(11);
        await Pin(Auto);
        await Prepared();
        await Pin(Auto);
    }

    async Task Prepared(string state = "ready", string head = "line-tip", string commit = "abc", string tree = "tree")
    {
        var request = await Take("copies.prepare@1");
        await Answer(request, new { state, head, commit, tree, paths = new[] { "a b" } });
    }

    async Task SettlePreparation() => await Answer(await BeforeFinish(CopiesService.Settled), new { });

    [Theory]
    [InlineData(true, "landed")]
    [InlineData(false, "readyToLand")]
    public async Task A_local_publication_keeps_the_checked_commit_when_only_the_destination_needs_attention(bool landed, string outcome)
    {
        const string local = """{"delivery":{"land":"git:local"}}""";
        files.CreateFolder(FilePath.Parse("/work"));
        var calls = new List<ProgramIo>();
        programs.Register("git", (io, _) => { calls.Add(io); return Task.FromResult(landed ? 0 : 1); });
        await Submit(11);
        await Pin(local);
        await Prepared();
        await Pin(local);
        var prove = await Take(CopiesService.Landed);
        var command = Assert.Single(calls);
        Assert.Equal("/work", command.WorkingFolder.Text);
        // Each of the two Gits is told of the one folder it opens.
        Assert.DoesNotContain("GIT_CONFIG_COUNT", command.Environment.Keys);
        Assert.Equal(["-c", "safe.directory=%(prefix)//work", "push", "--no-recurse-submodules",
            "--receive-pack=git -c receive.denyCurrentBranch=updateInstead -c 'safe.directory=%(prefix)//work/.git' receive-pack",
            "--force-with-lease=refs/heads/release:line-tip", ".", "abc:refs/heads/release"], command.Arguments);
        await Answer(prove, new { state = landed ? "landed" : "notLanded", head = landed ? "abc" : "line-tip",
            commit = "abc", tree = "tree", paths = Array.Empty<string>(), proof = landed ? "ancestry" : null });
        var result = await Fact();
        Assert.Equal(outcome, result.Body);
        if (!landed) Assert.Contains("git exited 1", result.Text);
    }

    [Fact]
    public async Task What_works_in_a_folder_a_site_keeps_runs_there_in_its_owners_environment()
    {
        const string local = """{"delivery":{"land":"git:local"}}""";
        files.CreateFolder(FilePath.Parse("/work"));
        files.ResolveFolder = path => path.Text == "/work" ? FilePath.Parse("/hill/people/me/work") : null;
        programs.Sites = new();
        await Detach();
        await Start(kernel.Attach(delivery.Consumer), root => root.StartsWith("/hill/") ? FakeSites.Garden : null);
        var calls = new List<ProgramIo>();
        programs.Register("git", (io, _) => { calls.Add(io); return Task.FromResult(0); });
        await Submit(11);
        await Pin(local);
        await Prepared();
        await Pin(local);
        await Take(CopiesService.Landed);
        var command = Assert.Single(calls);
        Assert.Equal((FakeSites.Garden, "/people/me/work"), (command.Site, command.WorkingFolder.Text));
        Assert.Contains("safe.directory=%(prefix)//people/me/work", command.Arguments);
        Assert.Equal("/site/bin", command.Environment["PATH"]);
        Assert.DoesNotContain("USERPROFILE", command.Environment.Keys);
    }

    async Task<Read> BeforeFinish(string kind)
    {
        var settled = Take(kind);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Until);
        var premature = observe.ReadAsync(stop.Token);
        Assert.Same(settled, await Task.WhenAny((Task)settled, premature).WaitAsync(Until));
        stop.Cancel();
        Assert.Null(await premature);
        return await settled;
    }

    [Theory]
    [InlineData("landed", "landed", 7)]
    [InlineData("notLanded", "fix", 0)]
    [InlineData("unknown", "fix", 0)]
    public async Task The_content_witness_decides_even_when_the_command_disagrees(string state, string outcome, int exit)
    {
        files.CreateFolder(FilePath.Parse("/work"));
        var calls = new List<ProgramIo>();
        programs.Register("ship", (io, _) => { calls.Add(io); return Task.FromResult(exit); });
        await LaunchLanding();
        var prove = await Take("copies.landed@1");
        Assert.Equal("held-1", prove.Message.Message.Subject);
        Assert.Contains(store.Broadcasts(0, long.MaxValue), r => r.Kind == DeliveryProtocol.Landing &&
            JsonElement.Parse(store.Get(r.Seq)!.Message.Body).TryGetProperty("wait", out var wait) && wait.GetString() == "admission");
        var command = Assert.Single(calls);
        Assert.Equal("/work", command.WorkingFolder.Text);
        Assert.Equal(["two words", "daoris/1", "--expected-candidate", "abc", "--expected-tree", "tree",
            "--expected-head", "line-tip", "--line", "release"], command.Arguments);
        await Answer(prove, new { state, head = "actual", commit = "abc", tree = "tree", paths = new[] { "conflict here" },
            proof = state == "landed" ? "ancestry" : null });
        var finish = await Fact();
        Assert.Equal(outcome, finish.Body);
        if (state == "landed")
        {
            var last = store.Broadcasts(0, long.MaxValue).Last(r => r.Kind == DeliveryProtocol.Landing);
            Assert.Equal("ancestry", JsonElement.Parse(store.Get(last.Seq)!.Message.Body).GetProperty("proof").GetString());
        }
        if (state == "unknown") Assert.Contains("conflict here", finish.Text);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Two_homes_share_the_destination_lock_through_proof_and_the_recorded_outcome()
    {
        var other = new DeliveryTests { files = files };
        await other.InitializeAsync();
        try
        {
            string? token = null, trusted = null;
            files.CreateFolder(FilePath.Parse("/work/.git"));
            programs.Register("ship", (io, _) =>
            {
                token = io.Environment.GetValueOrDefault("DAORIS_LAND_LOCK");
                trusted = io.Environment.GetValueOrDefault("GIT_CONFIG_VALUE_0");
                return Task.FromResult(0);
            });
            await Submit(11);
            await Pin(Auto);
            await Prepared();
            await Pin(Auto);
            var witness = await Take(CopiesService.Landed);
            Assert.False(string.IsNullOrEmpty(token));
            Assert.Equal("/work", trusted);
            var folder = FilePath.Parse("/work/.git/daoris-checks");
            var held = Assert.Single(await files.ListAsync(folder).ToListAsync(Until));
            Assert.Equal(token, JsonElement.Parse((await files.ReadAsync(held.Path, Until))!).GetProperty("token").GetString());
            await other.Submit(12);
            await other.Pin(Auto);
            var retry = TimeSpan.FromMilliseconds(100);
            await other.clock.UntilWaiting(other.clock.Now + retry, Until);
            store.RollBack = m => m.Kind == DeliveryProtocol.Finished;
            await Answer(witness, new LandResult("landed", "abc", "abc", "tree", []));
            await store.Lost.Task.WaitAsync(Until);
            other.clock.Now += retry;
            await other.clock.UntilWaiting(other.clock.Now + retry, Until);
            Assert.DoesNotContain(other.store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Prepare);
            await clock.UntilWaiting(clock.Now + retry, Until);
            clock.Now += retry;
            Assert.Equal("landed", (await Fact()).Body);
            await Detach();
            other.clock.Now += retry;
            await other.Prepared("person");
            Assert.Equal("person", (await other.Fact()).Body);
        }
        finally { await other.DisposeAsync(); }
    }

    [Fact]
    public async Task The_next_landing_waits_for_proof_and_a_stop_cancels_a_retried_preparation()
    {
        files.CreateFolder(FilePath.Parse("/work"));
        programs.Register("ship", (_, _) => Task.FromResult(0));
        await LaunchLanding();
        var prove = await Take("copies.landed@1");
        await Submit(12, "2");
        await Answer(await Take(CopiesService.Candidate), new CandidateSource("def", "tree", "line-tip", Auto));
        await work.DeclareAndJoinAsync("wait", ["delivery.landing@1"], true, Until);
        while ((await work.ReadAsync(Until))!.Message.Message.Subject != "2") { }
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        Assert.Single(store.Broadcasts(0, long.MaxValue), r => r.Kind == "copies.prepare@1");
        await using var release = files.Watch(FilePath.Parse("/work/.git/daoris-checks"), 1);
        await Answer(prove, new { state = "landed", head = "abc", commit = "abc", tree = "tree", paths = Array.Empty<string>() });
        Assert.Equal("landed", (await Fact()).Body);
        await release.Changes.ReadAsync(Until);
        clock.Now += FakeClock.Retry;
        var lost = await Take("copies.prepare@1");
        await copies.Acknowledge(lost.Receipt, new(CopiesService.Refused, "held-2"));
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        clock.Now += FakeClock.Retry;
        var again = await Take("copies.prepare@1");
        Assert.NotEqual(lost.Message.Message.Key, again.Message.Message.Key);
        await work.SendAdmittedAsync(new("task.cancelled@1", "2") { Re = 12 });
        await SettlePreparation();
        Assert.Equal("stopped", (await Fact()).Body);
        Assert.True(again.Ended.IsCancellationRequested);
    }

    [Fact]
    public async Task Reopening_during_proof_cannot_repeat_a_land_command()
    {
        files.CreateFolder(FilePath.Parse("/work"));
        programs.Register("ship", (_, _) => Task.FromResult(0));
        await LaunchLanding();
        var prove = await Take("copies.landed@1");
        await Detach();
        await Answer(prove, new { state = "landed", head = "abc", commit = "abc", tree = "tree", paths = Array.Empty<string>() });
        await Start(kernel.Attach(delivery.Consumer));
        Assert.Equal("landed", (await Fact()).Body);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
    }

    [Fact]
    public async Task A_moved_line_supplies_the_new_requirements_and_the_merged_tree_must_pass()
    {
        var runs = new List<string>();
        programs.Register("verify", (io, _) => { runs.Add(io.WorkingFolder.Text); return Task.FromResult(runs.Count - 1); });
        await Submit(11);
        var initial = One.Replace("{\"checks\"", "{\"delivery\":{\"land\":\"ship\"},\"checks\"");
        await Pin(initial);
        var before = await Proof();
        await Return();
        await Prepared("moved", "new");
        await Answer(await Take(CopiesService.Candidate), new CandidateSource("abc", "tree", "new", initial.Replace("test", "changed")));
        await Prepared("ready", "new", "merge", "merged");
        var after = await Proof("merge");
        Assert.True(Last(DeliveryProtocol.Pinned).GetProperty("merged").GetBoolean());
        var waiting = store.Broadcasts(0, long.MaxValue).Last(r => r.Kind == DeliveryProtocol.Landing);
        Assert.Equal("mergedChecks", JsonElement.Parse(store.Get(waiting.Seq)!.Message.Body).GetProperty("wait").GetString());
        await Return();
        var end = await Fact();
        Assert.Equal("fix", end.Body);
        Assert.Contains("changed", end.Text);
        Assert.Equal([before, after], runs);
        var last = store.Broadcasts(0, long.MaxValue).Last(r => r.Kind == DeliveryProtocol.Landing);
        Assert.Equal("notLanded", JsonElement.Parse(store.Get(last.Seq)!.Message.Body).GetProperty("state").GetString());
    }

    [Theory]
    [InlineData(true, "same", "second")]
    [InlineData(false, "different", "second")]
    [InlineData(false, "same", "first")]
    public async Task Only_a_clean_replay_with_the_same_patch_id_carries_a_reading(bool resolved, string patchId, string expected)
    {
        var declaration = Review.Replace("{\"checks\"", "{\"delivery\":{\"land\":\"ship\"},\"checks\"");
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await work.SendAdmittedAsync(new("config.loaded@1", "settings") { Body = """{"revision":"initial"}""" });
        await Submit(11);
        await Pin(declaration);
        await Proof();
        await Answer(await Take(CopiesService.Inspect), new Inspection(true, "patch", null, "same"));
        var reading = JsonSerializer.Deserialize<ReadingRequest>((await work.ReadAsync(Until))!.Message.Message.Body, Wire)!;
        await Report(11, reading, "first");
        var original = JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!;
        await Answer(await Take(CopiesService.Prepare), new LandResult("ready", "line-tip", "merged", "new", [], Resolved: resolved));
        await Proof("merged");
        await Answer(await Take(CopiesService.Inspect), new Inspection(true, "changed bytes", null, patchId));
        if (expected == "first") await Return();
        else
        {
            reading = JsonSerializer.Deserialize<ReadingRequest>((await work.ReadAsync(Until))!.Message.Message.Body, Wire)!;
            await Report(11, reading, "second", patch: "changed bytes");
        }
        var result = (await Fact("passed")).Body;
        var carried = JsonSerializer.Deserialize<Requirement>(result, Wire)!;
        Assert.Equal(expected, carried.Review!.Session);
        if (expected == "first")
        {
            Assert.Equal((original.Commit, original.Tree, original.Review, original.Inputs),
                (carried.Commit, carried.Tree, carried.Review, carried.Inputs));
            var target = JsonElement.Parse(result).GetProperty("carriedTo");
            Assert.Equal("merged", target.GetProperty("commit").GetString());
            Assert.Equal("new", target.GetProperty("tree").GetString());
            Assert.Equal("samePatch", target.GetProperty("reason").GetString());
        }
        else Assert.Equal(("merged", "new"), (carried.Commit, carried.Tree));
        var launch = await Take(CopiesService.Candidate);
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        Assert.Equal("stopped", (await Fact()).Body);
        Assert.True(launch.Ended.IsCancellationRequested);
    }

    [Theory]
    [InlineData("person", "person")]
    [InlineData("unknown", "fix")]
    [InlineData("notLanded", "fix")]
    public async Task An_unprepared_change_never_launches(string state, string outcome)
    {
        await Submit(11);
        await Pin(Auto);
        await Prepared(state);
        Assert.Equal(outcome, (await Fact()).Body);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
    }

    async Task<string> StartProof(string declaration = One)
    {
        await Submit(11);
        await Pin(declaration);
        return await Proof();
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
            var message = (await next)?.Message.Message ?? throw new TimeoutException(string.Join(" ", store.Broadcasts(0, long.MaxValue)
                .TakeLast(15).Select(b => $"{b.Kind} {store.Get(b.Seq)?.Message.Text}")));
            if (message.Kind == "delivery.finished@1")
            {
                Assert.Null(state);
                return message;
            }
            if (JsonElement.Parse(message.Body).GetProperty("state").GetString() == state) return message;
        }
    }

    [Theory]
    [InlineData(false, "not analysed")]
    [InlineData(true, "analysed, none found")]
    public async Task A_reader_sees_coverage_and_finished_checks_even_when_proofs_were_requested_together(bool analysed, string expected)
    {
        programs.Register("verify", async (io, killed) =>
        {
            await io.Output.WriteAsync("checked {all}"u8.ToArray(), killed);
            return 0;
        });
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        var requestBody = Request(11, "1");
        var source = System.Text.Json.Nodes.JsonNode.Parse(requestBody.Body)!;
        source["coverage"] = JsonSerializer.SerializeToNode(new { analysed });
        var accepted = await work.CallAsync(requestBody with { Body = JsonSerializer.Serialize(source) }, cancel: Until);
        Assert.Equal("delivery.accepted@1", accepted.Reply?.Message.Kind);
        await Pin("""{"checks":[{"name":"unit","run":"verify"},{"name":"design","role":"critic"}]}""");
        var first = await Take(CopiesService.Proof);
        var second = await Take(CopiesService.Proof);
        var (run, read) = first.Message.Message.Key!.Split('/')[2] == "0" ? (first, second) : (second, first);
        files.CreateFolder(FilePath.Parse("/agent-home/copies/program"));
        await Answer(run, new CopyLease("program", "/work", "1", "/agent-home/copies/program", null, "daoris/1", "abc"));
        Assert.Equal("checked {all}", JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!.Output);
        await Return();
        await Answer(read, new CopyLease("reader", "/work", "1", "/agent-home/copies/reader", null, "daoris/1", "abc"));
        var request = await Reading();
        Assert.Contains("unit: passed", request.Brief);
        Assert.Contains("Dependency coverage: " + expected, request.Brief);
        await Report(11, request, "reader");
        await Ready();
    }

    JsonElement lastReading;

    async Task<ReadingRequest> Reading(string patch = "patch")
    {
        await Answer(await Take(CopiesService.Inspect), new Inspection(true, patch, null));
        var body = (await work.ReadAsync(Until))!.Message.Message.Body;
        lastReading = JsonElement.Parse(body);
        return JsonSerializer.Deserialize<ReadingRequest>(body, Wire)!;
    }

    async Task Report(long claim, ReadingRequest reading, string author, bool single = false,
        string patch = "patch", string result = Pass, string revision = "initial")
    {
        var report = new ReadReport(author, result, null, new(revision, single, 1, 1, HandedBack: true,
            Exit: 0, Provider: "agent", Model: "actual", Family: "family"));
        await work.SendAdmittedAsync(new(DeliveryProtocol.ReadBack, "1")
            { Re = claim, Text = reading.Copy.Id, Body = JsonSerializer.Serialize(report, Wire) }).WaitAsync(Until);
        await Answer(await Take(CopiesService.Inspect), new Inspection(true, patch, null));
        Assert.Equal(reading.Copy.Path, await Return());
    }

    [Theory]
    [InlineData("""{"verdict":"pass","findings":"\uD800"}""")]
    [InlineData("""{"verdict":"\uDC00","findings":"ok"}""")]
    public async Task Unreadable_verdict_text_needs_a_fresh_reading(string result)
    {
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        var proof = await StartProof(Review);
        await Report(11, await Reading(), "first", result: result);
        await Fact("notRun");
        Assert.NotEqual(proof, await Proof());
        await Report(11, await Reading(), "second");
        await Ready();
    }

    [Fact]
    public async Task Even_a_single_ready_family_owes_distinct_sessions_and_marks_each_reading_a_fall_back()
    {
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await Submit(11);
        await Pin("""{"checks":[{"name":"design","role":"lead","readings":["wide","close"]}]}""");
        await Proof();
        await Report(11, await Reading(), "first", single: true);
        Assert.Equal(["builder"], Avoided());
        Assert.True(JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!.Review!.Fallback);
        await Proof();
        await Report(11, await Reading(), "first", single: true);
        Assert.Equal(["builder", "first"], Avoided());
        await Fact("notRun");
        await Proof();
        await Report(11, await Reading(), "second", single: true);
        Assert.True(JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!.Review!.Fallback);
        await Ready();
    }

    /// <summary>The sessions whose makers the last reading asked to avoid, in order.</summary>
    string[] Avoided() => lastReading.TryGetProperty("avoid", out var avoid) && avoid.ValueKind == JsonValueKind.Array
        ? [.. avoid.EnumerateArray().Select(s => s.GetString() ?? "")] : [];

    [Theory]
    [InlineData("wide", "close")]
    [InlineData("lead", "critic")]
    public async Task A_maker_cannot_pass_and_only_a_matching_scope_and_role_can_reuse_the_replacement(string from, string to)
    {
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await work.SendAdmittedAsync(new("config.loaded@1", "settings") { Body = """{"revision":"initial"}""" });
        await StartProof(Review);
        await Report(11, await Reading(), "builder");
        await Proof();
        await Report(11, await Reading(), "other");
        await Ready();
        await Submit(12);
        await Pin(Review.Replace(from, to));
        await Proof();
        await Report(12, await Reading(), "third");
        await Ready();
    }

    [Theory]
    [InlineData("patch", "initial", "initial", true)]
    [InlineData("patch", "initial", "initial", false, "fixer")]
    [InlineData("changed diff", "initial", "initial", false)]
    [InlineData("patch", "changed", "initial", false)]
    [InlineData("patch", "initial", "changed", false)]
    [InlineData("patch", "changed", "changed", true)]
    // A reading taken for one author never carries to another's submission: the makers it avoided were not theirs.
    public async Task Reuse_checks_the_inspected_patch_the_revision_that_ran_and_the_author(string patch, string ran, string current, bool reuse,
        string author = "builder")
    {
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await work.SendAdmittedAsync(new("config.loaded@1", "settings") { Body = """{"revision":"initial"}""" });
        await StartProof(Review);
        await Report(11, await Reading(), "first", revision: ran);
        await Ready();
        await copies.DeclareAndJoinAsync("reuse", [DeliveryProtocol.Finished], false, Until);
        await Submit(12, session: author);
        if (current != "initial")
            await work.SendAdmittedAsync(new("config.changed@1", "settings") { Body = JsonSerializer.Serialize(new { revision = current }) });
        await Pin(Review);
        var path = await Proof();
        if (reuse)
        {
            await Answer(await Take(CopiesService.Inspect), new Inspection(true, patch, null));
            Assert.Equal(path, await Return());
        }
        else
        {
            await Report(12, await Reading(patch), "second", patch: patch, revision: current);
            Assert.Equal([author], Avoided());
        }
        var result = (await Fact("passed")).Body;
        var evidence = JsonSerializer.Deserialize<Requirement>(result, Wire)!;
        Assert.Equal(reuse ? "first" : "second", evidence.Review!.Session);
        if (reuse) Assert.Equal("sameReading", JsonElement.Parse(result).GetProperty("carriedTo").GetProperty("reason").GetString());
        await Ready();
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
        await Pin("""{"checks":[{"name":"one","run":"slow"},{"name":"two","run":"verify \"two words\""}]}""");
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
        var checks = Assert.IsType<Value.Text>(finish.Attrs["checks"]);
        Assert.Equal("two", Assert.Single(JsonSerializer.Deserialize<Check[]>(checks.V, Wire)!).Name);
        Assert.Contains("two", finish.Text);
        Assert.Contains("last error", finish.Text);
    }

    [Fact]
    public async Task The_last_stdout_line_follows_earlier_stderr_in_the_record_and_the_fix_brief()
    {
        programs.Register("verify", async (io, killed) =>
        {
            // Fill the error pipe past its pause threshold so its first lines have been read.
            var lines = string.Concat(Enumerable.Repeat("early error\n", 45)) + new string('x', 100000) + "\n";
            await io.Error.WriteAsync(Encoding.UTF8.GetBytes(lines), killed);
            await io.Output.WriteAsync("final diagnosis\n"u8.ToArray(), killed);
            return 1;
        });
        await StartProof();
        await Return();
        var output = JsonElement.Parse((await Fact("failed")).Body).GetProperty("output").GetString()!;
        Assert.Contains("early error", output);
        Assert.True(output.IndexOf("early error", StringComparison.Ordinal) < output.IndexOf("final diagnosis", StringComparison.Ordinal));
        Assert.Contains("final diagnosis", (await Fact()).Text);
    }

    [Fact]
    public async Task A_mixed_resubmission_needs_a_proof_and_an_attributed_ask_only_for_the_changed_requirement()
    {
        const string both = """{"checks":[{"name":"one","run":"verify"},{"name":"two","run":"verify bad"}]}""";
        programs.Register("verify", (io, _) => Task.FromResult(io.Arguments.Contains("bad") ? 1 : 0));
        await Submit(11);
        await Pin(both);
        var paths = new[] { await Proof(), await Proof() };
        Assert.Equal(paths.Order(), new[] { await Return(), await Return() }.Order());
        Assert.Equal("fix", (await Fact()).Body);
        await Submit(12);
        await Pin(both.Replace("bad", "fixed"));
        var path = await Proof();
        Assert.Equal("sameProgram", JsonElement.Parse((await Fact("passed")).Body).GetProperty("carriedTo").GetProperty("reason").GetString());
        Assert.DoesNotContain(path, paths);
        Assert.Equal(path, await Return());
        await Ready();
        var rows = store.Broadcasts(0, long.MaxValue);
        Assert.Equal(3, rows.Count(m => m.Kind == CopiesService.Proof));
        var asks = rows.Where(m => m.Kind == AdmissionService.Ask).Select(m => store.Get(m.Seq)!.Message).ToArray();
        Assert.Equal(3, asks.Length);
        Assert.Equal(new Demand("program", "two", "lib", "builder", Span: TimeSpan.FromMinutes(15)),
            JsonSerializer.Deserialize<Demand>(asks.Last().Body, Wire));
    }

    [Fact]
    public async Task A_restart_keeps_a_failure_and_owes_only_the_return_then_each_new_submission_runs_the_check_again()
    {
        int Runs() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == HalProtocol.Start);
        programs.Register("verify", (_, _) => Task.FromResult(1));
        var path = await StartProof();
        var back = await Take(CopiesService.Return);
        await Detach();
        await Answer(back, new CopyReturn(back.Message.Message.Subject, null, []));
        await Start(kernel.Attach(delivery.Consumer));
        Assert.Equal("fix", (await Fact()).Body);
        Assert.Equal(1, Runs());
        await Submit(12);
        await Pin(One);
        Assert.NotEqual(path, await Proof());
        await Return();
        Assert.Equal("fix", (await Fact()).Body);
        await Submit(13);
        await Pin(One.Replace("verify", "verify fixed"));
        await Proof();
        await Return();
        Assert.Equal("blocked", (await Fact()).Body);
        Assert.Equal(3, Runs());
    }

    // The incident (note 55, item 28): a check went red once, two writers could not reproduce it and handed back the same commit, and the first
    // run's output answered for both, so one run spent every attempt.
    [Fact]
    public async Task A_check_that_failed_runs_again_when_the_same_commit_is_handed_back()
    {
        var runs = 0;
        programs.Register("verify", async (io, killed) =>
        {
            var run = Interlocked.Increment(ref runs);
            await io.Output.WriteAsync(Encoding.UTF8.GetBytes($"run {run}\n"), killed);
            return run == 1 ? 1 : 0;
        });
        await StartProof();
        await Return();
        Assert.Contains("run 1", (await Fact()).Text);
        await Submit(12);
        await Pin(One);
        await Proof();
        await Return();
        var passed = JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!;
        Assert.Null(passed.CarriedTo);
        Assert.Contains("run 2", passed.Output);
        await Ready();
        Assert.Equal(2, runs);
    }

    // A reader that judged this very patch would be paid to say it again. Only the program, which chance or the machine can fail, runs again.
    [Fact]
    public async Task Findings_on_the_same_patch_are_not_read_again_while_the_failed_program_beside_them_is_run_again()
    {
        const string both = """{"checks":[{"name":"unit","run":"verify"},{"name":"design","role":"critic"}]}""";
        var runs = 0;
        programs.Register("verify", (_, _) => Task.FromResult(Interlocked.Increment(ref runs) == 1 ? 1 : 0));
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await work.SendAdmittedAsync(new("config.loaded@1", "settings") { Body = """{"revision":"initial"}""" });
        await Submit(11);
        await Pin(both);
        await Proof();
        await Proof();
        // The program's copy goes back and the reader's is inspected in either order.
        async Task<ReadingRequest?> Beside(bool read)
        {
            for (var left = 2; left > 0; left--)
            {
                var take = Assert.IsType<Read>(await copies.ReadAsync(Until));
                if (take.Message.Message.Kind == CopiesService.Inspect) await Answer(take, new Inspection(true, "patch", null));
                else await Answer(take, new CopyReturn(take.Message.Message.Subject, null, [], "pending"));
            }
            return read ? JsonSerializer.Deserialize<ReadingRequest>((await work.ReadAsync(Until))!.Message.Message.Body, Wire) : null;
        }
        await Report(11, (await Beside(read: true))!, "critic", result: """{"verdict":"fix","findings":"The retry drops the claim."}""");
        Assert.Equal("fix", (await Fact()).Body);

        await Submit(12);
        await Pin(both);
        await Proof();
        await Proof();
        await Beside(read: false);
        await Return();
        var end = await Fact();
        Assert.Equal("fix", end.Body);
        Assert.Contains("The retry drops the claim.", end.Text);
        Assert.Equal("design", Assert.Single(JsonSerializer.Deserialize<Check[]>(Assert.IsType<Value.Text>(end.Attrs["checks"]).V, Wire)!).Name);
        Assert.Equal(2, runs);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == DeliveryService.Reading);
    }

    // What Work adds to a submission: the wording of the request it answers and everyone who wrote on it.
    async Task SubmitAs(long claim, long asked, params string[] authors)
    {
        var request = Request(claim, "1");
        var source = System.Text.Json.Nodes.JsonNode.Parse(request.Body)!;
        source["asked"] = asked;
        source["authors"] = JsonSerializer.SerializeToNode(authors);
        Assert.Equal(DeliveryService.Accepted, (await work.CallAsync(request with { Body = source.ToJsonString() }, cancel: Until)).Reply?.Message.Kind);
    }

    async Task PinLeft(LeftOut left, string? declaration = One) => await Answer(await Take(CopiesService.Candidate),
        new CandidateSource("abc", "tree", "line-tip", declaration) { Left = left });

    // A report made in the checkout and handed back with the answer is the answer's, not a file somebody forgot to commit (note 209).
    [Fact]
    public async Task A_file_handed_back_with_the_answer_is_not_one_left_out_of_the_commit()
    {
        async Task<Message> Handed(long claim, params string[] untracked)
        {
            var request = Request(claim, "1");
            var source = System.Text.Json.Nodes.JsonNode.Parse(request.Body)!;
            source["named"] = JsonSerializer.SerializeToNode(new[] { "report.csv" });
            await work.CallAsync(request with { Body = source.ToJsonString() }, cancel: Until);
            await PinLeft(new(null, [], untracked, Empty: true));
            return await Fact();
        }
        var answered = await Handed(11, "report.csv");
        Assert.Equal("unchanged", answered.Body);
        Assert.Contains("nothing was checked or landed", answered.Text);
        var forgot = await Handed(12, "report.csv", "notes.txt");
        Assert.Equal("fix", forgot.Body);
        Assert.Contains("notes.txt", forgot.Text);
        Assert.DoesNotContain("report.csv", forgot.Text);
    }

    // The person asked for the landing, and the line still has no command for one: they are told so rather than shown the same wait again.
    [Fact]
    public async Task A_press_to_land_where_no_landing_command_is_declared_says_why_nothing_landed()
    {
        async Task<Message> Ready(long claim, string? expected)
        {
            var request = Request(claim, "1");
            var source = System.Text.Json.Nodes.JsonNode.Parse(request.Body)!;
            source["expected"] = expected;
            await work.CallAsync(request with { Body = source.ToJsonString() }, cancel: Until);
            await Pin("""{"checks":[]}""");
            await Answer(await Take(CopiesService.Candidate), new CandidateSource("abc", "tree", "line-tip", """{"checks":[]}"""));
            return await Fact();
        }
        var first = await Ready(11, null);
        Assert.Equal(("readyToLand", null), (first.Body, first.Text));
        var pressed = await Ready(12, "abc");
        Assert.Equal("readyToLand", pressed.Body);
        Assert.Contains("declares no landing command", pressed.Text);
    }

    [Fact]
    public async Task Attempts_at_one_wording_of_the_request_do_not_count_against_the_next()
    {
        programs.Register("verify", (_, _) => Task.FromResult(1));
        var twice = One.Replace("{\"checks\"", "{\"delivery\":{\"tries\":2},\"checks\"");
        await SubmitAs(11, asked: 1);
        await Pin(twice);
        await Proof();
        await Return();
        Assert.Equal("fix", (await Fact()).Body);
        // The first attempt at new words.
        await SubmitAs(12, asked: 2);
        await Pin(twice);
        await Proof();
        await Return();
        Assert.Equal("fix", (await Fact()).Body);
        await SubmitAs(13, asked: 2);
        await Pin(twice);
        await Proof();
        await Return();
        // Nothing more goes on by itself. What the person reads first says why.
        var held = await Fact();
        Assert.Equal(("blocked", "test did not pass in 2 attempts."), (held.Body, held.Text!.Split('\n')[0]));
        Assert.Contains("Attempt 2 at abc", held.Text);
        // The person sends the same request on, with no new words: its attempts start at the first, across a restart too.
        await Detach();
        await Start(kernel.Attach(delivery.Consumer));
        foreach (var (claim, outcome) in new[] { (14, "fix"), (15, "blocked") })
        {
            await SubmitAs(claim, asked: 2);
            await Pin(twice);
            await Proof();
            await Return();
            Assert.Equal(outcome, (await Fact()).Body);
        }
        // Every attempt counted here ran its check.
        Assert.Equal(5, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == HalProtocol.Start));
    }

    [Fact]
    public async Task Work_left_outside_the_branch_until_the_last_attempt_is_the_persons_and_what_they_send_on_counts_from_the_first()
    {
        var twice = One.Replace("{\"checks\"", "{\"delivery\":{\"tries\":2},\"checks\"");
        foreach (var (claim, outcome) in new[] { (11, "fix"), (12, "blocked"), (13, "fix") })
        {
            await Submit(claim);
            await PinLeft(new(null, ["src/a.cs"], [], Empty: false), twice);
            var end = await Fact();
            Assert.Equal((outcome, "Changed but not committed: src/a.cs"), (end.Body, end.Text!.Split('\n')[0]));
        }
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Proof);
    }

    [Fact]
    public async Task Work_outside_the_branch_goes_back_before_any_check_and_an_untracked_file_only_once()
    {
        programs.Register("verify", (_, _) => Task.FromResult(0));
        await Submit(11);
        await PinLeft(new(null, ["src/a.cs"], ["notes.txt"], Empty: false));
        var back = await Fact();
        Assert.Equal("fix", back.Body);
        Assert.Contains("src/a.cs", back.Text);
        Assert.Contains("notes.txt", back.Text);
        await Submit(12);
        // With no commit there is nothing of the repository's to check or land: what its writer handed back is the answer (note 209).
        await PinLeft(new(null, [], [], Empty: true));
        Assert.Equal("unchanged", (await Fact()).Body);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Proof);
        await Submit(13);
        await PinLeft(new(null, [], ["notes.txt"], Empty: false));
        // The writer left it again, so the commit is checked and the outcome says what is not in it.
        await Proof();
        await Return();
        // Only the line moved, under the same rules.
        await Answer(await Take(CopiesService.Candidate), new CandidateSource("abc", "tree", "line-moved", One));
        var ready = await Fact();
        Assert.Equal("readyToLand", ready.Body);
        Assert.Contains("notes.txt", ready.Text);
    }

    [Theory]
    [InlineData(CopyRefusedException.Invalid, 1, "blocked")]
    [InlineData(CopyRefusedException.Setup, 2, "fix")]
    public async Task A_proof_Copies_will_never_give_ends_the_submission_with_the_reason(string code, int asked, string outcome)
    {
        await Submit(11);
        await Pin();
        for (var n = 1; n <= asked; n++)
        {
            if (n > 1)
            {
                await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
                clock.Now += FakeClock.Retry;
            }
            var take = await Take(CopiesService.Proof);
            await copies.Acknowledge(take.Receipt, new(CopiesService.Refused, "1") { Text = "the reason", Attrs = Attrs.None.With("code", code) });
        }
        var end = await Fact();
        Assert.Equal(outcome, end.Body);
        Assert.Contains("the reason", end.Text);
        Assert.Equal(asked, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == CopiesService.Proof));
    }

    [Fact]
    public async Task A_reading_taken_while_a_program_still_ran_stands_for_the_same_commit_and_no_author_gives_it()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (_, killed) => { await hold.Task.WaitAsync(killed); return 0; });
        const string both = """{"checks":[{"name":"unit","run":"verify"},{"name":"design","role":"critic"}]}""";
        await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        await work.SendAdmittedAsync(new("config.loaded@1", "settings") { Body = """{"revision":"initial"}""" });
        await SubmitAs(11, 1, "builder", "earlier");
        await Pin(both);
        await Proof();
        await Proof();
        var first = await Reading();
        Assert.DoesNotContain("unit: passed", first.Brief);
        Assert.Equal(["builder", "earlier"], Avoided());
        await Report(11, first, "earlier");
        await Fact("notRun");
        await Proof();
        await Report(11, await Reading(), "reader");
        Assert.NotNull(JsonSerializer.Deserialize<Requirement>((await Fact("passed")).Body, Wire)!.Review);
        hold.SetResult();
        await Return();
        await Ready();
        await SubmitAs(12, 1, "builder", "earlier");
        await Pin(both);
        await Proof();
        await Answer(await Take(CopiesService.Inspect), new Inspection(true, "patch", null));
        await Return();
        await Ready();
        Assert.Equal("sameReading", store.Broadcasts(0, long.MaxValue).Where(m => m.Kind == DeliveryProtocol.Checked)
            .Select(m => JsonSerializer.Deserialize<Requirement>(store.Get(m.Seq)!.Message.Body, Wire)!)
            .Last(r => r.Review is not null).CarriedTo?.Reason);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
    }

    [Fact]
    public async Task A_program_that_outlasts_its_time_twice_goes_back_to_the_writer()
    {
        for (var run = 0; run < 2; run++)
        {
            var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            programs.Register("verify", async (_, killed) =>
            {
                running.SetResult();
                await new TaskCompletionSource().Task.WaitAsync(killed);
                return 0;
            });
            if (run == 0) await StartProof();
            else await Proof();
            await running.Task.WaitAsync(Until);
            await Fact("running");
            clock.Now += TimeSpan.FromMinutes(1);
            await Fact("failed");
            if (run == 0) await Return();
        }
        await Return();
        var end = await Fact();
        Assert.Equal("fix", end.Body);
        Assert.Contains("timed out", end.Text);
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
        await StartProof();
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, Until);
        clock.Now += TimeSpan.FromSeconds(50);
        blocker.Dispose();
        await running.Task.WaitAsync(Until);
        clock.Now += TimeSpan.FromSeconds(20);
        finish.SetResult();
        await Return();
        await Ready();
        using var barrier = await AdmissionService.AskAsync(work, new("program", "later", "lib", "next"), clock.Now + Lease, Until);
        await barrier.FirstLook.WaitAsync(Until);
        var costs = await files.ReadAsync(FilePath.Parse("/agent-home/admission/costs.json"), Until);
        var sample = Assert.Single(JsonSerializer.Deserialize<Dictionary<string, Cost[]>>(costs!)!["program/test"]);
        Assert.Equal(new Cost(1234, 0.05), sample);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_timeout_ends_the_group_and_keeps_partial_diagnostics_before_a_fresh_proof(bool lostEnd)
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (io, killed) =>
        {
            // The process can run before Hal answers Start. Fill the pipe until
            // Delivery has taken the streams and drained the diagnostic.
            await io.Error.WriteAsync(Encoding.UTF8.GetBytes("started\n" + new string('x', 100000)), killed);
            running.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(killed);
            return 0;
        });
        var path = await StartProof();
        await running.Task.WaitAsync(Until);
        await Fact("running");
        if (lostEnd) store.RollBack = m => m.Kind == HalProtocol.EndGroup;
        clock.Now += TimeSpan.FromMinutes(1);
        var failed = await Fact("failed");
        if (lostEnd) Assert.True(store.Lost.Task.IsCompletedSuccessfully);
        Assert.Contains("started", failed.Body);
        Assert.True(JsonElement.Parse(failed.Body).GetProperty("interrupted").GetBoolean());
        Assert.Equal(path, await Return());
        Assert.Equal(0, programs.Alive);
        await Fresh(path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_check_cut_short_gets_to_clean_up_and_what_it_says_is_kept(bool stopped)
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (io, killed) =>
        {
            var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            io.TakeStopSignal(() => { asked.TrySetResult(); return Task.CompletedTask; });
            running.SetResult();
            await asked.Task.WaitAsync(killed);
            await io.Output.WriteAsync("removed its lock\n"u8.ToArray(), killed);
            return 1;
        });
        var path = await StartProof();
        await running.Task.WaitAsync(Until);
        await Fact("running");
        if (stopped) await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        else clock.Now += TimeSpan.FromMinutes(1);
        var cut = await Fact(stopped ? "notRun" : "failed");
        if (!stopped) Assert.Contains("removed its lock", cut.Body);
        Assert.Equal(path, await Return());
        var ended = Enumerable.Range(1, (int)store.Load().LastSeq).Select(seq => store.Get(seq)!.Message).Single(m => m.Kind == HalProtocol.ProcEnded);
        Assert.Equal(Value.Of("Stopped"), ended.Attrs[HalProtocol.AttrNames.End]);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task A_destination_lock_whose_holder_was_killed_does_not_block_the_landing()
    {
        var folder = FilePath.Parse("/work/.git/daoris-checks");
        files.CreateFolder(folder);
        programs.Register("ship", (_, _) => Task.FromResult(0));
        var name = "land-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("RELEASE"u8)) + ".lock";
        await files.WriteWholeAsync(folder / name, """{"pid":2147483647,"branch":"killed"}"""u8.ToArray());
        await LaunchLanding();
        await Answer(await Take(CopiesService.Landed), new LandResult("landed", "abc", "abc", "tree", []));
        Assert.Equal("landed", (await Fact()).Body);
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
        await Submit(14, refused: true);
        await Submit(12, "2");
        var second = await Take("copies.candidate@1");
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        var withdrawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = pending.Ended.Register(() => withdrawn.TrySetResult());
        await withdrawn.Task.WaitAsync(Until);
        var skipped = await Fact("notRun");
        Assert.Contains("stop", skipped.Body, StringComparison.OrdinalIgnoreCase);
        Assert.True(JsonElement.Parse(skipped.Body).GetProperty("interrupted").GetBoolean());
        Assert.Equal("stopped", (await Fact()).Body);
        await Answer(second, new { commit = "def", tree = "new", head = "tip", declaration = "{}" });
        await Ready("def", "new", "tip");
    }

    [Fact]
    public async Task A_denied_group_end_is_owed_across_detachment_without_losing_the_failed_output()
    {
        await Close();
        await Open(new Condition(0, Effect.Deny, new(HalProtocol.EndGroup, [])) { Expires = clock.Now + FakeClock.Retry });
        programs.Register("verify", async (io, killed) =>
        {
            await io.Output.WriteAsync("line 41"u8.ToArray(), killed);
            return 1;
        });
        await StartProof();
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        await Detach();
        clock.Now += FakeClock.Retry;
        await Start(kernel.Attach(delivery.Consumer));
        await Return();
        var outcome = await Fact();
        Assert.Equal("fix", outcome.Body);
        Assert.Contains("line 41", outcome.Text);
        Assert.Single(store.Broadcasts(0, long.MaxValue), row => row.Kind == HalProtocol.Start);
    }

    async Task Fresh(string old)
    {
        programs.Register("verify", (_, _) => Task.FromResult(0));
        var path = await Proof();
        Assert.NotEqual(old, path);
        Assert.Equal(path, await Return());
        await Ready();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lost_start_answer_spoils_the_copy_even_if_a_stop_arrives_during_launch(bool stop)
    {
        var launched = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", (io, _) =>
        {
            launched.TrySetResult(io.WorkingFolder.Text);
            return Task.FromResult(0);
        });
        store.RollBack = m => m is { Kind: HalProtocol.Done, Subject: "verify" };
        var path = await StartProof();
        await store.Lost.Task.WaitAsync(Until);
        Assert.Equal(path, await launched.Task.WaitAsync(Until));
        await work.DeclareAndJoinAsync("next", ["delivery.retrying@1", "delivery.check@1"], false, Until);
        if (stop) await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        else
        {
            await platform.DisposeAsync();
            platform = kernel.Attach(platform.Consumer);
            var hal = await HalService.OpenAsync(platform, files, programs, load, 4, Lease, clock, Until, person: () => Person);
            others = Task.WhenAll(others, hal.RunAsync());
        }
        Assert.NotEqual(HalProtocol.Start, (await work.ReadAsync(Until))!.Message.Message.Body);
        Assert.True(JsonElement.Parse((await Fact("notRun")).Body).GetProperty("interrupted").GetBoolean());
        Assert.Equal(path, await Return());
        if (stop)
        {
            Assert.Equal("stopped", (await Fact()).Body);
            await Submit(12);
            await Pin();
        }
        await Fresh(path);
        Assert.Equal(2, store.Broadcasts(0, long.MaxValue).Count(row => row.Kind == HalProtocol.Start));
    }

    [Fact]
    public async Task An_exit_must_be_acknowledged_before_expiry_to_certify_a_proof()
    {
        var retry = TimeSpan.FromMilliseconds(100);
        var rollback = store.RollBackAcknowledgementAsync(platform, delivery, HalProtocol.ProcEnded,
            () => clock.Now += TimeSpan.FromMinutes(1) - retry / 2, Until);
        programs.Register("verify", (_, _) => Task.FromResult(0));
        var path = await StartProof();
        await rollback;
        await clock.UntilWaiting(clock.Now + retry, Until);
        clock.Now += retry;
        Assert.Equal(path, await Return());
        Assert.True(JsonElement.Parse((await Fact("failed")).Body).GetProperty("interrupted").GetBoolean());
        await Fresh(path);
    }

    [Theory]
    [InlineData("running", false)]
    [InlineData("passed", false)]
    [InlineData("passed", true)]
    public async Task A_stop_or_expiry_prevents_certification_across_a_rolled_back_write(string state, bool stop)
    {
        programs.Register("verify", (_, _) => Task.FromResult(0));
        var retry = TimeSpan.FromMilliseconds(100);
        store.RollBack = m =>
        {
            if (m.Kind != DeliveryProtocol.Checked || JsonElement.Parse(m.Body).GetProperty("state").GetString() != state) return false;
            // Make expiry precede the retry, regardless of when its continuation runs.
            if (!stop) clock.Now += TimeSpan.FromMinutes(1) - retry / 2;
            return true;
        };
        var path = await StartProof();
        await store.Lost.Task.WaitAsync(Until);
        await clock.UntilWaiting(clock.Now + retry, Until);
        if (state == "running") Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), row => row.Kind == HalProtocol.Start);
        if (stop)
        {
            await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
            await Submit(12, refused: true); // The reader has processed the stop. Copies still owes the return.
        }
        clock.Now += retry;
        Assert.Equal(path, await Return());
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), row => row.Kind == DeliveryProtocol.Checked &&
            JsonElement.Parse(store.Get(row.Seq)!.Message.Body).GetProperty("state").GetString() == "passed");
        if (stop)
        {
            Assert.True(JsonElement.Parse((await Fact("notRun")).Body).GetProperty("interrupted").GetBoolean());
            Assert.Equal("stopped", (await Fact()).Body);
        }
        else await Fresh(path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_result_write_can_exhaust_its_lease_before_the_proof_deadline(bool reading)
    {
        if (reading) await work.DeclareAndJoinAsync("readings", [DeliveryService.Reading], false, Until);
        else programs.Register("verify", (_, _) => Task.FromResult(0));
        store.RollBack = m =>
        {
            if (m.Kind != DeliveryProtocol.Checked || JsonElement.Parse(m.Body).GetProperty("state").GetString() != "passed") return false;
            clock.Now += Lease;
            return true;
        };
        await Submit(11);
        await Pin(reading ? """{"checks":[{"name":"design","role":"lead","minutes":120}]}"""
            : """{"checks":[{"name":"test","run":"verify","minutes":120}]}""");
        var path = await Proof();
        if (reading) await Report(11, await Reading(), "first");
        else Assert.Equal(path, await Return());
        Assert.True(JsonElement.Parse((await Fact("notRun")).Body).GetProperty("interrupted").GetBoolean());
        if (reading)
        {
            Assert.NotEqual(path, await Proof());
            await Report(11, await Reading(), "second");
            await Ready();
        }
        else await Fresh(path);
    }

    [Fact]
    public async Task Replay_returns_an_interrupted_run_and_proves_the_requirement_in_a_fresh_copy()
    {
        var launched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (_, killed) =>
        {
            launched.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(killed);
            return 0;
        });
        var path = await StartProof();
        await Fact("running");
        await launched.Task.WaitAsync(Until);
        await Close();
        await InitializeAsync();
        Assert.Equal(path, await Return());
        Assert.Contains("Interrupted", (await Fact("notRun")).Body);
        await Fresh(path);
    }

    [Fact]
    public async Task A_stop_before_acceptance_withdraws_the_queued_submission_before_pinning()
    {
        await Detach();
        await copies.DeclareAndJoinAsync("ending", ["delivery.finished@1"], false, Until);
        await work.SendAdmittedAsync(Request(11, "1"));
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        await Start(kernel.Attach(delivery.Consumer));
        Assert.Equal("stopped", (await Take("delivery.finished@1")).Message.Message.Body);
    }

    [Fact]
    public async Task A_stop_while_detached_withdraws_the_outstanding_candidate_take()
    {
        await Submit(11);
        var take = await Take(CopiesService.Candidate);
        await Detach();
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        await Start(kernel.Attach(delivery.Consumer));
        var outcome = await Fact();
        Assert.Equal("stopped", outcome.Body);
        Assert.True(take.Ended.IsCancellationRequested);
        Assert.Contains("interrupted", outcome.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not run", outcome.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_while_detached_withdraws_the_proof_or_returns_a_handoff_that_won(bool handed)
    {
        await Submit(11);
        await Pin();
        var take = await Take(CopiesService.Proof);
        await Detach();
        if (handed) await Answer(take, new CopyLease("late", "/work", "1", "/agent-home/copies/late", null, "daoris/1", "abc"));
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        await copies.DeclareAndJoinAsync("ending", ["delivery.finished@1"], false, Until);
        await Start(kernel.Attach(delivery.Consumer));
        Assert.True(JsonElement.Parse((await Fact("notRun")).Body).GetProperty("interrupted").GetBoolean());
        if (handed) Assert.Equal("/agent-home/copies/late", await Return());
        else Assert.True(take.Ended.IsCancellationRequested);
        Assert.Equal("stopped", (await Fact()).Body);
    }

    [Fact]
    public async Task A_new_kernel_replaces_a_waiting_proof_but_keeps_the_pinned_commit()
    {
        load.MemoryAvailable = 0;
        using var blocker = await AdmissionService.AskAsync(work, new("program", "other", "lib", "busy"), clock.Now + Lease, Until);
        await blocker.Granted.WaitAsync(Until);
        var old = await StartProof();
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, Until);
        await Close();
        await InitializeAsync();
        programs.Register("verify", (_, _) => Task.FromResult(0));
        Assert.NotEqual(old, await Proof());
        Assert.Single(store.Broadcasts(0, long.MaxValue), row => row.Kind == "copies.candidate@1");
        await Return();
        await Ready();
    }

    [Fact]
    public async Task A_malformed_pin_is_owed_again_and_a_new_commit_cannot_use_the_previous_pass()
    {
        await Submit(11);
        var lost = await Take("copies.candidate@1");
        await Answer(lost, new { });
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        clock.Now += FakeClock.Retry;
        programs.Register("verify", (_, _) => Task.FromResult(0));
        foreach (var commit in new[] { "abc", "def" })
        {
            if (commit == "def") await Submit(12);
            await Pin(One, commit);
            await Proof(commit);
            await Return();
            await Ready(commit);
        }
    }

    [Fact]
    public async Task A_running_stop_ends_the_group_before_a_refused_return_is_retried()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        programs.Register("verify", async (_, killed) =>
        {
            started.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(killed);
            return 0;
        });
        var proof = await StartProof();
        await started.Task.WaitAsync(Until);
        await Fact("running");
        await work.SendAdmittedAsync(new("task.cancelled@1", "1") { Re = 11 });
        var back = await Take(CopiesService.Return);
        Assert.Equal(0, programs.Alive);
        await copies.Acknowledge(back.Receipt, new(CopiesService.Refused, back.Message.Message.Subject));
        await clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), Until);
        clock.Now += FakeClock.Retry;
        Assert.Equal(proof, await Return());
        Assert.Equal("stopped", (await Fact()).Body);
        await Submit(12);
        await Pin();
        await Fresh(proof);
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
