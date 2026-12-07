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
/// made as the page makes them. A question that needs root is asked through the stand-in agent.</summary>
[Trait("Category", "Process")]
public partial class ViewsTests
{
    sealed class Page : IAsyncDisposable
    {
        readonly List<JsonNode> changes = [];
        /// <summary>The folders the desktop was asked to open.</summary>
        public readonly List<string> Opened = [];
        readonly IDisposable subscription;
        TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int n;

        public Page(Home home)
        {
            Home = home;
            Runtime = HostRuntime.Start(home.Folder, Profile(home), Opened.Add);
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

        /// <summary>The machine's own sign-ins live beside the home under the scratch folder, never in the user's real profile.</summary>
        public static string Profile(Home home) => Path.Combine(Path.GetDirectoryName(home.Folder)!, "profile");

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

        /// <summary>The place once it shows `row`: the units' first rows reach the views a moment after the host starts, as changes to the open place.</summary>
        public Task<JsonNode> OpenShowingAsync(string place, string row) => OpenShowingAsync(place, row, r => (string?)r["id"] == row);

        /// <summary>A change that shows it may be one already past (a card answered a moment before, pushed late), so the place is opened again until it shows it, a few rounds, each wait bounded.</summary>
        public async Task<JsonNode> OpenShowingAsync(string place, string what, Func<JsonNode, bool> shows)
        {
            for (var round = 0; round < 5; round++)
            {
                var from = Changes.Count;
                var snapshot = await OpenAsync(place);
                if (snapshot["rows"]!.AsArray().Any(r => shows(r!))) return snapshot;
                await ChangeAsync(what, c => c["upsert"]!.AsArray().Any(r => shows(r!)), from);
            }
            throw new InvalidOperationException($"{place} never showed {what}");
        }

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

    /// <summary>A line whose builder asks a role nobody holds: its question reaches root. Returns the snapshot that holds it.</summary>
    static async Task<JsonNode> AskedAsync(Page page)
    {
        var repo = page.Home.NewRepo();
        // A role nobody holds waits as vacant for its hours: none here, so the question is the final exit at once; the machine's Claude keeps `permissions`.
        Directory.CreateDirectory(Path.Combine(page.Home.Folder, "work"));
        File.WriteAllText(Path.Combine(page.Home.Folder, "work", "casting.json"), """{"vacancyHours":0,"roles":[{"role":"permissions","place":"machine","agent":"claude-code","account":"any"}]}""");
        string[][] steps =
        [
            ["repo", "add", "r", repo.Folder], ["account", "add", "claude-code"], ["account", "sign-in", "claude-code #1"],
            ["open", "r", "Needs a review\nstub:tool ask {\"role\":\"reviewer\",\"words\":\"may I\"}"],
        ];
        foreach (var step in steps) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        var opened = await page.OpenAsync();
        if (WaitingQuestion(opened) is null)   // not asked yet: the module pushes the question's row to the open place when it arrives
            await page.ChangeAsync("a question that needs root", c => c["upsert"]!.AsArray().Any(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou"));
        return await page.OpenAsync();
    }

    static JsonNode? WaitingQuestion(JsonNode snapshot) =>
        snapshot["rows"]!.AsArray().FirstOrDefault(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou");

    [Fact]
    public async Task Opening_Home_answers_a_snapshot_holding_a_question_that_needs_root()
    {
        using var home = new Home();
        await using var page = new Page(home);

        var snapshot = await AskedAsync(page);

        var waiting = snapshot["rows"]!.AsArray().Single(r => (string?)r!["id"] == "section/waiting");   // Waiting on you holds the wait that holds the question
        var asked = (string?)WaitingQuestion(snapshot)!["id"];
        var held = waiting!["children"]!.AsArray().Select(c => (string?)c).SelectMany(c => snapshot["rows"]!.AsArray().Where(r => (string?)r!["id"] == c).SelectMany(r => (r!["children"]?.AsArray() ?? []).Select(k => (string?)k).Append(c)));   // the wait that holds the question, or the card itself while its line is not yet published
        Assert.Contains(asked, held);
        Assert.Equal("home", (string?)snapshot["place"]);
        Assert.Contains(WaitingQuestion(snapshot)!["acts"]!.AsArray(), a => (string?)a!["verb"] == "yes");
    }

    [Fact]
    public async Task A_press_of_yes_answers_the_question_as_root_and_the_change_that_follows_shows_it_answered()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var snapshot = await AskedAsync(page);
        var question = WaitingQuestion(snapshot)!;
        var id = (string)question["id"]!;
        var from = page.Changes.Count;

        var reply = await page.PressAsync(id, "yes", (long)question["version"]!);

        Assert.Equal("Done", (string?)reply["row"]!["state"]);
        var change = await page.ChangeAsync("the question answered in a change (it leaves the wait it stood in)", c => c.ToJsonString().Contains(id), from);
        Assert.True((long)change["seq"]! > (long)snapshot["seq"]!);
    }

    [Fact]
    public async Task A_press_is_refused_when_it_names_a_stale_version_comes_from_the_anonymous_seat_or_is_on_a_row_outside_the_open_place()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var question = WaitingQuestion(await AskedAsync(page))!;
        var id = (string)question["id"]!;
        var version = (long)question["version"]!;

        var stale = await page.PressAsync(id, "yes", version - 1);
        var anonymous = await page.Runtime.Seat.Views.PressAsync(Actor.Anonymous, new Kernel.Rows.Press(id, "yes", null, version), Bounded.Token);
        await page.OpenAsync("settings/repositories");
        var elsewhere = await page.PressAsync(id, "yes", version);

        Assert.Equal("work.refused.version", (string?)stale["refusal"]!["key"]);
        Assert.Equal("views.refused.permission", anonymous.Refusal!.Key);
        Assert.Equal("views.refused.place", (string?)elsewhere["refusal"]!["key"]);
        Assert.Equal(version, (long)WaitingQuestion(await page.OpenAsync())!["version"]!);   // none of them answered it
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
        await page.ChangeAsync("the question answered in a change", c => c.ToJsonString().Contains(id), from);   // the question, answered, is upserted or leaves its thread

        var fresh = await page.OpenAsync();   // the page missed that change (a gap in `seq`) and asks again

        Assert.True((long)fresh["seq"]! > (long)first["seq"]!);
        Assert.Null(WaitingQuestion(fresh));
        Assert.DoesNotContain(fresh["rows"]!.AsArray(), r => (string?)r!["id"] == (string?)question["id"] && (string?)r["state"] == "NeedsYou");   // answered: it no longer waits in its thread
    }

    [Fact]
    public async Task An_account_is_added_and_signed_in_from_a_provider_s_row_with_no_name_asked_and_the_card_is_named_by_its_provider_until_it_is_signed_in()
    {
        using var home = new Home();
        await using var page = new Page(home);
        await page.OpenShowingAsync("settings/accounts", "provider/claude-code");
        var from = page.Changes.Count;
        var added = await page.PressAsync("provider/claude-code", "sign-in", new { });
        Assert.Null(added["refusal"]);
        var card = await page.ChangeAsync("the account", c => c["upsert"]!.AsArray().Any(r => Is(r, "account")), from);
        var id = (string)card["upsert"]!.AsArray().First(r => Is(r, "account"))!["id"]!;
        Assert.Equal(("agents.account.title", null), ((string?)Row(await page.OpenAsync("settings/accounts"), id)!["title"]!["words"]!["key"], (string?)Row(await page.OpenAsync("settings/accounts"), id)!["title"]!["authored"]));
        await page.ChangeAsync("the studio, still the open place, pushing the account ready", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == id && (string?)r["detail"]?["words"]?["key"] == "agents.account.detail.ready"), from);
    }


    static JsonNode? Row(JsonNode snapshot, Func<JsonNode, bool> where) => snapshot["rows"]!.AsArray().FirstOrDefault(r => where(r!));

    static JsonNode? Row(JsonNode snapshot, string id) => Row(snapshot, r => (string?)r["id"] == id);

    static bool Is(JsonNode? row, string kind) => (string?)row?["kind"] == kind;

    [Fact]
    public async Task A_repository_and_an_account_added_through_presses_are_listed_each_with_its_acts()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        await page.OpenShowingAsync("settings/repositories", "composer/repository");
        var reply = await page.PressAsync("composer/repository", "add", new { name = "r", path = repo.Folder });
        await page.OpenShowingAsync("settings/accounts", "provider/claude-code");
        var added = await page.PressAsync("provider/claude-code", "sign-in", new { });

        Assert.True(reply["refusal"] is null && added["refusal"] is null, reply.ToJsonString() + added.ToJsonString());
        await page.OpenShowingAsync("settings/repositories", "the repository", r => (string?)r["id"] == "repository/r");
        await page.OpenShowingAsync("settings/accounts", "the account", r => Is(r, "account"));
        var accountsPage = await page.OpenAsync("settings/accounts");
        var listed = await page.OpenAsync("settings/repositories");
        Assert.Equal("r", (string?)Row(listed, "repository/r")!["title"]!["authored"]);
        Assert.Null(Row(listed, "repository/r")!["detail"]);   // a row carries no machine path: the folder is root's to open
        Assert.Contains(Row(listed, "repository/r")!["acts"]!.AsArray(), a => (string?)a!["verb"] == "open-folder");
        Assert.True((await page.CallAsync("PRESS", new { row = "repository/r", verb = "open-folder" }))["refusal"] is null);
        Assert.Equal([repo.Folder], page.Opened);
        Assert.Contains("repository/r", Row(listed, "section/repositories")!["children"]!.AsArray().Select(c => (string?)c));
        Assert.Contains(Row(accountsPage, r => Is(r, "account"))!["acts"]!.AsArray(), a => (string?)a!["verb"] == "rename");
    }

