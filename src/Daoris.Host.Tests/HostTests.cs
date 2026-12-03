using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;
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

    static bool SessionDone(string rows) => Regex.IsMatch(rows, @"^\s*session/[^\t]+\tsession\tDone\t", RegexOptions.Multiline);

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
        var repo = home.NewRepo();
        await home.ServeAsync(consoleSeat: false);

        var reply = await home.SeatAsync("repo", "add", "r", repo.Folder);

        Assert.False(reply["ok"]!.GetValue<bool>());
        Assert.Contains("no console seat", reply["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_stopped_runtime_refuses_a_press_with_words_and_has_let_the_home_go()
    {
        using var home = new Home();
        var runtime = HostRuntime.Start(home.Folder);
        await runtime.DisposeAsync();

        var refused = await Assert.ThrowsAnyAsync<Exception>(() => runtime.PressAsync(["rows"], runtime.Seat.Owner, Bounded.Token));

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
        var refusals = new[] { new[] { "set", "nonsense", "machine", "owner" }, ["set", "ask.part", "machine", "sometimes"], ["set", "ask.part", "machine", "ask"], ["set", "ask.part", "machine", "owner", "a.cs"], ["remove", "ask.part", "machine/nowhere"] };
        foreach (var verb in refusals) Assert.False((await home.SeatAsync(["policy", .. verb]))["ok"]!.GetValue<bool>(), string.Join(' ', verb));
        Assert.Contains("ask.part", await home.OkAsync("policy", "set", "ask.part", "machine/r", "deny"));   // a deny is a rule like any
        Assert.Contains("land", await home.OkAsync("policy", "remove", "land", "machine/r", "docs/**", "src/**"));
        Assert.False((await home.SeatAsync("policy", "remove", "land", "machine/r", "docs/**", "src/**"))["ok"]!.GetValue<bool>());   // already gone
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
        Assert.Contains("no permission for operate", elsewhere.Error);
        Assert.DoesNotContain("x at", await home.OkAsync("rows") + (await home.OkAsync("repo", "add", "y", repo.Folder)));
        foreach (var verb in new[] { new[] { "answer", "q", "yes", "ok" }, ["policy", "remove", "ask.part", "machine"], ["ask", "r", "words"], ["stop", "l", "why"] })
        {
            var refused = await home.RunAsync(verb);
            Assert.Equal(1, refused.Exit);
            Assert.Contains("no permission for operate", refused.Error);
        }
        var anonymousPipe = await home.OwnerPressAsync("policy", "set", "ask.part", "machine", "owner");
        Assert.False(anonymousPipe["ok"]!.GetValue<bool>());   // the pipe is no owner's door whatever it says
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);   // reads are anonymous's
    }

    [Fact]
    public async Task Repo_add_ask_and_rows_take_the_session_through_the_host_end_to_end_and_rows_shows_it_done()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync();
        await SetUp(home, repo);

        Assert.Matches(@"^session s-[0-9a-f]{8}$", (await home.OkAsync("ask", "r", "Add b.txt\nstub:build b.txt feature")).Trim());   // the one id, said once

        var rows = await home.UntilAsync("the session done", SessionDone, "rows");
        Assert.Matches(@"(?m)^line/[^\t]+\tline\t", rows);
        Assert.Matches(@"(?m)^  part/[^\t]+\tpart\t", rows);   // a line's parts are its children, indented
        Assert.Equal("feature", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
        var facts = ActorFacts(home);
        Assert.Equal(1, facts.Count(f => f["type"]!.GetValue<string>() == "minted" && f["role"]?.GetValue<string>() == "builder" && f["kind"]!.GetValue<int>() == 1));   // one builder, an agent
        Assert.Contains("session", (await home.OkAsync("rows", "session")));
        Assert.DoesNotContain("\tline\t", await home.OkAsync("rows", "session"));   // a kind narrows the rows
    }

    [Fact]
    public async Task A_check_a_review_statement_puts_to_a_role_is_asked_in_the_session_of_the_runs_line()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync();
        await SetUp(home, repo);
        await home.OkAsync("policy", "set", "land", "machine/r", "ask:supervisor");   // the landing's requirement: the supervisor reviews

        await home.OkAsync("ask", "r", "Add b.txt\nstub:build b.txt feature");

        var path = Path.Combine(home.Folder, "work", "questions.jsonl");
        await home.UntilAsync("the check asked", _ => TryRead(path, out var text) && text.Contains("change.check"), "rows");
        TryRead(path, out var asked);
        var asker = Regex.Match(asked.Split('\n').First(l => l.Contains("change.check")), "\"[Aa]skerActor\":\"(actor-[0-9a-f]+)\"").Groups[1].Value;
        var session = ActorFacts(home).First(f => f["id"]!.GetValue<string>() == asker && f["session"] is not null)["session"]!.GetValue<string>();   // the run, the line and the session have one id: no list of makers carries it
        Assert.True(File.Exists(Path.Combine(home.Folder, "lines", "sessions", session + ".jsonl")));
    }

    static bool TryRead(string path, out string text)
    {
        try { using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); text = new StreamReader(s).ReadToEnd(); return true; }
        catch (IOException) { text = ""; return false; }
    }

    [Fact]
    public async Task With_an_intake_role_cast_one_ask_about_two_repositories_publishes_two_sessions_the_unnamed_ones_on_the_supervisors_yes_and_the_owner_dispatches_nothing()
    {
        using var home = new Home();
        var first = home.NewRepo("r");
        Directory.CreateDirectory(Path.Combine(home.Folder, "work"));
        File.WriteAllText(Path.Combine(home.Folder, "work", "casting.json"), """{"roles":[{"role":"intake","place":"machine","agent":"claude-code","account":"any"},{"role":"supervisor","place":"machine","agent":"claude-code","account":"any"}]}""");
        await home.ServeAsync();
        await SetUp(home, first);
        await home.OkAsync("repo", "add", "s", home.NewRepo("s").Folder);

        // The stand-in agent answers the intake with the plan it is told to say: YES, then a session for each repository.
        await home.OkAsync("ask", "r", """both repositories need a note stub:say YES [{"repo":"r","title":"Note in r","brief":"add the note to r"},{"repo":"s","title":"Note in s","brief":"add the note to s stub:say YES it belongs there"}]""");

        var sessions = await home.UntilAsync("both sessions published", t => Regex.Matches(t, @"(?m)^session/[^\t]+\tsession\t").Count == 2, "rows", "session");   // the press returned at once: the answer publishes them
        Assert.Equal(2, Regex.Matches(sessions, @"(?m)^session/[^\t]+\tsession\t").Count);
        Assert.Contains("Note in r", sessions);
        Assert.Contains("Note in s", sessions);
    }

    [Fact]
    public async Task A_landing_the_policy_makes_the_owners_in_one_repository_is_their_card_for_a_run_there()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        await home.ServeAsync();
        await SetUp(home, repo);
        await home.OkAsync("policy", "set", "land", "machine/r", "owner");

        await home.OkAsync("ask", "r", "Add b.txt\nstub:build b.txt feature");

        await home.UntilAsync("the owner's landing card", t => Regex.IsMatch(t, @"(?m)^question/\S+\tquestion\tNeedsYou\t.*work\.kind.land") && Regex.IsMatch(t, @"(?m)^\s*evidence/\S+\tevidence\t.*\tr [0-9a-f]{40}\b"), "rows", "question");   // its kind, over the candidate it decides on
        Assert.False(File.Exists(Path.Combine(repo.Folder, "b.txt")));   // nothing lands before their yes
    }

    [Fact]
    public async Task A_host_killed_in_the_middle_of_a_run_and_served_again_recovers_the_run_and_the_line_and_the_run_lands_once()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        var host = await home.ServeAsync();
        await SetUp(home, repo);
        await home.OkAsync("ask", "r", "Add b.txt\nstub:hold\nstub:build b.txt feature");   // the builder holds until `release` exists
        await home.UntilAsync("the builder's turn", rows => Regex.IsMatch(rows, @"^\s*line/\S+\tline\tWorking\t", RegexOptions.Multiline), "rows");   // the ask returns before its line starts
        var agents = Path.Combine(home.Folder, "agents");

        host.Crash();
        foreach (var folder in Directory.GetDirectories(agents, "conversations", SearchOption.AllDirectories))
        {
            // The agent no longer has the conversation, so its resume is refused and the line goes on as a briefed new part, whose brief
            // holds the turn until `release` exists.
            foreach (var conversation in Directory.GetFiles(folder)) File.Delete(conversation);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(folder)!, "release"), "");
        }
        await home.ServeAsync();

        await home.UntilAsync("the session done after recovery", SessionDone, "rows");
        Assert.Equal("feature", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
        Assert.Single(repo.Git("log", "--format=%s", "main", "--", "b.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries));   // landed once
        var facts = ActorFacts(home);   // the crash ended the first epoch's builder as interrupted; the part that went on is minted of its session
        var builders = facts.Where(f => f["type"]!.GetValue<string>() == "minted" && f["role"]?.GetValue<string>() == "builder").ToList();
        Assert.True(builders.Count >= 2);   // the resume that was refused and the briefed part after it are each minted
        Assert.Contains(facts, f => f["type"]!.GetValue<string>() == "ended" && f["id"]!.GetValue<string>() == builders[0]["id"]!.GetValue<string>() && f["why"]!.GetValue<string>() == "interrupted");
        Assert.All(builders, b => Assert.Equal(builders[0]["session"]!.GetValue<string>(), b["session"]!.GetValue<string>()));
        Assert.NotEqual(builders[0]["epoch"]!.GetValue<string>(), builders[^1]["epoch"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_session_opened_in_the_ledger_that_nobody_took_and_has_no_log_is_started_when_the_host_is_served_and_lands()
    {
        using var home = new Home();
        var repo = home.NewRepo();
        var host = await home.ServeAsync();
        await SetUp(home, repo);
        host.Crash();   // the host ended between its words and any start
        var at = DateTimeOffset.UtcNow.ToString("O");
        File.WriteAllLines(Path.Combine(home.Folder, "work", "ledger.jsonl"),
        [
            $$$"""{"seq":1,"at":"{{{at}}}","fact":{"type":"said","id":"a-0001","words":"Add b.txt","by":"owner"}}""",
            $$$"""{"seq":2,"at":"{{{at}}}","fact":{"type":"opened","session":"s-00000001","said":"a-0001","repo":"r","title":"Add b.txt","brief":"stub:build b.txt feature"}}""",
        ]);

        await home.ServeAsync();

        await home.UntilAsync("the unstarted session done", SessionDone, "rows");
        Assert.Equal("feature", File.ReadAllText(Path.Combine(repo.Folder, "b.txt")));
    }

    [Fact]
    public async Task A_fact_its_subscriber_cannot_take_is_one_stalled_row_and_the_host_serves_on()
    {
        using var home = new Home();
        var clock = new SystemClock();   // a timer an earlier host left, due now, for a line this home does not hold
        var actors = new Actors(Path.Combine(home.Folder, "actors"), clock);
        var job = actors.Mint(ActorKind.Job, null, new ActorScope("bus"));
        new Bus(Path.Combine(home.Folder, "bus"), clock, job).Set("line.due@1", "gone", clock.Now, job);
        await home.ServeAsync();

        await home.LogUntilAsync("the subject parked", t => t.Contains("parked gone"));
        await home.UntilAsync("the stalled row", t => t.Contains("stalled/lines/gone"), "rows", "stalled");   // the subject is parked in the log before its row is read
    }

    [Fact]
    public async Task A_log_that_cannot_be_written_never_stops_the_host_and_each_failed_write_is_counted()
    {
        using var home = new Home();
        Directory.CreateDirectory(Path.Combine(home.Folder, "host.log"));   // nothing can be written there
        var host = await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_REGISTRY"] = "elsewhere" });   // ignored, and said: a line to write

        var until = DateTime.UtcNow.AddSeconds(30);
        while (!host.Error.Contains("log write failed") && DateTime.UtcNow < until) await Task.Delay(100);

        Assert.Contains("log write failed", host.Error);
        Assert.Equal(0, (await home.RunAsync("rows")).Exit);
    }

    [Fact]
    public void The_rows_verb_prints_a_part_of_words_once_in_its_place_and_never_fills_a_value_that_looks_like_one()
    {
        var words = new Kernel.Rows.Words("k", new Dictionary<string, string> { ["role"] = "{by}" }, new Dictionary<string, Kernel.Rows.Words> { ["by"] = new("actor.agent", new Dictionary<string, string> { ["role"] = "builder" }) });

        Assert.Equal("k role={by} by=(actor.agent role=builder)", RowsText.Say(words));
    }
}
