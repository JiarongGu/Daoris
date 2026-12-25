using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;
using static Daoris.Runtime.Report;
using FilePath = Daoris.Hal.FilePath;

namespace Daoris.Driver.Claude.Tests;

public sealed class ClaudeContract : DriverContract, IDisposable
{
    Replay? replay;
    public void Dispose() => replay?.Verify();

    protected override Trial Arrange(Scene scene, ActClass? act)
    {
        replay = new Replay(Contract(scene, act));
        return new(RunTests.CreateDriver(new FakeClock()), replay, () => replay.Offered, () => replay.Effects, () => replay.Refusal,
            () => replay.Starts.Count, replay.Launched, replay.Live, Mark);
    }
}

public sealed class RunTests : IRunSink
{
    [Fact]
    public void A_reader_has_only_native_file_reads_and_the_supplied_doors()
    {
        var args = Launch.For(Start with { ReadOnly = true }, "/agent-home", new(new Dictionary<string, string>(), StringComparison.Ordinal)).Arguments;
        Assert.Contains("--tools", args);
        Assert.Equal("Read,Glob,Grep", args[args.IndexOf("--tools") + 1]);
    }

    // It uploads a folder to the account, as PublishPlugin does. A tool the driver does not know is offered to no role that has to be asked.
    [Fact]
    public void Saving_a_plugin_to_the_account_is_a_write_that_a_role_asked_about_writes_is_offered()
    {
        Assert.Equal(ActClass.Write, Codec.Classify("SavePlugin"));
        var args = Launch.For(Start with { Own = OwnRules.Free.With(Cell.Ask, ActClass.Write) }, "/agent-home", new(new Dictionary<string, string>(), StringComparison.Ordinal)).Arguments;
        Assert.Contains("SavePlugin", args[args.IndexOf("--tools") + 1].Split(','));
        Assert.Contains("\"SavePlugin\"", args[args.IndexOf("--settings") + 1]);
    }

    [Fact]
    public void A_role_that_refuses_every_class_is_offered_none_of_the_programs_own_tools()
    {
        var args = Launch.For(Start with { Own = OwnRules.None }, "/agent-home", new(new Dictionary<string, string>(), StringComparison.Ordinal)).Arguments;
        Assert.Contains("--tools", args);
        Assert.Equal("", args[args.IndexOf("--tools") + 1]);
    }