    [Fact]
    public async Task The_provider_list_adds_an_account_in_a_home_of_Daoris_s_own_or_in_the_machine_s_and_lists_no_agent_held_by_a_key_configured_elsewhere()
    {
        using var home = new Home();
        await using var page = new Page(home);
        new Daoris.Kernel.FileStore(home.Folder).Write("toolchain", new Dictionary<string, Daoris.Agents.ToolEntry> { ["claude-code"] = new("@example/adapter", "1.0.0", Path.Combine(home.Folder, "no-such-adapter")) });   // installed (its program starts nowhere: only the add and the press are looked at)
        var studio = await page.OpenShowingAsync("settings/accounts", "provider/claude-code");
        var list = Row(studio, "composer/account")!;
        Assert.Equal("Providers", (string?)list["shape"]);
        Assert.Equal(["provider/claude-code", "provider/codex-acp", "provider/gemini-cli"], list["children"]!.AsArray().Select(c => (string?)c).Order());   // the OpenAI-compatible kind's key is not something the window takes; Gemini's is pasted on its row
        Assert.Equal(["sign-in", "use-machine", "update"], Row(studio, "provider/claude-code")!["acts"]!.AsArray().Select(a => (string?)a!["verb"]));
        Assert.Null(Row(studio, "provider/openai-compatible"));

        var own = await page.PressAsync("provider/claude-code", "sign-in", new { });
        var machine = await page.PressAsync("provider/claude-code", "use-machine", new { });

        Assert.True(own["refusal"] is null && machine["refusal"] is null, own.ToJsonString() + machine.ToJsonString());
        var listed = await page.OpenShowingAsync("settings/accounts", "two accounts counted", r => (string?)r["id"] == "status/accounts" && (string?)r["title"]?["words"]?["args"]?["total"] == "2");
        Assert.All(listed["rows"]!.AsArray().Where(r => Is(r, "account")), r => Assert.Equal("Account", (string?)r!["shape"]));
        var twice = await page.PressAsync("provider/claude-code", "use-machine", new { });
        Assert.Contains("already keeps its sign-in in that folder", (string?)twice["refusal"]!["args"]!["why"]);   // one sign-in on one folder: refused in words, never silent
        var folders = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(home.Folder, "accounts.json", SearchOption.AllDirectories).Single()))!["accounts"]!.AsArray().Select(a => (string)a!["folder"]!).ToList();
        Assert.Equal(1, folders.Count(f => f.StartsWith(home.Folder, StringComparison.Ordinal)));
        Assert.Contains(Path.Combine(Page.Profile(home), ".claude"), folders);   // the scratch profile's, not the user's own
        var refused = await page.PressAsync("provider/openai-compatible", "sign-in", new { });
        Assert.Equal("views.refused.place", (string?)refused["refusal"]!["key"]);   // no such row is on the place
    }

    // What leaves the window carries a provider and a number and never who the account is signed in as nor the label the owner gave it: the console's rows, the assistant's
    // reads and brief, and everything the home keeps (logs, facts, bus records) but the accounts' own file, which holds the label.
    [Theory]
    [InlineData("the console's rows")]
    [InlineData("the assistant's read_accounts")]
    [InlineData("the assistant's brief")]
    [InlineData("everything the home keeps beside the accounts' file")]
    public async Task What_leaves_the_window_names_an_account_by_its_provider_and_number_and_never_by_its_identity_or_label(string path)
    {
        const string Label = "Zed-Private-Label", Who = "owner@example.invalid";
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        Directory.CreateDirectory(Page.Profile(home));
        File.WriteAllText(Path.Combine(Page.Profile(home), ".claude.json"), "{\"oauthAccount\":{\"displayName\":\"Owner\",\"emailAddress\":\"" + Who + "\"}}");
        foreach (var step in new[] { new[] { "repo", "add", "r", repo.Folder }, ["account", "add", "claude-code", "--machine"], ["account", "sign-in", "claude-code #1"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        var card = Row(await page.OpenShowingAsync("settings/accounts", "the account", r => Is(r, "account")), r => Is(r, "account"))!;
        Assert.Null((await page.PressAsync((string)card["id"]!, "rename", new { label = Label }))["refusal"]);
        await Her(page);
        await page.Runtime.PressAsync(["open", "r", "Work\nstub:echo"], page.Runtime.Seat.Root, Bounded.Token);   // a session under the account: its facts and bus records
        string Kept(string f) { try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return new StreamReader(s).ReadToEnd(); } catch (IOException) { return ""; } }
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!(await page.Runtime.PressAsync(["rows"], page.Runtime.Seat.Root, Bounded.Token)).Contains("	part	", StringComparison.Ordinal)) { guard.Token.ThrowIfCancellationRequested(); await Task.Yield(); }   // the part starts on its own task: its row, and so its facts, exist before they are looked in

        var out_ = path switch
        {
            "the console's rows" => await page.Runtime.PressAsync(["rows"], page.Runtime.Seat.Root, Bounded.Token),
            "the assistant's read_accounts" => await AssistantCall(page, "read_accounts", new { }),
            "the assistant's brief" => await AssistantHeard(page, await AssistantSay(page, "stub:echo")),   // her first turn is briefed, and the stub says its prompt back
            _ => string.Join("\n", Directory.GetFiles(home.Folder, "*", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).StartsWith("accounts.json", StringComparison.Ordinal)).Select(Kept)),
        };

        Assert.DoesNotContain(Label, out_);
        Assert.DoesNotContain(Who, out_);
        if (path != "everything the home keeps beside the accounts' file") Assert.Contains("Claude Code 1", out_);
    }


    [Fact]
    public async Task The_set_up_offers_an_account_of_Codex_to_cast_as_it_does_one_of_Claude()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        foreach (var step in new[] { new[] { "repo", "add", "r", repo.Folder }, ["account", "add", "codex-acp"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        await page.OpenShowingAsync("repository/r", "a Codex account among the choices", r => ((string?)r["id"])?.Contains("/codex-acp/acct-", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task An_ask_pressed_for_a_repository_starts_a_session_and_a_line_that_Home_lists_the_lines_panel_holds_its_parts_and_no_row_the_Chinese_window_shows_says_an_id()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        await page.OpenShowingAsync("home", "composer/ask");
        foreach (var step in new[] { new[] { "repo", "add", "r", repo.Folder }, ["account", "add", "claude-code"], ["account", "sign-in", "claude-code #1"] })
            await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        await page.ChangeAsync("the repository among the composer's choices", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == "composer/ask" && r["children"]!.AsArray().Any(k => (string?)k == "repository/r")));
        var from = page.Changes.Count;

        var reply = await page.PressAsync("composer/ask", "ask", new { repo = "repository/r", words = "Add b.txt\nstub:build b.txt feature" });

        Assert.True(reply["refusal"] is null, reply.ToJsonString());
        var made = (string?)reply["made"];   // the act names what it made, the session the words opened, which the window opens
        Assert.StartsWith("session/", made);
        var place = made!;
        var shown = await page.OpenShowingAsync("home", "the session's row in the side list", r => (string?)r["id"] == "line/" + place["session/".Length..] && r["opens"] is not null);   // its line arrives a moment after it
        Assert.NotNull(Row(shown, r => ((string?)r["id"])!.StartsWith("side/") && r["children"]!.AsArray().Any(c => (string?)c == "line/" + place["session/".Length..])));
        var line = "line/" + place["session/".Length..];
        from = page.Changes.Count;
        var panel = await page.OpenAsync(place);
        if (Row(panel, r => Is(r, "part")) is null)   // the part and its story come after the line's: the part opens when the scheduler admits its session and its agent answers
        {
            await page.ChangeAsync("the line's part", c => c["upsert"]!.AsArray().Any(r => Is(r, "part")), from);
            panel = await page.OpenAsync(place);
        }
        Assert.Contains(line, Row(panel, "section/session")!["children"]!.AsArray().Select(c => (string?)c));
        Assert.NotNull(Row(panel, r => Is(r, "part")));
        Assert.NotEmpty(Row(panel, "section/story")!["children"]!.AsArray());
        // The Chinese window shows a row's words with their arguments in place: none is a role's, an end's, a place's, a tier's or a copy's id.
        string[] ids = ["builder", "reader", "supervisor", "permissions", "panel", "Done", "Cancelled", "Lost", "machine", "machine/r"];
        static IEnumerable<string> Said(JsonNode? n) => n is JsonArray a ? a.SelectMany(Said) : n is not JsonObject o ? [] : o.SelectMany(p => p.Key == "authored" ? [(string?)p.Value ?? ""] : p.Key == "args" ? p.Value!.AsObject().Select(v => (string?)v.Value ?? "") : Said(p.Value));
        var (ended, risk) = (await page.OpenShowingAsync(place, "the session's end", r => Is(r, "story") && (string?)r["title"]?["words"]?["key"] == "lines.story.part-ended"), await page.OpenAsync("settings/risk"));
        await page.OpenShowingAsync("repository/r", "setup/r/cast/reader");
        await page.PressAsync("setup/r/cast/reader", "set", new { value = "setup/r/cast/reader/claude-code/any" });   // a plan that casts a role at the repository's place
        var plan = await page.OpenShowingAsync("repository/r", "the reader cast", r => (string?)r["title"]?["words"]?["key"] == "host.setup.cast.to.any");
        Assert.DoesNotContain(new[] { ended, risk, plan }.SelectMany(Said), ids.Contains);
    }

    [Fact]
    public async Task An_ask_pressed_with_the_assistant_picked_opens_her_session_with_the_words_standing_as_its_first_block_before_any_model_answers()
    {
        using var home = new Home();
        await using var page = new Page(home);
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"] }) await Root(page, step);
        var sid = await Her(page);
        await page.OpenShowingAsync("home", "composer/ask");

        var reply = await page.PressAsync("composer/ask", "ask", new { repo = "choice/assistant", words = "Plan the week\nstub:echo" });

        Assert.True(reply["refusal"] is null, reply.ToJsonString());
        Assert.Equal($"session/{sid}", (string?)reply["made"]);
        var place = await page.OpenShowingAsync($"session/{sid}", "her words as the first block", r => (string?)r["shape"] == "SaidTo");
        Assert.Equal("Plan the week\nstub:echo", (string?)Row(place, r => (string?)r["shape"] == "SaidTo")!["title"]!["authored"]);
    }

    [Fact]
    public async Task Each_composer_states_the_form_it_takes_words_in_and_what_it_asks_root_to_pick()
    {
        using var home = new Home();
        await using var page = new Page(home);

        var opened = await page.OpenShowingAsync("home", "composer/ask");

        var ask = Row(opened, "composer/ask")!;
        Assert.Equal(("Form", "ask", "words", "repo"), ((string?)ask["shape"], (string?)ask["form"]!["send"]!["verb"], (string?)ask["form"]!["field"], (string?)ask["form"]!["pick"]));
        Assert.Empty(ask["acts"]!.AsArray());
        var studio = await page.OpenShowingAsync("settings/repositories", "composer/repository");
        Assert.Equal(("name", "path"), ((string?)Row(studio, "composer/repository")!["form"]!["field"], (string?)Row(studio, "composer/repository")!["form"]!["folder"]));
    }

    [Fact]
    public async Task The_assistants_tools_act_when_called_a_writers_refusal_reaches_the_agent_and_a_setting_or_cast_changes_only_the_draft_which_apply_then_writes()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        await Her(page);
        await Root(page, "policy", "set", "--role", "assistant", "configure", "machine", "allow");   // her configuring tools are decided: a rule, here the machine's, lets them act
        Task<string> Call(string tool, object fields) => AssistantCall(page, tool, fields);

        Assert.Equal(("not done: the tool failed", "not done: no room"), (AssistantTools.Told(new IOException(@"C:\secret\file")), AssistantTools.Told(new ArgumentException("no room"))));   // only a refusal's own words reach her, never a path or a system message
        var told = AssistantTools.Applied("r", [new Daoris.Delivery.SetupStep("commit", Daoris.Delivery.StepOutcome.Done), new Daoris.Delivery.SetupStep("push", Daoris.Delivery.StepOutcome.Refused, new Words("x", new Dictionary<string, string> { ["why"] = "https://user:secret@host/r.git" }))]);
        Assert.Contains("commit done; push refused; the repository's set-up page says why", told);   // each step's name and outcome only, never its why
        Assert.DoesNotContain("secret", told);
        Assert.Contains("not done: give the folder's full path", (await Call("add_repository", new { name = "r", path = "r" })));   // never read against the host's folder
        Assert.Contains("is not the root of a git repository", (await Call("add_repository", new { name = "r", path = home.Folder })));
        Assert.Contains("ok: done: ", await Call("add_repository", new { name = "r", path = repo.Folder }));
        Assert.Contains("not done: a repository named r is registered", (await Call("add_repository", new { name = "r", path = repo.Folder })));
        Assert.Contains("ok: done: account Claude Code 2 is added", (await Call("add_account", new { agent = "claude-code" })));
        Assert.Contains("ok: done: ", (await Call("sign_in", new { account = "claude-code #2" })));
        Assert.Contains("the settings are line, push, checks, reader, generated, doctrine", (await Call("set_setting", new { repository = "r", setting = "delivery.line", value = "main" })));
        await Call("set_setting", new { repository = "r", setting = "generated", value = "dist/**" });
        await Call("cast", new { repository = "r", role = "builder", agent = "claude-code" });
        var setUp = await page.OpenShowingAsync("repository/r", "the builder cast", r => (string?)r["id"] == "setup/r/cast/builder" && (string?)r["form"]?["initial"] != "");
        string Initial(string id) => (string)Row(setUp, id)!["form"]!["initial"]!;
        Assert.Equal(("dist/**", "setup/r/cast/builder/claude-code/any"), (Initial("setup/r/generated"), Initial("setup/r/cast/builder")));
        Assert.False(File.Exists(Path.Combine(repo.Folder, "daoris.json")));   // a draft writes nothing
        await Her(page);

        var applying = await AssistantSay(page, $"stub:tool apply_setup {JsonSerializer.Serialize(new { repository = "r" })}");
        await CardAsync(page, "yes");   // it writes the declaration, whose landing the starting rules put to root
        var applied = await AssistantHeard(page, applying);
        Assert.True(applied.Contains("ok: done: "), applied);
        Assert.True(File.Exists(Path.Combine(repo.Folder, "daoris.json")));
    }

    /// <summary>One tool call of the assistant a turn: what the agent heard of it.</summary>
    static async Task<string> AssistantCall(Page page, string tool, object fields) => await AssistantHeard(page, await AssistantSay(page, $"stub:tool {tool} {JsonSerializer.Serialize(fields)}"));

    /// <summary>Her line between turns: waiting for a word, its part parked.</summary>
    static bool Parked(JsonNode? r, string sid) => (string?)r?["id"] == $"line/{sid}" && (string?)r["state"] == "Waiting" && (string?)r["waitsOn"]?["words"]?["key"] == "lines.waits.parked";

    /// <summary>Her session's id as the side list stands it, first: the thread of her main session.</summary>
    static async Task<string> Her(Page page)
    {
        var home = await page.OpenShowingAsync("home", "her session first in the side", r => Is(r, "thread"));
        return ((string)Row(home, r => Is(r, "thread"))!["id"]!)["thread/".Length..];
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Page, string> Hers = new();

    /// <summary>Root's words to her, pressed in her session; how many of her answers stood before, from which her turn's end is awaited.</summary>
    static async Task<int> AssistantSay(Page page, string words)
    {
        var sid = await Her(page);
        Hers.AddOrUpdate(page, sid);
        var open = await page.OpenShowingAsync($"session/{sid}", "her composer", r => (string?)r["id"] == $"line/{sid}");
        var before = open["rows"]!.AsArray().Count(r => (string?)r!["shape"] == "SaidAgent");
        var said = await page.PressAsync($"line/{sid}", "say", new { words });
        Assert.True(said["refusal"] is null, said["refusal"]?.ToJsonString());
        return before;
    }

    /// <summary>What the agent heard of the turn, once it ended: her session read again at each change of her line or her story until a new answer of hers stands and she is idle.</summary>
    static async Task<string> AssistantHeard(Page page, int before)
    {
        Hers.TryGetValue(page, out var sid);
        for (var round = 0; round < 30; round++)
        {
            var from = page.Changes.Count;
            var rows = (await page.OpenAsync($"session/{sid}"))["rows"]!.AsArray();
            var answers = rows.Where(r => (string?)r!["shape"] == "SaidAgent").OrderBy(r => (string?)r!["id"], StringComparer.Ordinal).ToList();
            if (answers.Count > before && rows.Any(r => Parked(r, sid!))) return (string)answers[^1]!["title"]!["authored"]!;
            await page.ChangeAsync("her turn's progress", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == $"line/{sid}" || ((string?)r!["id"])!.StartsWith($"story/{sid}/", StringComparison.Ordinal)), from);
        }
        throw new InvalidOperationException("her turn never ended");
    }

    /// <summary>The card a turn of hers waits on, as root is shown it, answered by the verb.</summary>
    static async Task<JsonNode> CardAsync(Page page, string verb, Func<Task>? between = null)
    {
        var card = WaitingQuestion(await page.OpenShowingAsync("home", "a card for root", r => (string?)r["kind"] == "question" && (string?)r["state"] == "NeedsYou"))!;
        if (between is not null) await between();   // root's card waits while something else happens
        var from = page.Changes.Count;
        var pressed = await page.PressAsync((string)card["id"]!, verb, (long)card["version"]!);
        if (pressed["refusal"] is not null)   // the card's present state is read only for a refusal's message: a press that passes opens nothing more
            Assert.Fail($"{verb} on {card.ToJsonString()} was refused: {pressed["refusal"]!.ToJsonString()}; the card now: {Row(await page.OpenAsync("home"), r => (string?)r["id"] == (string)card["id"]!)?.ToJsonString()}");
        await page.ChangeAsync("the card answered", c => c["remove"]!.AsArray().Any(r => (string?)r!["id"] == (string)card["id"]!) || c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == (string)card["id"]! && (string?)r["state"] != "NeedsYou"), from);   // the next card is not this one, which the view still shows waiting until its answer is pushed: it leaves, or is drawn settled
        return card;
    }

    static async Task Root(Page page, params string[] words) => await page.Runtime.PressAsync(words, page.Runtime.Seat.Root, Bounded.Token);

    [Fact]
    public async Task Her_session_tools_and_configuring_tools_are_wired_through_the_gate_two_sessions_of_a_turn_share_one_said_a_card_gates_the_first_change_and_a_checks_change_asks_for_a_landing_though_configure_is_allowed()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var (one, two) = (home.NewRepo("r1"), home.NewRepo("r2"));
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "r1", one.Folder], ["repo", "add", "r2", two.Folder] }) await Root(page, step);
        await Her(page);
        string Open(string repo, string title) => $"stub:tool open_session {JsonSerializer.Serialize(new { repository = repo, title, brief = "look around" })}";

        var told = await AssistantHeard(page, await AssistantSay(page, $"Look at both\n{Open("r1", "First")}\n{Open("r2", "Second")}"));   // the starting rules: allowed at once, nobody asked
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(told, "asked part s-").Count);
        var sid = await Her(page);
        var side = await page.OpenShowingAsync("home", "the two sessions nested under hers", r => (string?)r["id"] == $"thread/{sid}" && r["children"]!.AsArray().Count == 2);
        Assert.Equal("side/main", (string?)Row(side, r => ((string?)r["id"])!.StartsWith("side/") && r["children"]!.AsArray().Any(c => (string?)c == $"thread/{sid}"))!["id"]);   // hers stands first, the sessions she opened under it
        Assert.DoesNotContain(Row(side, "region/side")!["children"]!.AsArray(), c => Row(side, (string)c!)!["children"]!.AsArray().Any(k => ((string?)k)!.StartsWith("line/")));   // and nowhere else in the side
        var hers = await page.OpenShowingAsync($"session/{sid}", "one handout of two links", r => ((string?)r["class"])?.Contains("handout") == true && r["children"]!.AsArray().Count == 2);
        Assert.Equal(Row(side, $"thread/{sid}")!["children"]!.AsArray().Select(c => (string?)c), Row(hers, r => ((string?)r["class"])?.Contains("handout") == true)!["children"]!.AsArray().Select(c => (string?)c));   // one row, two places
        var read = await AssistantCall(page, "read_sessions", new { });
        Assert.All(new[] { "First", "Second" }, title => Assert.Contains(title, read));

        object Set(string setting) => new { repository = "r1", setting, value = "dist/**" };
        var once = await AssistantSay(page, $"stub:tool set_setting {JsonSerializer.Serialize(Set("generated"))}");   // no rule: root's card the first time
        var dock = await page.OpenShowingAsync($"session/{sid}", "her ask in her dock", r => Is(r, "question") && (string?)r["state"] == "NeedsYou");
        Assert.Contains((string)Row(dock, r => Is(r, "question") && (string?)r["state"] == "NeedsYou")!["id"]!, Row(dock, "section/waits")!["children"]!.AsArray().Select(c => (string?)c));
        await CardAsync(page, "yes");
        Assert.Contains("done: generated of r1", await AssistantHeard(page, once));
        var again = await AssistantSay(page, $"stub:tool set_setting {JsonSerializer.Serialize(Set("generated"))}");   // nothing is remembered: a card that changes configuration offers Once and No alone
        await CardAsync(page, "yes");
        Assert.Contains("done: generated of r1", await AssistantHeard(page, again));

        var checks = await AssistantSay(page, $"stub:tool set_setting {JsonSerializer.Serialize(Set("checks"))}");   // the declaration's commands are a landing's too: a no to the change's card ends it
        await CardAsync(page, "no");
        Assert.Contains("not done", await AssistantHeard(page, checks));

        var applying = await AssistantSay(page, $"stub:tool apply_setup {JsonSerializer.Serialize(new { repository = "r1" })}");   // the plan the card shows is the plan applied: one changed meanwhile is not
        await CardAsync(page, "yes");   // the change's card (no rule allows her configure), then the landing of the declaration it writes
        await CardAsync(page, "yes", async () =>
        {
            await page.OpenShowingAsync("repository/r1", "setup/r1/generated");
            var changed = await page.PressAsync("setup/r1/generated", "set", new { value = "other/**" });
            Assert.True(changed["refusal"] is null, changed.ToJsonString());
            await page.OpenAsync("home");   // back where root's card is
        });
        var heard = await AssistantHeard(page, applying);
        Assert.True(heard.Contains("plan-changed"), heard);
        Assert.False(File.Exists(Path.Combine(one.Folder, "daoris.json")));

        object Rule(string effect) => new { role = "helper", act = "run:curl *", place = "machine", effect, paths = "" };
        var tighten = await AssistantSay(page, $"stub:tool set_rule {JsonSerializer.Serialize(Rule("deny"))}");   // no grant: root's card, then the write bound as hers
        await CardAsync(page, "yes");
        Assert.Contains("set run:curl * at machine: deny", await AssistantHeard(page, tighten));
        var loosen = await AssistantSay(page, $"stub:tool set_rule {JsonSerializer.Serialize(Rule("allow"))}");
        await CardAsync(page, "yes");
        Assert.Contains("not done: that would loosen helper", await AssistantHeard(page, loosen));   // a pattern act's loosening is root's, whatever the answer
    }

    [Fact]
    public async Task What_read_sessions_says_of_a_session_root_stopped_is_what_her_hand_back_says_stopped_by_root()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var one = home.NewRepo("r1");
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "r1", one.Folder] }) await Root(page, step);
        var sid = await Her(page);
        await AssistantHeard(page, await AssistantSay(page, $"Look\nstub:tool open_session {JsonSerializer.Serialize(new { repository = "r1", title = "First", brief = "look around" })}"));
        var listed = await AssistantCall(page, "read_sessions", new { });
        var session = System.Text.RegularExpressions.Regex.Match(listed, @"([^ ]+) of r1, First", System.Text.RegularExpressions.RegexOptions.None).Groups[1].Value;
        Assert.NotEmpty(session);

        await page.OpenShowingAsync($"session/{session}", $"line/{session}");
        var stopped = await page.PressAsync($"line/{session}", "stop", new { });
        Assert.True(stopped["refusal"] is null, stopped.ToJsonString());
        await page.OpenShowingAsync($"session/{sid}", "her note of the stop", r => ((string?)r["title"]?["authored"])?.Contains("stopped by root") == true);
        await page.OpenShowingAsync($"session/{sid}", "her hand-back answered", r => Parked(r, sid));

        Assert.Contains("First: stopped by root", await AssistantCall(page, "read_sessions", new { }));
    }

    [Fact]
    public async Task The_sessions_she_opened_stay_nested_under_her_when_the_host_starts_again()
    {
        using var home = new Home();
        var (one, two) = (home.NewRepo("r1"), home.NewRepo("r2"));
        string sid;
        await using (var page = new Page(home))
        {
            foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "r1", one.Folder], ["repo", "add", "r2", two.Folder] }) await Root(page, step);
            sid = await Her(page);
            string Open(string repo, string title) => $"stub:tool open_session {JsonSerializer.Serialize(new { repository = repo, title, brief = "look around" })}";
            await AssistantHeard(page, await AssistantSay(page, $"Look at both\n{Open("r1", "First")}\n{Open("r2", "Second")}"));
            await page.OpenShowingAsync("home", "the two nested", r => (string?)r["id"] == $"thread/{sid}" && r["children"]!.AsArray().Count == 2);
        }

        await using var again = new Page(home);
        var side = await again.OpenShowingAsync("home", "the two nested again", r => (string?)r["id"] == $"thread/{sid}" && r["children"]!.AsArray().Count == 2);
        Assert.All(Row(side, $"thread/{sid}")!["children"]!.AsArray(), c => Assert.StartsWith("link/", (string?)c));
        var hers = await again.OpenShowingAsync($"session/{sid}", "her handout card", r => ((string?)r["class"])?.Contains("handout") == true);
        Assert.Equal(2, Row(hers, r => ((string?)r["class"])?.Contains("handout") == true)!["children"]!.AsArray().Count);   // both sessions of the one ask, one card
    }

    [Fact]
    public async Task A_session_that_ends_is_told_to_her_line_once_and_a_host_started_again_shows_her_conversation_and_that_note_once()
    {
        using var home = new Home();
        var one = home.NewRepo("r1");
        string sid;
        await using (var page = new Page(home))
        {
            foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "r1", one.Folder] }) await Root(page, step);
            sid = await Her(page);
            await AssistantHeard(page, await AssistantSay(page, $"Look\nstub:tool open_session {JsonSerializer.Serialize(new { repository = "r1", title = "First", brief = "look around" })}"));
            var session = System.Text.RegularExpressions.Regex.Match(await AssistantCall(page, "read_sessions", new { }), @"([^ ]+) of r1, First").Groups[1].Value;
            await page.OpenShowingAsync($"session/{session}", $"line/{session}");
            Assert.Null((await page.PressAsync($"line/{session}", "stop", new { }))["refusal"]);
            await page.OpenShowingAsync($"session/{sid}", "her note of the end", Note);
            await page.OpenShowingAsync($"session/{sid}", "her answer to the note", r => (string?)r["class"] == "message" && ((string?)r["title"]?["authored"])?.Contains("A session you opened has ended") == true);   // parked alone is true before the note wakes her
            await page.OpenShowingAsync($"session/{sid}", "her hand-back answered", r => Parked(r, sid));
        }

        await using var again = new Page(home);
        await again.OpenShowingAsync($"session/{sid}", "her conversation again, her line parked", r => Parked(r, sid));
        var rows = (await again.OpenAsync($"session/{sid}"))["rows"]!.AsArray();
        Assert.Single(rows, Note);   // the note, once
        Assert.DoesNotContain(rows, r => ((string?)r!["title"]?["authored"])?.Contains("The part you asked for") == true);   // and no second telling: the line hears no part of its own
        Assert.Contains(rows, r => (string?)r!["class"] == "message");   // and what she said before
    }

    static bool Note(JsonNode? r) => ((string?)r?["title"]?["authored"])?.StartsWith("A session you opened has ended", StringComparison.Ordinal) == true;

    [Fact]
    public async Task A_fresh_home_spends_no_turn_on_her_before_anyone_speaks_and_her_line_waits_for_no_account()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var sid = await Her(page);

        var open = await page.OpenShowingAsync($"session/{sid}", "her line waiting for a word", r => (string?)r["id"] == $"line/{sid}" && (string?)r["waitsOn"]?["words"]?["key"] == "lines.waits.word");

        var rows = open["rows"]!.AsArray();
        Assert.DoesNotContain(rows, r => (string?)r!["kind"] == "part" || (string?)r["shape"] == "SaidAgent");   // no part opened, nothing said
        await page.OpenShowingAsync("home", "Get started, the floor that needs no model, is what stands", r => (string?)r["id"] == "need/start/1");
    }

    [Fact]
    public async Task Root_s_words_while_she_works_are_queued_on_her_line_and_a_stopped_turn_holds_until_root_speaks_and_words_withdrawn_never_reach_her()
    {
        using var home = new Home();
        await using var page = new Page(home);
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"] }) await Root(page, step);
        await AssistantSay(page, "work\nstub:hold");
        var sid = Hers.TryGetValue(page, out var her) ? her : throw new InvalidOperationException();
        await page.OpenShowingAsync($"session/{sid}", "her turn running", r => (string?)r["id"] == $"line/{sid}" && (string?)r["state"] == "Working");
        async Task Said(string words) { var said = await page.PressAsync($"line/{sid}", "say", new { words }); Assert.True(said["refusal"] is null, said["refusal"]?.ToJsonString()); }

        await Said("second");
        var queued = Row(await page.OpenShowingAsync($"session/{sid}", "the queued word", r => (string?)r["kind"] == "word" && (string?)r["title"]?["authored"] == "second"), r => (string?)r["kind"] == "word")!;
        Assert.Equal("lines.word.queued", (string?)queued["detail"]!["words"]!["key"]);   // queued, not yet said
        await Said("withdrawn-word");
        var withdrawn = Row(await page.OpenShowingAsync($"session/{sid}", "the second queued word", r => (string?)r["kind"] == "word" && (string?)r["title"]?["authored"] == "withdrawn-word"), r => (string?)r["kind"] == "word" && (string?)r["title"]?["authored"] == "withdrawn-word")!;
        var removed = await page.PressAsync((string)withdrawn["id"]!, "remove", new { });
        Assert.True(removed["refusal"] is null, removed["refusal"]?.ToJsonString());
        var cut = await page.PressAsync($"line/{sid}", "stop-turn", new { });
        Assert.True(cut["refusal"] is null, cut["refusal"]?.ToJsonString());   // root stops her turn from her line

        var stopped = await page.OpenShowingAsync($"session/{sid}", "the stop held", r => (string?)r["id"] == $"line/{sid}" && (string?)r["waitsOn"]?["words"]?["key"] == "lines.waits.stopped");
        Assert.DoesNotContain(stopped["rows"]!.AsArray(), r => (string?)r!["kind"] == "word" && (string?)r["title"]?["authored"] == "withdrawn-word");   // taken back: no word of it stands
        Assert.True(!stopped["rows"]!.AsArray().Any(r => (string?)r!["shape"] == "SaidAgent" && ((string?)r["title"]?["authored"])?.Contains("withdrawn-word") == true), string.Join(" | ", stopped["rows"]!.AsArray().Where(r => ((string?)r!["id"])!.StartsWith("story/")).Select(r => r!.ToJsonString())));   // and she answered nothing of it
    }

    [Fact]
    public async Task The_assistant_reads_who_builds_and_who_reviews_with_their_modes_the_declaration_and_the_accounts_and_the_set_up_offers_the_reader_families_by_name()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        var (build, reader) = (CastRoles.All[0], CastRoles.All[1]);
        File.WriteAllText(Path.Combine(home.Folder, "work", "casting.json"), $$"""{"roles":[{"role":"{{build}}","place":"machine/r","agent":"claude-code","account":"any","mode":"ask"},{"role":"{{reader}}","place":"machine","agent":"codex-acp","account":"any","model":"m"}]}""");
        File.WriteAllText(Path.Combine(repo.Folder, "daoris.json"), """{"checks":[{"name":"syntax","run":"node --check a.js"},{"name":"reader","role":"reader"}]}""");
        repo.Git("add", "-A");
        repo.Git("commit", "-q", "-m", "declare");
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "r", repo.Folder] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        await Her(page);

        // Read-only tools: what a set-up question needs, read now, and no card is made.
        var setup = await AssistantCall(page, "read_setup", new { repository = "r" });
        Assert.All(new[] { $"{build}: claude-code, any account, mode ask, cast at r", $"{reader}: codex-acp, any account, model m, mode own, cast at the machine", "checks: syntax (node --check a.js); reader (read by the role reader)" },
            said => Assert.Contains(said, setup));
        Assert.Contains("Claude Code 1: claude-code", (await AssistantCall(page, "read_accounts", new { })));

        // That the changes are read is a yes or no, never a family; the reader's own seat is cast beside it.
        var setUp = await page.OpenShowingAsync("repository/r", "setup/r/reader");
        var reading = Row(setUp, "setup/r/reader")!;
        Assert.Equal(("setup/r/reader/yes", 0, "host.setup.key.reader"), ((string?)reading["form"]!["initial"], (int)reading["form"]!["lines"]!, (string?)reading["title"]!["words"]!["key"]));
        Assert.Null(Row(setUp, "setup/r/readers"));
        Assert.Null((await page.PressAsync("setup/r/generated", "set", new { value = "dist/**" }))["refusal"]);
        var apply = Row(await page.OpenShowingAsync("repository/r", "the plan to apply", r => (string?)r["id"] == "setup/r/apply" && r["acts"]!.AsArray().Count > 0), "setup/r/apply")!;
        Assert.Null((await page.PressAsync("setup/r/apply", "apply", (long)apply["version"]!))["refusal"]);
        var steps = (await page.OpenShowingAsync("repository/r", "the steps Apply took", r => (string?)r["id"] == "step/r/05"))["rows"]!.AsArray().Where(r => (string?)r!["kind"] == "step").ToList();
        Assert.All(steps.Where(s => (string?)s!["detail"]?["words"]?["key"] == "host.setup.step.skipped"), s => Assert.Equal("Idle", (string?)s!["state"]));   // a skipped step says so once, with no mark beside it
        Assert.Equal(3, steps.Count(s => (string?)s!["detail"]?["words"]?["key"] == "host.setup.step.skipped"));
    }

    [Fact]
    public async Task The_assistant_reads_what_a_repository_uses_and_who_uses_it_with_evidence_and_coverage_after_the_map_is_refreshed_and_a_name_that_is_no_repository_is_not_read()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var (lib, app) = (home.NewRepo("lib"), home.NewRepo("app"));
        File.WriteAllText(Path.Combine(lib.Folder, "package.json"), "{\n  \"name\": \"shared-lib\"\n}\n");
        File.WriteAllText(Path.Combine(app.Folder, "package.json"), "{\n  \"name\": \"app\",\n  \"dependencies\": { \"shared-lib\": \"1\", \"left-pad\": \"1\" }\n}\n");
        foreach (var repo in new[] { lib, app }) { repo.Git("add", "-A"); repo.Git("commit", "-q", "-m", "manifest"); }
        foreach (var step in new[] { new[] { "account", "add", "claude-code" }, ["account", "sign-in", "claude-code #1"], ["repo", "add", "lib", lib.Folder], ["repo", "add", "app", app.Folder], ["map", "refresh"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Root, Bounded.Token);
        await Her(page);

        var told = await AssistantCall(page, "read_dependencies", new { repository = "app" });

        Assert.All(new[] { "app uses lib: package npm/shared-lib (resolved)", "consumed at package.json:3", "provided at package.json:2", "unmatched: package npm/left-pad (package.json:3)", "npm 1; not understood: .txt 1" }, said => Assert.Contains(said, told));
        Assert.Contains("lib is used by app: package npm/shared-lib (resolved)", await AssistantCall(page, "read_dependencies", new { repository = "lib" }));
        Assert.Contains("not read: no repository named nowhere", await AssistantCall(page, "read_dependencies", new { repository = "nowhere" }));

        var trunk = home.NewRepo("trunk");   // no `main`: the map says it could not read it, and goes on
        trunk.Git("branch", "-m", "main", "trunk");
        await page.Runtime.PressAsync(["repo", "add", "trunk", trunk.Folder], page.Runtime.Seat.Root, Bounded.Token);
        var refreshed = await page.Runtime.PressAsync(["map", "refresh"], page.Runtime.Seat.Root, Bounded.Token);
        Assert.Contains("not read: trunk: ", refreshed);
        Assert.DoesNotContain(home.Folder, refreshed);
        Assert.Contains("app uses lib", await AssistantCall(page, "read_dependencies", new { repository = "app" }));
    }

    [Fact]
    public async Task A_host_started_while_the_accounts_file_is_held_comes_up_says_the_accounts_part_failed_and_shows_its_rows_once_the_hold_is_let_go()
    {
        using var home = new Home();
        var held = new FileStore(Path.Combine(home.Folder, "agents", "accounts")).Lock("accounts", TimeSpan.FromSeconds(5));   // another process holds the file before the host starts
        try
        {
            await using var page = new Page(home);   // the start does not throw out of the composition
            var failing = await page.OpenShowingAsync("settings/accounts", "the accounts part failed", r => (string?)r["id"] == "failed/account");
            Assert.Equal("views.failed", (string?)Row(failing, "failed/account")!["title"]!["words"]!["key"]);
            Assert.Contains("failed/account", Row(failing, "shell/failed")!["children"]!.AsArray().Select(c => (string?)c));
            Assert.Contains("views: account failed, retried:", home.LogText());   // the log says why, and other sources may still be writing to it

            held.Dispose();
            var up = await page.OpenShowingAsync("settings/accounts", "no part failing", r => (string?)r["id"] == "shell/failed" && r["children"]!.AsArray().Count == 0);   // each part that read the accounts is retried by the one mechanism
            Assert.NotNull(Row(up, "provider/claude-code"));
        }
        finally { held.Dispose(); }
    }
}
