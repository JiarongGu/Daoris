using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Views;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The window's first slice with no window: the host's runtime in this process, Views' IPC module over it, and the page's two calls and its one event
/// made as the page makes them. A question that needs the owner is asked through the stand-in agent.</summary>
[Trait("Category", "Process")]
public class ViewsTests
{
    sealed class Page : IAsyncDisposable
    {
        readonly List<JsonNode> changes = [];
        readonly IDisposable subscription;
        TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int n;

        public Page(Home home)
        {
            Home = home;
            Runtime = HostRuntime.Start(home.Folder, TimeSpan.FromSeconds(0.5));
            var bus = new EventBus();
            subscription = bus.SubscribeToModule(ViewsModule.Name, message =>
            {
                TaskCompletionSource done;
                lock (changes)
                {
                    changes.Add(JsonSerializer.SerializeToNode((JsonElement)message.Payload!)!);
                    done = arrived;
                    arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                done.SetResult();
                return Task.CompletedTask;
            });
            Module = new ViewsModule(Runtime.Seat, bus);
        }

        public Home Home { get; }
        public HostRuntime Runtime { get; }
        ViewsModule Module { get; }

        public IReadOnlyList<JsonNode> Changes { get { lock (changes) return [.. changes]; } }

        public async Task<JsonNode> CallAsync(string type, object payload)
        {
            var response = await Module.HandleMessageAsync(new IpcRequest { Id = (++n).ToString(), Module = ViewsModule.Name, Type = type, Payload = JsonSerializer.SerializeToElement(payload) });
            Assert.True(response.Success, response.Error?.Code);
            return JsonSerializer.SerializeToNode((JsonElement)response.Data!)!;
        }

        public Task<JsonNode> OpenAsync() => OpenAsync("home");

        public Task<JsonNode> OpenAsync(string place) => CallAsync("OPEN", new { place });

        public Task<JsonNode> PressAsync(string row, string verb, object payload) => CallAsync("PRESS", new { row, verb, payload });

        public Task<JsonNode> PressAsync(string row, string verb, long version) => CallAsync("PRESS", new { row, verb, version });

        /// <summary>The first pushed change after the first `from` ones that the test accepts; a wait that never ends fails with what arrived.</summary>
        public async Task<JsonNode> ChangeAsync(string what, Func<JsonNode, bool> accept, int from = 0)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while (true)
            {
                Task next;
                lock (changes) next = arrived.Task;   // taken before the look, so a change that arrives during it is not missed
                if (Changes.Skip(from).FirstOrDefault(accept) is { } found) return found;
                try { await next.WaitAsync(stop.Token); }
                catch (OperationCanceledException) { throw new TimeoutException("the page never saw: " + what + "; it saw: " + string.Join("\n", Changes.Select(c => c.ToJsonString()))); }
            }
        }

        public async ValueTask DisposeAsync()
        {
            Module.Dispose();
            subscription.Dispose();
            await Runtime.DisposeAsync();
        }
    }

    /// <summary>A line whose builder asks a role nobody holds: its question reaches the owner. Returns the snapshot that holds it.</summary>
    static async Task<JsonNode> AskedAsync(Page page)
    {
        var repo = page.Home.NewRepo();
        string[][] steps =
        [
            ["repo", "add", "r", repo.Folder], ["account", "add", "claude-code", "a"], ["account", "sign-in", "a"],
            ["ask", "r", "Needs a review\nstub:tool ask {\"role\":\"reviewer\",\"words\":\"may I\"}"],
        ];
        foreach (var step in steps) await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        var opened = await page.OpenAsync();
        if (WaitingQuestion(opened) is null)   // not asked yet: the module pushes the question's row to the open place when it arrives
            await page.ChangeAsync("a question that needs the owner", c => c["upsert"]!.AsArray().Any(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou"));
        return await page.OpenAsync();
    }

    static JsonNode? WaitingQuestion(JsonNode snapshot) =>
        snapshot["rows"]!.AsArray().FirstOrDefault(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou");

    [Fact]
    public async Task Opening_Home_answers_a_snapshot_holding_a_question_that_needs_the_owner()
    {
        using var home = new Home();
        await using var page = new Page(home);

        var snapshot = await AskedAsync(page);

        var waiting = snapshot["rows"]!.AsArray().Single(r => (string?)r!["id"] == "section/waiting");   // Waiting on you holds the question
        Assert.Contains((string?)WaitingQuestion(snapshot)!["id"], waiting!["children"]!.AsArray().Select(c => (string?)c));
        Assert.Equal("home", (string?)snapshot["place"]);
        Assert.Contains(WaitingQuestion(snapshot)!["acts"]!.AsArray(), a => (string?)a!["verb"] == "yes");
    }

    [Fact]
    public async Task A_press_of_yes_answers_the_question_as_the_owner_and_the_change_that_follows_shows_it_answered()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var snapshot = await AskedAsync(page);
        var question = WaitingQuestion(snapshot)!;
        var id = (string)question["id"]!;
        var from = page.Changes.Count;

        var reply = await page.PressAsync(id, "yes", (long)question["version"]!);

        Assert.Equal("Done", (string?)reply["row"]!["state"]);
        var change = await page.ChangeAsync("the question answered in a change", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == id && (string?)r["state"] == "Done"), from);
        Assert.True((long)change["seq"]! > (long)snapshot["seq"]!);
    }

    [Fact]
    public async Task A_press_through_the_anonymous_pipe_is_refused_and_a_press_naming_a_stale_version_is_refused_by_its_unit()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var question = WaitingQuestion(await AskedAsync(page))!;
        var id = (string)question["id"]!;
        var version = (long)question["version"]!;

        var pipe = await home.OwnerPressAsync("answer", id.Replace("question/", ""), "yes", "ok");
        var stale = await page.PressAsync(id, "yes", version - 1);

        Assert.False(pipe["ok"]!.GetValue<bool>());
        Assert.Equal("work.refused.version", (string?)stale["refusal"]!["key"]);
        var again = WaitingQuestion(await page.OpenAsync());
        Assert.NotNull(again);   // neither press answered it
        Assert.Equal(version, (long)again["version"]!);
    }

