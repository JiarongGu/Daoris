using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The host as a process: its executable started over a scratch home, the real pipe, the stand-in agent behind an account.</summary>
[Trait("Category", "Process")]
public class HostTests
{
    [Fact]
    public async Task An_account_of_the_machines_own_sign_in_keeps_the_agents_own_folder_and_a_second_on_it_is_refused()
    {
        using var home = new Home();
        await home.ServeAsync();

        await home.OkAsync("account", "add", "claude-code", "--machine");
        var twice = await home.SeatAsync("account", "add", "claude-code", "--machine");   // one sign-in is one account

        var stored = File.ReadAllText(Path.Combine(home.Folder, "agents", "accounts", "accounts.json"));
        Assert.Contains(JsonSerializer.Serialize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")).Trim('"'), stored);
        Assert.False(twice["ok"]!.GetValue<bool>());
        Assert.Contains("already keeps its sign-in", twice["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_plugin_added_at_the_seat_shows_what_it_declares_and_goes_on_only_with_the_digest_shown()
    {
        using var home = new Home();
        var source = Directory.CreateDirectory(Path.Combine(home.Folder, "..", "plugin")).FullName;   // a plugin that declares an agent kind: no process
        File.WriteAllText(Path.Combine(source, "plugin.json"), """{ "id": "p", "version": "1.0.0", "wire": 1, "agents": [ { "name": "x" } ] }""");
        await home.ServeAsync();
        var added = await home.OkAsync("plugin", "add", source);
        Assert.Contains("""agents/x {"name":"x"}""", added);
        Assert.False((await home.SeatAsync("plugin", "on", "p", "0000"))["ok"]!.GetValue<bool>());
        Assert.Contains("plugin p 1.0.0, on", await home.OkAsync("plugin", "on", "p", added.Split(' ')[^1]));
    }

    [Fact]
    public async Task A_host_served_without_the_console_seat_answers_a_press_on_its_input_that_it_has_no_seat_and_does_not_run_it()
    {
        using var home = new Home();
        await home.ServeAsync(consoleSeat: false);

        var reply = await home.SeatAsync("account", "add", "claude-code");

        Assert.False(reply["ok"]!.GetValue<bool>());
        Assert.Contains("no console seat", reply["text"]!.GetValue<string>());
        TryRead(Path.Combine(home.Folder, "agents", "accounts", "accounts.json"), out var accounts);   // an add that ran is written before its answer
        Assert.DoesNotContain("claude-code", accounts);
    }

    [Fact]
    public async Task A_verb_typed_at_the_seat_is_roots_and_the_same_verb_from_another_process_is_anonymous_and_refused_roots()
    {
        using var home = new Home();
        await home.ServeAsync();

        Assert.Contains("Claude Code 1", await home.OkAsync("account", "add", "claude-code"));

        var elsewhere = await home.RunAsync("account", "add", "claude-code");   // the same verb, from the command line
        Assert.Equal(1, elsewhere.Exit);
        Assert.Contains("no permission for operate", elsewhere.Error);
        Assert.Contains("Claude Code 2", await home.OkAsync("account", "add", "claude-code"));   // the refused add made no account
        foreach (var verb in new[] { new[] { "answer", "q", "yes", "ok" }, ["policy", "remove", "ask.part", "machine"], ["open", "r", "words"], ["stop", "l", "why"] })
        {
            var refused = await home.RunAsync(verb);
            Assert.Equal(1, refused.Exit);
            Assert.Contains("no permission for operate", refused.Error);
        }
        var anonymousPipe = await home.RootPressAsync("policy", "set", "ask.part", "machine", "root");
        Assert.False(anonymousPipe["ok"]!.GetValue<bool>());   // the pipe is no root's door whatever it says
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);   // reads are anonymous's
    }

    [Fact]
    public async Task A_stopped_runtime_refuses_a_press_with_words_and_has_let_the_home_go()
    {
        using var home = new Home();
        var runtime = HostRuntime.Start(home.Folder);
        await runtime.DisposeAsync();

        var refused = await Assert.ThrowsAnyAsync<Exception>(() => runtime.PressAsync(["rows"], runtime.OwnerSurface.Root, Patience.Token));

        Assert.Contains("stopping", refused.Message);
        await using var again = HostRuntime.Start(home.Folder);   // the lock was released
    }

    [Fact]
    public async Task A_second_host_on_the_same_home_refuses_and_names_the_first()
    {
        using var home = new Home();
        var first = await home.ServeAsync();

        var second = await home.RunAsync("serve");

        Assert.NotEqual(0, second.Exit);
        Assert.Contains(first.Pid.ToString(), second.Error);
        Assert.Equal(first.Pid, home.Lock()["pid"]!.GetValue<int>());   // the lock still names the first
        Assert.False(first.Process.HasExited);
    }

    [Fact]
    public async Task The_console_sets_and_removes_a_statement_at_once_naming_the_effect_its_reviewer_and_paths_and_refuses_what_the_policy_cannot_hold()
    {
        using var home = new Home();
        await home.ServeAsync();

        Assert.Contains("land", await home.OkAsync("policy", "set", "land", "machine/r", "ask:supervisor", "docs/**", "src/**"));
        var refusals = new[] { new[] { "set", "nonsense", "machine", "root" }, ["set", "ask.part", "machine", "sometimes"], ["set", "ask.part", "machine", "ask"], ["set", "ask.part", "machine", "root", "a.cs"], ["remove", "ask.part", "machine/nowhere"] };
        foreach (var verb in refusals) Assert.False((await home.SeatAsync(["policy", .. verb]))["ok"]!.GetValue<bool>(), string.Join(' ', verb));
        Assert.Contains("ask.part", await home.OkAsync("policy", "set", "ask.part", "machine/r", "deny"));   // a deny is a rule like any
        Assert.Contains("land", await home.OkAsync("policy", "remove", "land", "machine/r", "docs/**", "src/**"));
        Assert.False((await home.SeatAsync("policy", "remove", "land", "machine/r", "docs/**", "src/**"))["ok"]!.GetValue<bool>());   // already gone
    }

    static bool TryRead(string path, out string text)
    {
        try { using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); text = new StreamReader(s).ReadToEnd(); return true; }
        catch (IOException) { text = ""; return false; }
    }

    [Fact]
    public async Task A_fact_its_subscriber_cannot_take_is_one_stalled_row_and_the_host_serves_on()
    {
        using var home = new Home();
        var clock = TimeProvider.System;   // a timer an earlier host left, due now, for a session this home does not hold
        var actors = new Actors(Path.Combine(home.Folder, "actors"), clock);
        var job = actors.Mint(ActorKind.Job, null, new ActorScope("bus"));
        new Bus(Path.Combine(home.Folder, "bus"), clock, job).Set("line.due@1", "gone", clock.GetUtcNow(), job);
        await home.ServeAsync();

        await home.LogUntilAsync("the subject stalled", t => t.Contains("stalled gone"));
        await home.UntilAsync("the stalled row", t => t.Contains("stalled/lines/gone"), "rows", "stalled");   // the subject is stalled in the log before its row is read
    }

    [Fact]
    public async Task A_log_that_cannot_be_written_never_stops_the_host_and_each_failed_write_is_counted()
    {
        using var home = new Home();
        Directory.CreateDirectory(Path.Combine(home.Folder, "host.log"));   // nothing can be written there
        var host = await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_REGISTRY"] = "elsewhere" });   // ignored, and said: a line to write

        await host.Said.UntilAsync(() => Task.FromResult(host.Error.Contains("log write failed")), () => "the host never said its log write failed: " + host.Error);   // the wait is the assertion: its guard fails a host that never says it

        Assert.Equal(0, (await home.RunAsync("rows")).Exit);
    }

    [Fact]
    public void The_rows_verb_prints_a_part_of_words_once_in_its_place_and_never_fills_a_value_that_looks_like_one()
    {
        var words = new Kernel.Rows.Words("k", new Dictionary<string, string> { ["role"] = "{by}" }, new Dictionary<string, Kernel.Rows.Words> { ["by"] = new("actor.agent", new Dictionary<string, string> { ["role"] = "builder" }) });

        Assert.Equal("k role={by} by=(actor.agent role=builder)", RowsText.Say(words));
    }
}
