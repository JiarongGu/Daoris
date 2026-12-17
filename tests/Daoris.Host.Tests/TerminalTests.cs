using System.Text;
using Daoris.Configuration;
using Daoris.Testing;
using Daoris.Views;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    async Task<(HostWindow Window, string Session)> TerminalSession(string rule = "allow")
    {
        programs.Register("tool", Behaviour.Run);
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), Encoding.UTF8.GetBytes($$$"""
            {"version":1,"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted"},"doors":{"run":"{{{rule}}}"}} }
            """));
        var window = await Interactive();
        var id = await StartSession(window);
        await Written(TurnRan);
        window.Open(new("session/" + id));
        return (window, id);
    }

    [Fact]
    public async Task Terminal_asks_as_the_session_then_streams_both_pipes_before_input_and_exit()
    {
        var (window, id) = await TerminalSession("ask");
        var row = "terminal/" + id;
        var payload = new { text = "tool \"cwd;eprint diagnostic;readline;exit 7\"", folder = "/work/other" };
        Assert.Null((await Press(window, row, "run", payload, "one")).Refusal);
        var ask = await window.Asks.ReadAsync(bound.Token);
        var card = Permission.Live(ask);
        Assert.Equal("door.run", card.Action.Key);
        Assert.Equal(id, card.Session);
        Assert.Contains("diagnostic", card.Input);
        Assert.Equal(0, programs.Alive);
        await Press(window, $"ask/{card.Seq}", "answer", new { answer = "once" }, version: ask.Version);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row &&
            r.Text?.Contains("/work") == true && r.Text.Contains("diagnostic")), "session/" + id);
        window.Open(new("home"));
        Assert.Null((await Press(window, row, "input", new { operation = "one", text = "枝" })).Refusal);
        var ended = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.exited"), "session/" + id);
        Assert.Contains("枝", ended.Text);
        Assert.DoesNotContain("other", ended.Text);
        Assert.Equal("7", ended.State!.Args!["code"]);
        Assert.Null((await Press(window, row, "run", payload, "one")).Refusal);
        Assert.Equal(0, programs.Alive);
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
        load.MemoryAvailable = 0;
        Assert.Null((await Press(window, row, "run", new { text = "tool hang" }, "two")).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.queued"), "session/" + id);
        Assert.Null((await Press(window, row, "cancel", new { operation = "two" })).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.State?.Key == "terminal.stopped"), "session/" + id);
        load.MemoryAvailable = load.MemoryTotal;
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
