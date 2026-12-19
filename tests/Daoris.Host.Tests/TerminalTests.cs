using System.Text;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    async Task ConfigureTerminal(string rule)
    {
        programs.Register("tool", Behaviour.Run);
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), Encoding.UTF8.GetBytes($$$"""
            {"version":1,"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted"},"doors":{"run":"{{{rule}}}"}} }
            """));
    }

    async Task<(HostWindow Window, string Session)> TerminalSession(string rule = "allow")
    {
        await ConfigureTerminal(rule);
        var (window, id, row) = await InteractiveSession();
        window.Open(new(row));
        return (window, id);
    }

    [Fact]
    public async Task Terminal_asks_as_the_session_then_streams_both_pipes_before_input_and_exit()
    {
        var (window, id) = await TerminalSession("ask");
        var row = "terminal/" + id;
        var payload = new { text = "tool \"cwd;env USERPROFILE;eprint diagnostic;readline;exit 7\" \"目录/枝 条🌱\"", folder = "/work/other" };
        Assert.Null((await Press(window, row, "run", payload, "one")).Refusal);
        var ask = await window.Asks.ReadAsync(bound.Token);
        var card = Permission.Live(ask);
        Assert.Equal("door.run", card.Action.Key);
        Assert.Equal(id, card.Session);
        Assert.Contains("diagnostic", card.Input);
        Assert.Contains("目录/枝 条🌱", card.Input);
        Assert.Equal(0, programs.Alive);
        await Press(window, $"ask/{card.Seq}", "answer", new { answer = "once" }, version: ask.Version);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row &&
            r.Text?.Contains("/work") == true && r.Text.Contains("diagnostic")), "session/" + id);
        window.Open(new("home"));
        Assert.Null((await Press(window, row, "input", new { operation = "one", text = "枝" })).Refusal);
        var ended = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.exited"), "session/" + id);
        Assert.Contains("枝", ended.Text);
        Assert.Contains("/profile", ended.Text);
        Assert.DoesNotContain("other", ended.Text);
        Assert.Equal("7", ended.State!.Args!["code"]);
        Assert.Null((await Press(window, row, "run", payload, "one")).Refusal);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Terminal_eof_closes_input_before_the_writer_drains_and_still_allows_cancel()
    {
        var (window, id) = await TerminalSession();
        var row = "terminal/" + id;
        var place = "session/" + id;
        var command = new { operation = "one" };
        Assert.Null((await Press(window, row, "run", new { text = "tool hang" }, command.operation)).Refusal);
        var running = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.running"), place);
        Assert.Equal(["cancel", "eof", "input"], running.Acts.Order());

        // Hang never reads stdin. The queued line cannot drain into the fake program's pipe.
        var text = new string('x', (int)System.IO.Pipelines.PipeOptions.Default.PauseWriterThreshold);
        Assert.Null((await Press(window, row, "input", new { command.operation, text })).Refusal);
        Assert.Null((await Press(window, row, "eof", command)).Refusal);
        Assert.Equal("views.stale", (await Press(window, row, "input", new { command.operation, text = "late" })).Refusal?.Words.Key);
        Assert.Equal(["cancel"], window.Open(new(place)).Snapshot!.Rows.Single(r => r.Id == row).Acts);
        Assert.Null((await Press(window, row, "cancel", command)).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), place);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Terminal_shows_a_full_buffer_prompt_before_input_and_decodes_split_characters()
    {
        var (window, id) = await TerminalSession();
        var prompt = new string('?', 1024);
        programs.Register("prompt", async (io, killed) =>
        {
            await io.Output.WriteAsync(Encoding.UTF8.GetBytes(prompt), killed);
            using var input = new StreamReader(io.Input);
            await input.ReadLineAsync(killed);
            var bytes = Encoding.UTF8.GetBytes("a枝");
            await io.Output.WriteAsync(bytes.AsMemory(0, 2), killed);
            await input.ReadLineAsync(killed);
            await io.Output.WriteAsync(bytes.AsMemory(2), killed);
            return 0;
        });
        var row = "terminal/" + id;
        Assert.Null((await Press(window, row, "run", new { text = "prompt" }, "one")).Refusal);
        foreach (var expected in new[] { prompt, prompt + "a" })
        {
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Text == expected), "session/" + id);
            Assert.Null((await Press(window, row, "input", new { operation = "one", text = "more" })).Refusal);
        }
        var end = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.exited"), "session/" + id);
        Assert.Equal(prompt + "a枝", end.Text);
    }

    [Theory]
    [InlineData("run")]
    [InlineData("input")]
    [InlineData("eof")]
    [InlineData("cancel")]
    [InlineData("fresh")]
    public async Task Terminal_retries_and_stale_controls_skip_preparation_and_a_refused_Run_leaves_the_session_parked(string action)
    {
        programs.Register("tool", Behaviour.Run);
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), Encoding.UTF8.GetBytes($$$"""
            {"version":1,"accounts":{"scripted":{{{Homes("day")}}} },"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted","account":"day"},"doors":{"run":"allow"}} }
            """));
        driver = new("scripted", new TaskCompletionSource().Task) { Accounts = new("HOME", (_, _, _, _) => Task.FromResult(report)) };
        host = WithDriver(policy.Backoff);
        var window = await Open();
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Ready);
        var id = await StartSession(window);
        await Written(TurnRan);
        var row = "terminal/" + id;
        var command = new { text = "tool \"print done\"" };
        Assert.Null((await Press(window, row, "run", command, "one")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.exited"), "session/" + id);
        driver.Current.End("yielded");
        await Written(TurnEnded);
        failures = 2;
        await StartSession(window, "/other");
        window = await windows.Reader.ReadAsync(bound.Token);
        await window.Ready.WaitAsync(bound.Token);
        report = new(AccountPhase.Expired);
        await Press(window, "accounts", "inspect");
        await Account(window, "scripted", a => a.Phase == AccountPhase.Expired);
        var prepares = 0;
        committed = m => { if (m.Kind == ConfigurationService.Prepare && m.Subject == id) Interlocked.Increment(ref prepares); };
        var reply = action is "run" or "fresh"
            ? await Press(window, row, "run", command, action == "run" ? "one" : "two")
            : await Press(window, row, action, new { operation = "one", text = "late" });
        Assert.Equal(action == "fresh" ? 1 : 0, prepares);
        Assert.Equal(action == "run", reply.Refusal is null);
        report = new(AccountPhase.SignedIn, "Day");
        await Press(window, "accounts", "refresh", new { provider = "scripted", account = "day" });
        await Account(window, "scripted", a => a.Ready);
        Assert.Null((await Press(window, row, "run", command, "two")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Text?.Contains("done") == true), "session/" + id);
    }

    [Theory]
    [InlineData("command")]
    [InlineData("session")]
    [InlineData("window")]
    public async Task Terminal_drains_the_program_at_each_end(string ending)
    {
        var (window, id) = await TerminalSession();
        var row = "terminal/" + id;
        Assert.Null((await Press(window, row, "run", new { text = "tool \"print live;hang\"" }, "one")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Text?.Contains("live") == true), "session/" + id);
        if (ending == "window") await Quit();
        else
        {
            Task<PressReply>? stopping = null;
            if (ending == "command")
            {
                Assert.NotNull((await Press(window, row, "cancel", new { operation = "old" })).Refusal);
                Assert.Null((await Press(window, row, "cancel", new { operation = "one" })).Refusal);
            }
            else stopping = Press(window, "session/" + id, "stop");
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), "session/" + id);
            if (stopping is not null)
            {
                await driver.Interrupted.WaitAsync(bound.Token);
                driver.Current.End("interrupted");
                Assert.Null((await stopping).Refusal);
            }
        }
        Assert.Equal(0, programs.Alive);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("impact")]
    public async Task Disposable_reads_leave_their_keys_free_but_cannot_reuse_an_operation(string verb)
    {
        var window = await Interactive();
        foreach (var key in new[] { "first", "next" })
        {
            Task<PressReply> Read() => Press(window, "home", verb, new { repository = "lib", text = key }, key);
            var reply = await Read();
            Assert.Null(reply.Refusal);
            if (verb == "load") Assert.NotNull(reply.Load);
            Assert.NotNull((await Press(window, "home", "disk", key: key)).Disk);
            Assert.Equal("views.operationConflict", (await Read()).Refusal?.Words.Key);
        }
    }

    [Fact]
    public async Task Machine_reports_the_admission_reservation_and_Hal_tree_beside_the_copy_budget()
    {
        var (window, id) = await TerminalSession();
        var row = "terminal/" + id;
        Assert.Null((await Press(window, row, "run", new { text = "tool \"alloc 8;print live;hang\"" }, "one")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Text?.Contains("live") == true), "session/" + id);
        load.Busy = .5;
        clock.Now += Admission.AdmissionService.Beat;
        var sample = (await Press(window, "home", "load")).Load!;
        Assert.Equal(load.MemoryAvailable, sample.Available);
        Assert.Equal(load.Processors / 2d, sample.Idle);
        var command = Assert.Single(sample.Places, p => p.Kind == "program");
        Assert.Equal(id, command.Session);
        Assert.Equal(command.Estimate.Memory - (8 << 20), command.Reserved!.Memory);
        Assert.Null(Assert.Single(sample.Programs, p => p.Program == "tool").End);
        Assert.Equal(host.CopyBudgetBytes, (await Press(window, "home", "disk")).Disk!.Budget);
        await Press(window, row, "cancel", new { operation = "one" });
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), "session/" + id);
        var after = (await Press(window, "home", "load")).Load!;
        Assert.DoesNotContain(after.Places, p => p.Kind == "program");
        Assert.NotNull(Assert.Single(after.Programs, p => p.Program == "tool").End);
    }

    [Fact]
    public async Task Terminal_retry_cannot_repeat_an_earlier_command_or_start_a_cancelled_wait()
    {
        var (window, id) = await TerminalSession();
        var row = "terminal/" + id;
        var first = new { text = "tool \"print first\"" };
        Assert.Null((await Press(window, row, "run", first, "one")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.exited"), "session/" + id);
        await files.CreateFolderAsync(Hal.FilePath.Parse("/other"));
        var holder = await StartSession(window, "/other");
        await Written(TurnRan);
        var other = "terminal/" + holder;
        Assert.Null((await Press(window, other, "run", new { text = "tool hang" }, "hold")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == other && r.State?.Key == "terminal.running"), "session/" + holder);
        load.MemoryAvailable = 0;
        var launches = 0;
        programs.Register("queued", (io, killed) => { Interlocked.Increment(ref launches); return Behaviour.Run(io, killed); });
        Assert.Null((await Press(window, row, "run", new { text = "queued hang" }, "two")).Refusal);
        MachineView loadAtDecision;
        do loadAtDecision = (await Press(window, "home", "load")).Load!;
        while (!loadAtDecision.Places.Any(p => p.Session == id && p.Kind == "program" && p.State.Key == "views.room.memory")
            && !loadAtDecision.Programs.Any(p => p.Program == "queued"));
        Assert.Contains(loadAtDecision.Places, p => p.Session == id && p.State.Key == "views.room.memory");
        Assert.Equal("terminal.queued", window.Open(new("session/" + id)).Snapshot!.Rows.Single(r => r.Id == row).State?.Key);
        Assert.Null((await Press(window, row, "run", first, "one")).Refusal);
        Assert.Null((await Press(window, row, "cancel", new { operation = "two" })).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), "session/" + id);
        load.MemoryAvailable = load.MemoryTotal;
        Assert.Null((await Press(window, other, "cancel", new { operation = "hold" })).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == other && r.State?.Key == "terminal.stopped"), "session/" + holder);
        Assert.Equal(0, launches);
        Assert.Null((await Press(window, row, "run", first, "one")).Refusal);
        Assert.Equal("two", window.Open(new("session/" + id)).Snapshot!.Rows.Single(r => r.Id == row).Terminal!.Operation);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Terminal_stop_withdraws_the_unanswered_permission()
    {
        var (window, id) = await TerminalSession("ask");
        var row = "terminal/" + id;
        Assert.Null((await Press(window, row, "run", new { text = "tool hang" }, "one")).Refusal);
        var ask = await window.Asks.ReadAsync(bound.Token);
        Assert.Null((await Press(window, row, "cancel", new { operation = "one" })).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), "session/" + id);
        await ask.Closed.WaitAsync(bound.Token);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Terminal_denial_never_reaches_Hal()
    {
        var (window, id) = await TerminalSession("ask");
        Assert.Equal("terminal.quote", (await Press(window, "terminal/" + id, "run", new { text = "tool \"hang" })).Refusal?.Words.Key);
        Assert.Null((await Press(window, "terminal/" + id, "run", new { text = "tool hang" })).Refusal);
        var ask = await window.Asks.ReadAsync(bound.Token);
        await Press(window, $"ask/{ask.Message.Seq}", "answer", new { answer = "refuse" }, version: ask.Version);
        await Observe(window, rows => rows.SingleOrDefault(r => r.State?.Key == "terminal.denied"), "session/" + id);
        Assert.Equal(0, programs.Alive);
    }
}
