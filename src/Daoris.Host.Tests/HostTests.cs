using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The host as a process: its executable started over a scratch home, the real pipe, the stand-in agent behind an account.</summary>
[Trait("Category", "Process")]
public class HostTests
{
    /// <summary>The owner's first steps: a repository, an account of the stand-in agent, its sign-in.</summary>
    static async Task SetUp(Home home, Repo repo)
    {
        await home.OkAsync("repo", "add", "r", repo.Folder);
        await home.OkAsync("account", "add", "claude-code", "a");
        await home.OkAsync("account", "sign-in", "a");
    }

    /// <summary>The actors' facts of the home, each as the log keeps it (a kind is its number: 0 owner, 1 agent, 2 job).</summary>
    static List<System.Text.Json.Nodes.JsonNode> ActorFacts(Home home)
    {
        using var stream = new FileStream(Path.Combine(home.Folder, "actors", "actors.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return [.. new StreamReader(stream).ReadToEnd().Split((char)10, StringSplitOptions.RemoveEmptyEntries).Select(l => System.Text.Json.Nodes.JsonNode.Parse(l)!["fact"]!)];
    }

    static bool QuestDone(string rows) => Regex.IsMatch(rows, @"^\s*quest/[^\t]+\tquest\tDone\t", RegexOptions.Multiline);

    [Fact]
    public async Task An_account_of_the_machines_own_sign_in_keeps_the_agents_own_folder_and_a_kind_with_a_key_is_refused()
    {
        using var home = new Home();
        await home.ServeAsync();

        await home.OkAsync("account", "add", "claude-code", "m", "--machine");
        var refused = await home.SeatAsync("account", "add", "openai-compatible", "k", "--machine");
        var twice = await home.SeatAsync("account", "add", "claude-code", "m2", "--machine");   // one sign-in is one account

        var stored = File.ReadAllText(Path.Combine(home.Folder, "agents", "accounts", "accounts.json"));
        Assert.Contains(JsonSerializer.Serialize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")).Trim('"'), stored);
        Assert.False(refused["ok"]!.GetValue<bool>());
        Assert.Contains("no sign-in of the machine's own", refused["text"]!.GetValue<string>());
        Assert.False(twice["ok"]!.GetValue<bool>());
        Assert.Contains("account 'm' already keeps its sign-in", twice["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_host_served_without_the_console_seat_answers_a_press_on_its_input_that_it_has_no_seat_and_does_not_run_it()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync(consoleSeat: false);

        var reply = await home.SeatAsync("repo", "add", "r", repo.Folder);

        Assert.False(reply["ok"]!.GetValue<bool>());
        Assert.Contains("no console seat", reply["text"]!.GetValue<string>());
        Assert.DoesNotContain("repository r", (await home.RunAsync("rows")).Out);
    }

    [Fact]
    public async Task A_stopped_runtime_refuses_a_press_with_words_and_has_let_the_home_go()
    {
        using var home = new Home();
        var runtime = HostRuntime.Start(home.Folder, TimeSpan.FromSeconds(0.5));
        await runtime.DisposeAsync();

        var refused = await Assert.ThrowsAnyAsync<Exception>(() => runtime.PressAsync(["rows"], runtime.Seat.Owner, CancellationToken.None));

        Assert.Contains("stopping", refused.Message);
        await using var again = HostRuntime.Start(home.Folder, TimeSpan.FromSeconds(0.5));   // the lock was released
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
    public async Task A_verb_typed_at_the_seat_is_the_owners_and_the_same_verb_from_another_process_is_anonymous_and_refused_the_owners()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync();

        var typed = await home.SeatAsync("repo", "add", "r", repo.Folder);
        Assert.True(typed["ok"]!.GetValue<bool>(), typed.ToJsonString());

        var elsewhere = await home.RunAsync("repo", "add", "x", repo.Folder);   // the same verb, from the command line
        Assert.Equal(1, elsewhere.Exit);
        Assert.Contains("seat", elsewhere.Error);
        Assert.DoesNotContain("x at", await home.OkAsync("rows") + (await home.OkAsync("repo", "add", "y", repo.Folder)));
        foreach (var verb in new[] { new[] { "answer", "q", "yes", "ok" }, ["policy", "accept", "p", "d"], ["ask", "r", "words"], ["stop", "l", "why"] })
        {
            var refused = await home.RunAsync(verb);
            Assert.Equal(1, refused.Exit);
            Assert.Contains("seat", refused.Error);
        }
        var anonymousPipe = await home.OwnerPressAsync("policy", "propose", "work.done:machine:owner");
        Assert.False(anonymousPipe["ok"]!.GetValue<bool>());   // the pipe is no owner's door whatever it says
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);   // reads are anonymous's
    }

    [Fact]
    public async Task Repo_add_ask_and_rows_take_the_quest_through_the_host_end_to_end_and_rows_shows_it_done()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync();
        await SetUp(home, repo);

        await home.OkAsync("ask", "r", "Add b.txt\nstub:build b.txt feature");

        var rows = await home.UntilAsync("the quest done", QuestDone, "rows");
        Assert.Matches(@"(?m)^line/[^\t]+\tline\t", rows);
        Assert.Matches(@"(?m)^  part/[^\t]+\tpart\t", rows);   // a line's parts are its children, indented
        Assert.Equal("feature", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
        var facts = ActorFacts(home);
        Assert.Equal(1, facts.Count(f => f["type"]!.GetValue<string>() == "minted" && f["role"]?.GetValue<string>() == "build" && f["kind"]!.GetValue<int>() == 1));   // one builder, an agent
        Assert.Contains("quest", (await home.OkAsync("rows", "quest")));
        Assert.DoesNotContain("\tline\t", await home.OkAsync("rows", "quest"));   // a kind narrows the rows
    }

    [Fact]
    public async Task With_an_intake_role_cast_one_ask_about_two_repositories_publishes_two_quests_and_the_owner_dispatches_nothing()
    {
        using var home = new Home();
        var first = home.NewRepo("r");
        Directory.CreateDirectory(Path.Combine(home.Folder, "work"));
        File.WriteAllText(Path.Combine(home.Folder, "work", "casting.json"), """{"roles":[{"role":"intake","place":"machine","agent":"claude-code","account":"any"}]}""");
        await home.ServeAsync();
        await SetUp(home, first);
        await home.OkAsync("repo", "add", "s", home.NewRepo("s").Folder);

        // The stand-in agent answers the intake with the plan it is told to say: YES, then a quest for each repository.
        await home.OkAsync("ask", "r", """both repositories need a note stub:say YES [{"repo":"r","title":"Note in r","brief":"add the note to r"},{"repo":"s","title":"Note in s","brief":"add the note to s"}]""");

        var quests = await home.OkAsync("rows", "quest");
        Assert.Equal(2, Regex.Matches(quests, @"(?m)^quest/[^\t]+\tquest\t").Count);
        Assert.Contains("Note in r", quests);
        Assert.Contains("Note in s", quests);
    }

    [Fact]
    public async Task A_host_killed_in_the_middle_of_a_run_and_served_again_recovers_the_run_and_the_line_and_the_run_lands_once()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        var host = await home.ServeAsync();
        await SetUp(home, repo);
        await home.OkAsync("ask", "r", "Add b.txt\nstub:hold\nstub:build b.txt feature");   // the builder holds until `release` exists
        var agents = Path.Combine(home.Folder, "agents");
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!Directory.Exists(agents) || !Directory.GetFiles(agents, "*", SearchOption.AllDirectories).Any(f => Path.GetDirectoryName(f)!.EndsWith("conversations")))
        {
            Assert.True(DateTime.UtcNow < until, "the builder's turn never began");
            await Task.Delay(100);
        }

        host.Crash();
        foreach (var folder in Directory.GetDirectories(agents, "conversations", SearchOption.AllDirectories))
        {
            // The agent no longer has the conversation, so its resume is refused and the line goes on as a briefed new part, whose brief
            // holds the turn until `release` exists.
            foreach (var conversation in Directory.GetFiles(folder)) File.Delete(conversation);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(folder)!, "release"), "");
        }
        await home.ServeAsync();

        await home.UntilAsync("the quest done after recovery", QuestDone, "rows");
        Assert.Equal("feature", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
        Assert.Single(repo.Git("log", "--format=%s", "main", "--", "b.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries));   // landed once
        var facts = ActorFacts(home);   // the crash ended the first epoch's builder as interrupted; the part that went on is minted of its family
        var builders = facts.Where(f => f["type"]!.GetValue<string>() == "minted" && f["role"]?.GetValue<string>() == "build").ToList();
        Assert.True(builders.Count >= 2);   // the resume that was refused and the briefed part after it are each minted
        Assert.Contains(facts, f => f["type"]!.GetValue<string>() == "ended" && f["id"]!.GetValue<string>() == builders[0]["id"]!.GetValue<string>() && f["why"]!.GetValue<string>() == "interrupted");
        Assert.All(builders, b => Assert.Equal(builders[0]["family"]!.GetValue<string>(), b["family"]!.GetValue<string>()));
        Assert.NotEqual(builders[0]["epoch"]!.GetValue<string>(), builders[^1]["epoch"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_look_that_throws_is_logged_by_its_stage_and_the_next_look_runs()
    {
        using var home = new Home();
        await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_FAULT"] = "lines", ["DAORIS_HOST_TESTING"] = "1" });   // Lines' look throws, every time

        var log = Path.Combine(home.Folder, "host.log");
        var until = DateTime.UtcNow.AddSeconds(30);
        var text = "";
        while (Regex.Matches(text, @"look lines: ").Count < 2 && DateTime.UtcNow < until)
        {
            await Task.Delay(100);
            if (!File.Exists(log)) continue;
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            text = new StreamReader(stream).ReadToEnd();
        }

        Assert.True(Regex.Matches(text, @"look lines: ").Count >= 2, "the look that threw was not followed by another");
        Assert.DoesNotContain("look delivery: ", text);   // the stage before it was not blamed
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);   // and the host still answers
    }

    static Dictionary<string, string> Testing(params (string, string)[] more) =>
        new(more.Select(m => KeyValuePair.Create(m.Item1, m.Item2))) { ["DAORIS_HOST_TESTING"] = "1" };

    static int Count(string text, string pattern) => Regex.Matches(text, pattern).Count;

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-3")]
    public async Task A_bad_look_period_is_ignored_with_a_log_line_and_the_host_serves(string period)
    {
        using var home = new Home();
        await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_LOOK_SECONDS"] = period });

        await home.LogUntilAsync("the ignored period", t => t.Contains("DAORIS_HOST_LOOK_SECONDS"));
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);
    }

    [Fact]
    public async Task The_fault_knob_is_honoured_only_when_testing_is_also_said()
    {
        using var home = new Home();
        await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_FAULT"] = "lines", ["DAORIS_HOST_TESTING"] = "0" });

        await home.LogUntilAsync("the ignored fault", t => t.Contains("DAORIS_HOST_FAULT"));
        await Task.Delay(2_000);   // several looks at this pace
        Assert.DoesNotContain("look lines: ", home.LogText());
    }

    [Fact]
    public async Task A_log_that_cannot_be_written_never_stops_the_looks_and_each_failed_write_is_counted()
    {
        using var home = new Home();
        Directory.CreateDirectory(Path.Combine(home.Folder, "host.log"));   // nothing can be written there
        var host = await home.ServeAsync(Testing(("DAORIS_HOST_FAULT", "delivery")));

        var until = DateTime.UtcNow.AddSeconds(30);
        while (Count(host.Error, "log write failed") < 2 && DateTime.UtcNow < until) await Task.Delay(100);

        Assert.True(Count(host.Error, "log write failed") >= 2, "the host's error stream: " + host.Error);
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);
    }

    [Fact]
    public async Task A_stage_that_runs_past_its_bound_is_cancelled_and_logged_and_the_next_looks_still_run()
    {
        using var home = new Home();
        await home.ServeAsync(Testing(("DAORIS_HOST_FAULT", "lines:hang"), ("DAORIS_HOST_STAGE_SECONDS", "1")));

        await home.LogUntilAsync("two stages cancelled", t => Count(t, @"look lines: .*timed out") >= 2);
        Assert.DoesNotContain("look delivery: ", home.LogText());
    }
}