    [Fact]
    public async Task A_change_after_a_gap_is_answered_by_a_fresh_snapshot_that_holds_the_state_as_it_is()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var first = await AskedAsync(page);
        var question = WaitingQuestion(first)!;
        var id = (string)question["id"]!;
        var from = page.Changes.Count;
        await page.PressAsync(id, "yes", (long)question["version"]!);
        await page.ChangeAsync("the question answered in a change", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == id && (string?)r["state"] == "Done"), from);

        var fresh = await page.OpenAsync();   // the page missed that change (a gap in `seq`) and asks again

        Assert.True((long)fresh["seq"]! > (long)first["seq"]!);
        Assert.Null(WaitingQuestion(fresh));
        Assert.Contains(fresh["rows"]!.AsArray(), r => (string?)r!["id"] == (string?)question["id"] && (string?)r["state"] == "Done");
    }

    static JsonNode? Row(JsonNode snapshot, Func<JsonNode, bool> where) => snapshot["rows"]!.AsArray().FirstOrDefault(r => where(r!));

    static JsonNode? Row(JsonNode snapshot, string id) => Row(snapshot, r => (string?)r["id"] == id);

    static bool Is(JsonNode? row, string kind) => (string?)row?["kind"] == kind;

    [Fact]
    public async Task A_repository_added_through_a_press_is_listed()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        Assert.NotNull(Row(await page.OpenAsync("company"), "composer/repository"));

        var reply = await page.PressAsync("composer/repository", "add", new { name = "r", path = repo.Folder });

        Assert.Null(reply["refusal"]);
        var listed = await page.OpenAsync("company");
        Assert.Equal("r", (string?)Row(listed, "repository/r")!["title"]!["authored"]);
        Assert.Contains("repository/r", Row(listed, "section/repositories")!["children"]!.AsArray().Select(c => (string?)c));
    }

    [Fact]
    public async Task An_account_added_with_the_machines_sign_in_and_signed_in_is_Ready()
    {
        using var home = new Home();
        await using var page = new Page(home);
        await page.OpenAsync("company");

        var added = await page.PressAsync("composer/account", "add", new { agent = "claude-code", name = "m" });
        var account = Row(await page.OpenAsync("company"), r => Is(r, "account") && (string?)r["title"]!["authored"] == "m")!;

        Assert.Null(added["refusal"]);
        Assert.Contains(account["acts"]!.AsArray(), a => (string?)a!["verb"] == "sign-in");
        var signed = await page.CallAsync("PRESS", new { row = (string)account["id"]!, verb = "sign-in" });
        Assert.Equal("agents.account.detail.ready", (string?)signed["row"]!["detail"]!["words"]!["key"]);
        Assert.DoesNotContain(signed["row"]!["acts"]!.AsArray(), a => (string?)a!["verb"] == "sign-in");
    }

    [Fact]
    public async Task An_ask_pressed_for_a_repository_starts_a_quest_and_a_line_that_Sessions_lists_and_the_lines_panel_holds_its_parts()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        foreach (var step in new[] { new[] { "repo", "add", "r", repo.Folder }, ["account", "add", "claude-code", "a"], ["account", "sign-in", "a"] })
            await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        Assert.Null(Row(await page.OpenAsync("sessions"), r => Is(r, "line")));
        Assert.Contains("repository/r", Row(await page.OpenAsync("asks"), "composer/ask")!["children"]!.AsArray().Select(c => (string?)c));
        await page.OpenAsync("sessions");
        var from = page.Changes.Count;

        var reply = await page.PressAsync("composer/ask", "ask", new { repo = "r", words = "Add b.txt\nstub:build b.txt feature" });

        Assert.Null(reply["refusal"]);
        var change = await page.ChangeAsync("the line in Sessions", c => c["upsert"]!.AsArray().Any(r => Is(r, "line")), from);
        var line = (string)change["upsert"]!.AsArray().First(r => Is(r, "line"))!["id"]!;
        var panel = await page.OpenAsync("session/" + line.Replace("line/", ""));
        Assert.Contains(line, Row(panel, "section/session")!["children"]!.AsArray().Select(c => (string?)c));
        Assert.NotNull(Row(panel, r => Is(r, "part")));
        Assert.NotEmpty(Row(panel, "section/story")!["children"]!.AsArray());
        Assert.NotEmpty(Row(await page.OpenAsync("asks"), r => Is(r, "ask"))!["children"]!.AsArray());
    }

    [Fact]
    public async Task A_press_from_the_anonymous_pipe_or_on_a_row_outside_the_open_place_is_refused()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        await page.OpenAsync("company");
        var payload = JsonSerializer.SerializeToElement(new { name = "x", path = repo.Folder });

        var anonymous = await page.Runtime.Seat.Views.PressAsync(Actor.Anonymous, new Press("composer/repository", "add", payload), CancellationToken.None);
        var pipe = await home.OwnerPressAsync("repo", "add", "x", repo.Folder);
        await page.OpenAsync("asks");
        var elsewhere = await page.PressAsync("composer/repository", "add", payload);

        Assert.Equal("views.refused.channel", anonymous.Refusal!.Key);
        Assert.False(pipe["ok"]!.GetValue<bool>());
        Assert.Equal("views.refused.place", (string?)elsewhere["refusal"]!["key"]);
        Assert.Null(Row(await page.OpenAsync("company"), "repository/x"));
    }
}
