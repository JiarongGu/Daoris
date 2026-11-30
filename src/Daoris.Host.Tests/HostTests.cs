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

    static bool QuestDone(string rows) => Regex.IsMatch(rows, @"^\s*quest/[^\t]+\tquest\tDone\t", RegexOptions.Multiline);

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
    public async Task The_key_is_made_at_the_first_start_and_its_file_is_the_current_users_alone()
    {
        using var home = new Home();
        await home.ServeAsync();

        Assert.Equal(32, home.Key.Length);
        if (OperatingSystem.IsWindows()) AssertOnlyMine(Path.Combine(home.Folder, "owner.key"));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static void AssertOnlyMine(string file)
    {
        var security = new FileInfo(file).GetAccessControl();
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var rules = security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
        Assert.True(security.AreAccessRulesProtected);
        Assert.All(rules, r => Assert.Equal(me, r.IdentityReference));
    }

    [Fact]
    public async Task A_press_with_a_wrong_mac_a_stale_time_or_a_replayed_mac_is_refused_and_the_clients_press_is_accepted()
    {
        using var home = new Home();
        await home.ServeAsync();

        var wrong = await home.PressAsync("rows", [], Home.Now, mac: new string('0', 64));
        Assert.False(wrong["ok"]!.GetValue<bool>());
        Assert.Contains("mac", wrong["text"]!.GetValue<string>());

        var stale = await home.PressAsync("rows", [], Home.Now - 3 * 60_000);   // a right mac, three minutes old
        Assert.False(stale["ok"]!.GetValue<bool>());
        Assert.Contains("stale", stale["text"]!.GetValue<string>());
        var ahead = await home.PressAsync("rows", [], Home.Now + 3 * 60_000);
        Assert.False(ahead["ok"]!.GetValue<bool>());

        var at = Home.Now;
        var first = await home.PressAsync("rows", [], at);
        Assert.True(first["ok"]!.GetValue<bool>());
        var replay = await home.PressAsync("rows", [], at);   // the same press again
        Assert.False(replay["ok"]!.GetValue<bool>());
        Assert.Contains("replay", replay["text"]!.GetValue<string>());

        var client = await home.RunAsync("rows");
        Assert.Equal(0, client.Exit);

        var refused = await home.RunAsync("repo", "add", "x", home.Folder);   // not a git root: the client prints the words and exits 1
        Assert.Equal(1, refused.Exit);
        Assert.NotEmpty(refused.Error + refused.Out);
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
        Assert.Contains("quest", (await home.OkAsync("rows", "quest")));
        Assert.DoesNotContain("\tline\t", await home.OkAsync("rows", "quest"));   // a kind narrows the rows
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
    }

    [Fact]
    public async Task A_look_that_throws_is_logged_by_its_stage_and_the_next_look_runs()
    {
        using var home = new Home();
        await home.ServeAsync(new Dictionary<string, string> { ["DAORIS_HOST_FAULT"] = "lines" });   // Lines' look throws, every time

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
}
