using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Kernel.Tests;
using Daoris.Records;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

public sealed partial class BoardTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly Record store = new();
    readonly CancellationToken until = Patience.Token;
    Microkernel bus = null!;
    Handle copies = null!, runtime = null!, window = null!, work = null!, delivery = null!;
    Handle records = null!;
    Handle map = null!, config = null!;
    Task serving = null!, reading = Task.CompletedTask;
    static readonly JsonSerializerOptions Wire = JsonSerializerOptions.Web;
    const string Brief = "Preserve {words}\n原文";

    sealed class Record : CommitStore
    {
        sealed class Busy : Exception;
        internal bool RollBackTake;
        internal bool FaultReturn;
        internal long? LateReply;
        internal readonly TaskCompletionSource<string> FirstSettlement = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
            foreach (var row in changes.Messages)
                if (row.Message.Kind is "task.status@1" or "task.released@1" or "task.returned@1")
                    FirstSettlement.TrySetResult(row.Message.Subject);
            if (changes.Decisions.Any(d => d.Outcome == "late")) LateReply = changes.Messages.First().Message.Re;
        }
    }

    public async Task InitializeAsync()
    {
        var charter = Wiring.Core.Charter;
        bus = Microkernel.Open(store, clock, charter with
        {
            Rules = charter.Rules.Add(new(0, Effect.Allow, new("act.*", [])))
                .Add(new(0, Effect.Deny, new(Act("record"), [new("consumer.session", Op.Eq, Value.Of("blocked"))])))
                .Add(new(0, Effect.Deny, new(Say, [new("msg.subject", Op.Eq, Value.Of("quiet"))])))
                .Add(new(0, Effect.Deny, new(CopiesService.Return, [new("msg.subject", Op.Eq, Value.Of("paused")),
                    new("now", Op.Gt, Value.Of(clock.Now.ToUnixTimeMilliseconds()))])) { Expires = clock.Now + FakeClock.Retry * 2 }),
        }, FakeClock.Retry, FakeClock.Lease);
        var members = Wiring.Core.Attach(bus);
        window = members[Services.Window];
        runtime = members[Services.Runtime];
        copies = members[CopiesService.Member.Name];
        delivery = members["delivery"];
        records = members["records"];
        map = members["map"];
        config = members["config"];
        await delivery.DeclareAndJoinAsync("delivery", ["delivery.prove@1"], 1, FakeClock.Lease, until: until);
        await copies.DeclareAndJoinAsync("copies", CopiesService.Member.Served, 1, FakeClock.Lease, until: until);
        await runtime.DeclareAndJoinAsync("runtime", [Start, Say, Stop], int.MaxValue, FakeClock.Lease, until: until);
        await Register("lib", "other", "elsewhere");
        await StartWork(members["work"]);
    }

    // The person's registrations, as configuration tells them: each repository at /work, its main line "line".
    async Task Register(params string[] names) => await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
        { Body = JsonSerializer.Serialize(new { repositories = names.Select(n => new Repository(n, "/work", "line", null)) }, Wire) });

    async Task StartWork(Handle handle)
    {
        work = handle;
        serving = (await WorkService.OpenAsync(work, FakeClock.Lease, clock, StringComparer.Ordinal, until)).RunAsync();
    }

    async Task Detach()
    {
        await work.DisposeAsync();
        await serving.WaitAsync(until);
    }

    async Task Close()
    {
        await bus.DisposeAsync().AsTask().WaitAsync(until);
        await Task.WhenAll(serving, reading).WaitAsync(until);
    }

    async Task StartRecords() =>
        reading = (await RecordService.OpenAsync(records, store, TaskHistory.Watched, TaskHistory.Project(), FakeClock.Lease, clock, until)).RunAsync();

    public async Task DisposeAsync()
    {
        await Close();
        store.Dispose();
    }

    async Task<JsonElement> Ask(string name, object args, string? key = null, Handle? from = null, bool refused = false, string? seat = null, KeptFile? file = null)
    {
        if (name != "record") Assert.Contains(name, Team.Doors.Keys);
        var attrs = Attrs.None.With("from", "forged");
        if (file is not null) attrs = attrs.With(FilesAttr, KeptFile.Write([file])!);
        var answer = await (from ?? window).CallAsync(new(Act(name), "caller")
        {
            Request = true, Key = key, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(args),
            Attrs = seat is null ? attrs : attrs.With("seat", seat),
        }).WaitAsync(until);
        var reply = Assert.IsType<Stored>(answer.Reply).Message;
        if (refused)
        {
            Assert.NotEqual(Done, reply.Kind);
            Assert.False(string.IsNullOrWhiteSpace(reply.Text));
            return JsonSerializer.SerializeToElement(reply.Text);
        }
        Assert.True(reply.Kind == Done, reply.Text);
        return JsonElement.Parse(reply.Text!);
    }

    async Task<string> Open(string title = "Repair", string repository = "lib", string? key = null, string? seat = null) =>
        (await Ask("open", new { repository, title, brief = Brief, role = "maker" }, key, seat: seat))
            .GetProperty("id").GetString()!;

    [Fact]
    public async Task Open_takes_the_folder_and_main_line_from_the_registration_and_refuses_what_differs_or_is_not_registered()
    {
        var task = await Open();
        var opened = await Ask("status", new { task });
        Assert.Equal(("/work", "line"), (opened.GetProperty("folder").GetString(), opened.GetProperty("branch").GetString()));
        await Ask("open", new { repository = "lib", folder = "/work", branch = "line", title = "Same", brief = Brief, role = "maker" });
        var wrongFolder = await Refusal(new { repository = "lib", folder = "/elsewhere", branch = "line" });
        Assert.Contains("lib", wrongFolder);
        Assert.Contains("/work", wrongFolder);
        Assert.Contains("/work", await Refusal(new { repository = "lib", folder = "/WORK", branch = "line" }));
        var wrongBranch = await Refusal(new { repository = "lib", branch = "next" });
        Assert.Contains("lib", wrongBranch);
        Assert.Contains("line", wrongBranch);
        var unknown = await Refusal(new { repository = "garden" });
        Assert.Contains("garden", unknown);
        Assert.Contains("register", unknown, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, (await Ask("board", new { repository = "lib" })).GetArrayLength());
    }

    [Fact]
    public async Task A_registration_the_person_changes_moves_the_next_open_and_takes_nothing_from_a_task_already_open()
    {
        var first = await Open();
        await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
            { Body = JsonSerializer.Serialize(new { repositories = new[] { new Repository("lib", "/moved", "trunk", null) } }, Wire) });
        var second = await Open("Later");
        Assert.Equal("/work", (await Ask("status", new { task = first })).GetProperty("folder").GetString());
        var later = await Ask("status", new { task = second });
        Assert.Equal(("/moved", "trunk"), (later.GetProperty("folder").GetString(), later.GetProperty("branch").GetString()));
    }

    [Fact]
    public async Task A_workspace_left_out_of_open_is_the_registrations_and_one_given_is_kept()
    {
        await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
            { Body = JsonSerializer.Serialize(new { repositories = new[] { new Repository("lib", "/work", "line", "garden") } }, Wire) });
        var left = await Ask("open", new { repository = "lib", title = "Left", brief = Brief, role = "maker" });
        var given = await Ask("open", new { repository = "lib", workspace = "other", title = "Given", brief = Brief, role = "maker" });
        Assert.Equal("garden", (await Ask("status", new { task = left.GetProperty("id").GetString() })).GetProperty("workspace").GetString());
        Assert.Equal("other", (await Ask("status", new { task = given.GetProperty("id").GetString() })).GetProperty("workspace").GetString());
    }

    async Task<string> Refusal(object fields)
    {
        var args = JsonSerializer.SerializeToNode(fields)!.AsObject();
        args["title"] = "Refused";
        args["brief"] = Brief;
        args["role"] = "maker";
        var answer = await window.CallAsync(new(Act("open"), "caller")
            { Request = true, Deadline = clock.Now + FakeClock.Lease, Body = args.ToJsonString() }).WaitAsync(until);
        var reply = Assert.IsType<Stored>(answer.Reply).Message;
        Assert.NotEqual(Done, reply.Kind);
        return reply.Text!;
    }

    [Fact]
    public async Task The_checked_doors_reject_missing_or_forged_fields_and_empty_words()
    {
        foreach (var (name, declaration) in Team.Doors)
        {
            Assert.Contains(Act(name), Team.Member.Served);
            Assert.False(string.IsNullOrWhiteSpace(declaration.Description));
            // A writer can omit the task, a colleague taking it on can omit the recipient. Work knows which one asked.
            if (name == "reassign")
            {
                var door = RunDoor.Of(name, declaration);
                door.ReadInput(JsonElement.Parse("""{"role":"writer"}"""));
                door.ReadInput(JsonElement.Parse("""{"task":"12"}"""));
                Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse("""{"task":""}""")));
                await Ask(name, new { }, refused: true);
            }
            else if (name is not ("status" or "wait" or "board")) Assert.Throws<JsonException>(() => RunDoor.Of(name, declaration).ReadInput(JsonElement.Parse("{}")));
        }
        RunDoor.Of("open", Team.Doors["open"]).ReadInput(JsonElement.Parse("""{"repository":"lib","title":"t","brief":"b","role":"r"}"""));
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

    // Note 53. Only the window service's request names a seat, and only one of the two.
    [Fact]
    public async Task A_note_keeps_the_window_s_seat_and_no_other_sender_or_value_claims_one()
    {
        var task = await Open();
        await Ask("note", new { task, text = "steward" }, seat: "console");
        await Ask("note", new { task, text = "elsewhere" }, seat: "phone");
        await using (var agent = await Agent("12"))
            await Ask("note", new { task, text = "agent" }, from: agent, seat: "desktop");
        var notes = (await Ask("status", new { task })).GetProperty("notes").EnumerateArray().Select(n =>
            (n.GetProperty("text").GetString(), n.TryGetProperty("seat", out var seat) ? seat.GetString() : null));
        Assert.Equal([("agent", null), ("elsewhere", null), ("steward", "console")], notes);
    }

    async Task<Handle> Agent(string id, string repository = "lib")
    {
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("writer", Attrs.None.With("session", id)
            .With("place", Value.List([Scope.Repository(repository).Name]))));
        return bus.Attach(child.Made!.Value);
    }

    [Theory]
    [InlineData("board")]
    [InlineData("status")]
    [InlineData("record")]
    [InlineData("retrospective")]
    [InlineData("interval")]
    [InlineData("checkout")]
    public async Task Repository_doors_refuse_another_board_before_answering_or_staffing(string door)
    {
        const string repository = "lib", title = "Review", role = "editor";
        var task = await Open();
        await Ask("status", new { task, status = "abandoned" });
        await using var agent = await Agent("visitor", door == "checkout" ? repository : "elsewhere");
        if (door == "record") await StartRecords();
        object query = door switch
        {
            "board" or "record" => new { repository },
            "status" => new { task },
            "retrospective" => new { repository, task, role, title },
            _ => new { repository, role, title, folder = door == "checkout" ? "/work/foreign" : "/work",
                branch = "line", from = clock.Now.AddDays(-1), until = clock.Now },
        };
        await Ask(door is "interval" or "checkout" ? "retrospective" : door, query, from: agent, refused: true);
        Assert.Single((await Ask("board", new { repository })).EnumerateArray());
    }

    [Theory]
    [InlineData("record")]
    [InlineData("board")]
    [InlineData("status")]
    public async Task A_reused_key_cannot_return_evidence_across_places(string door)
    {
        var task = await Open();
        object input = door == "status" ? new { task } : new { repository = "lib" };
        if (door == "record") await StartRecords();
        await using (var first = await Agent("owner"))
            await Ask(door, input, "evidence", first);
        await Close();
        await InitializeAsync();
        await using var peer = await Agent("peer");
        await Ask(door, input, "evidence", peer);
        await using var visitor = await Agent("visitor", "elsewhere");
        var answer = await visitor.CallAsync(new(Act(door), "caller")
        {
            Request = true, Key = "evidence", Deadline = clock.Now + FakeClock.Lease,
            Body = """{"repository":"elsewhere"}""",
        }).WaitAsync(until);
        Assert.Equal(Kinds.Refused, answer.Word);
        Assert.Null(answer.Reply);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_record_cursor_keeps_the_first_boundary_and_fold_across_pages(bool oneTask)
    {
        var task = await Open();
        await StartRecords();
        var query = new Dictionary<string, object> { ["repository"] = "lib", ["kind"] = "notes", ["limit"] = 2 };
        if (oneTask) query["task"] = task;
        foreach (var text in new[] { "a", "b", "c" }) await Ask("note", new { task, text });
        var first = await Ask("record", query);
        static IEnumerable<string?> Notes(JsonElement page) => page.GetProperty("entries").EnumerateArray()
            .Select(r => r.GetProperty("note").GetProperty("text").GetString());
        Assert.Equal(["c", "b"], Notes(first));
        await Ask("note", new { task, text = "too late" });
        if (oneTask) await Ask("record", new { repository = "lib" }); // Another question takes up the late note first.
        query["cursor"] = first.GetProperty("cursor").GetString()!;
        var last = await Ask("record", query);
        Assert.Equal(["a"], Notes(last));
        Assert.False(last.TryGetProperty("cursor", out _));
        query["cursor"] = first.GetProperty("start").GetString()!;
        Assert.Equal(first.ToString(), (await Ask("record", query)).ToString());
        query["cursor"] = "bad";
        await Ask("record", query, refused: true);
    }

    [Fact]
    public async Task Withdrawing_during_a_record_fold_frees_the_only_take_without_a_late_reply()
    {
        var task = await Open();
        await Ask("note", new { task, text = Brief });
        using var resume = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var project = TaskHistory.Project();
        TaskHistory? Held(Stored fact)
        {
            if (started.TrySetResult()) resume.Wait(until);
            return project(fact);
        }
        reading = (await RecordService.OpenAsync(records, store, Board.Watched, Held, FakeClock.Lease, clock, until)).RunAsync();
        try
        {
            using var cancel = new CancellationTokenSource();
            var pending = window.CallAsync(new(Act("record"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease,
                Body = """{"repository":"lib"}""" }, cancel: cancel.Token);
            await started.Task.WaitAsync(until);
            cancel.Cancel();
            var ended = await pending.WaitAsync(until);
            Assert.Equal(Kinds.Ended, ended.Word);
            resume.Set();
            await Ask("record", new { repository = "lib" }).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotEqual(ended.Seq, store.LateReply);
        }
        finally { resume.Set(); }
    }

    [Fact]
    public async Task Record_reads_admitted_facts_newest_first_after_restart_with_a_half_open_interval_and_the_sessions_place()
    {
        var task = await Open();
        var other = await Open(repository: "elsewhere");
        await Ask("note", new { task, text = "before" });
        clock.Now += FakeClock.Retry;
        var from = clock.Now;
        await Ask("note", new { task = other, text = "outside" });
        await using (var author = await Agent("12"))
            await Ask("note", new { task, text = Brief }, from: author);
        await Ask("note", new { task, text = "second" });
        clock.Now += FakeClock.Retry;
        var end = clock.Now;
        await Ask("note", new { task, text = "after" });
        var holder = await Staff(task, "used", brief: Brief + Of("before") + Of("second") + Of("after") + Of(Brief, "session:12"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Pass(task);
        await Returned("used");
        await Unheld(task, "done");
        await Close();
        await InitializeAsync();
        await StartRecords();
        await using var agent = await Agent("reader");
        const string repository = "lib";
        var query = new { repository, from, until = end, kind = "notes" };
        var facts = (await Ask("record", query, from: agent)).GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(["second", Brief], facts.Select(f => f.GetProperty("note").GetProperty("text").GetString()));
        Assert.Equal("session:12", facts[1].GetProperty("note").GetProperty("author").GetString());
        Assert.Equal(from, facts[1].GetProperty("at").GetDateTimeOffset());
        Assert.True(facts[0].GetProperty("seq").GetInt64() > facts[1].GetProperty("seq").GetInt64());
        var proof = Assert.Single((await Ask("record", new { repository, task, kind = "landings" })).GetProperty("entries").EnumerateArray());
        Assert.Equal("witness", proof.GetProperty("landing").GetProperty("head").GetString());
        Assert.Empty((await Ask("record", new { repository, task = other })).GetProperty("entries").EnumerateArray());
        await Ask("record", new { repository = "elsewhere" }, from: agent, refused: true);
        foreach (var input in new object[] { new { repository, from = end, until = from }, new { repository, kind = "reply" },
            new { repository, from = "yesterday" }, new { repository, author = "person" }, new { repository, limit = 0 },
            new { repository, limit = 65 } })
            await Ask("record", input, refused: true);
        await using var blocked = await Agent("blocked");
        var denial = await blocked.CallAsync(new(Act("record"), "caller") { Request = true, Deadline = end + FakeClock.Lease,
            Body = JsonSerializer.Serialize(query) }).WaitAsync(until);
        Assert.Null(denial.Reply);
        Assert.Equal(Kinds.Refused, denial.Word);
    }

    static string Id(JsonElement task) => task.GetProperty("id").GetString()!;

    static string Of(string text, string by = Person) => $"\n\n[{by}]\n{text}";

    // What a child on its parent's line starts from: the request it serves, closed off, then its own words under whoever wrote them.
    static string Serving(string parent, string words, string by = Person, string request = Brief, string asked = Person) =>
        $"[Task {parent}, which this task is part of]\n[{asked}]\n{request}\n[End of task {parent}]{Of(words, by)}";

    [Fact]
    public async Task Project_search_finds_a_reference_that_only_the_review_mentions()
    {
        await StartRecords();
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        var check = new { name = "reading", role = "reader", minutes = 1 };
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = proof.Re,
            Body = JsonSerializer.Serialize(new { commit = "abc", tree = "tree", head = "tip", checks = new[] { check } }) });
        var review = new Delivery.Review("12", "p", "m", null, "other", false, "abc", "patch", "pass", "北馆标记 JR-471", null);
        await delivery.SendAdmittedAsync(new("delivery.check@1", task) { Re = proof.Re,
            Body = JsonSerializer.Serialize(new { commit = "abc", tree = "tree", check, state = "passed", review }, Wire) });
        var page = await Ask("record", new { repository = "lib", kind = "findings", about = "jr-471" });
        var match = Assert.Single(page.GetProperty("entries").EnumerateArray());
        Assert.Equal(task, match.GetProperty("task").GetString());
    }

    [Fact]
    public async Task Splitting_an_agents_project_does_not_turn_its_brief_into_the_persons_words()
    {
        await using var lead = await Agent("lead");
        var task = Id(await Ask("open", new { repository = "lib", title = "Repair", brief = "Guess", role = "maker" }, from: lead));
        var child = Id((await Ask("split", new { task, children = Parts }, seat: "desktop"))[1]);
        await OnLine("line", "a", "b");
        await using var writer = await Agent("b");
        var guess = await Ask("learn", new { task = child, audience = "project", text = "Guess", why = "Inherited" }, from: writer);
        var sum = await Ask("learn", new { task = child, audience = "project", text = "Sum", why = "Requested" }, from: writer);
        Assert.Equal((false, true), (guess.GetProperty("personSaid").GetBoolean(), sum.GetProperty("personSaid").GetBoolean()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_check_between_a_redirect_and_its_commit_leaves_only_the_recorded_preview_current(bool subtree)
    {
        await RegisterSite();
        var task = await Open();
        var child = Id((await Ask("split", new { task, children = new[] { Site } }))[0]);
        await SiteBuilder("page", "b1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b1", Built).ToMessage());
        var proof = await Accept(child);
        var check = new { name = "unit", run = "verify", minutes = 1 };
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", child) { Re = proof.Re,
            Body = JsonSerializer.Serialize(new { commit = "abc", tree = "tree", head = "tip", checks = new[] { check }, tries = 3 }) });
        var request = new Message(Act("redirect"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease,
            Body = JsonSerializer.Serialize(new { task, subtree, text = "Keep the check" }) };
        using var unit = window.BeginUnit();
        var steer = unit.Call(request);
        var index = unit.Send(new("delivery.check@1", child) { Re = proof.Re,
            Body = JsonSerializer.Serialize(new { commit = "abc", tree = "tree", check, state = "passed" }) }, delivery);
        var sent = await unit.CommitAsync().WaitAsync(until);
        Assert.Equal(Done, (await steer.Answer.WaitAsync(until)).Reply!.Message.Kind);
        var live = await Ask("status", new { task = child });
        var replay = new Board();
        foreach (var row in store.Broadcasts(0, long.MaxValue).Where(r => Board.Watched.Contains(r.Kind)))
            TaskHistory.Apply(replay, store.Get(row.Seq)!);
        Assert.Equal("passed", live.GetProperty("requirements")[0].GetProperty("state").GetString());
        Assert.Equal(replay[child].Notes.Count, live.GetProperty("notes").GetArrayLength());
        Assert.True(replay[task].Version > sent[index].Seq);
        async Task<string> Redirect(long version) => (await window.CallAsync(request with
            { Attrs = Attrs.None.With("tree", version.ToString(System.Globalization.CultureInfo.InvariantCulture)) }).WaitAsync(until)).Reply!.Message.Kind;
        Assert.Equal(Refused, await Redirect(sent[index].Seq));
        Assert.Equal(Done, await Redirect(replay[task].Version));
    }

    async Task StartHelper(string parent, string child, string lease, string role = "maker")
    {
        // The child's request also answers the act in the parent's record.
        await Intends(parent, "help", JsonSerializer.Serialize(new { brief = "help" }), HelperDoor);
        await runtime.SendAdmittedAsync(new SessionFact.Requested(child, role, new(), $"/agent-home/copies/{lease}", "help", null,
            new(parent, ActOf("help"))).ToMessage());
    }

    [Fact]
    public async Task A_helper_delays_only_its_own_writer_in_a_subtree_resume()
    {
        var task = await Open();
        var parts = await Ask("split", new { task, children = Parts });
        var child = Id(parts[1]);
        await OnLine("line", "a", "b");
        await StartHelper("b", "helper", "b");
        await Ask("pause", new { task, subtree = true });
        foreach (var session in (string[])["a", "b"])
        {
            await Command(Stop, session);
            await runtime.SendAdmittedAsync(new SessionFact.Closed(session).ToMessage());
        }
        var resumed = await Ask("resume", new { task, subtree = true });
        Assert.Equal([task, Id(parts[0])], resumed.EnumerateArray().Select(Id));
        // Stopped, it goes back to its lead once nobody is left in its checkout.
        await Ask("stop", new { task = child });
        Assert.Equal(Value.Of("settling"), (await Claim(child)).Reply!.Message.Attrs["work"]);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("helper").ToMessage());
        await Returned("b");
        Assert.Equal("abandoned", await Status(child));
    }

    [Fact]
    public async Task A_split_combines_existing_waits_with_sibling_order_and_refuses_an_indirect_cycle_atomically()
    {
        var task = await Open();
        var other = await Open();
        var dependency = await Open();
        await Ask("wait", new { task = other, tasks = new[] { task } });
        object Split(string after) => new
        {
            task, ordered = true, children = new[] { Parts[0], new { title = "two", role = "test", brief = "read", tasks = new[] { after } } },
        };
        await Ask("split", Split(other), refused: true);
        Assert.Empty((await Ask("status", new { task })).GetProperty("children").EnumerateArray());
        var children = await Ask("split", Split(dependency));
        Assert.Equal([Id(children[0]), dependency], children[1].GetProperty("waitingFor").EnumerateArray().Select(t => t.GetString()));
        await Ask("status", new { task = dependency, status = "abandoned" });
        // What it was to start with will not come, so it comes back unstarted. The one before it works on.
        Assert.Equal(("abandoned", "staffing"), (await Status(Id(children[1])), await Status(Id(children[0]))));
    }

    [Fact]
    public async Task A_child_cannot_wait_on_its_own_ancestor()
    {
        var task = await Open();
        var child = Id((await Ask("split", new { task, children = Parts }))[0]);
        await Ask("wait", new { task = child, tasks = new[] { task } }, refused: true);
        Assert.Empty((await Ask("status", new { task = child })).GetProperty("waitingFor").EnumerateArray());
    }

    [Fact]
    public async Task Pause_holds_the_tree_across_restart_and_resume_restarts_only_previous_writers_with_distinct_claims()
    {
        var (task, holder) = await Staffed("used");
        var line = $"daoris/{branches.Single()}";
        var idle = Id((await Ask("split", new { task, ordered = true, children = Parts }))[1]);
        await OnLine(line, "sibling");
        await Ask("pause", new { task, subtree = true });
        await Command(Stop, holder);
        await Command(Stop, "sibling");
        await runtime.SendAdmittedAsync(new SessionFact.Became("sibling", SessionState.Stopped).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Became(holder, SessionState.Stopped).ToMessage());
        await Unheld(task, "waiting");
        await Restart();
        await Ask("claim", new { task = idle }, refused: true);
        await Ask("redirect", new { task, text = "more" });
        await Ask("resume", new { task, subtree = true });
        var root = await StartIn("used", Brief + Of("more"), later: true);
        await Answer(runtime, root, new(Started, "fresh"));
        var resumed = await Take(runtime, Start);
        Assert.NotEqual(root.Message.Message.Re, resumed.Message.Message.Re);
        await OnLine(resumed, "sibling", "other");
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task = idle })));
        Assert.Equal("fresh", (await Ask("status", new { task })).GetProperty("holder").GetString());
    }

    [Fact]
    public async Task The_inherited_checks_are_read_from_the_selected_line_with_delivery_scope_expansion()
    {
        Assert.Contains("requirements", Team.Doors.Keys);
        var reading = Ask("requirements", new { repository = "lib", folder = "/work", branch = "next" });
        var source = await Take(copies, CopiesService.Candidate);
        Assert.Equal("next", JsonElement.Parse(source.Message.Message.Body).GetProperty("line").GetString());
        await Answer(copies, source, new(CopiesService.Done, source.Message.Message.Subject)
        {
            Body = JsonSerializer.Serialize(new CandidateSource("tip", "tree", "tip",
                """{"checks":[{"name":"review","role":"reader","readings":["wide","close"]}]}"""), Wire),
        });
        var checks = (await reading).GetProperty("checks");
        Assert.Equal(["wide", "close"], checks.EnumerateArray().Select(c => c.GetProperty("scope").GetString()));
    }
    static readonly object[] Parts = [
        new { title = "First", brief = "  Count\n原样", role = "counter" },
        new { title = "Second", brief = "Sum", role = "maker" },
    ];

    async Task<Message> Command(string kind, string session)
    {
        var read = await Take(runtime, kind);
        var request = read.Message.Message;
        Assert.Equal(session, request.Subject);
        Assert.Equal("service:work", Services.From(read.Sender!));
        Assert.NotNull(request.Key);
        await Answer(runtime, read, new(kind == Say ? Queued : CarriedOut, session));
        return request;
    }

    // However long Work leaves a call that failed lately, it is tried again within this span.
    async Task Retry()
    {
        await clock.UntilWaitingWithin(FakeClock.Retry, until);
        clock.Now += FakeClock.Retry;
    }

    [Fact]
    public async Task A_part_that_ends_unanswered_is_told_to_its_lead_once_across_restarts()
    {
        var (task, holder) = await Staffed("parent");
        var parts = await Ask("split", new { task, children = Parts });
        var (first, last) = (Id(parts[0]), Id(parts[1]));
        await Ask("stop", new { task = first });
        var told = (await Command(Say, holder)).Body;
        Assert.Contains($"Task {first}", told);
        Assert.Equal(last, Assert.Single((await Ask("status", new { task })).GetProperty("waitingFor").EnumerateArray()).GetString());
        await Close();
        await InitializeAsync();
        await Ask("stop", new { task = last });
        Assert.Contains($"Task {last}", (await Command(Say, holder)).Body);
        await Close();
        await InitializeAsync();
        var working = await Ask("status", new { task });
        Assert.Equal(("working", holder), Held(working));
        Assert.Empty(working.GetProperty("waitingFor").EnumerateArray());
        Assert.Equal(2, Sent(Say));
    }

    [Fact]
    public async Task A_holder_cannot_replace_abandonment_and_what_it_handed_out_ends_with_it()
    {
        var (task, holder) = await Staffed("root");
        await using var writer = await Agent(holder);
        var parts = await Ask("split", new { task, children = Parts });
        await Ask("status", new { status = "abandoned" }, from: writer);
        await Ask("status", new { status = "working" }, from: writer, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Returned("root");
        await Unheld(task, "abandoned");
        foreach (var part in parts.EnumerateArray()) await Becomes(Id(part), "abandoned");
        Assert.Equal(1, Starts());
    }

    [Fact]
    public async Task An_untaken_wake_survives_timeout_and_a_runtime_refusal_without_repeating_the_board_wake()
    {
        var (task, holder) = await Staffed("parent");
        var dependency = await Open();
        await Ask("wait", new { task, tasks = new[] { dependency } });
        await window.DeclareAndJoinAsync("offers", [Say], fromStart: true, until);
        await Ask("status", new { task = dependency, status = "abandoned" });
        var missed = (await Take(window, Say)).Message.Message;
        clock.Now = missed.Deadline!.Value;
        var notes = (await Ask("status", new { task })).GetProperty("notes");
        Assert.Contains(holder, Assert.Single(notes.EnumerateArray(), n => n.GetProperty("action").GetString() is null).GetProperty("text").GetString());
        await Retry();
        var again = await Take(runtime, Say);
        Assert.NotEqual(missed.Key, again.Message.Message.Key);
        await Answer(runtime, again, new(Refused, holder) { Text = "busy" });
        await Retry();
        var delivered = await Command(Say, holder);
        Assert.Equal(missed.Body, delivered.Body);
        Assert.Contains(dependency, delivered.Body);
        Assert.Equal(1, Sent("task.offered@1"));
    }

    [Fact]
    public async Task An_unanswered_wake_rejoins_its_original_call_and_retries_a_refusal_after_reattach()
    {
        var (task, holder) = await Staffed("root");
        var other = await Open();
        await Ask("wait", new { task, tasks = new[] { other } });
        await Ask("status", new { task = other, status = "abandoned" });
        var wake = await Take(runtime, Say);
        await Restart();
        await Ask("redirect", new { task, text = Brief });
        Assert.Equal(Brief, (await Command(Say, holder)).Body);
        await Answer(runtime, wake, new(Refused, holder) { Text = "busy" });
        await Retry();
        Assert.Equal(wake.Message.Message.Body, (await Command(Say, holder)).Body);
    }

    [Fact]
    public async Task A_stop_cancels_an_outstanding_redirect_and_is_itself_retried_across_restart()
    {
        var (task, holder) = await Staffed("root");
        await Ask("redirect", new { task, text = Brief });
        var offer = await Take(runtime, Say);
        await Ask("stop", new { task });
        var stop = await Take(runtime, Stop);
        Assert.True(offer.Ended.IsCancellationRequested);
        await Answer(runtime, stop, new(Refused, holder) { Text = "try again" });
        await Ask("status", new { task });
        await Restart();
        await Command(Stop, holder);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == Say);
    }

    [Fact]
    public async Task A_stop_cancels_the_wake_even_if_the_wait_settles_while_Runtime_is_stopping()
    {
        var (task, holder) = await Staffed("root");
        var other = await Open();
        await Ask("wait", new { task, tasks = new[] { other } });
        await Ask("stop", new { task });
        await Command(Stop, holder);
        await Ask("status", new { task = other, status = "abandoned" });
        await runtime.SendAdmittedAsync(new SessionFact.Became(holder, SessionState.Stopped).ToMessage());
        await Unheld(task, "ready");
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == Say);
    }

    [Fact]
    public async Task An_untaken_start_retries_in_the_same_copy_and_delivers_new_directions()
    {
        var task = await Open();
        var pinned = await Ask("learn", new { task, audience = "project", text = "As assigned", why = "First" }, seat: "desktop");
        await window.DeclareAndJoinAsync("starts", [Start], fromStart: true, until);
        var claim = Claim(task);
        await HandOff(await Take(copies, CopiesService.Take), "one");
        var missed = (await Take(window, Start)).Message.Message;
        await Ask("learn", new { task, audience = "project", text = "For the next job", why = "Revised", replaces = Id(pinned) }, seat: "desktop");
        await Ask("redirect", new { task, text = "first change" });
        clock.Now = missed.Deadline!.Value;
        var retry = Retry();
        Assert.Same(retry, await Task.WhenAny(retry, claim));
        await retry;
        var start = await StartIn("one", Brief + "\n\n[person]\nfirst change");
        Assert.NotEqual(missed.Key, start.Message.Message.Key);
        Assert.Equal("As assigned", Assert.Single(Lessons(start)).Text);
        await Ask("redirect", new { task, text = "new direction" });
        await Answer(runtime, start, new(Started, "writer"));
        Assert.Equal(Done, (await claim).Reply?.Message.Kind);
        Assert.Equal("new direction", (await Command(Say, "writer")).Body);
    }

    // A first session that wrote notes of its own, then failed: the task is ready again, with Work's own note of the failure.
    async Task<string> Failed(string task, params string[] notes)
    {
        var holder = await Staff(task, "one");
        await using (var writer = await Agent(holder))
            foreach (var text in notes) await Ask("note", new { task, text }, from: writer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, null, "failed").ToMessage());
        await Unheld(task, "ready");
        return holder;
    }

    // What a colleague that does not hold the task leaves on it.
    async Task Left(string task, string text)
    {
        await using var colleague = await Agent("12");
        await Ask("note", new { task, text }, from: colleague);
    }

    // The head of the next start, which carries notes, whatever their text.
    async Task<string> Later(string task)
    {
        await Staff(task, "one", reuse: true, later: true);
        var start = store.Broadcasts(0, long.MaxValue).Last(r => r.Kind == Start);
        return store.Get(start.Seq)!.Message.Body.Split("\n\nDependency coverage: ")[0];
    }

    [Fact]
    public async Task A_later_start_carries_each_note_with_its_author_oldest_first()
    {
        var task = await Open();
        var first = await Failed(task, "while it worked");
        await Left(task, "for the next holder");
        var head = await Later(task);
        var seen = new[] { $"[session:{first}]\nwhile it worked", "[service:work]\n", "[session:12]\nfor the next holder" }
            .Select(n => head.IndexOf(n, StringComparison.Ordinal)).ToArray();
        Assert.All(seen, i => Assert.True(i > Brief.Length));
        Assert.Equal(seen.Order(), seen);
    }

    // A first writer is as new to the task as any later one. How Work staffed the task is not something a colleague left for it.
    [Fact]
    public async Task A_first_start_carries_what_a_colleague_left_and_nothing_of_how_Work_staffed_it()
    {
        var task = await Open();
        await Left(task, "The parser moved last week.");
        var claim = Claim(task);
        await HandOff(await Take(copies, CopiesService.Take), "one");
        await Answer(runtime, await Take(runtime, Start), new(Refused, task) { Text = "busy" });
        await Retry();
        await Answer(runtime, await StartIn("one", Brief + Of("The parser moved last week.", "session:12")), new(Started, "w1"));
        Assert.Equal(Done, (await claim).Reply?.Message.Kind);
    }

    [Fact]
    public async Task Notes_on_a_later_start_are_bounded_keeping_the_newest_and_the_brief()
    {
        var task = await Open();
        await Failed(task, new string('o', 60_000));
        await Left(task, "newest");
        var head = await Later(task);
        Assert.StartsWith(Brief, head);
        Assert.EndsWith(Of("newest", "session:12"), head);
        Assert.DoesNotContain(new string('o', 20_000), head);
        Assert.Contains("[1 earlier note left out]", head);
        Assert.DoesNotContain("[cut: the note goes on]", head);
        Assert.True(head.Length < 20_000, head.Length.ToString());
    }

    [Fact]
    public async Task One_note_larger_than_the_bound_is_cut_with_a_mark_after_its_author()
    {
        var task = await Open();
        await Failed(task);
        await Left(task, new string('o', 60_000));
        var head = await Later(task);
        var notes = head[head.IndexOf("\n\n[session:12]\noooo", StringComparison.Ordinal)..];
        Assert.EndsWith("[cut: the note goes on]", notes);
        Assert.True(notes.Length <= 8000, notes.Length.ToString());
    }

    [Fact]
    public async Task The_cut_never_splits_a_surrogate_pair()
    {
        var task = await Open();
        await Failed(task);
        // The author line is 15 characters and the mark 24, so the cut falls at 7976 and the pair starts at 7975.
        await Left(task, new string('o', 7960) + "\U0001F600" + new string('o', 60_000));
        var head = await Later(task);
        var notes = head[head.IndexOf("\n\n[session:12]\noooo", StringComparison.Ordinal)..];
        Assert.EndsWith("o\n[cut: the note goes on]", notes);
        Assert.DoesNotContain("\U0001F600", notes);
        Assert.DoesNotContain(notes, c => char.IsSurrogate(c));
        Assert.True(notes.Length <= 8000, notes.Length.ToString());
    }

    [Fact]
    public async Task An_old_redirection_survives_a_later_start_after_more_than_the_bound_of_newer_notes()
    {
        var task = await Open();
        // The redirection comes while the writer holds the task and is read there: on a ready task, or unread, it would start a writer itself.
        var holder = await Staff(task, "one");
        await Ask("redirect", new { task, text = "old direction" });
        await Told(holder);
        await Left(task, new string('o', 30_000));
        await Left(task, "newest");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, null, "failed").ToMessage());
        await Unheld(task, "ready");
        var head = await Later(task);
        Assert.StartsWith(Brief + Of("old direction"), head);
        Assert.Contains(Of("newest", "session:12"), head);
        Assert.DoesNotContain(new string('o', 20_000), head);
        Assert.Equal(1, head.Split("old direction").Length - 1);
    }

    [Fact]
    public async Task A_later_start_says_how_many_older_notes_it_leaves_out()
    {
        var task = await Open();
        await Failed(task, Enumerable.Range(0, 3).Select(i => new string((char)('a' + i), 5000)).ToArray());
        var head = await Later(task);
        Assert.Contains("\n\n[2 earlier notes left out]", head);
        Assert.DoesNotContain(new string('a', 100), head);
        Assert.Contains(new string('c', 5000), head);
    }

    [Fact]
    public async Task A_fix_start_keeps_its_findings_whole_beyond_the_bound()
    {
        var task = await Open();
        await Failed(task, new string('n', 9000));
        var id = await Staff(task, "one", reuse: true, later: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        var proof = await Accept(task);
        await Detach();
        var findings = new string('f', 12_000) + " end";
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "fix", Text = findings });
        await StartWork(bus.Attach(work.Consumer));
        var body = (await Take(runtime, Start)).Message.Message.Body;
        Assert.Contains(Of(findings, "service:delivery"), body);
        // What the first session left follows within the bound: why it failed, and its long note only counted.
        Assert.Matches(@" end\n\n\[1 earlier note left out\]\n\n\[service:work\]\n", body);
    }

    [Fact]
    public async Task A_part_on_its_leads_line_is_given_the_request_it_serves_then_its_own_words_and_never_the_leads_notes()
    {
        var (task, holder) = await Staffed("parent");
        await using var writer = await Agent(holder);
        await Ask("note", new { task, text = "secret for the next holder" }, from: writer);
        await Ask("split", new { children = Parts[1..] }, "parts", writer);
        var brief = Assert.Single(await OnLine($"daoris/{branches.Single()}", "child"));
        Assert.StartsWith(Serving(task, "Sum", $"session:{holder}") + "\n\n", brief);
        Assert.DoesNotContain("secret for the next holder", brief);
    }

    // Registers lib and client, and a mapped edge between them on the surface key "secretword", which only a brief
    // naming that word selects.
    async Task LibSharesASurfaceWithClient()
    {
        var repository = new Repository("lib", "/work", "line", null);
        var repositories = new[] { repository, new Repository("client", "/work/client", "main", null) };
        await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
            { Body = JsonSerializer.Serialize(new { repositories }, Wire) });
        var snapshot = new { repository, coverage = new { repo = "lib", commit = "tip", failure = (string?)null },
            declaration = new { kinds = Array.Empty<string>() }, files = Array.Empty<object>() };
        await map.SendAdmittedAsync(new("map.scanned@1", "map") { Body = JsonSerializer.Serialize(new[] { snapshot }, Wire) });
        await map.SendAdmittedAsync(new("map.corrected@1", "client") { Body = JsonSerializer.Serialize(new
        {
            act = "add", edge = new { consumer = "client", provider = "lib", surface = new { kind = "schema", key = "secretword" } },
            reason = "shared contract", by = "person",
        }) });
    }

    // Project work keeps the person's change all the way to its check: the reviewer reads what the writer was asked.
    [Fact]
    public async Task A_project_redirect_reaches_the_submission_the_checks_read()
    {
        var task = await Open();
        await Ask("redirect", new { task, text = "only the second paragraph" }, seat: "desktop");
        const string Changed = Brief + "\n\n[person]\nonly the second paragraph";
        var holder = await Staff(task, "used", brief: Changed);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var submission = JsonElement.Parse((await Accept(task)).Body);
        Assert.Equal(Changed, submission.GetProperty("brief").GetString());
    }

    // A change while Delivery checks the old request ends that check: its late verdict cannot make the old result
    // ready to land, and the writer starts again in the same checkout with the change.
    [Fact]
    public async Task A_project_redirect_while_delivery_checks_cancels_the_old_check_and_restarts_the_writer()
    {
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await Ask("redirect", new { task, text = "only the second paragraph" }, seat: "desktop");
        // Delivery's watch reads the cancellation; the record holds it for the old claim.
        Assert.Contains(store.Broadcasts(0, long.MaxValue), m => m.Kind == Daoris.Delivery.DeliveryProtocol.Cancelled);
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "readyToLand" });
        var again = await StartIn("used", Brief + "\n\n[person]\nonly the second paragraph", later: true);
        var restarted = await Ask("status", new { task });
        Assert.Equal("staffing", restarted.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, restarted.GetProperty("delivery").ValueKind);
        Assert.NotEqual(proof.Re, again.Message.Message.Re);
    }

    // The request decides what the work may touch, and the person's note is part of it. An agent's note is not.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_note_naming_another_repository_widens_the_affected_repositories_only_as_the_persons_words(bool person)
    {
        await LibSharesASurfaceWithClient();
        var (task, holder) = await Staffed("used");
        await using var writer = await Agent(holder);
        await Ask("note", new { task, text = "this also changes secretword" }, from: person ? null : writer);
        if (person) Assert.Equal("this also changes secretword", await Told(holder));
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var submission = JsonElement.Parse((await Accept(task)).Body);
        Assert.Equal(person ? ["lib", "client"] : ["lib"], submission.GetProperty("affected").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task A_note_naming_another_repository_does_not_widen_the_affected_repositories_a_later_start_names()
    {
        await LibSharesASurfaceWithClient();
        var task = await Open();
        await Failed(task, "this also changes secretword");
        await Staff(task, "one", reuse: true, later: true);
        var start = store.Broadcasts(0, long.MaxValue).Last(r => r.Kind == Start);
        var body = store.Get(start.Seq)!.Message.Body;
        Assert.Contains("this also changes secretword", body);
        Assert.Contains("Affected repositories: lib\n", body);
    }

    [Fact]
    public async Task A_held_start_cannot_block_another_redirect_or_a_stop_of_the_whole_tree()
    {
        var (task, parent) = await Staffed("root");
        var line = $"daoris/{branches.Single()}";
        var part = Id((await Ask("split", new { task, children = Parts[..1] }))[0]);
        await HandOff(await Take(copies, CopiesService.Take), "unused", line);
        var start = await Take(runtime, Start);
        await Ask("redirect", new { task, text = Brief });
        Assert.StartsWith(Brief, (await Command(Say, parent)).Body);
        await Ask("stop", new { task, subtree = true });
        await Command(Stop, parent);
        Assert.True(start.Ended.IsCancellationRequested);
        await Returned("unused");
        await Unheld(part, "abandoned");
    }

    [Fact]
    public async Task Ordered_children_follow_one_another_with_what_the_one_before_left_and_wake_the_writer_after_the_last()
    {
        var (task, holder) = await Staffed("parent");
        var line = $"daoris/{branches.Single()}";
        await using var writer = await Agent(holder);
        var split = new { children = Parts, ordered = true };
        var children = await Ask("split", split, "parts", writer);
        var (first, second) = (Id(children[0]), Id(children[1]));
        Assert.All(children.EnumerateArray(), child => Assert.Equal(task, child.GetProperty("parent").GetString()));
        await Ask("claim", new { task = second }, refused: true);
        await Ask("wait", new { task = first, tasks = new[] { second } }, refused: true);
        var waiting = await Ask("status", new { }, from: writer);
        Assert.Equal([first, second], waiting.GetProperty("waitingFor").EnumerateArray().Select(t => t.GetString()));
        await OnLine(line, "a");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("a", "计数已改。").ToMessage());
        var back = await Take(copies, CopiesService.Return);
        Assert.Equal("waiting", await Status(second));
        await AcceptReturn(back, "a");
        await Restart();
        Assert.Equal(first, Id((await Ask("split", split, "parts", writer))[0]));
        // The next has its colleague's answer and the branch that keeps those commits; the writer is not started to pass them on.
        var next = Assert.Single(await OnLine(line, "b"));
        foreach (var said in (string[])["计数已改。", $"daoris/{branches.ElementAt(1)}"]) Assert.Contains(said, next);
        Assert.Equal(0, Sent(Say));
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b", "求和已改。").ToMessage());
        await Returned("b");
        var told = (await Command(Say, holder)).Body;
        foreach (var said in (string[])[first, "计数已改。", second, "求和已改。"]) Assert.Contains(said, told);
        Assert.Equal([task, first, second], (await Ask("board", new { repository = "lib" })).EnumerateArray().Select(Id));
        Assert.Equal(("working", holder), Held(await Ask("status", new { }, from: writer)));
    }

    [Fact]
    public async Task A_denied_wake_message_cannot_undo_settlement_or_leave_the_holder_waiting()
    {
        var task = await Open();
        var dependency = await Open();
        await Staff(task, "one", session: "quiet");
        await Ask("wait", new { task, tasks = new[] { dependency } });
        await Ask("status", new { task = dependency, status = "abandoned" });
        var awake = await Ask("status", new { task });
        Assert.Equal("working", awake.GetProperty("status").GetString());
        var note = Assert.Single(awake.GetProperty("notes").EnumerateArray(), n => n.GetProperty("action").GetString() is null);
        Assert.Equal("service:work", note.GetProperty("author").GetString());
        Assert.Contains("quiet", note.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Named_waits_survive_claim_release_and_kernel_restart_and_refuse_cycles_and_other_boards()
    {
        var task = await Open();
        var other = await Open();
        var holder = await Staff(task, "writer");
        foreach (var tasks in new[] { new[] { task }, new[] { other, await Open(repository: "elsewhere") }, new[] { "missing" }, Array.Empty<string>() })
            await Ask("wait", new { task, tasks }, refused: true);
        await Ask("wait", new { task, tasks = new[] { other } });
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Unheld(task, "waiting");
        await Close();
        await InitializeAsync();
        await Ask("wait", new { task = other, tasks = new[] { task } }, refused: true);
        await Ask("claim", new { task }, refused: true);
        await Ask("status", new { task = other, status = "abandoned" });
        // Its writer stopped only to wait, so the next one starts by itself.
        Assert.Contains($"Task {other}", (await StartIn("writer", later: true)).Message.Message.Body);
    }

    [Fact]
    public async Task Steering_reaches_only_the_selected_tree_including_helpers_and_later_starts()
    {
        var (task, root) = await Staffed("root");
        var children = await Ask("split", new { task, children = Parts });
        var (first, second) = (Id(children[0]), Id(children[1]));
        await OnLine($"daoris/{branches.Single()}", "a", "child");
        await using var writer = await Agent("child");
        var leaf = Id((await Ask("split", new { children = Parts[..1] }, from: writer))[0]);
        await StartHelper("child", "helper", "child");
        const string text = "  Keep {this}\n别改 ";
        await Ask("redirect", new { task, text }, from: writer, refused: true);
        await Ask("redirect", new { task, text });
        Assert.StartsWith(text, (await Command(Say, root)).Body);
        var steer = new { task = second, text, subtree = true };
        await Ask("redirect", steer, "steer");
        await Ask("redirect", steer, "steer");
        var told = await Carried(2);
        Assert.Equal(["child", "helper"], told.Select(m => m.Subject).Order());
        Assert.All(told, m => Assert.StartsWith(text, m.Body));
        Assert.Empty((await Ask("status", new { task = first })).GetProperty("notes").EnumerateArray());
        var note = Assert.Single((await Ask("status", new { task = leaf })).GetProperty("notes").EnumerateArray());
        Assert.Equal(("person", text), (note.GetProperty("author").GetString(), note.GetProperty("text").GetString()));
        // The leaf's own writer had not started yet: its start brings the change.
        await HandOff(await Take(copies, CopiesService.Take), "leaf", $"daoris/{branches.ElementAt(2)}");
        var start = await Take(runtime, Start);
        Assert.Contains(text, start.Message.Message.Body);
        await Ask("stop", new { task, subtree = true });
        Assert.True(start.Ended.IsCancellationRequested);
        // Runtime ends a writer's helpers with it.
        Assert.Equal([(Stop, "a"), (Stop, "child"), (Stop, root)], (await Carried(3)).Select(m => (m.Kind, m.Subject)).Order());
        await runtime.SendAdmittedAsync(new SessionFact.Became(root, SessionState.Stopped).ToMessage());
        await Becomes(task, "ready");
    }

    [Fact]
    public async Task A_lead_steers_the_parts_it_handed_out_and_a_part_cannot_steer_its_sibling()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        var ids = await HandedOut(task, lead);
        await using var d1 = await Plain("d1");
        await Ask("pause", new { task = ids[1] }, from: d1, refused: true);
        const string text = "只问雨天场";
        await Ask("redirect", new { task = ids[0], text }, from: lead);
        Assert.Equal(text, (await Command(Say, "d1")).Body);
        var rain = new { task, children = new[] { new { title = "新安排", brief = text, role = "events", workspace = "camp" } } };
        await Ask("split", rain, from: lead, refused: true);
        var note = (await Ask("status", new { task = ids[0] })).GetProperty("notes")[0];
        Assert.Equal(("session:lead", "redirect"), (note.GetProperty("author").GetString(), note.GetProperty("action").GetString()));
        await Ask("stop", new { task = ids[1] }, from: lead);
        await Command(Stop, "d2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", "已分派。").ToMessage());
        await PartBack("d2");

        // The original turn handed back after Work sent the change but before a turn read it.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("d1", "晴天去鹭岛。").ToMessage());
        var changed = await Begin(await Take(runtime, Start), "rain", room: "d1");
        Assert.Contains(text, changed);
        await PartBack("rain", "雨天去石洞。", room: "d1");
        var final = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("雨天去石洞", final);
        Assert.Contains(text + " — session:lead", final);
        Assert.DoesNotContain("鹭岛", final);
        await using var next = await Lead("lead2", Events);
        await Ask("split", rain, from: next, refused: true);
        await Ask("split", new { task, children = new[] { Delegations[0] } }, from: next);
    }

    [Fact]
    public async Task A_retrospective_needs_one_finished_task_or_one_bounded_span_on_its_board()
    {
        var task = await Open();
        const string repository = "lib", title = "Review", role = "editor", folder = "/work", branch = "line";
        var from = clock.Now;
        var end = from.AddMinutes(1);
        await Ask("retrospective", new { repository, title, role, task }, refused: true);
        await Ask("status", new { task, status = "abandoned" });
        foreach (var input in new object[]
        {
            new { repository = "other", title, role, task },
            new { repository, title, role, task, from, until = end },
            new { repository, title, role, folder, branch, from },
            new { repository, title, role, folder, branch, from, until = from },
            new { repository, title, role, folder, branch, from = "2026-01-01T00:00", until = end },
        }) await Ask("retrospective", input, refused: true);
        Assert.Single((await Ask("board", new { repository })).EnumerateArray());
    }

    [Fact]
    public async Task A_retrospectives_helper_stays_read_only_on_the_source_after_the_holder_closes()
    {
        var task = Id(await Ask("open", new { repository = "lib", title = "Write", brief = Brief, role = "editor" }));
        await Ask("learn", new { task, audience = "project", text = "Keep dates", why = "Requested" }, seat: "desktop");
        await Ask("learn", new { task, audience = "role", text = "Draft twice", why = "Practice" }, seat: "desktop");
        await Ask("status", new { task, status = "abandoned" });
        var opened = await Ask("retrospective", new { repository = "lib", task, title = "Review", role = "editor" });
        var brief = opened.GetProperty("brief").GetString()!;
        await HandOff(await Take(copies, CopiesService.Take), "review");
        var start = await StartIn("review", brief, "editor");
        Assert.Equal("Keep dates", Assert.Single(Lessons(start)).Text);
        const string folder = "/agent-home/copies/review";
        await runtime.SendAdmittedAsync(new SessionFact.Requested("writer", "editor", new(), folder, brief, null)
            { Lease = "review" }.ToMessage());
        await Answer(runtime, start, new(Started, "writer") { Attrs = Attrs.None.With("session", "writer") });
        await StartHelper("writer", "child", "review", "editor");
        await using var helper = await Agent("child");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("writer").ToMessage());
        await Unheld(Id(opened), "ready");
        Assert.Contains("record", (await Ask("status", new { task = Id(opened) })).GetProperty("notes")[0].GetProperty("text").GetString());
        await Ask("note", new { task, text = "changed" }, from: helper, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("child").ToMessage());
    }

    [Fact]
    public async Task A_span_starts_once_retries_without_a_waiting_caller_and_stop_cancels_the_start()
    {
        var span = new { repository = "lib", title = "Week", role = "editor", folder = "/work", branch = "line",
            from = clock.Now.AddDays(-7), until = clock.Now };
        var opened = await Ask("retrospective", span, "week");
        var task = Id(opened);
        var take = await Take(copies, CopiesService.Take);
        Assert.Equal(task, Id(await Ask("retrospective", span, "week")));
        await Answer(copies, take, new("copies.refused@1", task));
        await Retry();
        await HandOff(await Take(copies, CopiesService.Take), "week");
        var start = await StartIn("week", opened.GetProperty("brief").GetString()!, "editor");
        Assert.Equal(Value.Of("true"), start.Message.Message.Attrs["readOnly"]);
        var source = opened.GetProperty("retrospective");
        RunDoor.Of("record", Records.RecordService.Door).ReadInput(source);
        Assert.Equal(span.from, source.GetProperty("from").GetDateTimeOffset());
        Assert.Equal(span.until, source.GetProperty("until").GetDateTimeOffset());
        await Ask("stop", new { task });
        Assert.True(start.Ended.IsCancellationRequested);
        await Returned("week");
        await Unheld(task, "ready");
        await Close();
        await InitializeAsync();
        Assert.Equal(task, Id(Assert.Single((await Ask("board", new { span.repository })).EnumerateArray())));
        await Unheld(task, "ready");
    }

    [Fact]
    public async Task A_stop_withdraws_an_unanswered_checkout_and_releases_the_reservation()
    {
        var task = await Open();
        var claim = Ask("claim", new { task }, refused: true);
        var take = await Take(copies, CopiesService.Take);
        await Ask("stop", new { task });
        Assert.True(take.Ended.IsCancellationRequested);
        await claim;
        await Unheld(task, "ready");
    }

    [Fact]
    public async Task Stop_during_a_take_prevents_a_late_start_and_returns_only_the_unused_copy()
    {
        var task = await Open();
        var claim = Ask("claim", new { task }, refused: true);
        var take = await Take(copies, CopiesService.Take);
        // Admit stop first, but make the committed checkout readable in the very same batch.
        using var unit = window.BeginUnit();
        unit.Send(new(Act("stop"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease,
            Body = JsonSerializer.Serialize(new { task }) });
        unit.Acknowledge(take.Receipt, HandOffReply(take, "unused"), copies);
        Assert.All(await unit.CommitAsync().WaitAsync(until), s => Assert.Equal(Verdict.Admitted, s.Verdict));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(until);
        var unexpected = runtime.ReadAsync(cancel.Token);
        Assert.Same(claim, await Task.WhenAny(claim, unexpected));
        cancel.Cancel();
        Assert.Null(await unexpected);
        await claim;
        await Returned("unused");
        await Unheld(task, "ready");
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == Start);
    }

    [Fact]
    public async Task Split_validates_every_child_before_publishing_any_and_requires_the_session_to_hold_the_parent()
    {
        var task = await Open();
        await using var stranger = await Agent("unrelated");
        await Ask("split", new { task, children = Parts }, from: stranger, refused: true);
        foreach (var bad in new object[] { new { title = "x", role = "a", brief = " " }, new { title = "x", brief = "x" },
            new { title = "x", role = "a", brief = "x", folder = "/work/other" } })
            await Ask("split", new { task, children = new[] { Parts[0], bad } }, refused: true);
        Assert.Single((await Ask("board", new { repository = "lib" })).EnumerateArray());
    }

    [Fact]
    public async Task The_writer_can_find_its_task_from_the_brief_alone_but_cannot_finish_a_replacement_claim()
    {
        var (task, id) = await Staffed("one");
        await using var first = await Agent(id);
        Assert.Equal(task, (await Ask("status", new { }, from: first)).GetProperty("id").GetString());
        await Ask("note", new { text = "progress" }, from: first);
        await runtime.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());
        await Unheld(task, "ready");
        var replacement = await Staff(task, "one", reuse: true, later: true);
        await Ask("status", new { task, status = "working" }, from: first, refused: true);
        await using var second = await Agent(replacement);
        var working = await Ask("status", new { status = "working" }, from: second);
        var notes = working.GetProperty("notes");
        Assert.Equal(("service:work", $"session:{id}"), (notes[0].GetProperty("author").GetString(), notes[1].GetProperty("author").GetString()));
    }

    [Fact]
    public async Task A_writers_hand_back_alone_submits_its_branch()
    {
        var (task, id) = await Staffed("one");
        await using var writer = await Agent(id);
        await Ask("status", new { status = "done" }, from: writer, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, "Added average.").ToMessage());
        await Unheld(task, "checking");
        await Pass(task);
        await Returned("one");
        await Unheld(task, "done");
    }

    [Fact]
    public async Task A_plain_request_keeps_the_reason_the_agent_could_not_start()
    {
        var task = await Leading("w1");
        const string why = "no provider is cast for it";
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: why).ToMessage());
        await Unheld(task, "ready");
        var note = (await Ask("status", new { task })).GetProperty("notes")[0].GetProperty("text").GetString();
        Assert.Contains(why, note);
        Assert.DoesNotContain("checkout", note);
    }

    [Fact]
    public async Task A_writer_that_ended_without_hand_back_leaves_the_reason_on_the_task()
    {
        var (task, id) = await Staffed("one");
        await runtime.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());
        await Unheld(task, "ready");
        var note = (await Ask("status", new { task })).GetProperty("notes")[0];
        Assert.Equal("service:work", note.GetProperty("author").GetString());
        Assert.Contains("hand_back", note.GetProperty("text").GetString());
        Assert.Equal("ready", note.GetProperty("action").GetString());
    }

    [Fact]
    public async Task A_note_admitted_during_the_claim_keeps_its_task_and_author_when_Work_replays_the_close_first()
    {
        var (task, id) = await Staffed("one");
        await using var writer = await Agent(id);
        await Detach();
        var input = new { text = Brief };
        await writer.SendAdmittedAsync(new(Act("note"), "caller")
        {
            Request = true, Key = "last", Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(input),
        }).WaitAsync(until);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        await Pass(task);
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
        var taskToStop = await Open();
        var claim = Ask("claim", new { task = taskToStop }, refused: true);
        var waiting = await Take(copies, CopiesService.Take);
        await runtime.SendAdmittedAsync(new SessionFact.Became(stopped, SessionState.Stopped).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed(closed, null, "failed").ToMessage());
        foreach (var task in new[] { first, second })
            Assert.Equal(task, (await Take(window, "task.released@1")).Message.Message.Subject);
        await Answer(copies, waiting, new("copies.refused@1", "busy") { Text = "budget" });
        await Ask("stop", new { task = taskToStop });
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
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        await Pass(task);
        var back = await Take(copies, CopiesService.Return);
        clock.Now += FakeClock.Retry;
        if (fault) store.FaultReturn = true;
        await Answer(copies, back, new("copies.refused@1", lease) { Text = "lost" });
        var waiting = clock.UntilWaiting(clock.Now + TimeSpan.FromMilliseconds(100), until);
        Assert.Same(waiting, await Task.WhenAny(serving, waiting).WaitAsync(until));
        // Reach the send while the gate still denies it (or the store faults).
        clock.Now += TimeSpan.FromMilliseconds(100);
        await Unheld(task, "returning");
        await Retry();
        await Returned(lease);
        await Unheld(task, "done");
    }

    [Fact]
    public async Task A_return_answered_offline_is_folded_once_even_after_a_new_kernel()
    {
        var (task, holder) = await Staffed("one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Pass(task);
        var back = await Take(copies, CopiesService.Return);
        await Detach();
        await AcceptReturn(back, "one");
        await Close();
        await InitializeAsync();
        await Unheld(task, "done");
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Return);
    }

    [Fact]
    public async Task A_return_interrupted_by_shutdown_is_still_owed_after_replay_without_a_holder()
    {
        var (task, id) = await Staffed("one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        await Pass(task);
        var waiting = await Take(copies, CopiesService.Return);
        await Detach();
        await Answer(copies, waiting, new("copies.refused@1", "one") { Text = "lost" });
        await StartWork(bus.Attach(work.Consumer));
        await Retry();
        var again = await Take(copies, CopiesService.Return);
        await Answer(copies, again, new("copies.refused@1", "one") { Text = "lost again" });
        await Unheld(task, "returning");
        clock.Now += FakeClock.Retry;
        await Returned("one");
        await Unheld(task, "done");
    }

    [Fact]
    public async Task An_unreadable_checkout_answer_cannot_poison_the_board_or_start_a_writer()
    {
        var task = await Open();
        var claim = Ask("claim", new { task }, refused: true);
        var take = await Take(copies, CopiesService.Take);
        await Answer(copies, take, new("copies.done@1", take.Message.Message.Subject) { Body = "{" });
        var again = Retry();
        Assert.Same(again, await Task.WhenAny(serving, again));
        await again;
        var next = await Take(copies, CopiesService.Take);
        Assert.NotEqual(take.Message.Message.Key, next.Message.Message.Key);
        await Ask("stop", new { task });
        await claim;
        await Close();
        await InitializeAsync();
        await Unheld(task, "ready");
    }

    [Fact]
    public async Task A_rolled_back_claim_renewal_fails_the_reader_without_retrying()
    {
        var claim = Claim(await Open());
        await Take(copies, CopiesService.Take);
        var due = clock.Now + FakeClock.Lease / 2;
        await clock.UntilWaiting(due, until);
        var failure = await store.RollBackBatchAsync(window, () => clock.Now = due, until);
        var retry = clock.UntilWaiting(clock.Now.AddMilliseconds(100), until);
        Assert.Same(serving, await Task.WhenAny(serving, retry).WaitAsync(until));
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => serving));
        serving = Task.CompletedTask;
        await work.DisposeAsync();
        Assert.Equal(Kinds.Interrupted, (await claim).Word);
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
        var back = await Take(copies, CopiesService.Return);
        await Unheld(task, "returning");
        await AcceptReturn(back, "unused");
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
        await runtime.SendAdmittedAsync(new SessionFact.Closed("writer", null, "failed").ToMessage());
        await Unheld(task, "ready");
        await Close();
        await InitializeAsync();
        await Staff(task, "one", reuse: true, later: true);
    }

    // The person's start rides the open as the window's attribute, never as a door field an agent's tool could fill.
    Task<Answer> OpenStarting(object args, string? key = null, Handle? from = null) => (from ?? window).CallAsync(new(Act("open"), "caller")
    {
        Request = true, Key = key, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(args),
        Attrs = Attrs.None.With("start", "true"),
    }).WaitAsync(until);

    [Fact]
    public async Task A_project_request_the_person_starts_is_staffed_by_its_builder_once_while_registering_or_an_agent_s_start_only_registers()
    {
        await using (var agent = await Agent("12"))
        {
            var forged = Assert.IsType<Stored>((await OpenStarting(new { repository = "lib", brief = Brief }, from: agent)).Reply).Message;
            Assert.True(forged.Kind == Done, forged.Text);
            var only = JsonElement.Parse(forged.Text!).GetProperty("id").GetString()!;
            Assert.Equal("builder", (await Ask("status", new { task = only })).GetProperty("role").GetString());
            await Unheld(only, "ready");
        }
        var registered = Id(await Ask("open", new { repository = "lib", brief = Brief }));
        Assert.Equal("builder", (await Ask("status", new { task = registered })).GetProperty("role").GetString());
        await Unheld(registered, "ready");
        var reply = Assert.IsType<Stored>((await OpenStarting(new { repository = "lib", brief = Brief }, "go")).Reply).Message;
        Assert.True(reply.Kind == Done, reply.Text);
        var task = JsonElement.Parse(reply.Text!).GetProperty("id").GetString()!;
        var start = await OfferCopy("one", "builder");
        var again = Assert.IsType<Stored>((await OpenStarting(new { repository = "lib", brief = Brief }, "go")).Reply).Message;
        Assert.Equal(task, JsonElement.Parse(again.Text!).GetProperty("id").GetString());
        await Answer(runtime, start, new(Started, "writer") { Attrs = Attrs.None.With("session", "writer") });
        Assert.Equal("writer", (await Ask("status", new { task })).GetProperty("holder").GetString());
        await Unheld(registered, "ready");
        var named = Assert.IsType<Stored>((await OpenStarting(new { repository = "lib", brief = Brief, role = "maker" })).Reply).Message;
        Assert.True(named.Kind == Done, named.Text);
        await OfferCopy("two");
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
    async Task<Read> OfferCopy(string lease, string role = "maker")
    {
        await HandOff(await Take(copies, CopiesService.Take), lease);
        return await StartIn(lease, role: role);
    }

    Task HandOff(Read take, string lease, string branch = "line") => Answer(copies, take, HandOffReply(take, lease, branch));

    Message HandOffReply(Read take, string lease, string branch = "line")
    {
        var request = JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!;
        Assert.Equal(("/work", branch), (request.Repository, request.Branch));
        Assert.True(branches.Add(request.Task), "A returned branch still exists");
        var copy = new CopyLease(lease, "/work", request.Task, $"/agent-home/copies/{lease}", request.Detached ? null : $"daoris/{request.Task}", branch, "tip");
        return new("copies.done@1", request.Task) { Body = JsonSerializer.Serialize(copy, Wire) };
    }

    async Task<Read> StartIn(string lease, string brief = Brief, string role = "maker", bool later = false)
    {
        var start = await Take(runtime, Start);
        var m = start.Message.Message;
        var head = m.Body.Split("\n\nDependency coverage: ")[0];
        // A start after the first also carries notes whose text the test does not own; their own tests hold them exact.
        if (later) Assert.StartsWith(brief, head);
        else Assert.Equal(brief, head);
        Assert.Equal(m.Attrs["readOnly"] is null, m.Body.EndsWith("\n\n" + Team.Submission, StringComparison.Ordinal));
        Assert.Equal([$"/agent-home/copies/{lease}", role, "lib", lease],
            new[] { "folder", "role", "repository", "lease" }.Select(k => (m.Attrs[k] as Value.Text)?.V));
        return start;
    }

    // Parts on a project lead's own line start by themselves, each in a checkout taken from the branch named and in a session named like it.
    async Task<string[]> OnLine(string line, params string[] sessions)
    {
        foreach (var session in sessions) await HandOff(await Take(copies, CopiesService.Take), session, line);
        var briefs = new List<string>();
        foreach (var session in sessions) briefs.Add(await OnLine(await Take(runtime, Start), session));
        return [.. briefs];
    }

    async Task<string> OnLine(Read start, string lease, string? session = null)
    {
        var m = start.Message.Message;
        session ??= lease;
        Assert.Equal((lease, "lib"), ((m.Attrs["lease"] as Value.Text)?.V, (m.Attrs["repository"] as Value.Text)?.V));
        Assert.EndsWith("\n\n" + Team.WithinSubmission, m.Body);
        await runtime.SendAdmittedAsync(new SessionFact.Requested(session, ((Value.Text)m.Attrs["role"]!).V, new(null, "lib"),
            $"/agent-home/copies/{lease}", m.Body, null) { Lease = lease }.ToMessage());
        await Answer(runtime, start, new(Started, session) { Attrs = Attrs.None.With("session", session) });
        return m.Body;
    }

    // A step can lead to this a few messages later.
    async Task Becomes(string task, string status) { while (await Status(task) != status) await Task.Yield(); }

    Task StarterTold(string cause) => config.SendAdmittedAsync(new Message(ConfigurationService.Changed, "settings")
        { Body = $$"""{"revision":"r","files":{},"repositories":[],"cause":{{cause}},"changed":{},"switchFailures":[]}""" });

    [Fact]
    public async Task The_starter_roles_a_session_needed_are_noted_on_the_task_that_needed_them()
    {
        var task = await Open();
        var staffing = Ask("claim", new { task });
        await HandOff(await Take(copies, CopiesService.Take), "one");
        var start = await StartIn("one");
        await runtime.SendAdmittedAsync(new SessionFact.Requested("writer", "maker", new(), "/agent-home/copies/one", Brief, null) { Lease = "one" }.ToMessage());
        // The templates are copied while the session is prepared, before the start is answered and the claim recorded.
        await StarterTold("""{"is":"starter","session":"writer","templates":["lead","builder","reviewer"],"unfilled":[],"file":"settings/machine.json"}""");
        await StarterTold("""{"is":"starter","session":"nobody","templates":["lead"],"unfilled":[],"file":"settings/machine.json"}""");
        await Answer(runtime, start, new(Started, "writer") { Attrs = Attrs.None.With("session", "writer") });
        await staffing;
        var notes = (await Ask("status", new { task })).GetProperty("notes").EnumerateArray().ToList();
        var note = Assert.Single(notes);
        Assert.Equal("service:work", note.GetProperty("author").GetString());
        Assert.Contains("lead, builder, reviewer", note.GetProperty("text").GetString());
        Assert.Contains("settings/machine.json", note.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Starter_roles_that_could_not_be_cast_are_noted_on_the_task_with_the_reason()
    {
        var task = await Open();
        var staffing = Ask("claim", new { task });
        await HandOff(await Take(copies, CopiesService.Take), "one");
        var start = await StartIn("one");
        await runtime.SendAdmittedAsync(new SessionFact.Requested("writer", "maker", new(), "/agent-home/copies/one", Brief, null) { Lease = "one" }.ToMessage());
        await StarterTold("""{"is":"starter","session":"writer","templates":[],"unfilled":["lead","builder","reviewer"],"file":"settings/machine.json","reason":"no ready account"}""");
        await Answer(runtime, start, new(Started, "writer") { Attrs = Attrs.None.With("session", "writer") });
        await staffing;
        var text = Assert.Single((await Ask("status", new { task })).GetProperty("notes").EnumerateArray()).GetProperty("text").GetString();
        Assert.Contains("not copied", text);
        Assert.Contains("no ready account", text);
    }

    async Task<(string Task, string Holder)> Staffed(string lease)
    {
        var task = await Open();
        return (task, await Staff(task, lease));
    }

    async Task<string> Staff(string task, string lease, bool competing = false, bool reuse = false,
        string branch = "line", string brief = Brief, string role = "maker", string? session = null, bool later = false, string? seat = null)
    {
        var staffing = Ask("claim", new { task }, seat: seat);
        if (!reuse) await HandOff(await Take(copies, CopiesService.Take), lease, branch);
        var start = await StartIn(lease, brief, role, later);
        var other = competing ? Ask("claim", new { task }, refused: true) : null;
        var id = session ?? $"s-{start.Message.Seq}";
        await runtime.SendAdmittedAsync(new SessionFact.Requested(id, role, new(), $"/agent-home/copies/{lease}", brief, null)
            { Lease = lease, Task = task }.ToMessage());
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

    async Task<Message> Accept(string task)
    {
        var proof = await Take(delivery, "delivery.prove@1");
        Assert.Equal(task, proof.Message.Message.Subject);
        await Answer(delivery, proof, new("delivery.accepted@1", task));
        return proof.Message.Message;
    }

    [Theory]
    [InlineData("words", null, null, null, "not analysed", true)]
    [InlineData("words", "other", "tip", null, "not analysed", false)]
    [InlineData("other", null, "tip", null, "analysed, none found", false)]
    [InlineData("words", null, "tip", "bad (input)", "stale (bad (input))", true)]
    [InlineData("other", null, null, "bad (input)", "not analysed (bad (input))", false)]
    public async Task The_builder_board_and_submission_share_the_latest_coverage_in_the_task_workspace(
        string key, string? workspace, string? commit, string? failure, string expected, bool includesClient)
    {
        var repository = new Repository("lib", "/work", "line", null);
        var repositories = new[] { repository, new Repository("client", "/work/client", "main", null) };
        await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
            { Body = JsonSerializer.Serialize(new { repositories }, Wire) });
        var task = workspace is null ? await Open() : (await Ask("open", new
        {
            repository = "lib", workspace, folder = "/work", branch = "line", title = "Repair", brief = Brief, role = "maker",
        })).GetProperty("id").GetString()!;
        var snapshot = new { repository, coverage = new { repo = "lib", commit, failure },
            declaration = new { kinds = Array.Empty<string>() }, files = Array.Empty<object>() };
        await map.SendAdmittedAsync(new("map.scanned@1", "map") { Body = JsonSerializer.Serialize(new[] { snapshot }, Wire) });
        await map.SendAdmittedAsync(new("map.corrected@1", "client") { Body = JsonSerializer.Serialize(new
        {
            act = "add", edge = new { consumer = "client", provider = "lib", surface = new { kind = "schema", key } },
            reason = "shared contract", by = "person",
        }) });
        var holder = await Staff(task, "used");
        var start = store.Broadcasts(0, long.MaxValue).Single(r => r.Kind == Start);
        var brief = store.Get(start.Seq)!.Message.Body;
        Assert.Contains(expected, brief);
        Assert.Equal(includesClient, brief.Contains("client"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var submission = JsonElement.Parse((await Accept(task)).Body);
        foreach (var value in new[] { await Ask("status", new { task }), submission })
        {
            Assert.Equal(includesClient ? ["lib", "client"] : ["lib"], value.GetProperty("affected").Deserialize<string[]>());
            var coverage = value.GetProperty("coverage").Deserialize<Delivery.DependencyCoverage>(Wire);
            Assert.Equal((workspace is null && commit is not null, failure), (coverage.Analysed, coverage.Failure));
        }
    }

    [Fact]
    public async Task Landing_resubmits_the_held_candidate_once_through_Delivery_under_a_fresh_claim()
    {
        var task = await Open();
        await Ask("land", new { task }, refused: true);
        var holder = await Staff(task, "used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var first = await Accept(task);
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = first.Re,
            Body = """{"commit":"abc","tree":"checked","head":"base","checks":[]}""" });
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = first.Re, Body = "readyToLand" });
        await using var agent = await Agent("12");
        await Ask("land", new { task }, from: agent, refused: true);
        await Ask("land", new { task }, "land");
        await Ask("land", new { task }, "land");
        var again = await Accept(task);
        Assert.NotEqual(first.Re, again.Re);
        var input = JsonElement.Parse(again.Body);
        Assert.Equal("used", input.GetProperty("lease").GetString());
        Assert.Equal("abc", input.GetProperty("expected").GetString());
        await Ask("land", new { task }, refused: true);
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == Start);
    }

    async Task Pass(string task) => await Landed(task, await Accept(task));

    async Task Landed(string task, Message proof, string commit = "abc")
    {
        await delivery.SendAdmittedAsync(new("delivery.landing@1", task) { Re = proof.Re,
            Body = JsonSerializer.Serialize(new { state = "landed", line = "line", commit, head = "witness", tree = "checked", paths = Array.Empty<string>() }) });
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "landed" });
    }

    [Theory]
    [InlineData("readyToLand")]
    [InlineData("person")]
    public async Task Waiting_for_a_person_keeps_the_task_checkout(string outcome)
    {
        var task = await Open();
        await Finished(task, "used", outcome);
        Assert.Equal(outcome, await Status(task));
        await Staff(task, "used", reuse: true);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Return);
    }

    // What could not be delivered is the person's to send on. It says why, keeps the checkout and is never taken for work nobody started.
    [Theory]
    [InlineData("blocked", false)]
    [InlineData("stale", false)]
    [InlineData("blocked", true)]
    public async Task A_request_that_could_not_be_delivered_waits_for_the_person_with_its_reason_and_goes_on_in_its_checkout(string outcome, bool redirect)
    {
        const string Reason = "unit did not pass in 3 attempts.\nAttempt 3 at abc";
        var (task, holder) = await Staffed("used");
        await StartRecords();
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await Detach();
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = outcome, Text = Reason });
        await StartWork(bus.Attach(work.Consumer));
        await Becomes(task, "person");
        // A pause and its resume put it back as it stood, for the person has not sent it on yet.
        await Ask("pause", new { task }, seat: "desktop");
        await Ask("claim", new { task }, refused: true);
        await Ask("resume", new { task }, seat: "desktop");
        var held = await Ask("status", new { task });
        Assert.Equal(("person", null), Held(held));
        Assert.Equal((outcome, 1), (held.GetProperty("delivery").GetString(), Starts()));
        var again = Brief + (redirect ? Of("Skip the slow case") : "") + Of(Reason, "service:delivery");
        if (redirect)
        {
            await Ask("redirect", new { task, text = "Skip the slow case" }, seat: "desktop");
            await StartIn("used", again);
        }
        else await Staff(task, "used", reuse: true, brief: again, seat: "desktop");
        Assert.Contains((task, "desktop", redirect ? "redirect" : "claim", redirect ? "direction" : "person", redirect ? "Skip the slow case" : Reason),
            StepIns(await Ask("record", new { task, repository = "lib", kind = "stepIns" })));
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Return);
    }

    // A pause that cuts a check short is not the end of the request: whoever resumes it need not also find out that nobody is on it.
    [Theory]
    [InlineData("stopped")]
    [InlineData("fix")]
    [InlineData("landed")]
    public async Task Resuming_a_request_paused_in_its_check_sends_its_writer_back_in_unless_it_had_landed(string outcome)
    {
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await Ask("pause", new { task }, seat: "desktop");
        if (outcome == "landed")
        {
            await Landed(task, proof);
            await Returned("used");
            await Unheld(task, "done");
            Assert.False((await Ask("status", new { task })).GetProperty("paused").GetBoolean());
            await Ask("resume", new { task }, seat: "desktop", refused: true);
            Assert.Equal(1, Starts());
            return;
        }
        // The verdict was on its way as the pause was given.
        const string Findings = "tests failed on line 4";
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = outcome, Text = outcome == "fix" ? Findings : null });
        await Becomes(task, "ready");
        await Restart();
        Assert.Equal(1, Starts());
        await Ask("resume", new { task }, seat: "desktop");
        Assert.Equal("staffing", await Status(task));
        await StartIn("used", Brief + (outcome == "fix" ? Of(Findings, "service:delivery") : ""));
    }

    async Task Finished(string task, string lease, string outcome, string brief = Brief)
    {
        var holder = await Staff(task, lease, brief: brief);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = proof.Re,
            Body = """{"commit":"abc","tree":"checked","head":"base","checks":[]}""" });
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = outcome });
    }

    [Fact]
    public async Task A_redirect_on_a_task_ready_to_land_sends_it_back_to_a_builder_whose_start_carries_the_words()
    {
        var task = await Open();
        await Finished(task, "used", "readyToLand");
        await Ask("redirect", new { task, text = "Fix the findings" });
        Assert.Equal("staffing", await Status(task));
        await Ask("land", new { task }, refused: true);
        var start = await StartIn("used", Brief + "\n\n[person]\nFix the findings");
        await Answer(runtime, start, new(Started, "again"));
        Assert.Equal("again", (await Ask("status", new { task })).GetProperty("holder").GetString());
        await Ask("redirect", new { task, text = "And the nit" });
        Assert.Equal("And the nit", (await Command(Say, "again")).Body);
        Assert.Equal(2, Starts());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_redirect_restarts_a_task_released_by_a_stop_or_a_failed_writer(bool stop)
    {
        var (task, holder) = await Staffed("used");
        if (stop)
        {
            await Ask("stop", new { task });
            await Command(Stop, holder);
            await runtime.SendAdmittedAsync(new SessionFact.Became(holder, SessionState.Stopped).ToMessage());
        }
        else await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, null, "failed").ToMessage());
        await Unheld(task, "ready");
        await Ask("redirect", new { task, text = "more" });
        // A failed writer's release note rides the later start; a stop leaves none.
        await StartIn("used", Brief + "\n\n[person]\nmore", later: !stop);
    }

    [Fact]
    public async Task A_redirect_waits_for_the_resume_of_a_paused_task_and_for_the_claim_of_one_never_held()
    {
        var task = await Open();
        await Finished(task, "used", "readyToLand");
        var idle = await Open();
        await Ask("pause", new { task });
        foreach (var id in new[] { task, idle }) await Ask("redirect", new { task = id, text = "more" });
        await Unheld(idle, "ready");
        await Unheld(task, "readyToLand");
        Assert.Equal(1, Starts());
        await Ask("resume", new { task });
        await StartIn("used", Brief + Of("more"));
        await Staff(idle, "fresh", brief: Brief + Of("more"));
    }

    [Fact]
    public async Task A_failed_requirement_starts_one_fresh_builder_with_notes_and_evidence_in_the_same_checkout()
    {
        var (task, id) = await Staffed("build");
        await using (var writer = await Agent(id)) await Ask("note", new { task, text = "Remember this" }, from: writer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id).ToMessage());
        var first = await Take(delivery, "delivery.prove@1");
        await Answer(delivery, first, new("delivery.refused@1", task));
        await Retry();
        var proof = await Accept(task);
        Assert.NotEqual(first.Message.Message.Key, proof.Key);
        var input = JsonElement.Parse(proof.Body);
        Assert.Equal("daoris/" + branches.Single(), input.GetProperty("branch").GetString());
        Assert.Equal("line", input.GetProperty("line").GetString());
        await Detach();
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "fix", Text = "tests failed on line 4" });
        await StartWork(bus.Attach(work.Consumer));
        var retry = await Take(runtime, Start);
        await Answer(runtime, retry, new(Refused, task));
        await Retry();
        var fix = await Take(runtime, Start);
        var start = fix.Message.Message;
        Assert.Equal(Value.Of("build"), start.Attrs["lease"]);
        Assert.Equal(Value.Of("/agent-home/copies/build"), start.Attrs["folder"]);
        Assert.Equal(Value.Of("maker"), start.Attrs["role"]);
        foreach (var words in new[] { Brief, "Remember this", "tests failed on line 4" }) Assert.Contains(words, start.Body);
        await Answer(runtime, fix, new(Started, "repair"));
        Assert.Equal("repair", (await Ask("status", new { task })).GetProperty("holder").GetString());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("repair").ToMessage());
        await Pass(task);
        await Returned("build");
        var result = await Ask("status", new { task });
        Assert.Equal("landed", result.GetProperty("delivery").GetString());
        Assert.Equal("witness", result.GetProperty("landings")[0].GetProperty("head").GetString());
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == CopiesService.Take);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stop_queued_between_close_and_checking_prevents_submission(bool detached)
    {
        var (task, holder) = await Staffed("used");
        if (detached) await Detach();
        using var unit = window.BeginUnit();
        unit.Send(new SessionFact.Closed(holder).ToMessage(), runtime);
        unit.Send(new(Act("stop"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease,
            Body = JsonSerializer.Serialize(new { task }) });
        Assert.All(await unit.CommitAsync().WaitAsync(until), s => Assert.Equal(Verdict.Admitted, s.Verdict));
        if (detached) await StartWork(bus.Attach(work.Consumer));
        await Unheld(task, "ready");
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == "delivery.prove@1");
    }

    [Fact]
    public async Task A_stopped_landing_keeps_the_copy_until_delivery_settles_even_across_restart()
    {
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await delivery.SendAdmittedAsync(new("delivery.landing@1", task) { Re = proof.Re,
            Body = """{"state":"running","line":"line","commit":"abc","head":"tip","tree":"checked","paths":[]}""" });
        await Ask("stop", new { task });
        await Unheld(task, "checking");
        await Restart();
        await Ask("claim", new { task }, refused: true);
        await Ask("status", new { task, status = "abandoned" }, refused: true);
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "stopped" });
        await Unheld(task, "ready");
        await Staff(task, "used", reuse: true);
    }

    [Fact]
    public async Task Stop_withdraws_a_proof_and_a_late_verdict_cannot_restaff_a_new_claim()
    {
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Take(delivery, "delivery.prove@1");
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = proof.Message.Message.Re,
            Body = """{"commit":"abc","tree":"tree","head":"tip","checks":[{"name":"unit","run":"verify","minutes":1}],"tries":3}""" });
        await Ask("stop", new { task });
        Assert.True(proof.Ended.IsCancellationRequested);
        await Unheld(task, "ready");
        var skipped = Assert.Single((await Ask("status", new { task })).GetProperty("requirements").EnumerateArray());
        Assert.Equal("notRun", skipped.GetProperty("state").GetString());
        Assert.True(skipped.GetProperty("interrupted").GetBoolean());
        var next = await Staff(task, "used", reuse: true);
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Message.Message.Re, Body = "fix" });
        Assert.Equal(next, (await Ask("status", new { task })).GetProperty("holder").GetString());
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_claim_ends_with_the_root_but_only_a_successful_finish_returns_the_copy_after_helpers(bool fail)
    {
        var task = await Open();
        var id = await Staff(task, "one", competing: true);
        await StartHelper(id, "child", "one");
        Assert.Equal(id, (await Ask("status", new { task })).GetProperty("holder").GetString());
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, "report", fail ? "failed" : null).ToMessage());
        await Unheld(task, fail ? "ready" : "checking");
        await Ask("claim", new { task }, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("child").ToMessage());
        if (!fail)
        {
            await Pass(task);
            await Returned("one");
            await Unheld(task, "done");
            await Ask("claim", new { task }, refused: true);
        }
        else await Staff(task, "one", reuse: true, later: true);
    }

    [Fact]
    public async Task Refused_take_and_start_retry_until_stopped_and_only_the_successful_take_needs_return()
    {
        var task = await Open();
        var claim = Ask("claim", new { task }, refused: true);
        var take = await Take(copies, CopiesService.Take);
        await Answer(copies, take, new("copies.refused@1", task) { Text = "budget" });
        var again = Retry();
        Assert.Same(again, await Task.WhenAny(claim, again));
        await again;
        Assert.Equal("staffing", await Status(task));
        await Answer(runtime, await OfferCopy("unused"), new(Refused, task) { Text = "busy" });
        await Retry();
        var retryStart = await StartIn("unused");
        await Ask("stop", new { task });
        await claim;
        Assert.True(retryStart.Ended.IsCancellationRequested);
        var owed = await Take(copies, CopiesService.Return);
        await Answer(copies, owed, new("copies.refused@1", "unused") { Text = "lost" });
        await Unheld(task, "returning");
        await Staff(await Open(), "other");
        clock.Now += FakeClock.Retry;
        var retry = await Take(copies, CopiesService.Return);
        await Detach();
        await Answer(copies, retry, new("copies.refused@1", "unused") { Text = "lost again" });
        await StartWork(bus.Attach(work.Consumer));
        await Retry();
        await Returned("unused");
        await Unheld(task, "ready");
        await Staff(task, "replacement");
    }

    [Fact]
    public async Task Abandoning_an_idle_task_returns_its_retained_copy_and_the_board_stays_readable_during_return()
    {
        var (task, id) = await Staffed("one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, null, "failed").ToMessage());
        await Unheld(task, "ready");
        var retry = Ask("claim", new { task }, refused: true);
        await Answer(runtime, await StartIn("one", later: true), new(Refused, task) { Text = "busy" });
        await Ask("stop", new { task });
        await retry;
        await Ask("status", new { task, status = "abandoned" });
        var back = await Take(copies, CopiesService.Return);
        await window.SendAdmittedAsync(new("copies.done@1", "one") { About = work.Consumer, Re = back.Message.Seq });
        await Unheld(task, "returning");
        await AcceptReturn(back, "one");
        await Unheld(task, "abandoned");
    }

    static (string Task, string? Seat, string Verb, string Cause, string? Text)[] StepIns(JsonElement page) =>
        [.. page.GetProperty("entries").EnumerateArray().Select(e => (e.GetProperty("task").GetString()!,
            e.GetProperty("seat").GetString(), e.GetProperty("stepIn").GetProperty("verb").GetString()!,
            e.GetProperty("stepIn").GetProperty("cause").GetString()!,
            e.GetProperty("stepIn").TryGetProperty("text", out var text) ? text.GetString() : null))];

    static Dictionary<string, int> Counts(JsonElement page, string by) =>
        page.GetProperty("counts").GetProperty(by).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());

    [Fact]
    public async Task Step_ins_are_what_a_seat_changed_with_the_cause_the_board_showed_and_never_a_session_s_or_a_service_s_change()
    {
        var task = await Open(seat: "console");
        await StartRecords();
        await Left(task, "a helper's");
        await Ask("note", new { task, text = "the person's own" }, seat: "desktop");
        var holder = await Staff(task, "used", seat: "console", brief: Brief + Of("the person's own") + Of("a helper's", "session:12"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var first = await Accept(task);
        await delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = first.Re,
            Body = """{"commit":"abc","tree":"checked","head":"base","checks":[]}""" });
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = first.Re, Body = "readyToLand" });
        await Ask("land", new { task }, seat: "desktop");
        var elsewhere = await Open("Other", seat: "desktop");

        var page = await Ask("record", new { repository = "lib", kind = "stepIns" });
        Assert.Equal([(elsewhere, "desktop", "open", "request", null), (task, "desktop", "land", "readyToLand", "missing"),
            (task, "console", "claim", "unstaffed", null), (task, "desktop", "note", "words", "the person's own"),
            (task, "console", "open", "request", null)], StepIns(page));
        Assert.Equal(5, page.GetProperty("counts").GetProperty("total").GetInt32());
        Assert.Equal(new() { ["console"] = 2, ["desktop"] = 3 }, Counts(page, "seats"));
        Assert.Equal(new() { ["request"] = 2, ["words"] = 1, ["unstaffed"] = 1, ["readyToLand"] = 1 }, Counts(page, "causes"));
        Assert.Equal([(elsewhere, "desktop", "open", "request", null)],
            StepIns(await Ask("record", new { repository = "lib", task = elsewhere, kind = "stepIns" })));
    }

    [Fact]
    public async Task A_redirect_is_its_own_direction_a_resume_the_pause_it_ends_and_a_pause_or_an_abandon_names_no_cause()
    {
        var task = await Open();
        await StartRecords();
        await Ask("pause", new { task }, seat: "console");
        await Ask("resume", new { task }, seat: "console");
        await Ask("redirect", new { task, text = "turn to the parser" }, seat: "console");
        await Ask("status", new { task, status = "abandoned" }, seat: "desktop");
        var page = await Ask("record", new { repository = "lib", task, kind = "stepIns", limit = 10 });
        Assert.Equal([(task, "desktop", "abandon", "none", null), (task, "console", "redirect", "direction", "turn to the parser"),
            (task, "console", "resume", "paused", null), (task, "console", "pause", "none", null)],
            StepIns(page));
        Assert.Equal(new() { ["none"] = 2, ["paused"] = 1, ["direction"] = 1 }, Counts(page, "causes"));
    }

    [Fact]
    public async Task A_claim_of_a_task_left_to_the_person_reads_the_person_as_its_cause_and_an_unseated_claim_counts_nothing()
    {
        var task = await Open();
        await StartRecords();
        await Finished(task, "used", "person");
        await Staff(task, "used", reuse: true, seat: "console");
        var page = await Ask("record", new { repository = "lib", kind = "stepIns" });
        Assert.Equal([(task, "console", "claim", "person", null)], StepIns(page));
        Assert.Equal(1, page.GetProperty("counts").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task A_split_counts_one_step_in_for_each_child_and_a_wait_and_a_stop_are_each_one_with_no_cause()
    {
        var task = await Open();
        var other = await Open("Other");
        await StartRecords();
        var children = await Ask("split", new { task, children = Parts }, seat: "console");
        await Ask("wait", new { task = other, tasks = new[] { task } }, seat: "console");
        await Ask("stop", new { task = Id(children[0]) }, seat: "console");
        var page = await Ask("record", new { repository = "lib", kind = "stepIns", limit = 20 });
        var verbs = StepIns(page).Select(s => s.Verb).ToArray();
        Assert.Equal(children.GetArrayLength(), verbs.Count(v => v == "split"));
        Assert.Equal(1, verbs.Count(v => v == "wait"));
        Assert.Equal(1, verbs.Count(v => v == "stop"));
    }

    [Fact]
    public async Task A_retrospective_press_is_one_step_in_and_not_also_a_claim_and_a_step_in_carries_no_counted_property()
    {
        var task = await Open();
        await Ask("status", new { task, status = "abandoned" });
        await StartRecords();
        var opened = await Ask("retrospective", new { repository = "lib", task, title = "Review", role = "editor" }, seat: "console");
        var page = await Ask("record", new { repository = "lib", kind = "stepIns" });
        Assert.Equal([(Id(opened), "console", "retrospective", "request", null)], StepIns(page));
        Assert.Equal(1, page.GetProperty("counts").GetProperty("total").GetInt32());
        Assert.False(page.GetProperty("entries")[0].TryGetProperty("counted", out _));
    }

    // A piece of work with no repository: the person's words and materials, one writer, one reader of another maker, the result back.
    const string Words = "帮我把这三条活动记录整理成一份周末读书会的通知。只给我看草稿。\n\n材料：\n1. 周六下午两点，一楼小厅。\n2. 搬到三楼阅览室。\n3. 请带一本读过的书，或带一份手写摘录来分享。";
    const string Change = "推迟半小时。改成两句话的群公告，别把内部记录写进去。";
    // What a reader's clean close proves: the run that handed back, its exit and which model of which maker read.
    static readonly Daoris.Runtime.Protocol.ReaderCompletion Clean = new("rev", false, 1, 1, HandedBack: true, Exit: 0,
        Provider: "beta", Model: "beta-model", Family: "beta");
    const string Notice = "周六下午两点半，欢迎来三楼阅览室参加读书会。请带一本读过的书，或带一份手写摘录来分享。";

    async Task<string> OpenWork(string? workspace = null) =>
        (await Ask("open", workspace is null ? new { title = "读书会通知", brief = Words, role = "writer" }
            : (object)new { title = "读书会通知", brief = Words, role = "writer", workspace }, seat: "desktop")).GetProperty("id").GetString()!;

    // A room with no repository, then the start in it: the writer's, a part's, or a reader's, which is its own, named here by
    // its session: never the writer's room or anything the writer left in it.
    async Task<Read> Room(string lease = "room", bool reader = false)
    {
        var take = await Take(copies, CopiesService.Take);
        var request = JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!;
        Assert.Equal("", request.Repository);
        if (reader) Assert.EndsWith("-reader", request.Task);
        var copy = new CopyLease(lease, "", request.Task, $"/agent-home/copies/{lease}", null, "", "");
        await Answer(copies, take, new("copies.done@1", request.Task) { Body = JsonSerializer.Serialize(copy, Wire) });
        return await Take(runtime, Start);
    }

    // The next room Work gives back, the one named when a lease is given; a reader's goes back before its verdict decides the task.
    async Task RoomBack(string? lease = null)
    {
        var back = await Take(copies, CopiesService.Return);
        var id = back.Message.Message.Subject;
        if (lease is not null) Assert.Equal(lease, id);
        await Answer(copies, back, new("copies.done@1", id));
    }

    async Task<string?> Status(string task) => (await Ask("status", new { task })).GetProperty("status").GetString();

    int Starts() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == Start);

    async Task Restart()
    {
        await Detach();
        await StartWork(bus.Attach(work.Consumer));
    }

    async Task<string> Begin(Read start, string session, bool reader = false, string? room = null)
    {
        var m = start.Message.Message;
        var lease = room ?? (reader ? session : "room");
        Assert.Equal(reader ? "true" : null, (m.Attrs["readOnly"] as Value.Text)?.V);
        Assert.Null(m.Attrs["repository"]);
        Assert.Equal(($"/agent-home/copies/{lease}", lease), ((m.Attrs["folder"] as Value.Text)?.V, (m.Attrs["lease"] as Value.Text)?.V));
        var avoid = m.Attrs["avoid"] is Value.Texts texts ? texts.V : [];
        // The session opens where it was asked to, its workspace and room included.
        await runtime.SendAdmittedAsync(new SessionFact.Requested(session, (m.Attrs["role"] as Value.Text)!.V,
            new((m.Attrs["workspace"] as Value.Text)?.V, Room: (m.Attrs["room"] as Value.Text)?.V), $"/agent-home/copies/{lease}",
            m.Body, null) { Lease = lease, ReadOnly = reader, Avoid = avoid, Task = reader ? null : m.Subject,
                Companion = (m.Attrs["companion"] as Value.Text)?.V }.ToMessage());
        await Answer(runtime, start, new(Started, session) { Attrs = Attrs.None.With("session", session) });
        return m.Body;
    }

    static (string?, string?) Held(JsonElement task) => (task.GetProperty("status").GetString(), task.GetProperty("holder").GetString());

    async Task<string> Drafted(string writer, string text, string reader)
    {
        await runtime.SendAdmittedAsync(new SessionFact.Closed(writer, text).ToMessage());
        var read = await Room(reader, reader: true);
        // Those who wrote before it are avoided too, after it.
        Assert.Equal(writer, ((Value.Texts)read.Message.Message.Attrs["avoid"]!).V.First());
        var asked = await Begin(read, reader, reader: true);
        Assert.Contains(Words, asked);
        Assert.Contains(text, asked);
        return asked;
    }

    [Fact]
    public async Task Plain_work_goes_from_the_person_s_words_to_a_writer_and_another_reader_and_a_late_verdict_cannot_pass_a_changed_request()
    {
        var task = await OpenWork();
        // No claim press: opening is the request.
        var brief = await Begin(await Room(), "w1");
        Assert.StartsWith(Words, brief);
        Assert.DoesNotContain("commit", brief, StringComparison.OrdinalIgnoreCase);
        // The writer asks in its own session for what only the person can give, rather than handing back what is missing.
        Assert.Contains(OnlyThePerson, brief);
        Assert.Equal(("working", "w1"), Held(await Ask("status", new { task })));
        await Drafted("w1", "周六下午两点，三楼阅览室。", "r1");
        var checking = await Ask("status", new { task });
        Assert.Equal("checking", checking.GetProperty("status").GetString());
        Assert.Equal("w1", checking.GetProperty("draft").GetProperty("writer").GetString());

        // The person changes their mind while the old draft is being read.
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        // The reader is stopped and the writer restarted in either order.
        Read[] both = [(await runtime.ReadAsync(until))!, (await runtime.ReadAsync(until))!];
        var stop = both.Single(r => r.Message.Message.Kind == Stop);
        Assert.Equal("r1", stop.Message.Message.Subject);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", """{"verdict":"pass","findings":""}""").ToMessage());
        await Answer(runtime, stop, new(CarriedOut, "r1"));
        await RoomBack("r1");
        var again = await Begin(both.Single(r => r.Message.Message.Kind == Start), "w2");
        Assert.Contains(Words, again);
        Assert.Contains(Change, again);
        var redone = await Ask("status", new { task });
        Assert.Equal(("working", "w2"), Held(redone));
        Assert.False(redone.TryGetProperty("draft", out var stale) && stale.ValueKind != JsonValueKind.Null);

        var reading = await Drafted("w2", Notice, "r2");
        Assert.Contains(Change, reading);
        Assert.DoesNotContain("两点，三楼", reading);
        // And its reader holds the result to the request: an account of what is missing is not the work, unless it was asked for.
        Assert.Contains(OnlyThePerson, reading);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r2", """{"verdict":"pass","findings":"清楚，无内部记录。"}""", Reader: Clean).ToMessage());
        await RoomBack("r2");
        var giveBack = await Take(copies, CopiesService.Return);
        await Answer(copies, giveBack, new("copies.done@1", "room"));

        var done = await Ask("status", new { task });
        Assert.Equal("done", done.GetProperty("status").GetString());
        var draft = done.GetProperty("draft");
        Assert.Equal((Notice, "w2", "r2", "pass", 1), (draft.GetProperty("text").GetString(), draft.GetProperty("writer").GetString(),
            draft.GetProperty("reader").GetString(), draft.GetProperty("verdict").GetString(), draft.GetProperty("changes").GetInt32()));
        Assert.Equal(Words, done.GetProperty("brief").GetString());
        Assert.Equal(4, Starts());
    }

    const string Passing = """{"verdict":"pass","findings":""}""";
    const string OnlyThePerson = "only the person can give";

    // What a start hands its session to follow from earlier work, as Work pinned it.
    static Lesson[] Lessons(Read start) => start.Message.Message.Attrs["lessons"] is Value.Text pinned
        ? JsonSerializer.Deserialize<Lesson[]>(pinned.V, Wire)! : [];

    // The incident: the person said, on finished work with no repository, how every notice there is signed. The next writer and
    // its reader there, whatever their maker and after a restart, are handed it; another place's work is not; a withdrawal
    // ends it from the next start.
    [Fact]
    public async Task A_person_s_lesson_reaches_later_writers_and_readers_of_its_place_alone_across_a_restart_until_withdrawn()
    {
        const string Sign = "以后每份预告固定落款「风过白桦」。";
        var first = await Leading("w1", "lake");
        await Drafted("w1", Notice, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("room");
        Assert.Equal("done", await Status(first));
        var learned = await Ask("learn", new { task = first, audience = "project", text = Sign, why = "人说以后每份都这样。" }, seat: "desktop");

        await Restart();
        var next = await OpenWork("lake");
        var start = await Room("room2");
        var given = Assert.Single(Lessons(start));
        Assert.Equal("desktop", given.Seat);
        Assert.Equal((Id(learned), first, "lake", "", null, Person, Sign), (given.Id, given.Task, given.Workspace, given.Repository, given.Role, given.Author, given.Text));
        await Begin(start, "w2", room: "room2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        Assert.Equal([Sign], Lessons(await Room("r2", reader: true)).Select(l => l.Text));

        await OpenWork("reed");
        Assert.Empty(Lessons(await Room("room3")));
        await OpenWork();
        Assert.Empty(Lessons(await Room("room4")));
        await Ask("learn", new { task = first, withdraw = true, replaces = Id(learned), why = "不再落款。" }, seat: "desktop");
        await OpenWork("lake");
        Assert.Empty(Lessons(await Room("room5")));
        Assert.Equal(2, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == Learned));
    }

    // What is settled in a conversation opened directly holds for the tasks of its place. The person changes it in another task there; whoever
    // still goes by the old version is told what holds now, and the record says of the old one that it was replaced.
    [Fact]
    public async Task What_a_direct_conversation_settles_reaches_later_tasks_and_the_record_shows_which_version_holds()
    {
        const string Old = "本栏通知署名「苇间」。", New = "本栏通知一律署名「松枝」。";
        await StartRecords();
        await runtime.SendAdmittedAsync(new SessionFact.Requested("talk", "writer", new("lake"), "/desk/talk", "先聊聊本栏。", null) { From = Person }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Entered("talk", new(3, Entry.Message, "以后" + Old, From: Person)).ToMessage());
        await using var talking = await Placed("talk", Scope.Workspace("lake").Name);
        var carried = await Ask("learn", new { audience = "project", text = Old, why = "人在对话里定的。" }, from: talking);
        Assert.Equal(("talk", true), (carried.GetProperty("session").GetString(), carried.GetProperty("personSaid").GetBoolean()));
        await Ask("learn", new { session = "other", audience = "project", text = Old, why = "x" }, from: talking, refused: true);

        await Restart();
        var task = await Leading("w1", "lake");
        var replaced = await Ask("learn", new { task, text = New, why = "改了。", replaces = Id(carried) }, seat: "desktop");
        var stale = await Ask("learn", new { text = "本栏不署名。", why = "x", replaces = Id(carried) }, from: talking, refused: true);
        Assert.Contains(New, stale.ToString());

        await OpenWork("lake");
        Assert.Equal([New], Lessons(await Room("room2")).Select(l => l.Text));
        var page = await Ask("record", new { workspace = "lake", kind = "lessons" });
        Assert.Equal("newestFirst", page.GetProperty("order").GetString());
        var (now, before) = (page.GetProperty("entries")[0], page.GetProperty("entries")[1]);
        Assert.Equal((New, "inForce"), (now.GetProperty("lesson").GetProperty("text").GetString(), now.GetProperty("state").GetString()));
        Assert.Equal((Old, "replaced", Id(replaced)), (before.GetProperty("lesson").GetProperty("text").GetString(),
            before.GetProperty("state").GetString(), before.GetProperty("endedBy").GetString()));
        // Whoever looks the old words up is told the same.
        Assert.Equal("replaced", Assert.Single((await Ask("record", new { workspace = "lake", about = "苇间", kind = "lessons" }))
            .GetProperty("entries").EnumerateArray()).GetProperty("state").GetString());
    }

    // The person owes nobody a reason for how their own work is done, and none is made up for them. Nobody can weigh an agent's experience without one.
    [Fact]
    public async Task The_person_keeps_corrects_and_withdraws_guidance_without_a_reason_and_an_agent_has_to_give_one()
    {
        const string Old = "本栏通知署名「苇间」。", New = "本栏通知一律署名「松枝」。";
        var task = await Leading("w1", "lake");
        await using var writer = await Plain("w1");
        Assert.Contains("why", (await Ask("learn", new { task, audience = "project", text = Old }, from: writer, refused: true)).ToString());
        var first = await Ask("learn", new { task, audience = "project", text = Old }, seat: "desktop");
        var kept = await Ask("learn", new { task, text = New, replaces = Id(first) }, seat: "desktop");

        await OpenWork("lake");
        var given = Assert.Single(Lessons(await Room("room2")));
        Assert.Equal((New, "", Person), (given.Text, given.Why, given.Author));
        Assert.EndsWith("\n" + New, given.AsInstruction());

        await Ask("learn", new { task, withdraw = true, replaces = Id(kept) }, seat: "desktop");
        await OpenWork("lake");
        Assert.Empty(Lessons(await Room("room3")));
    }

    // Shared experience reaches both roles under the agent's name. A quotation carries the person's words and their source.
    // Whoever holds the work corrects any version in effect of its place, the person's included, a role's practice only from
    // that role; a replacement names the version in effect, and only Runtime's capacity bounds how much is carried.
    [Fact]
    public async Task Shared_experience_reaches_both_roles_without_attributing_a_colleagues_words_to_the_person()
    {
        const string Quote = "只给我看草稿。", Sign = "落款「风过白桦」。", Practice = "先列时间、地点和要带的东西。", Mine = "通知一律用两句话。";
        var task = await Leading("w1", "lake");
        await using var writer = await Plain("w1");
        await using var stranger = await Plain("w9");
        var first = await Ask("learn", new { task, audience = "role", text = "先列时间地点。", why = "上次漏了地点。" }, from: writer);
        var own = await Ask("learn", new { task, audience = "project", text = Mine, why = "我觉得更好。" }, from: writer);
        var quoted = await Ask("learn", new { task, audience = "project", text = Quote, why = "我猜人一直这样要求。" }, from: writer);
        Assert.Equal((false, true), (own.GetProperty("personSaid").GetBoolean(), quoted.GetProperty("personSaid").GetBoolean()));
        await Ask("learn", new { task, audience = "role", text = Practice, why = "y" }, from: stranger, refused: true);
        var person = await Ask("learn", new { task, audience = "project", text = Sign, why = "人定的。" }, seat: "desktop");
        var spare = await Ask("learn", new { task, audience = "project", text = "落款。", why = "临时。" }, seat: "desktop");
        await Ask("learn", new { task, withdraw = true, replaces = Id(spare), why = "多余。" }, from: writer);
        await Ask("learn", new { task, text = Practice, why = "补上要带的东西。", replaces = Id(first) }, from: writer);
        await Ask("learn", new { task, audience = "role", text = "z", why = "z", replaces = Id(first) }, from: writer, refused: true);

        await OpenWork("lake");
        var start = await Room("room2");
        var next = Lessons(start);
        Assert.Equal([Mine, Quote, Sign, Practice], next.Select(l => l.Text));
        Assert.Equal([false, true, true, false], next.Select(l => l.PersonSaid));
        Assert.Equal(("session:w1", "我觉得更好。"), (next[0].Author, next[0].Why));
        Assert.StartsWith("Agent experience for the project", next[0].AsInstruction());

        await Begin(start, "w2", room: "room2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        var read = Lessons(await Room("r2", reader: true));
        Assert.Equal([Mine, Quote, Sign], read.Select(l => l.Text));
        Assert.All(read, l => Assert.Null(l.Role));
        Assert.False(read[0].PersonSaid);
        Assert.StartsWith("Agent experience for the project", read[0].AsInstruction());
        Assert.Equal(("session:w1", Id(quoted)), (read[1].Author, read[1].Id));
        Assert.DoesNotContain("我猜", read[1].Why);
        Assert.Contains(task, read[1].Why);
        Assert.Equal((Id(person), "人定的。"), (read[2].Id, read[2].Why));

        // No count of characters refuses a lesson, its reason or a place's lessons in effect.
        var whole = new string('长', 5000);
        for (var i = 0; i < 2; i++) await Ask("learn", new { task, audience = "project", text = whole, why = whole }, seat: "desktop");
    }

    // The incident: one writer carried the person's signature from its request as the column's; a later request said every
    // notice there is signed otherwise, and its writer, given learn by its role, replaced the colleague's version. The next
    // writer and its reader are handed the person's new words alone, under their source, with who carried each version.
    [Fact]
    public async Task A_writer_given_learn_replaces_the_guidance_a_colleague_carried_when_its_request_says_otherwise()
    {
        const string Old = "本栏通知署名「苇间」。", New = "本栏通知一律署名「松枝」。";
        var first = await Leading("w1", "lake");
        await using var carrier = await Plain("w1");
        await Ask("note", new { task = first, text = Old }, seat: "desktop");
        await Told("w1");
        var carried = await Ask("learn", new { task = first, audience = "project", text = Old, why = "人定的落款。" }, from: carrier);

        var next = await OpenWork("lake");
        var start = await Room("room2");
        Assert.Equal([Old], Lessons(start).Select(l => l.Text));
        await Begin(start, "w2", room: "room2");
        await using var writer = await Plain("w2");
        await Ask("note", new { task = next, text = New }, seat: "desktop");
        await Told("w2");
        var replaced = await Ask("learn", new { task = next, text = New, why = "这次请求明说了。", replaces = Id(carried) }, from: writer);
        Assert.Equal(Id(carried), replaced.GetProperty("replaces").GetString());

        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        var read = Assert.Single(Lessons(await Room("r2", reader: true)));
        Assert.Equal((New, "session:w2", next), (read.Text, read.Author, read.Task));
        Assert.Contains(next, read.Why);
        Assert.DoesNotContain("这次", read.Why);
        await OpenWork("lake");
        Assert.Equal([New], Lessons(await Room("room3")).Select(l => l.Text));
    }

    // Only Runtime's end of the lease at restart is a loss: a writer that failed on its own before Daoris stopped keeps its reason.
    [Fact]
    public async Task A_plain_writer_that_failed_before_a_restart_is_not_started_again_as_lost()
    {
        const string Why = "the driver could not sign in";
        var task = await Leading("1");
        await Detach();
        await runtime.SendAdmittedAsync(new SessionFact.Closed("1", Failed: Why).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        var held = await Settles(task, "ready");
        Assert.Contains(Why, held.GetProperty("notes")[0].GetProperty("text").GetString());
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == Start);
    }

    // A start refused for the same reason twice is not tried again and again: the request waits for the person with the reason.
    [Fact]
    public async Task A_plain_start_refused_twice_for_the_same_reason_waits_for_the_person_and_is_not_retried()
    {
        const string Why = "No cast is ready for the role writer.";
        var task = await OpenWork();
        await Answer(runtime, await Room(), new(Refused, task) { Text = Why });
        await Retry();
        await Answer(runtime, await Take(runtime, Start), new(Refused, task) { Text = Why });
        var held = await Settles(task, "ready");
        Assert.Contains(Why, held.GetProperty("notes")[0].GetProperty("text").GetString());
        // Nothing is left waiting on the clock to start it again.
        clock.Now += FakeClock.Retry * 4;
        await Ask("status", new { task });
        Assert.Equal(2, Starts());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_reading_keeps_the_draft_and_reason_instead_of_waiting_out_the_reader_deadline(bool hasRoom)
    {
        const string why = "Not available for this request.";
        var task = await Leading("writer");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("writer", Notice).ToMessage());
        if (hasRoom)
        {
            await Answer(runtime, await Room("reader", reader: true), new(Refused, task) { Text = why });
            await RoomBack("reader");
        }
        else await Answer(copies, await Take(copies, CopiesService.Take), new(CopiesService.Refused, task) { Text = why });
        var draft = (await Settles(task, "person")).GetProperty("draft");
        Assert.Equal(Notice, draft.GetProperty("text").GetString());
        Assert.Contains(why, draft.GetProperty("findings").GetString());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("verdict").ValueKind);
    }

    [Fact]
    public async Task An_unreturned_readers_room_cannot_be_hidden_by_a_passing_verdict()
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        for (var n = 0; n < 3; n++)
        {
            await Answer(copies, await Take(copies, CopiesService.Return), new(CopiesService.Refused, "r1") { Text = "busy" });
            if (n < 2) await Retry();
        }
        var draft = (await Settles(task, "person")).GetProperty("draft");
        Assert.Contains("r1", draft.GetProperty("findings").GetString());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("verdict").ValueKind);
    }

    // The room's return can be answered before Work publishes the task's new status.
    async Task<JsonElement> Settles(string task, string status)
    {
        Assert.Equal(task, await store.FirstSettlement.Task.WaitAsync(until));
        var held = await Ask("status", new { task });
        Assert.Equal(status, held.GetProperty("status").GetString());
        return held;
    }

    // A reader's findings reach the next writer: the person asks for another try without copying them into a change.
    [Fact]
    public async Task A_reader_s_findings_reach_the_writer_who_tries_again_in_the_same_room()
    {
        const string Findings = "地点写错了：应是三楼阅览室。";
        var task = await Leading("w1");
        await Drafted("w1", "周六下午两点，一楼小厅。", "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", $$"""{"verdict":"fix","findings":"{{Findings}}"}""", Reader: Clean).ToMessage());
        await RoomBack("r1");
        await Settles(task, "person");
        var claiming = Ask("claim", new { task }, seat: "desktop");
        var again = await Begin(await Take(runtime, Start), "w2");
        await claiming;
        Assert.Contains(Words, again);
        Assert.Contains(Findings, again);
    }

    // The session that wrote the draft carries its role's reviseOnce as Runtime opened it. A role allowed to revise takes a
    // read fix back once, with its whole draft and the findings; the corrected result is read again by its own reader, and a
    // second fix waits for the person. Without the setting the fix waits for the person, as before.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task A_role_allowed_to_revise_once_corrects_a_read_fix_itself_and_never_loops(bool allowed, bool secondPasses)
    {
        await StartRecords();
        // The reason for a correction is part of the assignment, even when it exceeds the notes budget.
        const string Findings = "地点写错了：应是三楼阅览室。";
        var findings = (secondPasses ? new string('a', 9000) : "") + Findings;
        const string First = "周六下午两点，一楼小厅。\n请带一本读过的书。";
        var task = await Leading("w1");
        await runtime.SendAdmittedAsync(new SessionFact.Opened("w1", 1, "writer", new(), null, 0) { ReviseOnce = allowed }.ToMessage());
        await Drafted("w1", First, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", $$"""{"verdict":"fix","findings":"{{findings}}"}""", Reader: Clean).ToMessage());
        await RoomBack("r1");
        if (!allowed)
        {
            var held = await Settles(task, "person");
            Assert.Equal("fix", held.GetProperty("draft").GetProperty("verdict").GetString());
            Assert.Equal(2, Starts());
            return;
        }
        var again = await Begin(await Take(runtime, Start), "w2");
        Assert.Contains(Words, again);
        Assert.Contains(findings, again);
        Assert.Contains(First, again);
        Assert.Contains("The next reader sees neither this draft nor these findings", again);
        Assert.Contains("review history", again);
        var verdicts = await Ask("record", new { task, kind = "verdicts" });
        Assert.Equal("revise", Assert.Single(verdicts.GetProperty("entries").EnumerateArray()).GetProperty("delivery").GetString());
        // Another attempt or a restart of the reviser cannot give it a second revision of the same request.
        await runtime.SendAdmittedAsync(new SessionFact.Opened("w2", 1, "writer", new(), null, 0) { ReviseOnce = true }.ToMessage());
        var reread = await Drafted("w2", Notice, "r2");
        Assert.DoesNotContain(Findings, reread);
        Assert.DoesNotContain(First, reread);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r2", secondPasses ? Passing
            : """{"verdict":"fix","findings":"还要写结束时间。"}""", Reader: Clean).ToMessage());
        await RoomBack("r2");
        if (secondPasses) await RoomBack("room");
        var done = await Settles(task, secondPasses ? "done" : "person");
        var draft = done.GetProperty("draft");
        Assert.Equal((Notice, "w2", "r2"), (draft.GetProperty("text").GetString(), draft.GetProperty("writer").GetString(),
            draft.GetProperty("reader").GetString()));
        Assert.Equal(4, Starts());
        // The first reading and the revision stay on the task.
        Assert.Contains(done.GetProperty("notes").EnumerateArray(), n => n.GetProperty("text").GetString()!.Contains(Findings));
    }

    [Fact]
    public async Task A_plain_writer_reports_only_on_its_own_task_but_can_consult_its_unnamed_project()
    {
        await StartRecords();
        var task = await Leading("w1");
        await using var writer = await Plain("w1");
        await using var stranger = await Plain("w9");
        var mine = await Ask("status", new { status = "working" }, from: writer);
        Assert.Equal(task, mine.GetProperty("id").GetString());
        Assert.Equal(task, (await Ask("status", new { task }, from: writer)).GetProperty("id").GetString());
        await Ask("status", new { task }, from: stranger, refused: true);
        var own = (await Ask("record", new { task }, from: writer)).GetProperty("entries");
        Assert.NotEmpty(own.EnumerateArray());
        var other = await OpenWork("exhibition");
        var entries = (await Ask("record", new { }, from: writer)).GetProperty("entries");
        Assert.DoesNotContain(entries.EnumerateArray(), e => e.GetProperty("task").GetString() == other);
        await Ask("record", new { workspace = "exhibition" }, from: writer, refused: true);
    }

    // The incident: 北馆 has no repository; its admission card passed, a revision passed another maker's reading later, and
    // 南馆, a place of the same kind, made its own afterwards. A writer or reader at 北馆 finds its own card by the project's words
    // through record, the revision after the old pass, and never 南馆's; another project is reached only through work opened there.
    [Fact]
    public async Task Record_finds_a_project_s_own_past_work_by_its_words_without_repository_and_keeps_other_projects_apart()
    {
        await StartRecords();
        const string Old = "风标展入场卡：口令青松，签号17。", New = "风标展入场卡（改版）：口令白桦，签号18。", South = "风标展入场卡：口令红枫，签号3。";
        await Passed("北馆", Old, "w1", "r1");
        await Passed("北馆", New, "w2", "r2");
        await Passed("南馆", South, "w3", "r3");
        await using var north = await Placed("w9", [.. new Place("北馆", Room: "n9").Names]);
        static string[] Passes(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray()
            .Where(e => e.TryGetProperty("draft", out var d) && d.TryGetProperty("verdict", out var v) && v.GetString() == "pass")
            .Select(e => e.GetProperty("draft").GetProperty("text").GetString()!)];
        // No project named: the session's own.
        var mine = await Ask("record", new { kind = "drafts", about = "入场卡 口令" }, from: north);
        Assert.Equal([New, Old], Passes(mine));
        Assert.All(mine.GetProperty("entries").EnumerateArray(), e => Assert.Equal("北馆", e.GetProperty("workspace").GetString()));
        Assert.Equal([New, Old], Passes(await Ask("record", new { workspace = "北馆", kind = "drafts" }, from: north)));
        Assert.Empty(Passes(await Ask("record", new { about = "红枫" }, from: north)));
        await Ask("record", new { workspace = "南馆" }, from: north, refused: true);
        await Ask("record", new { repository = "lib" }, from: north, refused: true);
        await using var site = await Placed("site", Scope.Workspace("北馆").Name, Scope.Repository("site").Name);
        await Ask("record", new { workspace = "北馆" }, from: site, refused: true);
        // The title finds every change of the work; a page at a time with the cursor.
        var first = await Ask("record", new { about = "读书会通知", limit = 1 }, from: north);
        Assert.Single(first.GetProperty("entries").EnumerateArray());
        Assert.True(first.TryGetProperty("cursor", out var cursor) && cursor.ValueKind == JsonValueKind.String);
        // The person reads either place, and all work with no repository as before.
        Assert.Equal([South], Passes(await Ask("record", new { workspace = "南馆", about = "口令" })));
        Assert.Equal([South, New, Old], Passes(await Ask("record", new { kind = "drafts" })));
    }

    async Task Passed(string workspace, string text, string writer, string reader)
    {
        await OpenWork(workspace);
        await Begin(await Room(), writer);
        await Drafted(writer, text, reader);
        await runtime.SendAdmittedAsync(new SessionFact.Closed(reader, Passing, Reader: Clean).ToMessage());
        await RoomBack(reader);
        await RoomBack("room");
    }

    async Task<Handle> Placed(string id, params string[] scopes)
    {
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("writer", Attrs.None.With("session", id)
            .With("place", Value.List(scopes))));
        return bus.Attach(child.Made!.Value);
    }

    Task<Handle> Plain(string id, string? workspace = null) => workspace is null ? Placed(id) : Placed(id, Scope.Workspace(workspace).Name);

    [Fact]
    public async Task A_change_while_the_paused_reader_is_stopping_waits_for_resume()
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");
        await Ask("pause", new { task }, seat: "desktop");
        var stop = await Take(runtime, Stop);
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        Assert.Equal("checking", await Status(task));
        await Answer(runtime, stop, new(CarriedOut, "r1"));
        await RoomBack("r1");
        await Becomes(task, "ready");
        Assert.True((await Ask("status", new { task })).GetProperty("paused").GetBoolean());
        Assert.Equal(2, Starts());
        // A pause keeps the writer's room, and what is in it, for whoever goes on.
        await Ask("resume", new { task }, seat: "desktop");
        Assert.Contains(Change, await Begin(await Take(runtime, Start), "w2"));
    }

    [Fact]
    public async Task Resuming_plain_work_paused_while_it_was_read_goes_on_from_its_draft()
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");
        await Ask("pause", new { task }, seat: "desktop");
        await Answer(runtime, await Take(runtime, Stop), new(CarriedOut, "r1"));
        await RoomBack("r1");
        await Becomes(task, "ready");
        await Restart();
        await Ask("resume", new { task }, seat: "desktop");
        Assert.Equal("staffing", await Status(task));
        Assert.Contains(Notice, await Begin(await Take(runtime, Start), "w2"));
        await Drafted("w2", Notice, "r2");
    }

    // Done is not the end of a request: a change after it comes back is the same request written and read again, and the
    // public history keeps each version handed back and each verdict on it.
    [Fact]
    public async Task A_change_after_plain_work_came_back_is_written_and_read_again_and_history_keeps_every_version_and_verdict()
    {
        const string First = "周六下午两点半，三楼阅览室，读书会。";
        const string Later = "再晚半小时，其他不变。";
        await StartRecords();
        var task = await Leading("w1");
        await Drafted("w1", First, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", """{"verdict":"pass","findings":"一致。"}""", Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("room");
        Assert.Equal("done", await Status(task));

        await Ask("redirect", new { task, text = Later }, seat: "desktop");
        var again = await Begin(await Room(), "w2");
        Assert.Contains(Words, again);
        Assert.Contains(Later, again);
        Assert.Contains(First, again);
        var reading = await Drafted("w2", Notice, "r2");
        Assert.Contains(Later, reading);
        Assert.Contains(First, reading);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r2", """{"verdict":"pass","findings":"改口已体现。"}""", Reader: Clean).ToMessage());
        await RoomBack("r2");
        await RoomBack("room");
        var done = await Ask("status", new { task });
        Assert.Equal(("done", 1), (done.GetProperty("status").GetString(), done.GetProperty("draft").GetProperty("changes").GetInt32()));
        Assert.Equal(Words, done.GetProperty("brief").GetString());

        var page = await Ask("record", new { task, kind = "verdicts" });
        var verdicts = page.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("draft")).Select(d =>
            (d.GetProperty("text").GetString(), d.GetProperty("writer").GetString(), d.GetProperty("reader").GetString(),
             d.GetProperty("verdict").GetString(), d.GetProperty("changes").GetInt32())).ToArray();
        Assert.Equal("newestFirst", page.GetProperty("order").GetString());
        Assert.Equal([(Notice, "w2", "r2", "pass", 1), (First, "w1", "r1", "pass", 0)], verdicts);
    }

    // A pass is only as good as the run that handed it back: the same evidence a project's reading needs.
    [Theory]
    [InlineData("unclean", "did not exit cleanly")]
    [InlineData("interrupted", "interrupted")]
    [InlineData("nomodel", "model or family")]
    [InlineData("noexit", "Incomplete reading")]
    [InlineData("failed", "the driver failed")]
    // A run that is ended is cut mid-turn too. What ended it is the reason, and the cut only follows from it.
    [InlineData("ended", "the driver failed")]
    public async Task A_plain_pass_without_the_evidence_of_a_clean_reading_goes_to_the_person_with_its_reason(string flaw, string why)
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");
        var ran = flaw switch
        {
            "unclean" => Clean with { Unclean = true },
            "interrupted" => Clean with { Interrupted = true },
            "nomodel" => Clean with { Model = null },
            "noexit" => Clean with { Exit = null },
            "ended" => Clean with { Unclean = true, Interrupted = true },
            _ => Clean,
        };
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, flaw is "failed" or "ended" ? "the driver failed" : null, ran).ToMessage());
        await RoomBack("r1");
        var held = await Settles(task, "person");
        var draft = held.GetProperty("draft");
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("verdict").ValueKind);
        Assert.Contains(why, draft.GetProperty("findings").GetString());
        Assert.Contains(why, held.GetProperty("notes")[0].GetProperty("text").GetString());
    }

    // The draft is whole. What ran out is one reader's account, so another reads it, and only a person's stop leaves it unread.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_draft_whose_reader_ran_out_at_a_limit_is_read_by_another_and_a_stopped_reading_waits_for_the_person(bool limited)
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");

        await runtime.SendAdmittedAsync(new SessionFact.Became("r1", SessionState.Stopped, limited ? AtLimit : null).ToMessage());

        if (limited)
        {
            var asked = await Begin(await Take(runtime, Start), "r2", reader: true, room: "r1");
            Assert.Contains(Notice, asked);
            await runtime.SendAdmittedAsync(new SessionFact.Closed("r2", Passing, Reader: Clean).ToMessage());
        }
        await RoomBack("r1");
        if (limited) await Answer(copies, await Take(copies, CopiesService.Return), new("copies.done@1", "room"));
        var held = await Settles(task, limited ? "done" : "person");
        Assert.Equal(limited ? "r2" : "r1", held.GetProperty("draft").GetProperty("reader").GetString());
        Assert.Equal(limited, held.GetProperty("notes").EnumerateArray().Any(n => n.GetProperty("text").GetString()!.Contains("replacement reader")));
    }

    // Runtime ended the writer's lease when Daoris opened again; Work starts another. A stop before that start is answered
    // must reach only the new writer, and Work goes on serving.
    [Fact]
    public async Task Stopping_while_a_lost_writer_is_replaced_stops_only_the_new_writer_and_Work_keeps_serving()
    {
        var task = await Leading("1");
        await Detach();
        await runtime.SendAdmittedAsync(new SessionFact.Closed("1", Failed: LeaseEnded).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        var again = await Take(runtime, Start);
        var restarting = await Ask("status", new { task });
        Assert.Equal("staffing", restarting.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, restarting.GetProperty("holder").ValueKind);
        await Ask("stop", new { task }, seat: "desktop");
        // The stop withdraws the start it can; a start that already won is stopped once it is answered.
        var m = again.Message.Message;
        await runtime.SendAdmittedAsync(new SessionFact.Requested("w2", (m.Attrs["role"] as Value.Text)!.V, new(), "/agent-home/copies/room",
            m.Body, null) { Lease = "room" }.ToMessage());
        var won = (await runtime.Acknowledge(again.Receipt, new(Started, "w2") { Attrs = Attrs.None.With("session", "w2") })
            .WaitAsync(until)).Verdict == Verdict.Admitted;
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Failed: "Stopped.").ToMessage());
        if (won)
        {
            var stop = await Take(runtime, Stop);
            Assert.Equal("w2", stop.Message.Message.Subject);
            await Answer(runtime, stop, new(CarriedOut, "w2"));
        }
        var giveBack = await Take(copies, CopiesService.Return);
        await Answer(copies, giveBack, new("copies.done@1", "room"));
        var other = await Open();
        Assert.Equal("ready", await Status(other));
        var stopped = await Ask("status", new { task });
        Assert.Equal(("ready", "stopped"), (stopped.GetProperty("status").GetString(), stopped.GetProperty("delivery").GetString()));
    }

    // Work answers the end of a lease alike whoever held it, whichever writers Runtime can carry over: it starts the next one itself in the same
    // checkout, never a new take.
    async Task<string> Lost(string task, string session, string lease, bool quickReply = false)
    {
        await Detach();
        await runtime.SendAdmittedAsync(new SessionFact.Closed(session, Failed: LeaseEnded).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        var start = await StartIn(lease, later: true);
        var m = start.Message.Message;
        Assert.Equal(lease, (m.Attrs["lease"] as Value.Text)?.V);
        Assert.Equal(("staffing", null), Held(await Ask("status", new { task })));
        var next = $"s-{start.Message.Seq}";
        await runtime.SendAdmittedAsync(new SessionFact.Requested(next, "maker", new(), $"/agent-home/copies/{lease}", m.Body, null)
            { Lease = lease, Task = task }.ToMessage());
        if (quickReply)
        {
            await WaitsOnPerson(next, 1, "I have the two totals. Include the average?");
            await PersonSays(next, 2, "Yes.");
        }
        await Answer(runtime, start, new(Started, next) { Attrs = Attrs.None.With("session", next) });
        await Holds(task, next);
        return next;
    }

    [Fact]
    public async Task A_project_writer_lost_to_a_restart_goes_on_in_the_same_checkout_and_its_submission_is_still_checked()
    {
        var (task, first) = await Staffed("one");
        var next = await Lost(task, first, "one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(next, "Added average.").ToMessage());
        await Unheld(task, "checking");
        await Pass(task);
        await Returned("one");
        await Unheld(task, "done");
        Assert.Equal(1, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == CopiesService.Take));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_writer_that_answered_between_restarts_is_not_a_third_consecutive_loss(bool beforeClaim)
    {
        var (task, id) = await Staffed("one");
        id = await Lost(task, id, "one");
        id = await Lost(task, id, "one", beforeClaim);
        if (!beforeClaim)
        {
            await WaitsOnPerson(id, 1, "I have the two totals. Include the average?");
            await PersonSays(id, 2, "Yes.");
        }
        Assert.Contains((await Ask("status", new { task })).GetProperty("notes").EnumerateArray(), n => n.GetProperty("text").GetString() == "Yes.");
        var next = await Lost(task, id, "one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(next, "Added average.").ToMessage());
        await Unheld(task, "checking");
        Assert.Equal(1, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == CopiesService.Take));
    }

    // The same loss twice is enough: a third waits on the person, saying where the work is, and nothing starts again.
    [Fact]
    public async Task A_project_writer_lost_a_third_time_waits_for_the_person_with_its_commits_in_the_checkout()
    {
        var (task, id) = await Staffed("one");
        // Quoting the notice in conversation must not count as a lost run.
        await runtime.SendAdmittedAsync(new SessionFact.Entered(id, new(1, Entry.Message,
            "The writer was lost when Daoris restarted. It starts again with the same request.", From: Person)).ToMessage());
        for (var i = 0; i < 2; i++) id = await Lost(task, id, "one");
        await Detach();
        await runtime.SendAdmittedAsync(new SessionFact.Closed(id, Failed: LeaseEnded).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        await Unheld(task, "ready");
        var note = (await Ask("status", new { task })).GetProperty("notes")[0].GetProperty("text").GetString();
        Assert.Contains("restart", note);
        Assert.Contains("checkout", note);
        clock.Now += FakeClock.Retry * 4;
        await Ask("status", new { task });
        Assert.Equal(3, Starts());
    }

    // A stop the person gave before Daoris quit still holds after it. A writer that goes on is asked to stop then, and a lost one is not replaced.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_writer_stopped_before_a_restart_stays_stopped_after_it(bool lost)
    {
        var (task, id) = await Staffed("one");
        await Ask("stop", new { task }, seat: "desktop");
        await Detach();
        if (lost) await runtime.SendAdmittedAsync(new SessionFact.Closed(id, Failed: LeaseEnded).ToMessage());
        await StartWork(bus.Attach(work.Consumer));
        if (!lost)
        {
            var stop = await Take(runtime, Stop);
            Assert.Equal(id, stop.Message.Message.Subject);
            await runtime.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());
            await Answer(runtime, stop, new(CarriedOut, id));
        }
        await Unheld(task, "ready");
        clock.Now += FakeClock.Retry * 4;
        await Ask("status", new { task });
        Assert.Equal(1, Starts());
    }

    // A start the person claimed that Runtime refuses twice for the same reason answers the claim with it, instead of
    // trying again for as long as the claim lasts.
    [Fact]
    public async Task A_claimed_start_refused_twice_for_the_same_reason_answers_the_claim_and_is_not_retried()
    {
        const string Why = "No cast is ready for the role maker.";
        var task = await Open();
        var staffing = Ask("claim", new { task }, refused: true);
        await HandOff(await Take(copies, CopiesService.Take), "one");
        await Answer(runtime, await StartIn("one"), new(Refused, task) { Text = Why });
        await Retry();
        await Answer(runtime, await Take(runtime, Start), new(Refused, task) { Text = Why });
        Assert.Contains(Why, (await staffing).GetString());
        clock.Now += FakeClock.Retry * 4;
        await Ask("status", new { task });
        Assert.Equal(2, Starts());
    }

    // A team, from settings alone: the lead's role names whom it may hand parts to and where they work. Nothing below
    // names a team in production; the roles and places are this test's.
    const string Camp = "掌握活动的集合、地点和结束安排。", Valley = "掌握接驳时刻、上客位置和班名。";
    static readonly object[] Delegations =
    [
        new { title = "活动安排", brief = "雨天场几点在哪儿集合、几点散场？", role = "events", workspace = "camp" },
        new { title = "接驳安排", brief = "雨天场散场后在哪儿搭哪班接驳车？", role = "rides", workspace = "valley" },
    ];

    // Whom a role's setting lets it hand work to, as Configuration writes it on the session: never spelled here.
    static string Target(string? workspace, string role, string? repository = null) =>
        Daoris.Configuration.Delegate.Target(workspace, role, repository)!;
    static readonly string Events = Target("camp", "events"), Rides = Target("valley", "rides");

    Task<Handle> Lead(string id, params string[] delegates) => Seated(id, [], delegates);

    async Task<Handle> Seated(string id, string[] place, string[] delegates)
    {
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("writer", Attrs.None.With("session", id)
            .With("place", Value.List(place)).With("delegates", Value.List(delegates))));
        return bus.Attach(child.Made!.Value);
    }

    // A delegate starts at once in a room of its own, in its own role and workspace, with only the words it was given.
    async Task<(string Brief, Message Start)> Delegate(string session)
    {
        var start = await Room(session);
        return (await Begin(start, session, room: session), start.Message.Message);
    }

    // Start the person's plain request in the writer's room.
    async Task<string> Leading(string session = "lead", string? workspace = null)
    {
        var task = await OpenWork(workspace);
        await Begin(await Room(), session);
        return task;
    }

    async Task<(string Task, string[] Parts)> Delegated(int parts = 2)
    {
        var task = await Leading();
        await using var lead = await Lead("lead", parts == 1 ? [Events] : [Events, Rides]);
        return (task, await HandedOut(task, lead, parts));
    }

    // The lead hands out the first parts of Delegations and each starts as d1, d2, ...
    async Task<string[]> HandedOut(string task, Handle lead, int parts = 2)
    {
        string[] ids = [.. (await Ask("split", new { task, children = Delegations[..parts] }, from: lead)).EnumerateArray().Select(Id)];
        for (var i = 1; i <= parts; i++) await Delegate($"d{i}");
        return ids;
    }

    // A session's turn ends, the lead's by default while its parts are out.
    async Task Yielded(string session = "lead", string? said = "已分头去问。") =>
        await runtime.SendAdmittedAsync(new SessionFact.Closed(session, said).ToMessage());

    // A part's session ends with its reply or failure, and its room, named by the session unless it went on in another's, goes back.
    async Task PartBack(string session, string? reply = null, string? failed = null, string? room = null)
    {
        await runtime.SendAdmittedAsync(new SessionFact.Closed(session, reply, Failed: failed).ToMessage());
        await RoomBack(room ?? session);
    }

    [Fact]
    public async Task A_lead_delegates_across_two_places_yields_its_seat_and_brings_the_replies_with_their_source_to_an_independent_reading()
    {
        await StartRecords();
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        await using var narrow = await Lead("lead", Events);
        // The lead's setting bounds what it may hand out; a refused split opens nothing.
        await Ask("split", new { task, children = Delegations }, from: narrow, refused: true);
        var ids = (await Ask("split", new { task, children = Delegations }, from: lead)).EnumerateArray().Select(Id).ToArray();
        Assert.Equal(2, ids.Length);

        var (campBrief, campStart) = await Delegate("d1");
        var (valleyBrief, valleyStart) = await Delegate("d2");
        Assert.Equal(("events", "camp"), (((Value.Text)campStart.Attrs["role"]!).V, ((Value.Text)campStart.Attrs["workspace"]!).V));
        Assert.Equal(("rides", "valley"), (((Value.Text)valleyStart.Attrs["role"]!).V, ((Value.Text)valleyStart.Attrs["workspace"]!).V));
        // A delegate gets the lead's question under the lead's name, never the person's words or the lead's other parts.
        Assert.StartsWith("[session:lead]\n雨天场几点", campBrief);
        Assert.DoesNotContain(Words, campBrief);
        Assert.DoesNotContain("接驳", campBrief);
        // A delegate reaches only its own part.
        await using var d1 = await Plain("d1");
        await Ask("status", new { task }, from: d1, refused: true);

        // The lead ends its turn while it waits: no session is held for the replies and nothing goes to a reader.
        await Yielded();
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));

        // The reply goes straight back: the delegate's room is returned, and no reader is seated for a part.
        await PartBack("d1", "17:45 蓝鲸厅集合，19:50 散场。");
        Assert.Equal("done", await Status(ids[0]));

        // A restart while one part is still out keeps the wait and the reply already given.
        await Restart();
        Assert.Equal("waiting", await Status(task));

        await PartBack("d2", "20:05 连廊西口，云雀号。");
        // Both back: the lead starts again in its own room with each reply and where it came from.
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains(Words, again);
        foreach (var said in (string[])["17:45 蓝鲸厅集合", "20:05 连廊西口", "events", "camp", "rides", "valley", "d1", "d2"])
            Assert.Contains(said, again);

        var reading = await Drafted("lead2", Notice, "r1");
        Assert.Contains("17:45 蓝鲸厅集合", reading);
        Assert.Contains("d2", reading);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("room");
        var done = await Ask("status", new { task });
        Assert.Equal(("done", "lead2", "r1"), (done.GetProperty("status").GetString(),
            done.GetProperty("draft").GetProperty("writer").GetString(), done.GetProperty("draft").GetProperty("reader").GetString()));
        // One reading for the whole request: lead, two parts, lead again and one reader; the parts were not each read.
        Assert.Equal(5, Starts());
    }

    // Files handed over with the request are kept as given beside the brief, each by its name: the writer and its reader get the
    // current text, a change can bring a new version of one, which replaces it by name and leaves the others, and the record
    // gives the same versions back after a restart. An empty file is a file.
    const string Tides = "date,high\n12-23,06:40\n", NewTides = "date,high\n12-23,07:15\n";
    static readonly object[] Given = [new { name = "tide.csv", text = Tides }, new { name = "note.txt", text = "" }];
    static readonly object[] NewTable = [new { name = "tide.csv", text = NewTides }];

    static (string?, string?, int)[] Materials(JsonElement task) => [.. task.GetProperty("materials").EnumerateArray()
        .Select(m => (m.GetProperty("name").GetString(), m.GetProperty("text").GetString(), m.GetProperty("revision").GetInt32()))];

    async Task<string> OpenWithMaterials() => (await Ask("open", new { title = "潮汐简讯", brief = Words, role = "writer", materials = Given },
        seat: "desktop")).GetProperty("id").GetString()!;

    [Fact]
    public async Task Materials_go_whole_to_the_writer_and_its_reader_and_a_change_replaces_one_by_name_across_a_restart()
    {
        var task = await OpenWithMaterials();
        var brief = await Begin(await Room(), "w1");
        Assert.StartsWith(Words, brief);
        Assert.Contains(Tides, brief);
        Assert.Contains("note.txt", brief);
        Assert.Contains(Tides, await Drafted("w1", Notice, "r1"));

        await Ask("redirect", new { task, text = Change, materials = NewTable }, seat: "desktop");
        Read[] both = [(await runtime.ReadAsync(until))!, (await runtime.ReadAsync(until))!];
        var stop = both.Single(r => r.Message.Message.Kind == Stop);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing).ToMessage());
        await Answer(runtime, stop, new(CarriedOut, "r1"));
        await RoomBack("r1");
        var again = await Begin(both.Single(r => r.Message.Message.Kind == Start), "w2");
        Assert.Contains(NewTides, again);
        Assert.DoesNotContain(Tides, again);
        Assert.Contains("note.txt", again);

        await Restart();
        var kept = await Ask("status", new { task });
        Assert.Equal(Words, kept.GetProperty("brief").GetString());
        Assert.Equal([("tide.csv", NewTides, 2), ("note.txt", "", 1)], Materials(kept));
        await using var lead = await Lead("w2", Events);
        var request = new { title = "Check", role = "events", workspace = "camp", brief = "Check the time.", materials = new[] { "tide.csv" } };
        await Ask("split", new { task, children = new[] { request } }, from: lead);
        var (asked, _) = await Delegate("station");
        Assert.Contains("tide.csv, version 2", asked);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", "Waiting for confirmation.").ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("station", "07:15").ToMessage());
        await RoomBack("station");
        var back = await Begin(await Take(runtime, Start), "w3");
        Assert.Contains("received tide.csv, version 2", back);
        var reading = await Drafted("w3", Notice, "r2");
        Assert.Contains("received tide.csv, version 2", reading);
        Assert.Contains(NewTides, reading);
        Assert.DoesNotContain(Tides, reading);
    }

    [Fact]
    public async Task An_assignment_keeps_the_selected_version_and_a_child_on_the_line_gets_only_what_it_names_too()
    {
        var task = Id(await Ask("open", new { repository = "lib", title = "Tables", brief = Words, role = "maker", materials = Given }));
        await Ask("redirect", new { task, text = Change, materials = NewTable }, seat: "desktop");
        var line = new { title = "Check", brief = "Read.", role = "maker", materials = new[] { "tide.csv", "tide.csv" } };
        var parts = await Ask("split", new { task, children = new object[] {
            new { line.title, line.brief, line.role, line.materials, workspace = "camp" }, line, new { line.title, line.brief, line.role }
        } });
        Assert.Equal([("tide.csv", NewTides, 2)], Materials(parts[0]));
        Assert.Equal(Materials(parts[0]), Materials(parts[1]));
        Assert.Empty(Materials(parts[2]));
    }

    // A lead hands a part only the files it names from its own task, by name; a name it does not have, or the same name twice in one
    // batch, is refused and opens nothing. A change with a new version reaches the lead still in its turn, with the new text, and the lead
    // sends that version on to the part it touches by its name alone.
    [Fact]
    public async Task A_lead_hands_a_part_only_the_materials_it_names_and_sends_a_new_version_on_by_name()
    {
        var twice = await Ask("open", new { brief = Words, materials = new[] { Given[0], Given[0] } }, refused: true);
        Assert.Contains("tide.csv", twice.GetString());
        var task = await OpenWithMaterials();
        await Begin(await Room(), "lead");
        await using var lead = await Lead("lead", Events, Rides);
        var openings = Openings();
        object Named(params string[] materials) =>
            new { title = "活动安排", brief = "雨天场几点在哪儿集合、几点散场？", role = "events", workspace = "camp", materials };
        var unknown = await Ask("split", new { task, children = new[] { Named("潮汐.csv") } }, from: lead, refused: true);
        Assert.Contains("潮汐.csv", unknown.GetString());
        Assert.Equal(openings, Openings());
        var part = Id((await Ask("split", new { task, children = new[] { Named("tide.csv"), Delegations[1] } }, from: lead))[0]);
        var (named, _) = await Delegate("d1");
        var (other, _) = await Delegate("d2");
        Assert.Contains(Tides, named);
        Assert.DoesNotContain("note.txt", named);
        Assert.DoesNotContain(Words, named);
        Assert.DoesNotContain(Tides, other);

        await Ask("redirect", new { task, text = Change, materials = NewTable }, seat: "desktop");
        var told = await Command(Say, "lead");
        Assert.Contains(Change, told.Body);
        Assert.Contains(NewTides, told.Body);
        await Ask("redirect", new { task = part, text = "按新表再核。", materials = new[] { new { name = "note.md" } } }, from: lead, refused: true);
        await Ask("redirect", new { task = part, text = "按新表再核。", materials = new[] { new { name = "tide.csv" } } }, from: lead);
        Assert.Contains(NewTides, (await Command(Say, "d1")).Body);
    }

    // Each change settles the versions it brings when it is made: a writer whose start was still on its way gets every change in
    // order with its own version, and the record keeps the same versions and who gave them.
    [Fact]
    public async Task Each_change_brings_its_own_version_to_a_writer_still_starting_and_to_the_record()
    {
        const string Third = "date,high\n12-23,07:40\n", Later = "再推迟一刻钟。";
        await StartRecords();
        var task = await OpenWithMaterials();
        var start = await Room();
        await Ask("redirect", new { task, text = Change, materials = NewTable }, seat: "desktop");
        await Ask("redirect", new { task, text = Later, materials = new[] { new { name = "tide.csv", text = Third } } }, seat: "desktop");
        await Begin(start, "w1");
        var told = (await Command(Say, "w1")).Body.Split("\n\n" + Later);
        Assert.StartsWith(Change, told[0]);
        Assert.Contains("tide.csv, version 2", told[0]);
        Assert.Contains(NewTides, told[0]);
        Assert.Contains("tide.csv, version 3", told[1]);
        Assert.Contains(Third, told[1]);
        var changes = (await Ask("record", new { task, kind = "notes" })).GetProperty("entries").EnumerateArray()
            .Select(e => e.GetProperty("note"))
            .Where(n => n.TryGetProperty("action", out var action) && action.GetString() == "redirect")
            .Select(n => Assert.Single(n.GetProperty("materials").EnumerateArray()))
            .Select(m => (m.GetProperty("revision").GetInt32(), m.GetProperty("from").GetString())).ToArray();
        Assert.Equal([(3, Person), (2, Person)], changes);
    }

    // A landing under way cannot be taken back. The change goes on from what landed, and only then does the lead hear.
    [Fact]
    public async Task A_part_told_of_a_new_version_while_it_lands_goes_on_from_what_landed_before_its_lead_hears()
    {
        await RegisterSite();
        var task = await OpenWithMaterials();
        await Begin(await Room(), "lead");
        await using var lead = await Lead("lead", Target("web", "builder", "site"));
        var page = new { title = "雨天路线页", brief = Page, role = "builder", repository = "site", materials = new[] { "tide.csv" } };
        var part = Id((await Ask("split", new { task, children = new[] { page } }, from: lead))[0]);
        Assert.Contains("tide.csv, version 1", await SiteBuilder("page", "b1"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", "已请网站改页。").ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b1", Built).ToMessage());
        var landing = await Accept(part);
        await Ask("redirect", new { task = part, text = Change, materials = NewTable }, seat: "desktop");
        await Landed(part, landing, "c0ffee");
        await Returned("page");
        var again = await SiteBuilder("page2", "b2");
        foreach (var said in (string[])["tide.csv, version 2", Change, Built, "c0ffee"]) Assert.Contains(said, again);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b2", "活动页已按新潮汐表改。").ToMessage());
        await Landed(part, await Accept(part));
        await Returned("page2");
        var back = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("received tide.csv, version 2", back);
        Assert.DoesNotContain(Built, back);
        Assert.Equal(4, Starts());
    }

    static int Times(string text, string part) => text.Split(part).Length - 1;
    int Openings() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == "task.opened@1");

    // The person answers the lead in its own session with an ordinary send: those words go on with the request, in order, to the
    // lead's next start once its part came back, to its independent reader and into the task's record, across a restart. They are
    // not a change of the request, so the part out still answers it; Work's own words to the session, and what the person tells a
    // part in the part's session, do not reach the lead as the person's.
    [Fact]
    public async Task What_the_person_tells_the_lead_in_its_session_goes_on_to_the_next_lead_its_reader_and_the_record()
    {
        const string Said = "雨天场照常办，地点改到二楼。";
        const string Aside = "只问你：蓝鲸厅能坐几个人？";
        await StartRecords();
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        // The person answers a question the writer asked, so its claim is on record first.
        while (Held(await Ask("status", new { task })).Item2 != "lead") await Task.Yield();
        await runtime.SendAdmittedAsync(new SessionFact.Entered("lead", new(3, Entry.Message, Said, From: Person) { Seat = "desktop" }).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Entered("lead", new(4, Entry.Message, "Work's own words", From: "service:work")).ToMessage());
        await Ask("split", new { task, children = new[] { Delegations[0] } }, from: lead);
        var (brief, _) = await Delegate("d1");
        Assert.DoesNotContain(Said, brief);
        await runtime.SendAdmittedAsync(new SessionFact.Entered("d1", new(3, Entry.Message, Aside, From: Person)).ToMessage());
        await Yielded(said: "等活动那边回话。");

        await Restart();
        await PartBack("d1", "17:45 蓝鲸厅集合，19:50 散场。");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Equal(1, Times(again, Said));
        Assert.True(again.IndexOf(Said) < again.IndexOf("17:45 蓝鲸厅集合"));
        Assert.DoesNotContain("before the latest change", again);
        Assert.DoesNotContain(Aside, again);
        Assert.DoesNotContain("Work's own words", again);

        var reading = await Drafted("lead2", Notice, "r1");
        Assert.Contains(Said, reading);
        Assert.DoesNotContain(Aside, reading);
        var page = await Ask("record", new { task, kind = "notes" });
        Assert.Equal([Said], page.GetProperty("entries").EnumerateArray()
            .Where(e => e.GetProperty("note").GetProperty("author").GetString() == Person)
            .Select(e => e.GetProperty("note").GetProperty("text").GetString()));
    }

    [Fact]
    public async Task A_chain_can_revisit_a_role_for_a_new_question_but_cannot_repeat_an_assignment()
    {
        await Delegated(1);
        await using var events = await Lead("d1", Rides, Events);
        var why = await Ask("split", new { children = Delegations[..1] }, from: events, refused: true);
        Assert.Contains("events in camp", why.GetString());

        var question = new { title = "接驳", brief = "雨天场散场后几点有车？", role = "rides", workspace = "valley" };
        await Ask("split", new { children = new[] { question } }, from: events);
        await Delegate("d2");
        await using var rides = await Lead("d2", Events);
        var count = Openings();
        // A real return to an earlier assignment refuses the whole list.
        var lookup = question with { role = "events", workspace = "camp" };
        await Ask("split", new { children = new[] { lookup, Delegations[0] } }, from: rides, refused: true);
        Assert.Equal(count, Openings());

        // The events desk organised the outing. It has yet to answer the shuttle question.
        await Ask("split", new { children = new[] { lookup } }, from: rides);
        var (brief, _) = await Delegate("d3");
        Assert.Contains(question.brief, brief);
        await using var desk = await Lead("d3", Rides);
        await Ask("split", new { children = new[] { question } }, from: desk, refused: true);
        Assert.Equal(count + 1, Openings());

        await Ask("note", new { text = "内部电话" }, from: rides);
        await Yielded();
        await Yielded("d1");
        await Yielded("d2");
        await PartBack("d3", "场馆台账：末班车为 20:05。");
        await Begin(await Take(runtime, Start), "rides2", room: "d2");
        await PartBack("rides2", "20:05，西口发车。", room: "d2");
        await Begin(await Take(runtime, Start), "events2", room: "d1");
        await PartBack("events2", "可赶上接驳。", room: "d1");
        await Begin(await Take(runtime, Start), "lead2");
        await Restart();
        var reading = await Drafted("lead2", Notice, "reader");
        Assert.Contains("rides in valley", reading);
        Assert.Equal(1, Times(reading, "场馆台账"));
        Assert.Equal(1, Times(reading, "西口发车"));
        Assert.DoesNotContain("内部电话", reading);
    }

    // A part cannot answer its lead with the lead's own question. It is told what to do instead, however far up the question came from, and the same
    // words may still go to someone who has not been asked.
    [Fact]
    public async Task A_part_cannot_hand_the_request_it_was_given_back_up_the_chain_unchanged()
    {
        await Delegated(1);
        await using var events = await Lead("d1", Rides, Events);
        async Task Returns(Handle from, object request, string to)
        {
            var before = Openings();
            var why = (await Ask("split", new { children = new[] { request } }, from: from, refused: true)).GetString()!;
            Assert.Contains($"Handing {to} this request word for word sends it back up the chain", why);
            Assert.Contains("Answer it with what you have, or ask a narrower question.", why);
            Assert.Equal(before, Openings());
        }
        await Returns(events, Delegations[0], "events in camp");

        var asked = new { title = "接驳", brief = "雨天场散场后几点有车？", role = "rides", workspace = "valley" };
        await Ask("split", new { children = new[] { asked } }, from: events);
        await Delegate("d2");
        await using var rides = await Lead("d2", Events, Rides, Target("camp", "food"));
        await Returns(rides, asked, "rides in valley");
        await Returns(rides, Delegations[0], "events in camp");
        // A new title makes no new question.
        await Returns(rides, asked with { title = "再问一次" }, "rides in valley");

        var before = Openings();
        await Ask("split", new { children = new[] { asked with { role = "food", workspace = "camp" }, asked with { brief = "蓝鲸厅几点关门？" } } }, from: rides);
        Assert.Equal(before + 2, Openings());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reply_nobody_read_starts_the_next_writer_with_it_and_one_that_was_read_is_not_told_again(bool read)
    {
        var (task, holder) = await Staffed("site");
        await using var lead = await Seated(holder, [Scope.Repository("lib").Name], [Events]);
        await HandedOut(task, lead, 1);
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await Receive(await Take(runtime, Say));
        await Restart();
        if (read) await runtime.SendAdmittedAsync(new SessionFact.TurnStarted(holder, 1, 2, 5).ToMessage());

        var line = Id((await Ask("split", new { task, children = Parts[..1] }, from: lead))[0]);
        if (!read)
        {
            await Yielded(holder);
            var start = await StartIn("site", later: true);
            Assert.Equal(1, Times(start.Message.Message.Body, "蓝鲸厅"));
            Assert.Contains($"Task {line}", start.Message.Message.Body);
            return;
        }
        await Ask("stop", new { task = line }, seat: "desktop");
        var wake = await Command(Say, holder);
        Assert.Contains($"Task {line}", wake.Body);
        Assert.DoesNotContain("蓝鲸厅", wake.Body);
    }

    // A lead that hands out again, word for word to the same role at the same place, a request a part already answered is told
    // to use that answer or to send the same part on, which is how the person's wish to ask again reaches it.
    [Fact]
    public async Task A_lead_cannot_hand_out_an_answered_request_again_and_sends_that_part_on_instead()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Target("valley", "events"));
        var before = Openings();
        await Ask("split", new { task, children = new[] { Delegations[0], Delegations[0] } }, from: lead, refused: true);
        Assert.Equal(before, Openings());
        var ids = await HandedOut(task, lead, 1);
        await Yielded(said: "等活动那边回话。");
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await Begin(await Take(runtime, Start), "lead2");
        await using var lead2 = await Lead("lead2", Events, Target("valley", "events"));

        var openings = Openings();
        var why = await Ask("split", new { task, children = new[] { Delegations[0] } }, from: lead2, refused: true);
        Assert.Contains(ids[0], why.GetString());
        Assert.Contains("answer", why.GetString());
        Assert.Contains("with redirect, if you have the tool", why.GetString());
        Assert.Equal(openings, Openings());
        // The same question at another place is another hand-off.
        await Ask("split", new { task, children = new[] { new { title = "活动安排", brief = "雨天场几点在哪儿集合、几点散场？", role = "events", workspace = "valley" } } }, from: lead2);
        await runtime.SendAdmittedAsync(new SessionFact.Entered("lead2", new(3, Entry.Message, "活动那边换人了，再问一次。", From: Person)).ToMessage());
        await Ask("redirect", new { task = ids[0], text = "换了负责人，请再答一次。" }, from: lead2);
        Assert.Equal((openings + 1, "staffing"), (Openings(), await Status(ids[0])));
    }

    // A part that fails comes back to the lead as a failure it can act on, never a wait that hangs.
    [Fact]
    public async Task A_failed_part_wakes_the_lead_with_the_reason()
    {
        var (task, _) = await Delegated();
        await Yielded();
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await PartBack("d2", failed: "the driver could not sign in");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("the driver could not sign in", again);
        Assert.Contains("17:45 蓝鲸厅集合", again);
    }

    // The runtime commands a step sends, answered as carried out, whatever their order.
    async Task<Message[]> Carried(int count)
    {
        var sent = new List<Message>();
        for (var i = 0; i < count; i++)
        {
            var read = Assert.IsType<Read>(await runtime.ReadAsync(until));
            sent.Add(read.Message.Message);
            await Answer(runtime, read, new(read.Message.Message.Kind == Say ? Queued : CarriedOut, read.Message.Message.Subject));
        }
        return [.. sent];
    }

    async Task Receive(Read call, int entry = 5)
    {
        var message = call.Message.Message;
        await runtime.SendAdmittedAsync(new SessionFact.Entered(message.Subject, new(entry, Entry.Message, message.Body,
            From: "service:work") { OperationId = message.Key }).ToMessage());
        await Answer(runtime, call, new(Queued, message.Subject));
    }

    // The next words Work sends a session, taken up by it.
    async Task<string> Told(string session)
    {
        var call = await Take(runtime, Say);
        Assert.Equal(session, call.Message.Message.Subject);
        await Receive(call);
        await runtime.SendAdmittedAsync(new SessionFact.Taken(session, 5).ToMessage());
        return call.Message.Message.Body;
    }

    [Fact]
    public async Task A_reader_can_check_which_quoted_notes_the_writer_recorded_without_seeing_its_other_notes()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        foreach (var text in new[] { "分拣种子", "我的备忘", "分装纸袋" })
            await Ask("note", new { task, text }, from: lead);
        // The person's note is part of the request, not one of the writer's own.
        await Ask("note", new { task, text = "清点工具" }, seat: "desktop");
        await Told("lead");
        var reading = await Drafted("lead", "登记了分装纸袋、分拣种子、清点工具。", "r1");
        Assert.Contains(Of("清点工具"), reading);
        Assert.Contains("[Recorded notes in order]\n分拣种子\n分装纸袋\n\nResult", reading);
        Assert.DoesNotContain("我的备忘", reading);
    }

    [Fact]
    public async Task The_last_reply_reaches_a_lead_still_in_its_session_and_the_turn_it_starts_can_finish_the_request()
    {
        var (task, _) = await Delegated();
        await runtime.SendAdmittedAsync(new SessionFact.Became("lead", SessionState.WaitingOnPerson).ToMessage());
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await PartBack("d2", "20:05 连廊西口。");
        while (await Status(task) == "waiting") await Task.Yield();
        Assert.Single(store.Broadcasts(0, long.MaxValue), m => m.Kind == "task.offered@1");
        var reply = await Take(runtime, Say);
        var message = reply.Message.Message;
        Assert.Equal("lead", message.Subject);
        Assert.Equal(Value.Of("next"), message.Attrs["delivery"]);
        Assert.Contains("17:45 蓝鲸厅集合", message.Body);
        Assert.Contains("20:05 连廊西口", message.Body);
        await Receive(reply);
        await Restart();
        await runtime.SendAdmittedAsync(new SessionFact.TurnStarted("lead", 1, 2, 5).ToMessage());
        await Drafted("lead", Notice, "r1");
        Assert.Equal(4, Starts());
    }

    // Seen on a real run: the parts answered while the lead was still up, and the lead's hand_back, which only said it had
    // handed the parts out, went to the reader as the result. A turn that handed parts out is never a draft, whenever the
    // replies come; the lead starts again once, with every reply.
    [Fact]
    public async Task Replies_back_before_the_lead_yields_start_one_lead_with_them_and_the_yield_is_never_read()
    {
        var (task, _) = await Delegated();
        await PartBack("d1", "17:45 蓝鲸厅集合，19:50 散场。");
        await PartBack("d2", "20:05 连廊西口，云雀号。");
        await Receive(await Take(runtime, Say));
        // The driver takes a newer direction live while the replies still await their turn.
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        await Receive(await Take(runtime, Say), 6);
        await runtime.SendAdmittedAsync(new SessionFact.Taken("lead", 6).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", "我已派工，在等回复。").ToMessage());
        Assert.Equal("staffing", await Status(task));
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("17:45 蓝鲸厅集合", again);
        Assert.Contains("20:05 连廊西口", again);
        Assert.False((await Ask("status", new { task })).TryGetProperty("draft", out var draft) && draft.ValueKind != JsonValueKind.Null);
        await Drafted("lead2", Notice, "r1");
        Assert.Equal(5, Starts());
    }

    // The same run's other half, with a single part: the person changes the request while the lead is still up, and its turn ends before it reads
    // the change. The next lead starts with it at once; the part works on, and its answer is told as one to the old request.
    [Fact]
    public async Task A_change_the_lead_never_read_starts_the_next_lead_with_it_while_its_part_works_on()
    {
        var (task, ids) = await Delegated(1);
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        var told = Assert.Single(await Carried(1));
        Assert.Equal((Say, "lead"), (told.Kind, told.Subject));
        Assert.StartsWith(Change, told.Body);
        Assert.Contains($"Task {ids[0]}", told.Body);
        await Yielded(said: "我已派工，在等回复。");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains(Change, again);
        Assert.Contains($"Task {ids[0]}", again);
        await PartBack("d1", "18:10 松塔门集合。");
        Assert.Contains("18:10 松塔门集合。\n(It answers what was asked before the latest change.)", await Told("lead2"));
        await Drafted("lead2", Notice, "r1");
        Assert.Equal(4, Starts());
    }

    // The person's stop of the request is an ordinary stop: it reaches the parts still out though the lead has yielded,
    // nothing starts again when they come back, and the lead's room goes back.
    [Fact]
    public async Task Stopping_a_request_whose_lead_yielded_stops_its_parts_and_starts_nothing_again()
    {
        var (task, ids) = await Delegated();
        await Yielded();
        await Ask("stop", new { task }, seat: "desktop");
        Assert.Equal([(Stop, "d1"), (Stop, "d2")], (await Carried(2)).Select(m => (m.Kind, m.Subject)).Order());
        // The lead's room goes back at once; it has no session left to end.
        await RoomBack("room");
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await PartBack("d2");
        foreach (var part in ids)
            Assert.Equal("abandoned", await Status(part));
        var stopped = await Ask("status", new { task });
        Assert.Equal(("ready", "stopped"), (stopped.GetProperty("status").GetString(), stopped.GetProperty("delivery").GetString()));
        Assert.Equal(3, Starts());
    }

    // A pause holds the lead, not the parts already at work: their replies wait for the resume, which starts the lead once.
    [Fact]
    public async Task A_paused_request_keeps_its_parts_replies_and_its_resume_starts_the_lead_with_them()
    {
        var (task, _) = await Delegated();
        await Yielded();
        await Ask("pause", new { task }, seat: "desktop");
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await PartBack("d2", "20:05 连廊西口。");
        // A restart keeps the held lead, its replies and what its resume owes.
        await Restart();
        var held = await Ask("status", new { task });
        Assert.Equal(("ready", null, true), (held.GetProperty("status").GetString(), held.GetProperty("holder").GetString(), held.GetProperty("paused").GetBoolean()));
        await Ask("resume", new { task }, seat: "desktop");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("17:45 蓝鲸厅集合", again);
        Assert.Contains("20:05 连廊西口", again);
        Assert.Equal(4, Starts());
    }

    // A part Work cannot start, with a room or without one, comes back to its lead as a failure with the reason;
    // the lead is never left waiting on a part that sits ready for no one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_part_that_cannot_start_comes_back_failed_and_wakes_its_lead(bool hasRoom)
    {
        const string Why = "No cast is ready for the role events.";
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        var part = Id((await Ask("split", new { task, children = Delegations[..1] }, from: lead))[0]);
        await Yielded();
        if (hasRoom)
        {
            await Answer(runtime, await Room("d1"), new(Refused, part) { Text = Why });
            await Retry();
            await Answer(runtime, await Take(runtime, Start), new(Refused, part) { Text = Why });
            await RoomBack();
        }
        else
        {
            await Answer(copies, await Take(copies, CopiesService.Take), new(Refused, part) { Text = Why });
            await Retry();
            await Answer(copies, await Take(copies, CopiesService.Take), new(Refused, part) { Text = Why });
        }
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains(Why, again);
        Assert.Equal("abandoned", await Status(part));
        await Drafted("lead2", "活动安排待确认。", "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack();
        Assert.Equal("done", await Status(task));
    }

    // A part that handed out parts of its own and yielded has no session to stop: what it handed out is stopped, it goes back to its lead, and
    // its lead starts at once to go on without it.
    [Fact]
    public async Task A_stop_reaches_through_a_part_that_yielded_and_its_lead_starts_again()
    {
        var (_, ids) = await Delegated(1);
        await using var middle = await Lead("d1", Rides);
        var below = Id((await Ask("split", new { task = ids[0], children = Delegations[1..] }, from: middle))[0]);
        await Delegate("c1");
        await Yielded("d1", "已转交接驳。");
        await Yielded();
        await Ask("stop", new { task = ids[0] }, seat: "desktop");
        Assert.Equal([(Stop, "c1")], (await Carried(1)).Select(m => (m.Kind, m.Subject)));
        await RoomBack("d1");
        Assert.Contains($"Task {ids[0]}", await Begin(await Take(runtime, Start), "lead2"));
        await PartBack("c1", "20:40 石桥南站，鹭羽号。");
        Assert.Equal(("abandoned", "abandoned"), (await Status(ids[0]), await Status(below)));
        // Nobody is left to use the late answer.
        Assert.Equal((4, 0), (Starts(), Sent(Say)));
    }

    // A stop after a pause ends a lead whose parts all came back while it was held: it is stopped and its room goes back.
    [Fact]
    public async Task Stopping_a_paused_lead_after_its_parts_came_back_stops_it_and_gives_its_room_back()
    {
        var (task, _) = await Delegated(1);
        await Yielded();
        await Ask("pause", new { task }, seat: "desktop");
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await Ask("stop", new { task }, seat: "desktop");
        await RoomBack();
        var stopped = await Ask("status", new { task });
        Assert.Equal(("ready", "stopped", false), (stopped.GetProperty("status").GetString(), stopped.GetProperty("delivery").GetString(),
            stopped.GetProperty("paused").GetBoolean()));
        Assert.Equal(2, Starts());
    }

    // A stop is on record before the lead's session has ended: what the lead still sends cannot hand out more work.
    [Fact]
    public async Task A_lead_being_stopped_cannot_hand_out_parts()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        await Ask("stop", new { task }, seat: "desktop");
        await Take(runtime, Stop);
        await Ask("split", new { task, children = Delegations[..1] }, from: lead, refused: true);
        Assert.Equal(1, Openings());
    }

    // A reply given for the old request stays the old request's even when its room comes back after the change.
    [Fact]
    public async Task A_reply_given_before_a_change_is_marked_though_its_room_came_back_after_it()
    {
        var (task, _) = await Delegated();
        await Yielded();
        await runtime.SendAdmittedAsync(new SessionFact.Closed("d1", "18:10 松塔门集合。").ToMessage());
        var held = await Take(copies, CopiesService.Return);
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        Assert.Contains(Change, await Begin(await Take(runtime, Start), "lead2"));
        await Answer(copies, held, new("copies.done@1", "d1"));
        await PartBack("d2", "20:05 连廊西口。");
        Assert.Contains("18:10 松塔门集合。\n(It answers what was asked before the latest change.)", (await Command(Say, "lead2")).Body);
    }

    [Fact]
    public async Task Changing_the_request_starts_its_lead_though_a_part_paused_before_its_room_arrived()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        var part = Id((await Ask("split", new { task, children = Delegations[..1] }, from: lead))[0]);
        var take = await Take(copies, CopiesService.Take);
        await Ask("pause", new { task = part }, seat: "desktop");
        Assert.True(take.Ended.IsCancellationRequested);
        Assert.True((await Settles(part, "ready")).GetProperty("paused").GetBoolean());
        await Yielded();
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains(Change, again);
        Assert.Contains($"Task {part} (活动安排): events in camp, paused.", again);
        Assert.Contains("stop one that is no longer needed, if you have the tools.", again);
    }

    [Fact]
    public async Task A_paused_part_owes_an_answer_until_it_resumes()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        var ids = await HandedOut(task, lead);
        await Ask("pause", new { task = ids[0] }, seat: "desktop");
        Assert.Equal([(Stop, "d1")], (await Carried(1)).Select(m => (m.Kind, m.Subject)));
        var count = Openings();
        await Ask("split", new { task, children = Delegations[..1] }, from: lead, refused: true);
        Assert.Equal(count, Openings());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("d1").ToMessage());
        Assert.True((await Settles(ids[0], "ready")).GetProperty("paused").GetBoolean());
        await Yielded();
        await PartBack("d2", "20:05 连廊西口。");
        await Ask("resume", new { task = ids[0] }, seat: "desktop");
        await Begin(await Take(runtime, Start), "resumed", room: "d1");
        await PartBack("resumed", "17:45 蓝鲸厅集合。", room: "d1");
        Assert.Contains("17:45 蓝鲸厅集合", await Begin(await Take(runtime, Start), "lead2"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_person_can_stop_one_part_and_redirect_another_and_the_turn_that_reads_it_can_finish(bool live)
    {
        var (task, ids) = await Delegated();
        await Yielded();
        await Ask("redirect", new { task = ids[1], text = Change }, seat: "desktop");
        var call = await Take(runtime, Say);
        var message = call.Message.Message;
        Assert.Equal(("d2", Change), (message.Subject, message.Body));
        Assert.Null(message.Attrs["delivery"]);
        await Receive(call);
        SessionFact read = live ? new SessionFact.Taken("d2", 5) : new SessionFact.TurnStarted("d2", 1, 2, 5);
        await runtime.SendAdmittedAsync(read.ToMessage());
        await PartBack("d2", "20:05 连廊西口，云雀号。");
        await Ask("stop", new { task = ids[0] }, seat: "desktop");
        Assert.Equal([(Stop, "d1")], (await Carried(1)).Select(m => (m.Kind, m.Subject)));
        await PartBack("d1");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("came back abandoned: stopped by the person.", again);
        Assert.Contains(Change, again);
        Assert.Contains("20:05 连廊西口", again);
    }

    // Plain work waits on its own workspace's requests (note 209). Another workspace's is another project's.
    [Fact]
    public async Task Plain_work_cannot_wait_on_another_projects_request()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        var other = await OpenWork("camp");
        await Ask("wait", new { task, tasks = new[] { other } }, from: lead, refused: true);
        Assert.Equal("working", await Status(task));
    }

    // One request across kinds of project. The site is a registered repository in a workspace of its own; the events group has
    // only a room. Whoever leads, a part works where it is sent, under that place's role and requirements, and what comes back
    // to the lead is what that work actually produced.
    const string Page = "把活动页的雨天集合地点改成蓝鲸厅，写明 19:50 散场。";
    const string Built = "活动页已改：雨天在蓝鲸厅集合，19:50 散场。";
    const string Hours = "散场时间以活动组为准，先不写。";
    static readonly object Site = new { title = "雨天路线页", brief = Page, role = "builder", repository = "site" };

    async Task RegisterSite() => await config.SendAdmittedAsync(new(ConfigurationService.Loaded, "settings")
    {
        Body = JsonSerializer.Serialize(new { repositories = new[] { new Repository("lib", "/work", "line", null),
            new Repository("site", "/work/site", "main", "web") } }, Wire),
    });

    [Fact]
    public async Task A_workspace_assignment_reuses_a_site_or_creates_and_registers_a_new_one_before_checkout()
    {
        await config.DeclareAndJoinAsync("config", [ConfigurationService.Write], 1, FakeClock.Lease, until: until);
        await RegisterSite();
        var task = await Leading();
        await using var lead = await Lead("lead", Daoris.Configuration.Delegate.ProjectsTarget("web", "builder")!);
        object Part(string repository, bool create = false) =>
            new { title = "改页", brief = Page, role = "builder", workspace = "web", repository, create };
        var missing = await Ask("split", new { task, children = new[] { Part("sight") } }, from: lead, refused: true);
        Assert.Contains("site", missing.GetString());
        await Ask("split", new { task, children = new[] { Part("..", true) } }, from: lead, refused: true);
        // A workspace override cannot bring lib into web. Neither part of the refused batch starts.
        await Ask("split", new { task, children = new[] { Part("other-site", true), Part("lib", true) } }, from: lead, refused: true);

        await Ask("split", new { task, children = new[] { Site } }, from: lead);
        await SiteBuilder("listed", "existing");
        var unnamed = new { title = "新页", brief = Page, role = "builder", workspace = "web", create = true };
        var why = await Ask("split", new { task, children = new[] { unnamed } }, from: lead, refused: true);
        Assert.Contains("repository", why.GetString());

        var made = Id((await Ask("split", new { task, children = new[] { Part("notes", true) } }, from: lead))[0]);
        var init = await Take(copies, CopiesService.Init);
        Assert.Equal("notes", init.Message.Message.Subject);
        Assert.Equal("web", init.Message.Message.Text);
        var declaration = JsonElement.Parse(init.Message.Message.Body);
        Assert.Equal("reader", declaration.GetProperty("checks")[0].GetProperty("role").GetString());
        Assert.Equal("git:local", declaration.GetProperty("delivery").GetProperty("land").GetString());
        await Detach();
        clock.Now += TimeSpan.FromMilliseconds(50);
        await StartWork(bus.Attach(work.Consumer));
        const string folder = "/agent-home/projects/notes";
        await Answer(copies, init, new(CopiesService.Done, "notes") { Text = folder });
        var write = await Take(config, ConfigurationService.Write);
        var m = write.Message.Message;
        Assert.Equal(("repositories/notes", ""), ((m.Attrs["scope"] as Value.Text)?.V, (m.Attrs["replaces"] as Value.Text)?.V));
        var registration = JsonElement.Parse(m.Body);
        await Detach();
        clock.Now += TimeSpan.FromMilliseconds(50);
        await StartWork(bus.Attach(work.Consumer));
        Assert.Equal((folder, "web"), (registration.GetProperty("repositoryFolder").GetString(), registration.GetProperty("workspace").GetString()));
        await Answer(config, write, new(ConfigurationService.Written, m.Subject) { Body = """{"inForce":false}""", Text = "Reload failed" });
        await Retry();
        var retry = await Take(config, ConfigurationService.Write);
        await config.SendAdmittedAsync(new(ConfigurationService.Changed, "settings")
        {
            Body = JsonSerializer.Serialize(new { repositories = new[] { new Repository("notes", folder, "main", "web") } }, Wire),
        });
        await Answer(config, retry, new(ConfigurationService.Refused, m.Subject) { Text = "The file is already there" });
        var take = JsonSerializer.Deserialize<CopyRequest>((await Take(copies, CopiesService.Take)).Message.Message.Body, Wire)!;
        Assert.Equal((folder, "main"), (take.Repository, take.Branch));
        Assert.Equal("notes", (await Ask("status", new { task = made })).GetProperty("repository").GetString());
    }

    // The site's part starts at once in a checkout of the site's registration, as its builder, with the words it was handed.
    async Task<string> SiteBuilder(string lease, string session)
    {
        var take = await Take(copies, CopiesService.Take);
        var request = JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!;
        Assert.Equal(("/work/site", "main", false), (request.Repository, request.Branch, request.Detached));
        await Answer(copies, take, new("copies.done@1", request.Task) { Body = JsonSerializer.Serialize(
            new CopyLease(lease, "/work/site", request.Task, $"/agent-home/copies/{lease}", $"daoris/{request.Task}", "main", "tip"), Wire) });
        var start = await Take(runtime, Start);
        var m = start.Message.Message;
        Assert.Equal(["builder", "site", "web", $"/agent-home/copies/{lease}"],
            new[] { "role", "repository", "workspace", "folder" }.Select(k => (m.Attrs[k] as Value.Text)?.V));
        await runtime.SendAdmittedAsync(new SessionFact.Requested(session, "builder", new("web", "site"), $"/agent-home/copies/{lease}",
            m.Body, null) { Lease = lease }.ToMessage());
        await Answer(runtime, start, new(Started, session) { Attrs = Attrs.None.With("session", session) });
        return m.Body;
    }

    [Theory]
    [InlineData("land")]
    [InlineData("crossed")]
    [InlineData("pausedLanding")]
    [InlineData("readyToLand")]
    [InlineData("checking")]
    [InlineData("blocked")]
    [InlineData("abandon")]
    [InlineData("pause")]
    public async Task A_plain_request_has_its_page_changed_in_the_site_and_goes_on_with_only_what_landed(string at)
    {
        await RegisterSite();
        var task = await Leading();
        // The setting names the site's builder; that role in that workspace with no repository is someone else.
        await using var narrow = await Lead("lead", Target("web", "builder"));
        await Ask("split", new { task, children = new[] { Site } }, from: narrow, refused: true);
        await using var lead = await Lead("lead", Target("web", "builder", "site"));
        var part = Id((await Ask("split", new { task, children = new[] { Site } }, from: lead))[0]);
        var brief = await SiteBuilder("page", "b1");
        Assert.StartsWith("[session:lead]\n" + Page, brief);
        Assert.DoesNotContain(Words, brief);
        Assert.Contains(Team.Submission, brief);
        // The lead steers the change it handed out, though its own place holds no repository.
        await Ask("redirect", new { task = part, text = Hours }, from: lead);
        Assert.Equal(Hours, await Told("b1"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", "已请网站改页。").ToMessage());

        // The site's checks read what its builder was asked, and the lead waits for what they and the site's landing decide.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b1", Built).ToMessage());
        var proof = await Accept(part);
        var read = JsonElement.Parse(proof.Body).GetProperty("brief").GetString()!;
        Assert.Contains(Page, read);
        Assert.Contains(Hours, read);
        const string Unchecked = "The checks could not run at the site's head.";
        if (at is "land" or "crossed" or "readyToLand" or "pausedLanding")
        {
            await delivery.SendAdmittedAsync(new("delivery.candidate@1", part) { Re = proof.Re,
                Body = """{"commit":"c0ffee","tree":"checked","head":"base","checks":[]}""" });
            await delivery.SendAdmittedAsync(new("delivery.finished@1", part) { Re = proof.Re, Body = "readyToLand" });
            Assert.Equal("readyToLand", await Status(part));
        }
        if (at is "pause" or "pausedLanding")
        {
            await Ask("pause", new { task = part }, seat: "desktop");
            if (at == "pausedLanding") await Ask("redirect", new { task = part, text = Change }, seat: "desktop");
            else await delivery.SendAdmittedAsync(new("delivery.finished@1", part) { Re = proof.Re, Body = "stopped" });
        }
        await Restart();
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));
        if (at is "pause" or "pausedLanding")
        {
            // An interrupted check or a changed request needs its writer on resume, even after a restart.
            var held = await Ask("status", new { task = part });
            Assert.True(held.GetProperty("paused").GetBoolean());
            Assert.Equal(at == "pause" ? "ready" : "readyToLand", held.GetProperty("status").GetString());
            await Ask("resume", new { task = part }, seat: "desktop");
            Assert.Equal("staffing", await Status(part));
            var resumed = (await Take(runtime, Start)).Message.Message;
            Assert.Equal(("builder", "/agent-home/copies/page"), (((Value.Text)resumed.Attrs["role"]!).V, ((Value.Text)resumed.Attrs["folder"]!).V));
            Assert.Contains(at == "pause" ? Hours : Change, resumed.Body);
            return;
        }
        if (at == "abandon")
        {
            await Ask("status", new { task, status = "abandoned" }, seat: "desktop");
            Assert.Equal(1, Sent(Daoris.Delivery.DeliveryProtocol.Cancelled));
            return;
        }
        if (at is "readyToLand" or "checking")
        {
            // A change of the request starts its lead and leaves the page where it stands, for the lead to keep, change or stop.
            await Ask("redirect", new { task, text = Change }, seat: "desktop");
            var told = await Begin(await Take(runtime, Start), "lead2");
            foreach (var said in (string[])[Words, Change, $"Task {part} (雨天路线页): builder of site in web, {at}."]) Assert.Contains(said, told);
            await using var next = await Lead("lead2", Target("web", "builder", "site"));
            await Ask("stop", new { task = part }, from: next);
            if (at == "checking") await delivery.SendAdmittedAsync(new("delivery.finished@1", part) { Re = proof.Re, Body = "stopped" });
            await Returned("page");
            await Becomes(part, "abandoned");
            Assert.Empty((await Ask("status", new { task })).GetProperty("waitingFor").EnumerateArray());
            return;
        }
        if (at == "blocked")
            await delivery.SendAdmittedAsync(new("delivery.finished@1", part) { Re = proof.Re, Body = "blocked", Text = Unchecked });
        else
        {
            await Ask("land", new { task = part }, seat: "desktop");
            var landing = await Accept(part);
            // The landing is already irreversible when a correction arrives for the whole request.
            if (at == "crossed")
            {
                await Ask("redirect", new { task, text = Change }, seat: "desktop");
                Assert.Contains(Change, await Begin(await Take(runtime, Start), "lead2"));
            }
            await Landed(part, landing, "c0ffee");
        }
        await Returned("page");
        var again = at == "crossed" ? await Told("lead2") : await Begin(await Take(runtime, Start), "lead2");
        if (at == "blocked")
        {
            Assert.Contains($"came back abandoned: {Unchecked}", again);
            Assert.DoesNotContain(Built, again);
            return;
        }
        foreach (var said in (string[])[Built, "c0ffee", "builder", "site", "b1", Hours]) Assert.Contains(said, again);
        Assert.Equal(at == "crossed", again.Contains("before the latest change"));
        var reading = await Drafted("lead2", Notice, "r1");
        Assert.Contains(Built, reading);
        Assert.Contains("c0ffee", reading);
        Assert.Equal(4, Starts());
    }

    // The editor hands back the old page while the change is still on its way: nothing is submitted, and it writes again with the change.
    [Fact]
    public async Task A_site_part_that_hands_back_before_reading_its_change_writes_again_instead_of_submitting()
    {
        await RegisterSite();
        var task = await Leading();
        await using var lead = await Lead("lead", Target("web", "builder", "site"));
        var part = Id((await Ask("split", new { task, children = new[] { Site } }, from: lead))[0]);
        await SiteBuilder("page", "b1");
        await Ask("redirect", new { task = part, text = Hours }, from: lead);
        await Command(Say, "b1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b1", Built).ToMessage());
        var again = (await Take(runtime, Start)).Message.Message;
        Assert.Equal("/agent-home/copies/page", ((Value.Text)again.Attrs["folder"]!).V);
        Assert.Contains(Hours, again.Body);
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == Daoris.Delivery.DeliveryService.Prove);
    }

    // The answer comes back while the writer's helper is still leaving its checkout: the writer goes on once the helper is gone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_project_writer_goes_on_with_an_answer_only_after_its_helper_has_left(bool answeredFirst)
    {
        var (task, holder) = await Staffed("site");
        await using var lead = await Seated(holder, [Scope.Repository("lib").Name], [Events]);
        await HandedOut(task, lead, 1);
        await StartHelper(holder, "helper", "site");
        if (answeredFirst)
        {
            await PartBack("d1", "17:45 蓝鲸厅集合。");
            await Take(runtime, Say);
            await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, "等活动组回话。").ToMessage());
        }
        else
        {
            await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, "等活动组回话。").ToMessage());
            await PartBack("d1", "17:45 蓝鲸厅集合。");
        }
        Assert.Equal("staffing", await Status(task));
        // The second read is served after the dispatch the first one overtook.
        await Ask("status", new { task });
        Assert.Equal(2, Starts());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("helper").ToMessage());
        Assert.Contains("17:45 蓝鲸厅集合", (await StartIn("site", Brief, later: true)).Message.Message.Body);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("redirect")]
    public async Task A_project_writer_asks_a_colleague_with_no_repository_and_goes_on_in_its_checkout_with_the_answer(string step)
    {
        const string Moved = "只改雨天那一段。", Asking = "等活动组回话。";
        var (task, holder) = await Staffed("site");
        await using var lead = await Seated(holder, [Scope.Repository("lib").Name], [Events]);
        var part = Id((await Ask("split", new { task, children = Delegations[..1] }, from: lead))[0]);
        // A repository's board lists the work done there; the colleague's part answers the lead and is not on it.
        Assert.Equal([task], (await Ask("board", new { repository = "lib" })).EnumerateArray().Select(Id));
        var (brief, _) = await Delegate("d1");
        Assert.StartsWith($"[session:{holder}]\n雨天场几点", brief);
        Assert.DoesNotContain(Brief, brief);
        // The turn ends while the answer is out: the seat is yielded and nothing is submitted.
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, Asking).ToMessage());
        await Restart();
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));
        await Ask(step, step == "pause" ? new { task } : (object)new { task, text = Moved }, seat: "desktop");
        if (step == "pause")
        {
            // A pause holds the writer, not the colleague: the answer comes back and waits for the resume, which starts one writer.
            await PartBack("d1", "17:45 蓝鲸厅集合，雨天走连廊。");
            Assert.True((await Ask("status", new { task })).GetProperty("paused").GetBoolean());
            await Ask("resume", new { task }, seat: "desktop");
        }
        // The next writer goes on in the same checkout, with no new take: with the answer, or with the change while the question is still out.
        var again = await StartIn("site", Brief, later: true);
        var told = again.Message.Message.Body;
        foreach (var said in step == "pause" ? (string[])["17:45 蓝鲸厅集合", "events in camp", "d1", Asking] : [Moved, $"Task {part}", Asking])
            Assert.Contains(said, told);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("w2", "maker", new(), "/agent-home/copies/site", told, null)
            { Lease = "site" }.ToMessage());
        await Answer(runtime, again, new(Started, "w2") { Attrs = Attrs.None.With("session", "w2") });
        if (step == "redirect")
        {
            await PartBack("d1", "17:45 蓝鲸厅集合，雨天走连廊。");
            Assert.Contains("17:45 蓝鲸厅集合", await Told("w2"));
        }
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", "活动页按雨天路线改好了。").ToMessage());
        // The project's checks read the colleague's answer with the request it served, and not what the writer said while it waited.
        var read = JsonElement.Parse((await Accept(task)).Body).GetProperty("brief").GetString()!;
        Assert.Contains("17:45 蓝鲸厅集合", read);
        Assert.Equal(step == "redirect", read.Contains(Moved));
        Assert.DoesNotContain(Asking, read);
        Assert.Equal(3, Starts());
    }
}
