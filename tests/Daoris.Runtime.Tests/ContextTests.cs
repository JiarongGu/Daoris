using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class ContextTests
{
    [Fact]
    public async Task The_first_pin_survives_a_restart_and_resume_with_new_settings_apart_from_the_brief()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        const string instructions = " Read the plan.\nThen test. ";
        settings["defaults"]!["instructions"] = instructions;
        var driver = WaitFixture.Held();
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        var id = await rig.Running("build");
        var pin = Assert.Single(Assert.Single(driver.Starts).Window);
        Assert.Equal((Entry.Instructions, instructions), (pin.Kind, pin.Text));
        Assert.Equal("build", Assert.Single(driver.Turns).Input.Text);
        await rig.Call(Stop, id);
        settings["defaults"]!["instructions"] = "changed";
        await using var next = await rig.Restart(machine: settings.ToJsonString());
        await next.Call(Resume, id);
        await next.SayAndRun(id, "more", 2);
        Assert.Equal(pin, Assert.Single(driver.Starts.Last().Window, e => e.Kind == Entry.Instructions));
        var entries = Rig.Body((await next.Call(Context, id)).Reply!)["entries"]!.AsArray();
        Assert.Equal(instructions, entries.Single(e => e!["source"]!.ToString() == Entry.Instructions)!["text"]!.ToString());
    }

    [Fact]
    public async Task A_direct_conversation_goes_by_its_places_guidance_and_the_persons_next_words_bring_a_correction_once()
    {
        const string old = "Sign it Reed.", now = "Sign it Pine.";
        var driver = WaitFixture.Held();
        await using var rig = await Rig.Open(drivers: driver);
        Task Learn(string id, string text, string workspace = "w", string? replaces = null) => rig.Work.SendAdmittedAsync(new(Learned, "task")
            { Body = JsonSerializer.Serialize(new Lesson(id, "task", workspace, "", null, Person, text, "Settled.", replaces, false, rig.Clock.Now), SessionFact.Wire) });
        await Learn("1", old);
        await Learn("2", "Elsewhere.", "other");
        var id = await rig.Running();
        var pin = Assert.Single(Assert.Single(driver.Starts).Window).Text;
        Assert.Contains(old, pin);
        Assert.DoesNotContain("Elsewhere.", pin);

        await Learn("3", now, replaces: "1");
        await rig.Yield(id, driver.Current);
        await rig.SayAndRun(id, "Go on.", 2);
        var told = driver.Turns.Last().Input.Text;
        Assert.StartsWith("Go on.", told);
        Assert.Contains(now, told);
        Assert.DoesNotContain(old, told);
        // The words on record stay the person's own.
        var said = rig.Record().Last(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.ToString() == Entry.Message);
        Assert.Equal("Go on.", Rig.Body(said)["entry"]!["text"]!.ToString());
        var lessons = Rig.Body((await rig.Call(Context, id)).Reply!)["lessons"]!.AsArray();
        Assert.Equal(now, Assert.Single(lessons)!["text"]!.ToString());

        await rig.Yield(id, driver.Current, after: said.Seq);
        await rig.SayAndRun(id, "And then?", 3);
        Assert.Equal("And then?", driver.Turns.Last().Input.Text);
    }

    [Fact]
    public void A_hand_back_keeps_prose_separate_from_the_paths_the_writer_named()
    {
        const string words = "An example:\n\n[Files handed back]\n- not-an-attachment";
        var door = RunDoor.Of(Session.HandBack, new(HandBack, DoorIs.Tool, Cell.Allow));
        var args = JsonSerializer.SerializeToElement(new { result = words, files = new[] { "actual.csv" } });
        var proposal = door.Propose(new(1, 1, "submit"), Session.HandBack, args);
        Assert.Equal(words, proposal.Input);
        Assert.Equal("actual.csv", Assert.Single(proposal.Files!).Path);
        Assert.Null(door.Propose(proposal.Act, Session.HandBack, JsonSerializer.SerializeToElement(new { result = words })).Files);
    }

    [Fact]
    public async Task A_typed_call_reaches_the_concrete_door_with_its_original_argument_object()
    {
        var driver = WaitFixture.Held();
        await using var rig = await Rig.Open(DriverContract.SplitSettings, drivers: driver);
        await rig.Window.DeclareAndJoinAsync("split", [Act("split")], 1, Rig.QueueLease).WaitAsync(Patience.Token);
        var id = await rig.Running();
        var door = Assert.Single(driver.Starts).Doors["split"];
        const string raw = """{ "parts": [1, 2], "brief": "build" }""";
        var input = door.ReadInput(JsonElement.Parse(raw));
        driver.Current.Report(new Report.ActProposed(new(1, 1, "call"), ActClass.Door, "split", input));
        var request = await rig.Asked(Act("split"));
        Assert.Equal(raw, request.Message.Message.Body);
        await rig.Window.Acknowledge(request.Receipt, new Message(Done, id)).WaitAsync(Patience.Token);
    }

    [Theory]
    [InlineData("""{"brief":"a"}""", "parts")]
    [InlineData("""{"brief":"a","parts":[1,0]}""", "parts")]
    [InlineData("""{"brief":"a","parts":[],"extra":true}""", "extra")]
    public void The_schema_explains_the_offending_argument(string raw, string field)
    {
        var door = DriverContract.Split();
        var error = Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse(raw)));
        Assert.Contains(field, error.Message);
    }

    [Fact]
    public void Built_in_doors_offer_checked_schemas_and_identify_the_invalid_field()
    {
        foreach (var (name, field) in new[] { (Session.Ask, "text"), (Session.HelperStart, "brief") })
        {
            var door = RunDoor.Of(name, new(Act(name), DoorIs.Tool, Cell.Allow));
            var declaration = new Door(door.Kind, DoorIs.Tool, Cell.Allow) { Input = door.InputSchema };
            var args = JsonElement.Parse("""{"unexpected":42}""");
            var why = Assert.Throws<JsonException>(() => declaration.ValidateInput(args));
            Assert.Equal(why.Message, Assert.Throws<JsonException>(() => door.ReadInput(args)).Message);
            Assert.Contains(field, Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse("{}"))).Message);
        }
    }

    [Theory]
    [InlineData(Session.HelperStart, """{"brief":"\uD800"}""")]
    [InlineData(Session.HandBack, """{"result":"\uDC00"}""")]
    [InlineData("note", """{"input":"\uD800"}""")]
    public void A_lone_surrogate_is_refused_before_the_driver_reads_the_argument(string name, string raw)
    {
        var door = RunDoor.Of(name, new(Act(name), DoorIs.Tool, Cell.Allow));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse(raw)));
    }

    [Fact]
    public void A_description_alone_keeps_the_single_text_argument_and_refuses_extra_fields()
    {
        var door = RunDoor.Of("note", new(Act("note"), DoorIs.Tool, Cell.Allow) { Description = "Record a note." });
        Assert.Equal("Record a note.", door.Description);
        Assert.Equal("go", door.ReadInput(JsonElement.Parse("""{"input":"go"}""")));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonElement.Parse("""{"input":"go","extra":false}""")));
    }

    [Fact]
    public void Assembly_puts_the_pins_first_and_counts_the_delivered_entries()
    {
        Entry[] entries = [new(1, Entry.Message, "道衍", From: Person), new(2, Entry.Said, "outside"), new(3, Entry.Brief, "build"),
            new(4, Entry.Instructions, "read"), new(5, Entry.Said, "done", Tokens: 7)];
        var window = Window.Assemble(entries, [1, 3, 4, 5]);

        Assert.Equal([(4, true), (3, true), (1, false), (5, false)], window.Entries.Select(e => (e.N, e.Pinned)));
        Assert.Equal(12, window.Fill);
    }

    [Theory]
    [InlineData(2, 4, "warm 3")]
    [InlineData(2, 4, "warm 3,5", "cut")]
    [InlineData(1, 4, "warm", "late")]
    [InlineData(0, 4, "warm 6,7", "late door")]
    [InlineData(2, 4, "warm 1,2,4,3", "deferred")]
    [InlineData(2, 3, "cold 1,2,4,3")]
    [InlineData(3, 4, "next input")]
    [InlineData(4, 4, "window needs")]
    [InlineData(0, 4, "window needs", "plain")]
    public void Opening_checks_the_window_and_next_input_then_sends_the_uncovered_suffix(int reserve, int marked, string expected,
        string? scenario = null)
    {
        var cast = new Cast(Rig.Provider, "small");
        var empty = ImmutableSortedDictionary<string, string>.Empty;
        var given = new Given(1, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, empty, cast, empty, "", "");
        var card = new Scripted(Rig.Provider, resumes: true, plain: scenario == "plain").Describe();
        var session = new Session("s")
        {
            Entries = [new(1, Entry.Instructions, ""), new(2, Entry.Brief, "go"), new(3, Entry.Message, "more", From: Person),
                new(4, Entry.Said, "done", Tokens: 7), new(5, Entry.Message, "next", From: Person)],
            Delivered = [1, 2, 4, 3], Waiting = [5],
        };
        var last = new SessionFact.RunOpened("s", 1, cast, "m", Opening.Cold, card.Seeding, [new(1, 2), new(marked, marked)], 12, 8);
        if (scenario is "late" or "late door") last = last with { Window = session.Assemble().Spans };
        session = Session.Fold(session, last with { Seeded = scenario != "deferred" });
        if (scenario == "deferred") session = Session.Fold(session, new SessionFact.RunClosed("s", 1, "stopped", RunCause.Runtime));
        if (scenario == "late")
        {
            session = Session.Fold(session, new SessionFact.TurnStarted("s", 1, 1, 5));
            session = Session.Fold(session, new SessionFact.Entered("s", new Entry(6, Entry.Message, "hi", From: Person), 1));
            session = Session.Fold(session, new SessionFact.TurnEnded("s", 1, 1, new(1, "p", null, null, null), "yielded"));
            session = Session.Fold(session, new SessionFact.Taken("s", 6));
        }
        if (scenario == "cut")
        {
            session = Session.Fold(session, new SessionFact.TurnStarted("s", 1, 1, 5));
            session = Session.Fold(session, new SessionFact.TurnEnded("s", 1, 1, null, "cut"));
        }
        if (scenario == "late door")
        {
            var act = new ActId(1, 1, "a");
            session = Session.Fold(session, new SessionFact.ActIntended("s", act, ActClass.Door, "build", "", Catch.Decided));
            session = Session.Fold(session, new SessionFact.RunClosed("s", 1, "lost", RunCause.Lost));
            session = Session.Fold(session, last with { Run = 2, How = Opening.Warm });
            session = Session.Fold(session, new SessionFact.TurnStarted("s", 2, 2, 5));
            session = Session.Fold(session, new SessionFact.ActEnded("s", act, ActEnd.Done, new(6, Entry.ActResult, "ok")));
            session = Session.Fold(session, new SessionFact.Entered("s", new(7, Entry.Said, "ok")));
            session = Session.Fold(session, new SessionFact.TurnEnded("s", 2, 2, new(2, "p", null, null, null), "yielded"));
        }

        var plan = RunPlan.Decide(session, card, given, reserve);

        if (plan is RunPlan.Failure failure) Assert.Contains(expected, failure.Why);
        else
        {
            var seed = Assert.IsType<RunPlan.Seed>(plan);
            Assert.Equal(expected, $"{seed.Opened.How.ToString().ToLowerInvariant()} {string.Join(',', seed.Start.Window.Select(e => e.N))}".TrimEnd());
            Assert.Equal(seed.Start.Window.Select(e => e.N), seed.Opened.Sent.SelectMany(s => s.Numbers()));
        }
    }

    [Fact]
    public void Plain_counts_the_rendered_call_and_result_together()
    {
        var result = new Entry(3, Entry.ActResult, "完成", Tokens: 1, Act: new(1, 2, "a")) { Call = new(ActClass.Door, "build", "make", ActEnd.Done) };
        var window = Window.Assemble([new(1, Entry.Instructions, "read"), new(2, Entry.Brief, "build"), result], [1, 2, 3], Seeding.Plain);

        Assert.Equal("[instructions]\nread\n\n[brief]\nbuild\n\n[call 1/2/a build]\nmake\n[result 1/2/a done]\n完成", window.Plain());
        Assert.Equal((Encoding.UTF8.GetByteCount(window.Plain()) + 3) / 4, window.Fill);
    }

    [Fact]
    public async Task A_brief_past_the_limit_fails_before_the_driver_opens()
    {
        var driver = new Scripted(Rig.Provider);
        await using var rig = await Rig.Open(new Policy(Rig.Ending) { Reserve = 11 }, driver);
        var (id, _) = await rig.Start("build it", new Cast(Rig.Provider, "small"));

        var read = await rig.Until(Rig.Written(Closed, id));

        Assert.Contains("limit", Rig.Body(read[^1])["failed"]!.GetValue<string>());
        Assert.Empty(driver.Starts);
    }

    [Fact]
    public async Task Waiting_for_a_program_exit_leaves_the_sessions_requests_untaken()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, probe: true);
        await using var rig = await Rig.Open(drivers: driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Processes.Register("probe", (_, ct) => exit.Task.WaitAsync(ct).WaitAsync(Patience.Token));
        var id = await rig.Running("build it");
        var stopping = rig.Call(Stop, id);
        var ready = await rig.Until(Rig.Written(TurnEnded, id));
        var consumer = Rig.Body(ready.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();
        var taken = new System.Collections.Concurrent.ConcurrentQueue<Take>();
        rig.Store.Taken = taken.Enqueue;
        var request = await rig.Window.SendAdmittedAsync(new Message("work.ask@1", id)
            { About = consumer, Request = true, Deadline = rig.Clock.Now.AddHours(1) });

        exit.SetResult(17);
        Assert.Equal(CarriedOut, (await stopping).Reply?.Message.Kind);
        Assert.DoesNotContain(taken, t => t.Seq == request.Seq);
    }

    [Fact]
    public async Task A_cold_resume_gives_native_turns_with_the_call_and_result_and_the_doors_beside_them()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run], probe: true);
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["env"] = new JsonObject { ["MODE"] = "quick" };
        settings["doors"]![Session.HandBack]!["kind"] = "act.hand_*";
        settings["doors"]!["hidden"] = new JsonObject { ["kind"] = Act("hidden"), ["is"] = "tool" };
        settings["defaults"]!["doors"]!["hidden"] = false;
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse("/work/w"));
        rig.Processes.Register("probe", (_, _) => Task.FromResult(17));
        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);

        var start = await Reopen(rig, id, driver);

        Assert.Null(start.Mark);
        Assert.Equal(("/work/w", "quick"), (start.Folder, start.Env["MODE"]));
        var door = Assert.Single(start.Doors).Value;
        Assert.Equal(HandBack, door.Kind);
        Assert.NotEmpty(door.Description);
        Assert.Equal("string", door.InputSchema.GetProperty("properties").GetProperty("result").GetProperty("type").GetString());
        var record = rig.Record();
        Assert.Equal(record.Where(Rig.Written(Opened, id)).Select(m => Rig.Body(m)["consumer"]!.GetValue<long>()),
            record.Where(m => m.Message.Kind == Hal.Protocol.HalProtocol.Environment).Select(m => m.From!.Value));
        var exit = record.First(m => m.Message.Kind == Hal.Protocol.HalProtocol.ProcEnded);
        Assert.Equal(exit.Message.Subject, Rig.Body(record.First(Rig.Written(RunOpened, id)))["tree"]!.GetValue<string>());
        Assert.Equal(17, Rig.Body(record.Single(Rig.Written(RunClosed, id)))["exit"]!.GetValue<int>());
        Assert.Equal([Entry.Instructions, Entry.Brief, Entry.Said, Entry.ActResult], start.Window.Select(e => e.Kind));
        var result = start.Window[^1];
        Assert.Equal((Assert.Single(driver.Happened), "Run it", Scripted.Output), (result.Act, result.Call?.Input, result.Text));
    }

    [Theory]
    [InlineData(false, "warm")]
    [InlineData(true, "refused")]
    public async Task Session_context_reports_the_entries_and_each_opening_across_restart(bool plain, string how)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true, plain: plain, model: "asked", breaks: plain ? Scripted.RefusesMark : null);
        var policy = new Policy(Rig.Ending) { Reserve = 10 };
        await using var first = await Rig.Open(policy, driver);
        var (id, _) = await first.Start("build it", new Cast(Rig.Provider, "asked"), until: SessionState.WaitingOnPerson);
        await first.Call(Stop, id);
        await using var rig = await first.Restart();

        await ResumeAndWait(rig, id);

        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        var entries = view["entries"]!.AsArray();
        Assert.Equal(["configuration", "person", "agent"], entries.Select(e => e!["author"]!.GetValue<string>()));
        Assert.Equal(["instructions", "brief", "text"], entries.Select(e => e!["source"]!.GetValue<string>()));
        var fill = plain ? (Encoding.UTF8.GetByteCount(driver.Starts.Last().Plain!) + 3) / 4 : 9;
        Assert.Equal(fill, entries.Sum(e => e!["size"]!.GetValue<int>()));
        Assert.Equal(plain ? "estimate" : "provider", entries[^1]!["sizeSource"]!.GetValue<string>());
        Assert.Equal((fill, 32_000 - policy.Reserve), (view["fill"]!.GetValue<int>(), view["limit"]!.GetValue<int>()));
        var runs = view["runs"]!.AsArray();
        Assert.Equal([(1, "cold", 1), (2, how, 3)], runs.Select(r =>
            (r!["run"]!.GetValue<int>(), r["how"]!.GetValue<string>(), r["window"]![0]!["last"]!.GetValue<int>())));
        var reopened = runs[^1]!;
        Assert.Equal(fill, reopened["fill"]!.GetValue<int>());
        Assert.Equal(plain ? "plain" : "native", reopened["seeding"]!.GetValue<string>());
        Assert.Equal(how == "warm" ? "[]" : reopened["window"]!.ToJsonString(), reopened["sent"]!.ToJsonString());
        if (how == "refused")
        {
            Assert.Equal([null, "mark", null], driver.Starts.Select(s => s.Mark));
            Assert.Empty(driver.Starts.Last().Window);
            Assert.Equal($"[instructions]\n\n\n[brief]\nbuild it\n\n[text]\n{Scripted.Said}", driver.Starts.Last().Plain);
        }
    }

    // Whoever opens a session is the author of its request, and only the service that wrote one from several people's words can say whose they are.
    [Theory, ClassData(typeof(Both))]
    public async Task A_session_s_window_tells_who_asked_for_it_and_the_source_of_each_part_of_the_request(bool fromWork)
    {
        const string sources = """[{"kind":"request","from":"person","ref":"7"},{"kind":"reply","from":"session:5","ref":"7.1"}]""";
        await using var first = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var start = first.Starting("the request", folder: "/agent-home/copies/copy");
        var attrs = start.Attrs.With("sources", sources);
        var id = !fromWork ? (await first.Window.CallAsync(start with { Attrs = attrs.With("folder", "/work/other") }).WaitAsync(Patience.Token)).Reply!.Message.Subject
            : (await first.Work.CallAsync(start with { Attrs = attrs.With("lease", "copy") }).WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await first.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await using var rig = await first.Restart();

        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        Assert.Equal(fromWork ? "service:work" : Person, view["entries"]!.AsArray().Single(e => e!["source"]!.ToString() == "brief")!["author"]!.ToString());
        Assert.Equal(fromWork ? sources : null, view["sources"]?.ToJsonString());
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_changed_model_in_the_settings_or_on_the_card_leaves_the_previous_mark_behind(bool settingsChanged)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, resumes: true);
        var previous = settingsChanged ? driver : new Scripted(Rig.Provider, handsBack: false, resumes: true, model: "previous");
        var settings = JsonNode.Parse(Rig.Machine())!;
        if (settingsChanged) settings["defaults"]!["cast"]!["model"] = "asked";
        await using var first = await Rig.Open(settings.ToJsonString(), drivers: previous);
        var (id, _) = await first.Start("build it", until: SessionState.WaitingOnPerson);
        await using var rig = settingsChanged ? await first.Restart(machine: Rig.Machine()) : await first.Restart(driver);

        await rig.Call(Say, id, "again");
        var read = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var start = driver.Starts.Last();
        Assert.Null(start.Mark);
        Assert.Equal(driver.Describe().Models[0].Name, start.Cast.Model);
        Assert.Equal(start.Cast.Model, Rig.Body(read.Single(Rig.Written(RunOpened, id)))["cast"]!["model"]!.GetValue<string>());
        Assert.Equal(["", "build it", Scripted.Said], start.Window.Select(e => e.Text));
        Assert.Equal("again", driver.Turns.Last().Input.Text);
    }

    static async Task<RunStart> Reopen(Rig rig, string id, Scripted driver)
    {
        await rig.Call(Stop, id);
        await ResumeAndWait(rig, id);
        return driver.Starts.Last();
    }

    static async Task ResumeAndWait(Rig rig, string id)
    {
        var resumed = await rig.Call(Resume, id);
        await rig.Until(m => m.Seq > resumed.Reply!.Seq && Rig.Became(id, SessionState.WaitingOnPerson)(m));
        // The record is written before the session table folds it: a lookup through the session's inbox passes the fold.
        await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
    }
}
