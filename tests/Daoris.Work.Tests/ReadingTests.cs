using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Hal;
using Daoris.Records;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using Daoris.Runtime.Protocol;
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
    /// <summary>The builder's model, which is its family on the scripted card.</summary>
    const string Builder = "model-that-ran";
    const string Two ="""{"checks":[{"name":"design","role":"critic","readings":["wide","close"]}]}""";
    readonly CancellationToken until = new CancellationTokenSource(TimeSpan.FromSeconds(25)).Token;
    readonly Scripted builder = new("builder"), other = new("other", model: "second");
    Scripted first = new("first", model: "observed");
    readonly TaskCompletionSource built = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Rig rig = null!;
    Task workLoop = null!, deliveryLoop = null!, recordsLoop = Task.CompletedTask;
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
        await rig.Records.DisposeAsync();
        await Task.WhenAll(workLoop, deliveryLoop, recordsLoop).WaitAsync(Patience.Token);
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

    async Task<string> LeaseCopy(string kind, string commit, bool detached = false)
    {
        var take = await Take(kind);
        var name = "lease-" + take.Message.Seq;
        var folder = "/agent-home/copies/" + name;
        rig.Files.CreateFolder(FilePath.Parse(folder));
        var proof = kind == CopiesService.Proof;
        if (proof) Assert.Equal(commit, JsonElement.Parse(take.Message.Message.Body).GetProperty("commit").GetString());
        else Assert.Equal(detached, JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!.Detached);
        await Answer(take, new CopyLease(name, "/work", take.Message.Message.Subject, folder,
            proof || detached ? null : "change", proof ? "change" : "main", commit));
        return folder;
    }

    async Task Return(string path)
    {
        var take = await Take(CopiesService.Return);
        var id = take.Message.Message.Subject;
        Assert.Equal(path, "/agent-home/copies/" + id);
        await Answer(take, new CopyReturn(id, null, []));
    }

    CandidateSource tip = null!;
    async Task Pin(string declaration, string commit = "abc")
    {
        tip = new(commit, "tree", "base", declaration);
        await ConfirmTip();
    }

    async Task ConfirmTip() => await Answer(await Take(CopiesService.Candidate), tip);

    async Task Inspect(string folder, bool clean = true)
    {
        var request = await Take("copies.inspect@1");
        Assert.Equal(folder, "/agent-home/copies/" + request.Message.Message.Subject);
        await Answer(request, new { clean, patch = "diff contents", reason = clean ? null : "changed index" });
    }

    async Task StartServices(string settings, bool both)
    {
        first.HandBackText = other.HandBackText = () => Pass;
        rig = await Rig.Open(settings, [new Repository("lib", "/work", "main", null)], null, both ? [builder, first, other] : [builder, first]).WaitAsync(until);
        await rig.Window.DeclareAndJoinAsync("board", ["task.*", "delivery.*"], false, until);
        await Copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 10, Lease, until: until);
        var work = await WorkService.OpenAsync(rig.Work, Lease, rig.Clock, StringComparer.Ordinal, until);
        var delivery = await DeliveryService.OpenAsync(rig.Delivery, Lease, rig.Clock, until);
        workLoop = work.RunAsync();
        deliveryLoop = delivery.RunAsync();
    }

    async Task<(string Folder, string Session)> Submit(string declaration, bool both = false, string settings = Settings)
    {
        builder.BeforeTurn = built.Task;
        await StartServices(settings, both);
        task = (await Ask("open", new { repository = "lib", workspace = "tools",
            title = "Repair", brief = "Keep the inputs", role = "maker" })).GetProperty("id").GetString()!;
        var claim = Ask("claim", new { task });
        var folder = await LeaseCopy(CopiesService.Take, "base");
        var maker = (await claim).GetProperty("holder").GetString()!;
        await rig.Ran(maker, 1).WaitAsync(until);
        built.SetResult();
        await Pin(declaration);
        return (folder, maker);
    }

    async Task<string> ReadProof(string commit = "abc", bool clean = true)
    {
        var folder = await LeaseCopy(CopiesService.Proof, commit);
        await Inspect(folder);
        await Inspect(folder, clean);
        await Return(folder);
        return folder;
    }

    async Task<(string Path, string Session)> HoldReader()
    {
        first.BeforeTurn = new TaskCompletionSource().Task;
        var path = await LeaseCopy(CopiesService.Proof, "abc");
        await Inspect(path);
        var request = (await rig.Until(m => m.Message.Kind == Requested &&
            SessionFact.Read(m.Message) is SessionFact.Requested { Role: "critic" }).WaitAsync(until))[^1];
        await rig.Ran(request.Message.Subject, 1).WaitAsync(until);
        first.BeforeTurn = null;
        return (path, request.Message.Subject);
    }

    async Task<JsonElement> Settled(string outcome)
    {
        if (outcome == "readyToLand") await ConfirmTip();
        var seen = await rig.Until(Rig.Written("delivery.finished@1", task)).WaitAsync(until);
        Assert.Equal(outcome, seen[^1].Message.Body);
        if (outcome == "readyToLand") await rig.Until(m => m.Message.Kind == "task.status@1" && m.Message.Body == outcome).WaitAsync(until);
        return await Ask("status", new { task });
    }

    // The builder's model is its family. "first" is the role's first cast and "other" its next; each one's model is its family.
    [Theory]
    [InlineData("observed", true, "observed", false, "second", false)]
    [InlineData("observed", false, "observed", false, "observed", true)]
    [InlineData(Builder, true, "second", false, "second", true)]
    [InlineData(Builder, false, Builder, true, Builder, true)]
    public async Task Readings_avoid_the_authors_maker_then_the_wide_readers_and_mark_each_fall_back(string firstFamily, bool both,
        string wideFamily, bool wideFallback, string closeFamily, bool closeFallback)
    {
        first = new("first", model: firstFamily);
        var maker = await Submit(Two, both);
        var wide = await ReadProof();
        var close = await ReadProof();
        var board = await Settled("readyToLand");
        var checks = board.GetProperty("requirements");
        Assert.Equal(["wide", "close"], checks.EnumerateArray().Select(r => r.GetProperty("check").GetProperty("scope").GetString()));
        var sessions = new HashSet<string> { maker.Session };
        foreach (var (i, start) in first.Starts.Concat(other.Starts).Index())
        {
            Assert.True(sessions.Add(start.Session));
            Assert.Equal(i == 0 ? wide : close, start.Folder);
            Assert.Equal(["hand_back"], start.Doors.Keys);
            // Its account names the request it judges by and ends with the commit it reads.
            var asked = (SessionFact.Requested)SessionFact.Read(rig.Record().Single(Rig.Written(Requested, start.Session)).Message);
            Assert.Equal<Source>([new("request", Person, task), new("result", "session:" + maker.Session, "abc")], asked.Sources);
            Assert.Equal(task, asked.Reads);
            var review = checks[i].GetProperty("review");
            Assert.Equal(start.Session, review.GetProperty("session").GetString());
            Assert.Equal(i == 0 ? wideFamily : closeFamily, review.GetProperty("model").GetString());
            Assert.Equal("high", review.GetProperty("effort").GetString());
            Assert.Equal(i == 0 ? wideFamily : closeFamily, review.GetProperty("family").GetString());
            Assert.Equal("pass", review.GetProperty("verdict").GetString());
            Assert.Equal(i == 0 ? wideFallback : closeFallback, review.GetProperty("fallback").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(review.GetProperty("patch").GetString()));
        }
        Assert.Equal(3, sessions.Count);
        Assert.NotEqual(wide, close);
        var turns = first.Turns.Concat(other.Turns).Select(t => t.Input.Text).ToList();
        Assert.Contains("wide", turns[0]);
        Assert.Contains("diff contents", turns[0]);
        Assert.Contains("close", turns[^1]);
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
        fixedWork.SetResult();
        await Pin(One, "def");
        first.HandBackText = () => Pass;
        await ReadProof("def");
        await ConfirmTip();
        await rig.Until(m => m.Message.Kind == "task.status@1" && m.Message.Body == "readyToLand").WaitAsync(until);
        Assert.Equal(2, first.Starts.Count);
        Assert.Equal("readyToLand", (await Ask("status", new { task })).GetProperty("delivery").GetString());
        recordsLoop = (await RecordService.OpenAsync(rig.Records, rig.Store, TaskHistory.Watched, TaskHistory.Project(), Lease, rig.Clock, until)).RunAsync();
        var checks = (await Ask("record", new { repository = "lib", task, kind = "requirements" })).GetProperty("entries");
        Assert.Equal(["def", "abc"], checks.EnumerateArray().Select(r => r.GetProperty("commit").GetString()).Distinct());
        var findings = (await Ask("record", new { repository = "lib", task, kind = "findings" })).GetProperty("entries");
        var earlier = Assert.Single(findings.EnumerateArray(), r => r.GetProperty("commit").GetString() == "abc"
            && r.TryGetProperty("checks", out _));
        var review = earlier.GetProperty("checks")[0].GetProperty("review");
        Assert.Equal("fix", review.GetProperty("verdict").GetString());
        Assert.Equal(first.Starts.First().Session, review.GetProperty("session").GetString());
    }

    [Fact]
    public async Task A_read_only_retrospective_must_read_its_source_before_a_separate_writer_proves_and_lands_the_proposal()
    {
        var settings = JsonNode.Parse(Settings)!;
        foreach (var (name, door) in Team.Doors.Where(p => p.Key is "status" or "note")
            .Append(new("record", Records.RecordService.Door)))
        {
            settings["doors"]![name] = JsonSerializer.SerializeToNode(new { door.Kind, @is = "tool", door.Input }, Wire);
            settings["defaults"]!["doors"]![name] = name == "record" ? "ask" : "allow";
        }
        await StartServices(settings.ToJsonString(), false);
        recordsLoop = (await RecordService.OpenAsync(rig.Records, rig.Store, TaskHistory.Watched, TaskHistory.Project(), Lease, rig.Clock, until)).RunAsync();
        rig.Files.CreateFolder(FilePath.Parse("/work"));
        rig.Processes.Register("ship", (_, _) => Task.FromResult(0));
        const string repository = "lib";
        var source = (await Ask("open", new { repository,
            role = "maker", title = "Repair", brief = "Replace a lock" })).GetProperty("id").GetString()!;
        await Ask("note", new { task = source, text = "Lesson {one}" });
        await Ask("status", new { task = source, status = "abandoned" });
        var query = new { repository, task = source };
        const string change = "Add the lock ordering rule to the handbook.";
        builder.HandBackText = () => change;
        builder.Tools = [("record", query), ("status", new { status = "working" }),
            ("record", new { repository, kind = "notes" }), ("status", new { status = "working" }),
            ("status", new { task = source }), ("record", query), ("status", new { status = "working" })];
        var proposal = await Ask("retrospective", new { repository, task = source, title = "Document locks", role = "editor" });
        var review = proposal.GetProperty("id").GetString()!;
        Assert.NotEqual(source, review);
        var reading = await LeaseCopy(CopiesService.Take, "base", detached: true);
        var denied = await rig.Asked().WaitAsync(until);
        Assert.DoesNotContain("Lesson", builder.Turns.Single().Input.Text);
        Assert.Contains("record", builder.Turns.Single().Input.Text);
        Assert.Contains(source, builder.Turns.Single().Input.Text);
        var reader = Assert.Single(builder.Starts);
        Assert.True(reader.ReadOnly);
        Assert.True(reader.Doors.Keys.ToHashSet().SetEquals(["hand_back", "record", "status"]));
        Assert.Equal(reading, reader.Folder);
        builder.Tools = [];
        await rig.Answer(denied, "refuse");
        var unrelated = await rig.Asked(denied.Message.Seq).WaitAsync(until);
        await rig.Answer(unrelated, "once");
        await rig.Answer(await rig.Asked(unrelated.Message.Seq).WaitAsync(until), "once");
        await Return(reading);
        var acts = rig.Record().Where(Rig.Written(ActOutcome, reader.Session))
            .Select(m => (SessionFact.ActEnded)SessionFact.Read(m.Message)).ToArray();
        Assert.Equal([ActEnd.Refused, ActEnd.Done, ActEnd.Done, ActEnd.Done, ActEnd.Refused,
            ActEnd.Done, ActEnd.Done, ActEnd.Done], acts.Select(a => a.End));
        var note = Assert.Single(JsonElement.Parse(acts[5].Result.Text).GetProperty("entries").EnumerateArray(),
            row => row.TryGetProperty("note", out _));
        Assert.Equal("Lesson {one}", note.GetProperty("note").GetProperty("text").GetString());
        var path = await LeaseCopy(CopiesService.Take, "base");
        var declaration = """{"checks":[{"name":"review","role":"critic"}],"delivery":{"autoLand":true,"land":"ship"}}""";
        await Pin(declaration);
        var writer = Assert.Single(builder.Starts, start => start.Session != reader.Session);
        Assert.False(writer.ReadOnly);
        Assert.NotEqual(reading, path);
        Assert.Equal(path, writer.Folder);
        Assert.Contains(change, builder.Turns.Last().Input.Text);
        var board = (await Ask("board", new { repository })).EnumerateArray().ToArray();
        var documents = Assert.Single(board, item => item.GetProperty("status").GetString() == "checking");
        task = documents.GetProperty("id").GetString()!;
        Assert.NotEqual(review, task);
        Assert.NotEqual(source, task);
        Assert.Equal("done", (await Ask("status", new { task = review })).GetProperty("status").GetString());
        Assert.Empty((await Ask("status", new { task = review })).GetProperty("requirements").EnumerateArray());
        await ReadProof();
        await Answer(await Take(CopiesService.Prepare), new LandResult("ready", "base", "abc", "tree", []));
        await Pin(declaration);
        await Answer(await Take(CopiesService.Landed), new LandResult("landed", "abc", "abc", "tree", []));
        await Return(path);
        await rig.Until(Rig.Written("task.returned@1", task)).WaitAsync(until);
        Assert.Equal("done", (await Ask("status", new { task })).GetProperty("status").GetString());
        var verdict = Assert.Single((await Ask("record", new { repository, task, kind = "verdicts" })).GetProperty("entries").EnumerateArray());
        Assert.Equal("observed", verdict.GetProperty("checks")[0].GetProperty("review").GetProperty("model").GetString());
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
    public async Task A_hand_back_ends_the_reading_without_a_provider_yield_or_a_stop_at_the_deadline()
    {
        first = new("first", breaks: Scripted.NoYield);
        var maker = await Submit(One.Replace("\"critic\"", "\"critic\",\"minutes\":1"));
        var reader = await HoldReader();
        var deadline = rig.Clock.Now.AddMinutes(1);
        rig.Clock.Now = deadline - Rig.Ending / 2;
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.BeforeDispose = closing.Task;
        try
        {
            first.Current.Report(new Report.ActProposed(new(1, 1, "read"), ActClass.Door, HandBackDoor, Pass));
            await rig.Until(Rig.Written(ActOutcome, reader.Session)).WaitAsync(until);
            await Ask("status", new { task });
            rig.Clock.Now = deadline;
        }
        finally { closing.SetResult(); }
        var end = (await rig.Until(m => m.Message.Subject == reader.Session && m.Message.Kind is Stop or RunClosed).WaitAsync(until))[^1];
        Assert.Equal(RunClosed, end.Message.Kind);
        await Inspect(reader.Path);
        await Return(reader.Path);
        await Settled("readyToLand");
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Stop && m.Message.Subject == reader.Session);
        var close = Assert.Single(rig.Record(), Rig.Written(Closed, reader.Session).Invoke);
        Assert.True(SessionFact.Read(close.Message) is SessionFact.Closed
            { Result: Pass, Reader: { Turn: 1, HandedBack: true, Provider: "first", Exit: 0 } });
    }

    [Fact]
    public async Task A_verdict_survives_the_failing_exit_of_the_run_the_runtime_closed_after_hand_back()
    {
        first = new("first", model: "observed", breaks: Scripted.FailsWhenClosed);
        await Submit(One);
        var reader = await HoldReader();
        first.Current.Report(new Report.ActProposed(new(1, 1, "read"), ActClass.Door, HandBackDoor, Pass));
        await Inspect(reader.Path);
        await Return(reader.Path);
        await Settled("readyToLand");
        var close = Assert.Single(rig.Record(), Rig.Written(Closed, reader.Session).Invoke);
        Assert.True(SessionFact.Read(close.Message) is SessionFact.Closed
            { Result: Pass, Reader: { HandedBack: true, Exit: 1, Interrupted: false, Unclean: false } });
    }

    [Fact]
    public async Task A_yield_with_a_person_interrupt_cannot_supply_the_verdict()
    {
        first = new("first", breaks: Scripted.Deaf);
        var maker = await Submit(One);
        var reader = await HoldReader();
        first.Interrupting = () =>
        {
            first.Current.Report(new Report.ActProposed(new(1, 1, "read"), ActClass.Door, HandBackDoor, Pass));
            return Task.CompletedTask;
        };
        await rig.Call(Interrupt, reader.Session).WaitAsync(until);
        var end = (await rig.Until(Rig.Written(TurnEnded, reader.Session)).WaitAsync(until))[^1];
        Assert.True(SessionFact.Read(end.Message) is SessionFact.TurnEnded { Reason: "yielded", InterruptedBy: InterruptSource.Person });
        await Inspect(reader.Path);
        await Return(reader.Path);
        await ReadProof();
        await Settled("readyToLand");
    }

    [Fact]
    public async Task A_settings_edit_between_submission_and_preparation_binds_the_attempt_even_after_restore()
    {
        var maker = await Submit(One);
        await rig.Window.DeclareAndJoinAsync("reload", [ConfigurationService.Changed], false, until);
        async Task<Stored> Reload(string settings, long after = 0)
        {
            await rig.Files.WriteWholeAsync(FilePath.Parse(Rig.Home) / Scope.Machine.File(grants: false), Encoding.UTF8.GetBytes(settings));
            return (await rig.Until(m => m.Seq > after && m.Message.Kind == ConfigurationService.Changed).WaitAsync(until))[^1];
        }
        var changed = await Reload(Settings.Replace("Read carefully.", "Check the new contract."));
        var reader = await HoldReader();
        await Reload(Settings, changed.Seq);
        first.Current.Report(new Report.ActProposed(new(1, 1, "read"), ActClass.Door, HandBackDoor, Pass));
        await Inspect(reader.Path);
        await Return(reader.Path);
        var review = (await Settled("readyToLand")).GetProperty("requirements")[0].GetProperty("review");
        Assert.Equal(Rig.Body(changed)["revision"]!.GetValue<string>(), review.GetProperty("revision").GetString());
    }

    [Fact]
    public async Task A_clean_retry_cannot_erase_the_interrupted_turn_or_unclean_exit_of_the_first_run()
    {
        await Submit(One);
        var reader = await HoldReader();
        first.Current.Report(new Report.RunEnded("died", 1));
        await rig.Advance(rig.Backoff).WaitAsync(until);
        var close = (await rig.Until(Rig.Written(Closed, reader.Session)).WaitAsync(until))[^1];
        Assert.True(SessionFact.Read(close.Message) is SessionFact.Closed
            { Result: Pass, Reader: { Run: 2, HandedBack: true, Exit: 0, Interrupted: true, Unclean: true } });
        await Inspect(reader.Path);
        await Return(reader.Path);
        await ReadProof();
        await Settled("readyToLand");
    }

    [Fact]
    public async Task A_pass_without_a_confirmed_reader_exit_cannot_settle_the_task()
    {
        first = new("first", breaks: Scripted.NoExit);
        await Submit(One);
        for (var i = 0; i < 4; i++) await ReadProof();
        var check = (await Settled("blocked")).GetProperty("requirements")[0];
        Assert.Equal("notRun", check.GetProperty("state").GetString());
        Assert.Contains("exit", check.GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lost_reader_start_is_owed_until_a_stop(bool stop)
    {
        var maker = await Submit(One);
        var folder = await LeaseCopy(CopiesService.Proof, "abc");
        rig.Store.FailOnce(Start, new Rig.Recorded.Busy());
        await Inspect(folder);
        await rig.Until(Rig.Written("task.readRetry@1", task)).WaitAsync(until);
        if (stop)
        {
            await Ask("stop", new { task });
            await Return(folder);
            await Settled("stopped");
            Assert.Empty(first.Starts);
            return;
        }
        var due = rig.Clock.Now.AddMilliseconds(100);
        await rig.Clock.UntilWaiting(due, until);
        rig.Clock.Now = due;
        await Inspect(folder);
        await Return(folder);
        await Settled("readyToLand");
        Assert.Single(first.Starts);
    }

    [Fact]
    public async Task Replacing_Work_while_the_reader_is_closing_keeps_one_start_and_the_observed_turn()
    {
        var maker = await Submit(One);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.BeforeDispose = closing.Task;
        var path = await LeaseCopy(CopiesService.Proof, "abc");
        await Inspect(path);
        await first.Closing.Task.WaitAsync(until);
        await rig.Work.DisposeAsync();
        await workLoop.WaitAsync(until);
        var replacement = rig.Attach(rig.Work.Consumer);
        var work = await WorkService.OpenAsync(replacement, Lease, rig.Clock, StringComparer.Ordinal, until);
        workLoop = work.RunAsync();
        try
        {
            closing.SetResult();
            await Inspect(path);
            await Return(path);
            await Settled("readyToLand");
            Assert.Single(first.Starts);
        }
        finally
        {
            closing.TrySetResult();
            await replacement.DisposeAsync();
            await workLoop.WaitAsync(Patience.Token);
        }
    }

    [Fact]
    public async Task A_vacant_role_has_one_deadline_and_a_single_final_notice()
    {
        await Submit(One.Replace("\"critic\"", "\"critic\",\"minutes\":1"), settings: Settings.Replace("first", "absent"));
        var folder = await LeaseCopy(CopiesService.Proof, "abc");
        await Inspect(folder);
        await rig.Until(m => m.Message.Kind == Requested &&
            SessionFact.Read(m.Message) is SessionFact.Requested { Role: "critic" }).WaitAsync(until);
        var due = rig.Clock.Now.AddMinutes(1);
        await rig.Clock.UntilWaiting(due, until);
        rig.Clock.Now = due;
        await Inspect(folder);
        await Return(folder);
        var blocked = await Settled("blocked");
        Assert.Contains("deadline", Assert.Single(blocked.GetProperty("notes").EnumerateArray()).GetProperty("text").GetString());
        Assert.Empty(first.Starts);
    }

    [Fact]
    public async Task Stop_reaches_the_reader_and_waits_for_its_exit_before_returning_the_proof()
    {
        await Submit(One);
        var reader = await HoldReader();
        await Ask("stop", new { task });
        await first.Interrupted.WaitAsync(until);
        await Return(reader.Path);
        var board = await Settled("stopped");
        Assert.Equal("ready", board.GetProperty("status").GetString());
        Assert.Equal("notRun", board.GetProperty("requirements")[0].GetProperty("state").GetString());
    }
}