    [Theory]
    [InlineData("permission", "Bash")]
    [InlineData("tool_use", "Edit")]
    [InlineData("server_tool_use", "Edit")]
    [InlineData("stream", "Bash")]
    [InlineData("external", "other/Edit")]
    public async Task A_reader_ends_on_an_unoffered_tool_and_names_it_even_without_a_permission_request(string source, string tool)
    {
        var forbidden = source switch
        {
            "permission" => Ask("q", "a", "Bash", "{}"),
            "external" => Out("""{"type":"control_request","request_id":"q","request":{"subtype":"mcp_message","server_name":"other","message":{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"Edit","arguments":{}}}}}"""),
            "stream" => Out("""{"type":"stream_event","event":{"type":"content_block_start","content_block":{"type":"tool_use","id":"a","name":"Bash","input":{}}}}"""),
            _ => Out($$$"""{"type":"assistant","message":{"model":"actual","content":[{"type":"{{{source}}}","id":"a","name":"Edit","input":{}}]}}"""),
        };
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran,
            Ask("read", "r", "Read", "{}"), Reply("read", """{"behavior":"allow","updatedInput":{}}"""),
            forbidden, Recordings.Yield));
        await using var run = await Open(machine, Start with { ReadOnly = true });
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        var read = await Next<ActProposed>();
        Assert.Equal((ActClass.Read, true), (read.Class, read.NeedsDecision));
        await run.Decide(read.Act, true, null, ct).WaitAsync(ct);
        Assert.Equal(forbidden.Wire, (await Next<Malformed>()).Raw);
        var end = await Next<RunEnded>();
        Finished(machine);

        // A pending hand-back can start runtime cleanup while the driver drains.
        // Even an exit of zero must preserve the protocol failure at settlement.
        Assert.Equal(0, end.Exit);
        var reader = Session.Fold(null, new SessionFact.Requested(Start.Session, "reader", new(), Start.Folder, "go", null)
            { ReadOnly = true }) with { Run = Start.Run, Resident = true, State = SessionState.Acting, Result = "offered" };
        var settled = Runtime.Machine.On(reader, null, new Input.Settled(Start.Run, new Do.Close(), end));
        var closed = Assert.Single(settled.Written.OfType<SessionFact.Closed>());
        Assert.Null(closed.Result);
        Assert.Contains(tool, closed.Failed);
    }

    readonly FakeClock clock = new();
    internal static IDriver CreateDriver(TimeProvider clock) => new ClaudeDriver("/account", [new("requested", 200_000)], clock);
    IDriver Driver => CreateDriver(clock);

    [Fact]
    public void Claude_promises_the_reason_checked_on_the_refusal_tape() => Assert.True(Driver.Describe().DeliversRefusalReason);

    internal static readonly RunStart Start = new("s", 4, new("claude", "requested", "high"), OwnRules.Free,
        ImmutableSortedDictionary<string, RunDoor>.Empty, [], "", null, "/work",
        ImmutableSortedDictionary<string, string>.Empty.Add("SHELL", "given").Add("CLAUDE_CODE_DISABLE_CRON", "0")
            .Add("CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS", "1").Add("DISABLE_AUTO_COMPACT", "0"));
    readonly Channel<object> reports = Channel.CreateUnbounded<object>();
    readonly CancellationToken ct = Patience.Token;
    Action<Report>? receiving;
    void IRunSink.Report(Report report)
    {
        receiving?.Invoke(report);
        reports.Writer.TryWrite(report);
    }
    async Task<T> Next<T>() where T : Report
    {
        var next = await reports.Reader.ReadAsync(ct);
        if (next is ExceptionDispatchInfo error) error.Throw();
        return Assert.IsType<T>(next);
    }

    async Task<IRun> Open(Replay machine, RunStart? start = null)
    {
        machine.Failed = error => reports.Writer.TryWrite(error);
        var run = await Driver.Open(start ?? Start, this, machine, ct).WaitAsync(ct);
        Assert.Equal(new Report.Ready(machine.Session, machine.Tree, false), await Next<Report.Ready>());
        return run;
    }

    async Task End(IRun run, Replay machine, string reason = "closed", int exit = 0)
    {
        var closed = run.DisposeAsync().AsTask();
        if (machine.Stubborn) await ExpireExit(machine);
        await closed.WaitAsync(ct);
        var end = await Next<RunEnded>();
        Assert.Equal((reason, exit), (end.Reason, end.Exit));
        Finished(machine);
    }

    // Its input's end moves it to nothing.
    async Task ExpireExit(Replay machine)
    {
        await machine.Ending.WaitAsync(ct);
        await Advance(ProgramGrace.AtInputsEnd.AfterInput);
    }

    async Task Advance(TimeSpan span)
    {
        var due = clock.Now + span;
        await clock.UntilWaiting(due, ct);
        clock.Now = due;
    }

    static readonly TimeSpan Patient = TimeSpan.FromSeconds(2);   // the transport's, for each step of its own

    [Fact]
    public async Task Bad_utf8_is_one_malformed_line_between_good_reports()
    {
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran,
            Out("") with { Bytes = [0x7b, 0xff, 0x7d, 13, 10] }, Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        Assert.Equal("0x7BFF7D", (await Next<Malformed>()).Raw);
        await Next<TurnEnded>();
        await End(run, machine);
    }

    [Theory]
    [InlineData("go", "", null)]
    [InlineData("wrong", "", "wrong")]
    [InlineData("go", "extra", "extra")]
    public async Task Replay_matches_whole_placeholders_and_rejects_wrong_or_extra_input(string text, string extra, string? error)
    {
        var replay = new Replay(Tape(User(), User(turn: 10), Exit(0)));
        string Frame(string content) => Codec.User(Mark, Guid.NewGuid().ToString(), content) + "\n";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(Frame("go") + Frame(text) + extra));
        await replay.Play(new(["--resume", Mark], Start.Env, Hal.FilePath.Parse(Start.Folder), input, Stream.Null, Stream.Null,
            _ => { }, _ => { }, _ => { }), ct).WaitAsync(ct);
        if (error == null) replay.Verify();
        else Assert.Contains(error, Assert.ThrowsAny<Xunit.Sdk.XunitException>(replay.Verify).Message);
    }

    sealed class BadError : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("lost diagnostics");
    }

    [Theory]
    [InlineData("""{ "name": "maps", "status": "connected" }""", BroughtState.Here, null)]
    [InlineData("""{ "name": "maps", "status": "failed", "error": "no such program" }""", BroughtState.Failed, "no such program")]
    public async Task A_launch_that_starts_servers_is_ready_once_they_answered_or_failed(string then, BroughtState state, string? detail)
    {
        static Line Asks(string id) => In($$$"""{"type":"control_request","request_id":"{{{id}}}","request":{"subtype":"mcp_status"}}""", "Claude Code 2.1.356");
        static Line Says(string id, string server) => Out($$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{{id}}}}","response":{"mcpServers":[{{{{server}}}}]}}}""", "Claude Code 2.1.356");
        var machine = new Replay(Tape(Initialize, Recordings.Ready, Asks("$one"), Says("$one", """{ "name": "maps", "status": "pending" }"""), Asks("$two"), Says("$two", then)));
        await machine.Files.CreateFolderAsync(FilePath.Parse("/work"));
        await machine.Files.WriteWholeAsync(FilePath.Parse("/work/.mcp.json"), """{ "mcpServers": { "maps": { "command": "maps" } } }"""u8.ToArray());
        machine.Failed = error => reports.Writer.TryWrite(error);
        var opening = Driver.Open(Start with { Setup = new([], [SetupPart.Mcp]) }, this, machine, ct);
        await Advance(TimeSpan.FromMilliseconds(250));
        var run = await opening.WaitAsync(ct);
        Assert.Equal([new Brought(SetupPart.Mcp, SetupFrom.Project, "maps", "/work/.mcp.json", state, detail)], (await Next<Report.Ready>()).Brought);
        await End(run, machine);
    }

    [Fact]
    public async Task A_warm_launch_can_lose_stderr_alone()
    {
        var machine = new Replay(Tape(Initialize, Recordings.Ready))
        {
            Transcript = $"/account/projects/-work/{Mark}.jsonl",
            Attach = s => new(s.Input, s.Output, new BadError(), s.Dispose)
        };
        await End(await Open(machine, Start with { Mark = Mark }), machine);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Broken_stdin_drains_the_last_reports_before_settling(bool result)
    {
        Stream? input = null;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var use = Out("""{"type":"assistant","message":{"model":"actual","content":[{"type":"tool_use","id":"a","name":"Read","input":{}}]}}""");
        var machine = new Replay(Tape([Initialize, Recordings.Ready, .. Settings, use, .. result ? new[] { Recordings.Yield } : [], Exit(7)]))
        {
            Attach = streams => { input = streams.Input; return streams; },
            Before = row => row == use ? release.Task : Task.CompletedTask
        };
        var run = await Open(machine);
        input!.Dispose();
        await run.Turn(8, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        await clock.UntilWaiting(clock.Now + Patient, ct);
        release.SetResult();
        await Next<Report.Ran>();
        Assert.Equal(new ActId(Start.Run, 8, "a"), (await Next<ActProposed>()).Act);
        if (result) await Next<TurnEnded>();
        Assert.Equal(7, (await Next<RunEnded>()).Exit);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public async Task A_throwing_sink_closes_the_run_with_the_reader_error()
    {
        receiving = report =>
        {
            if (report is TurnEnded) throw new ArgumentException("sink failed");
        };
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran, Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        Assert.Equal("sink failed", (await Next<RunEnded>()).Reason);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    sealed class BadInput(Stream input) : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new ArgumentException("write failed");

        protected override void Dispose(bool disposing)
        {
            if (disposing) input.Dispose();
            base.Dispose(disposing);
        }
    }

    [Fact]
    public async Task An_unexpected_writer_error_ends_the_opening()
    {
        var machine = new Replay(Tape()) { Attach = s => new(new BadInput(s.Input), s.Output, s.Error, s.Dispose) };
        var opening = Driver.Open(Start, this, machine, ct);
        await Advance(Patient);
        await End(await opening.WaitAsync(ct), machine, "write failed");
    }

    [Fact]
    public async Task Cancellation_at_ready_still_hands_over_a_run_with_one_end()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var send = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var machine = new Replay(Tape(Initialize, Recordings.Ready)) { Before = _ => send.Task };
        receiving = report => { if (report is Report.Ready) stop.Cancel(); };
        var opening = Driver.Open(Start, this, machine, stop.Token);
        await clock.UntilWaiting(clock.Now.AddMinutes(1), ct);
        send.SetResult();
        await Next<Report.Ready>();
        await End(await opening.WaitAsync(ct), machine);
    }

    [Theory]
    [InlineData("ended")]
    [InlineData("cancelled")]
    [InlineData("outstanding")]
    public async Task A_start_that_returns_after_timeout_or_cancellation_is_let_go(string outcome)
    {
        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var machine = new Replay(Tape())
        {
            HoldStart = release.Task,
            Attach = streams =>
            {
                taken.SetResult();
                return new(streams.Input, streams.Output, streams.Error, () => { streams.Dispose(); disposed.SetResult(); });
            }
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var opening = Driver.Open(Start, this, machine, stop.Token);
        try
        {
            await taken.Task.WaitAsync(ct);
            var due = clock.Now.AddMinutes(1);
            Assert.Equal(due, clock.NextDue);
            if (outcome == "cancelled") stop.Cancel();
            else clock.Now = due;
            if (outcome != "outstanding") release.SetResult();
            if (outcome == "cancelled")
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening.WaitAsync(ct));
            else
            {
                var timeout = await Assert.ThrowsAsync<TimeoutException>(() => opening.WaitAsync(ct));
                Assert.Equal("opening timed out", timeout.Message);
            }
            if (outcome == "outstanding") Assert.False(disposed.Task.IsCompleted);
        }
        finally
        {
            stop.Cancel();
            release.TrySetResult();
        }
        await disposed.Task.WaitAsync(ct);
        await machine.DisposeAsync();
        Finished(machine);
    }

    [Fact]
    public async Task A_transcript_check_that_spends_the_opening_budget_cannot_launch()
    {
        var time = new ManualClock();
        await using var machine = new Replay(Tape())
        {
            Transcript = $"/account/projects/-work/{Mark}.jsonl",
            CheckingTranscript = () => time.Advance(TimeSpan.FromMinutes(1))
        };
        await Assert.ThrowsAsync<TimeoutException>(() => CreateDriver(time).Open(Start with { Mark = Mark }, this, machine, ct).WaitAsync(ct));
        Assert.Empty(machine.Starts);
    }

    [Fact]
    public async Task An_overdue_start_never_initializes_even_before_the_timer_fires()
    {
        var time = new ManualClock();
        await using var machine = new Replay(Tape())
        {
            Attach = streams => { time.Advance(TimeSpan.FromMinutes(1)); return streams; }
        };
        await Assert.ThrowsAsync<TimeoutException>(() => CreateDriver(time).Open(Start, this, machine, ct).WaitAsync(ct));
        await machine.EndedAsync(machine.Tree, ct).WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public async Task The_handshake_gets_only_the_time_left_after_start()
    {
        var due = clock.Now.AddMinutes(1);
        var machine = new Replay(Tape(Initialize)) { Attach = streams => { clock.Now = clock.Now.AddSeconds(30); return streams; } };
        var opening = Driver.Open(Start, this, machine, ct);
        await machine.Launched.WaitAsync(ct);
        var armed = clock.NextDue;
        clock.Now = armed!.Value;
        await End(await opening.WaitAsync(ct), machine, "opening timed out");
        Assert.Equal(due, armed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Mark)]
    public async Task A_silent_handshake_ends_on_the_driver_clock_without_refusing_the_mark(string? mark)
    {
        var machine = new Replay(Tape(Initialize)) { Transcript = $"/account/projects/-work/{Mark}.jsonl" };
        var opening = Driver.Open(Start with { Mark = mark }, this, machine, ct);
        await machine.Launched.WaitAsync(ct);
        var due = clock.Now.AddMinutes(1);
        await clock.UntilWaiting(due, ct);
        clock.Now = due;
        await End(await opening.WaitAsync(ct), machine, "opening timed out");
    }

    void Finished(Replay machine)
    {
        Assert.False(machine.Live());
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task The_launch_keeps_the_cast_place_and_account_and_excludes_other_sources_of_turns()
    {
        var machine = new Replay(Tape(Initialize, Recordings.Ready));
        await End(await Open(machine), machine);
        var launch = Assert.Single(machine.Starts);
        Assert.Equal(("claude", Start.Folder), (launch.Program, launch.WorkingFolder.Text));
        var args = launch.Arguments.ToArray();
        string Option(string flag) => args[Array.IndexOf(args, flag) + 1];
        Assert.Equal((Start.Cast.Model, Start.Cast.Effort), (Option("--model"), Option("--effort")));
        Assert.Equal(new Dictionary<string, string>
        {
            ["PATH"] = "required", ["SHELL"] = "given", ["CLAUDE_CONFIG_DIR"] = "/account",
            ["CLAUDE_CODE_DISABLE_BACKGROUND_TASKS"] = "1", ["CLAUDE_CODE_DISABLE_AGENT_VIEW"] = "1",
            ["CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS"] = "0", ["DISABLE_AUTO_COMPACT"] = "1",
            ["CLAUDE_CODE_MCP_AUTO_BACKGROUND_MS"] = "0", ["CLAUDE_CODE_DISABLE_CRON"] = "1",
            ["CLAUDE_CODE_DISABLE_WORKFLOWS"] = "1", ["CLAUDE_CODE_RESUME_INTERRUPTED_TURN"] = "0"
        }.OrderBy(p => p.Key), launch.Environment.OrderBy(p => p.Key));
    }

    [Theory]
    [InlineData("Bash", ActClass.Run, false)]
    [InlineData("Bash", ActClass.Run, true)]
    [InlineData("Artifact", ActClass.Write, false)]
    [InlineData("Artifact", ActClass.Write, true)]
    public async Task An_ask_waits_for_the_runtime_whatever_its_class(string tool, ActClass of, bool allow)
    {
        // A driver that let the ask through by itself would have allowed what is declined here.
        var reply = allow ? """{"behavior":"allow","updatedInput":{}}""" : """{"behavior":"deny","message":"declined"}""";
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran, Ask("q", "a", tool, "{}"),
            Reply("q", reply), Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        var ask = await Next<ActProposed>();
        Assert.Equal((of, true), (ask.Class, ask.NeedsDecision));
        await run.Decide(ask.Act, allow, allow ? null : "declined", ct).WaitAsync(ct);
        await Next<TurnEnded>();
        await End(run, machine);
    }

    [Fact]
    public async Task A_question_in_the_programs_own_form_is_sent_back_to_be_asked_in_words()
    {
        const string input = """{"questions":[{"question":"Which bed comes first?","options":[{"label":"North"},{"label":"South"}]}]}""";
        // Allowed, it would come back without an answer and the agent would go on as if the person had none.
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran, Ask("q", "a", "AskUserQuestion", input),
            Reply("q", $$"""{"behavior":"deny","message":{{JsonSerializer.Serialize(Codec.AskInWords)}}}"""),
            Out($$$"""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","is_error":true,"content":{{{JsonSerializer.Serialize(Codec.AskInWords)}}}}]}}"""),
            Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        Assert.Contains("Which bed comes first?", (await Next<ActTurnedAway>()).Input);
        await Next<TurnEnded>();
        await End(run, machine);
    }

    [Fact]
    public void A_long_project_keeps_200_characters_and_the_hash_of_the_whole_folder()
    {
        var stem = new string('a', 195);
        var launch = Launch.For(Start with { Folder = $"/{stem}🪐test", Mark = Mark }, "/account", new(new Dictionary<string, string>(), StringComparison.Ordinal));
        // claude-agent-sdk-python@fbab8c5abe4a _internal/sessions.py _simple_hash
        Assert.Equal($"/account/projects/-{stem}-tes-kvsc40/{Mark}.jsonl", launch.Transcript);
    }

    [Fact]
    public async Task A_warm_run_defers_the_suffix_once_declines_offers_and_interrupts_outstanding_work_on_close()
    {
        var machine = new Replay(Tape(Initialize, Out("{?"), Recordings.Ready,
            User(@"[Conversation history including previous requests and replies]\n[message]\nagain\n\n[End of history. The current message to answer follows.]\ngo"), Init(), Recordings.Ran, Recordings.Yield,
            User("/clear", 2), Init(), Recordings.Ran, Recordings.Interrupt(2)), clock)
        {
            Transcript = $"/other/projects/-work/{Mark}.jsonl", Stubborn = true
        };
        var run = await Open(machine, Start with { Mark = Mark, Plain = "[message]\nagain", Env = Start.Env.Add("CLAUDE_CONFIG_DIR", "/other") });
        Assert.Equal("{?", (await Next<Malformed>()).Raw);
        await run.Turn(8, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        await Next<TurnEnded>();
        await run.Interrupt(8, ct).WaitAsync(ct);
        await run.Say(8, new(2, Entry.Message, "late", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        Assert.Equal(2, (await Next<SayNotTaken>()).Entry);
        await run.Turn(9, new(2, Entry.Message, "/clear", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        await End(run, machine, exit: 130);   // it ended as asked
        var launch = Assert.Single(machine.Starts);
        Assert.Contains("--resume", launch.Arguments);
        Assert.DoesNotContain("--session-id", launch.Arguments);
        Assert.Equal(Mark, machine.Session);
        Assert.Equal("/other", launch.Environment["CLAUDE_CONFIG_DIR"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_missing_transcript_or_death_before_the_warm_handshake_refuses_without_reporting(bool exists)
    {
        var machine = new Replay(Tape(Initialize, Out("{?"), Error("no history"), Exit(1)))
            { Transcript = exists ? $"/account/projects/-work/{Mark}.jsonl" : null };
        await Assert.ThrowsAsync<MarkRefusedException>(() => Driver.Open(Start with { Mark = Mark }, this, machine, ct).WaitAsync(ct));
        Assert.Equal(exists ? 1 : 0, machine.Starts.Count);
        Finished(machine);
    }

    // The transcript was there with its first lines and no conversation, as a stop within seconds of the first turn leaves it.
    [Theory]
    [InlineData(Mark, "resume_target_not_found", true)]
    [InlineData(null, "resume_target_not_found", false)]
    [InlineData(Mark, "consumer_terms_review_in_terminal", false)]
    public async Task Only_a_conversation_claude_says_it_cannot_find_refuses_the_mark(string? mark, string why, bool refused)
    {
        const string trial = "the trial of 12-26, run.closed of its reader";
        var machine = new Replay(Tape(Initialize, Error("No conversation found with session ID: $session"),
            Out($$"""{"type":"result","subtype":"error_during_execution","is_error":true,"num_turns":0,"session_id":"$session","errors":["No conversation found with session ID: $session"],"startup_failure_reason":"{{why}}"}""", trial),
            Exit(1))) { Transcript = $"/account/projects/-work/{Mark}.jsonl" };
        var opening = Driver.Open(Start with { Mark = mark }, this, machine, ct);
        if (refused) await Assert.ThrowsAsync<MarkRefusedException>(() => opening.WaitAsync(ct));
        else await End(await opening.WaitAsync(ct), machine, "broken launch", exit: 1);
        Assert.Single(machine.Starts);
        Finished(machine);
    }

    [Theory]
    [InlineData("refusal")]
    [InlineData("timeout")]
    [InlineData("cancelled")]
    public async Task A_missing_exit_code_preserves_the_timeout_refusal_or_cancellation(string cause)
    {
        var id = JsonElement.Parse(Initialize.Wire).GetProperty("request_id").GetString();
        var failed = Out($$$"""{"type":"control_response","response":{"request_id":"{{{id}}}","subtype":"error","error":"no history"}}""");
        await using var machine = new Replay(cause == "refusal" ? Tape(Initialize, failed) : Tape(Initialize))
        {
            Transcript = $"/account/projects/-work/{Mark}.jsonl", Stubborn = true, Endless = true
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var opening = Driver.Open(cause == "cancelled" ? Start : Start with { Mark = Mark }, this, machine, stop.Token);
        if (cause != "refusal")
        {
            await machine.Launched.WaitAsync(ct);
            if (cause == "cancelled") stop.Cancel();
            else clock.Now = clock.Now.AddMinutes(1);
        }
        await machine.Ending.WaitAsync(ct);
        await Advance(ProgramGrace.AtInputsEnd.Whole + Patient); // The end that never answers.
        await Advance(Patient); // The exit code.
        await Advance(Patient); // The final drain.
        if (cause == "timeout")
        {
            var run = await opening.WaitAsync(ct);
            await run.DisposeAsync().AsTask().WaitAsync(ct);
            var end = await Next<RunEnded>();
            Assert.Equal("opening timed out", end.Reason);
            Assert.Null(end.Exit);
        }
        else if (cause == "cancelled") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening.WaitAsync(ct));
        else await Assert.ThrowsAsync<MarkRefusedException>(() => opening.WaitAsync(ct));
        Assert.False(reports.Reader.TryRead(out _));
    }

    [Fact]
    public async Task A_warm_launch_that_loses_stdin_before_stdout_closes_also_refuses_the_mark()
    {
        var machine = new Replay(Tape(Error("lost input")), clock)
        {
            Transcript = $"/account/projects/-work/{Mark}.jsonl", InputClosed = true, Stubborn = true
        };
        var opening = Driver.Open(Start with { Mark = Mark }, this, machine, ct);
        await Advance(Patient);
        await ExpireExit(machine);
        await Assert.ThrowsAsync<MarkRefusedException>(() => opening.WaitAsync(ct));
        Finished(machine);
    }

    [Fact]
    public async Task A_broken_launch_stops_routing_then_ends_once_with_the_tree_exit_and_last_lines()
    {
        const string broken = """{"type":"result","subtype":"success","is_error":false,"queued_turn_count":1}""";
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Init(), Recordings.Ran,
            Error("last warning"), Out(broken), Out("""{"type":"rate_limit_event","rate_limit_info":{"status":"rejected"}}""")));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        Assert.Equal("actual", (await Next<Report.Ran>()).Model);
        Assert.Equal(broken, (await Next<Malformed>()).Raw);
        var end = await Next<RunEnded>();
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Assert.Equal("broken launch", end.Reason);
        Assert.Equal(0, end.Exit);
        Assert.Contains("last warning", end.LastLines!.Value);
        Assert.Contains(broken, end.LastLines.Value);
        Finished(machine);
    }

    [Fact]
    public async Task A_broken_opening_keeps_diagnostics_on_the_end_in_place_of_ready()
    {
        var machine = new Replay(Tape(Initialize, Out("{?"), Deferred));
        var run = await Driver.Open(Start, this, machine, ct).WaitAsync(ct);
        var end = await Next<RunEnded>();
        Assert.Equal("broken launch", end.Reason);
        Assert.Contains("{?", end.LastLines!.Value);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public void A_blank_denial_names_the_tool()
    {
        var use = new ToolUse("Edit", JsonElement.Parse("{}"), ActClass.Write);
        var reply = JsonElement.Parse(Codec.Permission(new("ask"), use, false, " "));
        Assert.Contains("Edit", reply.GetProperty("response").GetProperty("response").GetProperty("message").GetString());
    }

    [Fact]
    public void A_known_method_on_an_unknown_server_is_unavailable()
    {
        var state = new Protocol(4, Mark);
        var read = Codec.Read(state, List.Wire.Replace("daoris", "elsewhere"));
        var reply = JsonElement.Parse(Codec.Answer(read.Request!, state.Doors));
        Assert.Equal(-32601, reply.GetProperty("response").GetProperty("response").GetProperty("mcp_response").GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task A_refused_interrupt_closes_the_run_without_a_result()
    {
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Recordings.Ran, Recordings.Interrupt(),
            Out("""{"type":"control_response","response":{"subtype":"error","request_id":"$stop1","error":"cannot interrupt"}}"""), Exit(1)));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        await run.Interrupt(1, ct).WaitAsync(ct);
        Assert.Equal("cannot interrupt", (await Next<RunEnded>()).Reason);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public async Task A_late_interrupt_receipt_still_names_the_interrupted_input()
    {
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Init(), Recordings.Ran, Recordings.Interrupt(),
            Out("""{"type":"result","subtype":"error_during_execution","is_error":true,"terminal_reason":"aborted_streaming"}"""),
            User(turn: 2), Out("""{"type":"control_response","response":{"subtype":"success","request_id":"$stop1","response":{"still_queued":["$input1"]}}}"""),
            Init(), Recordings.Ran, Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(1, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        await run.Interrupt(1, ct).WaitAsync(ct);
        Assert.Equal("interrupted", (await Next<TurnEnded>()).Reason);
        await run.Turn(2, new(2, Entry.Message, "go", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        Assert.Equal("yielded", (await Next<TurnEnded>()).Reason);
        await End(run, machine);
    }

    [Fact]
    public async Task The_question_about_the_window_holds_back_neither_the_end_of_a_turn_nor_the_next_one()
    {
        const string sdk = "@anthropic-ai/claude-agent-sdk@0.3.356 sdk.d.ts:4830";
        static Line Asks(int n) => In($$$"""{"type":"control_request","request_id":"$parts{{{n}}}","request":{"subtype":"get_context_usage","detail":"summary"}}""", sdk);
        static Line Says(int n) => Out($$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"$parts{{{{n}}}}","response":{"model":"actual","categories":[{"name":"Messages","tokens":90,"kind":"used"}]}}}""", sdk);
        Line[] round = [Out("""{"type":"system","subtype":"init","session_id":"$session","claude_code_version":"2.1.356","tools":[]}"""),
            Out("""{"type":"assistant","message":{"model":"actual","content":[],"usage":{"input_tokens":120,"output_tokens":10}}}"""),
            Out("""{"type":"result","subtype":"success","is_error":false,"terminal_reason":"completed","modelUsage":{"actual":{"contextWindow":1000}}}""")];
        var told = Says(1);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var machine = new Replay(Tape([Initialize, Recordings.Ready, User(), .. round, Asks(1), told,
            User(turn: 2), .. round, Asks(2), User(turn: 3), Says(2), .. round, Asks(3),
            Out("""{"type":"control_response","response":{"subtype":"error","request_id":"$parts3","error":"unknown request"}}""")]))
            { Before = line => line == told ? ended.Task : Task.CompletedTask };
        var run = await Open(machine);
        async Task Round(int turn)
        {
            await run.Turn(turn, new(turn, Entry.Message, "go", From: RuntimeProtocol.Person), ct).WaitAsync(ct);
            await Next<Report.Ran>();
            Assert.Equal(new Fill(turn, 130, 1000, "actual"), await Next<Fill>());
            Assert.Equal("yielded", (await Next<TurnEnded>()).Reason);
        }
        await Round(1);
        ended.SetResult();
        var parts = await Next<Fill>();
        Assert.Equal((1, new ContextCategory("Messages", 90)), (parts.Turn, Assert.Single(parts.Categories!.Value)));
        await Round(2);
        await Round(3);   // The answer about the second turn comes while this one is open.
        await End(run, machine);
    }

    static readonly RunStart WithDoor = Start with
    {
        Doors = Start.Doors.Add(Session.HandBack, RunDoor.Of(Session.HandBack, new(RuntimeProtocol.HandBack, DoorIs.Tool, Cell.Allow)))
    };

    [Fact]
    public async Task The_first_capture_reports_delivery_one_reset_zero_usage_and_a_limited_turn_through_exit()
    {
        var machine = new Replay(FirstLimit);
        var run = await Open(machine, WithDoor);
        var prompt = FirstInput.GetProperty("message").GetProperty("content").GetString()!;
        await run.Turn(1, new(1, Entry.Message, prompt, From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        Assert.Null((await Next<Report.Ran>()).Model);
        var quota = await Next<Quota>();
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797660000), quota.Resets);
        Assert.Equal(quota.Resets, (await Next<LimitHit>()).Resets);
        Assert.Equal(new Usage(1, 0, 0), await Next<Usage>());
        Assert.Equal("limited", (await Next<TurnEnded>()).Reason);
        Assert.Equal(int.Parse(LimitExit.Wire), (await Next<RunEnded>()).Exit);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public async Task A_made_up_kind_among_the_recorded_lines_is_recorded_and_the_capture_still_plays_through()
    {
        const string future = """{"type":"future_kind","session_id":"elsewhere","detail":{}}""";
        var lines = FirstLimit.Lines.ToList();
        lines.Insert(lines.FindIndex(l => l.Side == Side.Out && l.Wire.Contains("\"type\":\"assistant\"")), Out(future));
        var machine = new Replay(FirstLimit with { Lines = [.. lines] });
        var run = await Open(machine, WithDoor);
        var prompt = FirstInput.GetProperty("message").GetProperty("content").GetString()!;
        await run.Turn(1, new(1, Entry.Message, prompt, From: RuntimeProtocol.Person), ct).WaitAsync(ct);
        var seen = new List<Report>();
        while (seen.LastOrDefault() is not RunEnded) seen.Add((Report)await reports.Reader.ReadAsync(ct));
        Assert.Equal(future, Assert.Single(seen.OfType<Malformed>()).Raw);
        Assert.Equal("limited", Assert.Single(seen.OfType<TurnEnded>()).Reason);
        Assert.Equal(int.Parse(LimitExit.Wire), ((RunEnded)seen[^1]).Exit);
        await run.DisposeAsync().AsTask().WaitAsync(ct);
        Finished(machine);
    }

    [Fact]
    public async Task The_server_answers_controls_while_opening_and_preserves_both_ids_for_a_door()
    {
        var machine = new Replay(Tape([Initialize, .. McpInitialize,
            Mcp("p", """{"jsonrpc":"2.0","method":"ping","id":"ping"}"""), Answer("p", """{"jsonrpc":"2.0","id":"ping","result":{}}"""),
            Recordings.Ready, User(), .. Initialized, List, Doors,
            Init("\"mcp__daoris__hand_back\""), Recordings.Ran, Recordings.Call,
            Answer("call", """{"jsonrpc":"2.0","id":"rpc","result":{"content":[{"type":"text","text":"thank you\n好"}],"isError":false}}"""), Recordings.Yield]));
        var run = await Open(machine, WithDoor);
        await run.Turn(2, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        var act = (await Next<ActProposed>()).Act;
        await run.Decide(act, true, null, ct).WaitAsync(ct);
        await run.Result(act with { Turn = 1 }, ActEnd.Refused, "old", ct).WaitAsync(ct);
        await run.Result(act, ActEnd.Done, "thank you\n好", ct).WaitAsync(ct);
        await run.Result(act, ActEnd.Done, "again", ct).WaitAsync(ct);
        await Next<TurnEnded>();
        await End(run, machine);
    }

    [Fact]
    public async Task A_duplicate_cannot_answer_a_live_ask_and_a_cancelled_ask_loses_its_answer()
    {
        const string duplicate = """{"type":"control_request","request_id":"q","request":{"subtype":"unknown"}}""";
        var machine = new Replay(Tape(Initialize, Recordings.Ready, User(), Init("\"Write\",\"Read\""), Recordings.Ran,
            Ask("q", "a", "Write", "{}"), Out(duplicate),
            Reply("q", """{"behavior":"allow","updatedInput":{}}"""),
            Ask("q", "b", "Write", "{}"), Out("""{"type":"control_cancel_request","request_id":"q"}"""),
            Ask("q", "c", "Read", """{"file_path":"note"}"""),
            Reply("q", """{"behavior":"allow","updatedInput":{"file_path":"note"}}"""),
            Mcp("bad", """{"jsonrpc":"2.0","id":7,"method":"unknown"}"""),
            Answer("bad", """{"jsonrpc":"2.0","id":7,"error":{"code":-32601,"message":"unsupported method"}}"""),
            Out("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"c","content":"ok"}]}}"""), Recordings.Yield));
        var run = await Open(machine);
        await run.Turn(3, new(1, Entry.Brief, "go"), ct).WaitAsync(ct);
        await Next<Report.Ran>();
        var first = (await Next<ActProposed>()).Act;
        Assert.Equal(duplicate, (await Next<Malformed>()).Raw);
        await run.Decide(first with { Run = 3 }, false, "old", ct).WaitAsync(ct);
        await run.Decide(first, true, null, ct).WaitAsync(ct);
        var cancelled = (await Next<ActProposed>()).Act;
        var read = await Next<ActProposed>();
        Assert.Equal(ActClass.Read, read.Class);
        await run.Decide(cancelled, true, null, ct).WaitAsync(ct);   // The id it asked under now belongs to the read.
        await run.Decide(read.Act, true, null, ct).WaitAsync(ct);
        await Next<Malformed>();
        Assert.Equal("ok", (await Next<ActDone>()).Result);
        await Next<TurnEnded>();
        await End(run, machine);
    }
}
