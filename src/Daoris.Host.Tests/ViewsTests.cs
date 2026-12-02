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

        public async Task<JsonNode> OpenShowingAsync(string place, string what, Func<JsonNode, bool> shows)
        {
            var from = Changes.Count;
            var snapshot = await OpenAsync(place);
            if (snapshot["rows"]!.AsArray().Any(r => shows(r!))) return snapshot;
            await ChangeAsync(what, c => c["upsert"]!.AsArray().Any(r => shows(r!)), from);
            return await OpenAsync(place);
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

    /// <summary>A line whose builder asks a role nobody holds: its question reaches the owner. Returns the snapshot that holds it.</summary>
    static async Task<JsonNode> AskedAsync(Page page)
    {
        var repo = page.Home.NewRepo();
        // A role nobody holds waits as vacant for its hours: none here, so the question is the final exit at once; the machine's Claude keeps `permissions`.
        Directory.CreateDirectory(Path.Combine(page.Home.Folder, "work"));
        File.WriteAllText(Path.Combine(page.Home.Folder, "work", "casting.json"), """{"vacancyHours":0,"roles":[{"role":"permissions","place":"machine","agent":"claude-code","account":"any"}]}""");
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
    public async Task A_press_is_refused_when_it_names_a_stale_version_comes_from_the_anonymous_seat_or_is_on_a_row_outside_the_open_place()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var question = WaitingQuestion(await AskedAsync(page))!;
        var id = (string)question["id"]!;
        var version = (long)question["version"]!;

        var stale = await page.PressAsync(id, "yes", version - 1);
        var anonymous = await page.Runtime.Seat.Views.PressAsync(Actor.Anonymous, new Kernel.Rows.Press(id, "yes", null, version), CancellationToken.None);
        await page.OpenAsync("studio");
        var elsewhere = await page.PressAsync(id, "yes", version);

        Assert.Equal("work.refused.version", (string?)stale["refusal"]!["key"]);
        Assert.Equal("views.refused.channel", anonymous.Refusal!.Key);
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
        await page.ChangeAsync("the question answered in a change", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == id && (string?)r["state"] == "Done"), from);

        var fresh = await page.OpenAsync();   // the page missed that change (a gap in `seq`) and asks again

        Assert.True((long)fresh["seq"]! > (long)first["seq"]!);
        Assert.Null(WaitingQuestion(fresh));
        Assert.Contains(fresh["rows"]!.AsArray(), r => (string?)r!["id"] == (string?)question["id"] && (string?)r["state"] == "Done");
    }

    [Fact]
    public async Task An_account_is_signed_in_from_the_palette_as_the_owner_while_the_place_the_window_shows_stays_open()
    {
        using var home = new Home();
        await using var page = new Page(home);
        await page.OpenShowingAsync("studio", "composer/account");
        var from = page.Changes.Count;
        await page.PressAsync("composer/account", "add", new { agent = "choice/agent/claude-code", name = "m" });
        await page.ChangeAsync("the account", c => c["upsert"]!.AsArray().Any(r => Is(r, "account") && (string?)r!["title"]!["authored"] == "m"), from);
        var account = (string)Row(await page.OpenAsync("studio"), r => Is(r, "account") && (string?)r["title"]!["authored"] == "m")!["id"]!;

        var palette = await page.CallAsync("OPEN", new { place = "palette", query = "sign", lang = "en" });
        var command = Row(palette, $"command/act/{account}/sign-in")!;
        var signed = await page.PressAsync((string)command["id"]!, "sign-in", (long)command["version"]!);

        Assert.Equal(("palette", "Command"), ((string?)palette["place"], (string?)command["shape"]));
        Assert.DoesNotContain(signed["row"]!["acts"]!.AsArray(), a => (string?)a!["verb"] == "sign-in");   // the account's own row, answered at once: in flight or done
        await page.ChangeAsync("the studio, still the open place, pushing the account ready", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == account && (string?)r["detail"]?["words"]?["key"] == "agents.account.detail.ready"), from);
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
        await page.OpenShowingAsync("studio", "composer/repository");
        await page.OpenShowingAsync("studio", "composer/account");
        var from = page.Changes.Count;

        var reply = await page.PressAsync("composer/repository", "add", new { name = "r", path = repo.Folder });
        var added = await page.PressAsync("composer/account", "add", new { agent = "choice/agent/claude-code", name = "m" });

        Assert.True(reply["refusal"] is null && added["refusal"] is null, reply.ToJsonString() + added.ToJsonString());
        await page.ChangeAsync("the repository", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == "repository/r"), from);
        await page.ChangeAsync("the account", c => c["upsert"]!.AsArray().Any(r => Is(r, "account") && (string?)r!["title"]!["authored"] == "m"), from);
        var listed = await page.OpenAsync("studio");
        Assert.Equal("r", (string?)Row(listed, "repository/r")!["title"]!["authored"]);
        Assert.Null(Row(listed, "repository/r")!["detail"]);   // a row carries no machine path: the folder is the owner's to open
        Assert.Contains(Row(listed, "repository/r")!["acts"]!.AsArray(), a => (string?)a!["verb"] == "open-folder");
        Assert.True((await page.CallAsync("PRESS", new { row = "repository/r", verb = "open-folder" }))["refusal"] is null);
        Assert.Equal([repo.Folder], page.Opened);
        Assert.Contains("repository/r", Row(listed, "section/repositories")!["children"]!.AsArray().Select(c => (string?)c));
        Assert.Contains(Row(listed, r => Is(r, "account") && (string?)r["title"]!["authored"] == "m")!["acts"]!.AsArray(), a => (string?)a!["verb"] == "sign-in");
    }

    [Fact]
    public async Task The_account_composer_adds_an_account_in_a_home_of_Daoris_s_own_or_in_the_machine_s_and_offers_no_agent_signed_in_by_a_key()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var composer = Row(await page.OpenShowingAsync("studio", "composer/account"), "composer/account")!;
        Assert.Equal("add", (string?)composer["form"]!["send"]!["verb"]);
        Assert.Equal(["add-machine"], composer["acts"]!.AsArray().Select(a => (string?)a!["verb"]));
        Assert.Equal("host.composer.account.hint", (string?)composer["detail"]!["words"]!["key"]);   // signing back in is done on the card
        Assert.Contains("choice/agent/claude-code", composer["children"]!.AsArray().Select(c => (string?)c));

        var own = await page.PressAsync("composer/account", "add", new { agent = "choice/agent/claude-code", name = "own" });
        var machine = await page.PressAsync("composer/account", "add-machine", new { agent = "choice/agent/claude-code", name = "mine" });

        Assert.True(own["refusal"] is null && machine["refusal"] is null, own.ToJsonString() + machine.ToJsonString());
        var listed = await page.OpenShowingAsync("studio", "both accounts", r => Is(r, "account") && (string?)r["title"]!["authored"] == "mine");
        Assert.All(listed["rows"]!.AsArray().Where(r => Is(r, "account")), r => Assert.Equal("Account", (string?)r!["shape"]));
        var folders = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(home.Folder, "accounts.json", SearchOption.AllDirectories).Single()))!["accounts"]!.AsArray()
            .ToDictionary(a => (string)a!["name"]!, a => (string)a!["folder"]!);
        Assert.StartsWith(home.Folder, folders["own"]);
        Assert.DoesNotContain(home.Folder, folders["mine"]);
        Assert.Equal(Path.Combine(Page.Profile(home), ".claude"), folders["mine"]);   // the scratch profile's, not the user's own
        Assert.DoesNotContain("choice/agent/openai-compatible", composer["children"]!.AsArray().Select(c => (string?)c));   // its key is not something the window takes
        var refused = await page.PressAsync("composer/account", "add", new { agent = "choice/agent/openai-compatible", name = "k" });
        Assert.Equal("host.refused.key", (string?)refused["refusal"]!["key"]);
        Assert.DoesNotContain(listed["rows"]!.AsArray(), r => Is(r, "account") && (string?)r!["title"]!["authored"] == "k");
    }

    [Fact]
    public async Task An_ask_pressed_for_a_repository_starts_a_quest_and_a_line_that_Home_lists_the_lines_panel_holds_its_parts_and_no_row_the_Chinese_window_shows_says_an_id()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        await page.OpenShowingAsync("asks", "composer/ask");
        foreach (var step in new[] { new[] { "repo", "add", "r", repo.Folder }, ["account", "add", "claude-code", "a"], ["account", "sign-in", "a"] })
            await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        await page.ChangeAsync("the repository among the composer's choices", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == "composer/ask" && r["children"]!.AsArray().Any(k => (string?)k == "repository/r")));
        var from = page.Changes.Count;

        var reply = await page.PressAsync("composer/ask", "ask", new { repo = "repository/r", words = "Add b.txt\nstub:build b.txt feature" });

        Assert.True(reply["refusal"] is null, reply.ToJsonString());
        var sessions = await page.OpenAsync("home");   // the line may be in the snapshot, or arrive as a change to the open place
        var found = Row(sessions, r => Is(r, "line")) ?? (await page.ChangeAsync("the line on Home", c => c["upsert"]!.AsArray().Any(r => Is(r, "line")), from))["upsert"]!.AsArray().First(r => Is(r, "line"));
        var line = (string)found!["id"]!;
        var place = "session/" + line.Replace("line/", "");
        from = page.Changes.Count;
        var panel = await page.OpenAsync(place);
        if (Row(panel, "section/story")!["children"]!.AsArray().Count == 0)   // the story's rows come after the line's
        {
            await page.ChangeAsync("the line's story", c => c["upsert"]!.AsArray().Any(r => Is(r, "story")), from);
            panel = await page.OpenAsync(place);
        }
        Assert.Contains(line, Row(panel, "section/session")!["children"]!.AsArray().Select(c => (string?)c));
        Assert.NotNull(Row(panel, r => Is(r, "part")));
        Assert.NotEmpty(Row(panel, "section/story")!["children"]!.AsArray());
        Assert.NotEmpty(Row(await page.OpenShowingAsync("asks", "the ask", r => Is(r, "ask")), r => Is(r, "ask"))!["children"]!.AsArray());
        // The Chinese window shows a row's words with their arguments in place: none is a role's, an end's, a place's, a tier's or a copy's id.
        string[] ids = ["builder", "reader", "supervisor", "permissions", "intake", "panel", "Done", "Cancelled", "Lost", "machine", "machine/r"];
        static IEnumerable<string> Said(JsonNode? n) => n is JsonArray a ? a.SelectMany(Said) : n is not JsonObject o ? [] : o.SelectMany(p => p.Key == "authored" ? [(string?)p.Value ?? ""] : p.Key == "args" ? p.Value!.AsObject().Select(v => (string?)v.Value ?? "") : Said(p.Value));
        var (ended, risk) = (await page.OpenShowingAsync(place, "the session's end", r => Is(r, "story") && (string?)r["title"]?["words"]?["key"] == "lines.story.part-ended"), await page.OpenAsync("settings/risk"));
        await page.OpenShowingAsync("repository/r", "setup/r/cast/reader");
        await page.PressAsync("setup/r/cast/reader", "set", new { value = "setup/r/cast/reader/claude-code/any" });   // a plan that casts a role at the repository's place
        var plan = await page.OpenShowingAsync("repository/r", "the reader cast", r => (string?)r["title"]?["words"]?["key"] == "host.setup.cast.to.any");
        Assert.DoesNotContain(new[] { ended, risk, plan }.SelectMany(Said), ids.Contains);
    }

    [Fact]
    public async Task Each_composer_states_the_form_it_takes_words_in_and_what_it_asks_the_owner_to_pick()
    {
        using var home = new Home();
        await using var page = new Page(home);

        var opened = await page.OpenShowingAsync("home", "composer/ask");

        var ask = Row(opened, "composer/ask")!;
        Assert.Equal(("Form", "ask", "words", "repo"), ((string?)ask["shape"], (string?)ask["form"]!["send"]!["verb"], (string?)ask["form"]!["field"], (string?)ask["form"]!["pick"]));
        Assert.Empty(ask["acts"]!.AsArray());
        var studio = await page.OpenShowingAsync("studio", "composer/repository");
        Assert.Equal(("name", "path"), ((string?)Row(studio, "composer/repository")!["form"]!["field"], (string?)Row(studio, "composer/repository")!["form"]!["folder"]));
    }

    [Fact]
    public async Task The_assistant_does_a_config_act_alone_where_no_row_restricts_its_kind_and_a_setting_or_cast_changes_only_the_draft_which_apply_then_writes()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        foreach (var step in new[] { new[] { "account", "add", "claude-code", "a" }, ["account", "sign-in", "a"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        await page.OpenShowingAsync("desk", "composer/desk");
        Task<(string Heard, JsonNode? Card)> Call(string tool, object fields) => DeskCall(page, tool, fields);

        Assert.Contains("not done: give the folder's full path", (await Call("add_repository", new { name = "r", path = "r" })).Heard);   // never read against the host's folder
        Assert.Contains("is not the root of a git repository", (await Call("add_repository", new { name = "r", path = home.Folder })).Heard);
        var added = await Call("add_repository", new { name = "r", path = repo.Folder });
        Assert.Contains("done at once", added.Heard);
        Assert.Null(added.Card);
        Assert.Contains("not done: a repository named r is registered", (await Call("add_repository", new { name = "r", path = repo.Folder })).Heard);
        Assert.Contains("not done: an account named a exists", (await Call("add_account", new { agent = "claude-code", name = "a" })).Heard);
        Assert.Contains("done at once", (await Call("add_account", new { agent = "claude-code", name = "b" })).Heard);
        Assert.Contains("done at once", (await Call("sign_in", new { account = "b" })).Heard);
        Assert.Contains("the settings are line, push, gates, readers, generated, doctrine", (await Call("set_setting", new { repository = "r", setting = "delivery.line", value = "main" })).Heard);
        await Call("set_setting", new { repository = "r", setting = "push", value = "yes" });
        await Call("cast", new { repository = "r", role = "builder", agent = "claude-code" });
        var setUp = await page.OpenShowingAsync("repository/r", "the builder cast", r => (string?)r["id"] == "setup/r/cast/builder" && (string?)r["form"]?["initial"] != "");
        string Initial(string id) => (string)Row(setUp, id)!["form"]!["initial"]!;
        Assert.Equal(("setup/r/push/yes", "setup/r/cast/builder/claude-code/any"), (Initial("setup/r/push"), Initial("setup/r/cast/builder")));
        Assert.False(File.Exists(Path.Combine(repo.Folder, "daoris.json")));   // a draft writes nothing

        Assert.Contains("done at once", (await Call("apply_setup", new { repository = "r" })).Heard);
        Assert.True(File.Exists(Path.Combine(repo.Folder, "daoris.json")));
    }

    [Fact]
    public async Task With_an_owner_row_for_the_kind_the_same_call_is_a_card_that_performs_nothing_until_yes_and_a_target_that_moved_makes_yes_stale()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        Directory.CreateDirectory(Path.Combine(home.Folder, "work"));
        File.WriteAllText(Path.Combine(home.Folder, "work", "risk.json"), """{"revision":1,"rows":[{"kind":"config.repository","place":"machine","class":"owner"},{"kind":"config.setup","place":"machine","class":"owner"}]}""");
        foreach (var step in new[] { new[] { "account", "add", "claude-code", "a" }, ["account", "sign-in", "a"] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        await page.OpenShowingAsync("desk", "composer/desk");
        async Task<JsonNode?> Press(JsonNode card, string verb) => await page.PressAsync((string)card["id"]!, verb, (long)card["version"]!);

        var first = (await DeskCall(page, "add_repository", new { name = "r", path = repo.Folder })).Card!;
        var second = (await DeskCall(page, "add_repository", new { name = "r", path = repo.Folder })).Card!;   // both wait: nothing is registered yet
        Assert.Contains("waits on the owner", (await DeskCall(page, "add_repository", new { name = "q", path = repo.Folder })).Heard);
        Assert.Equal("Done", (string?)(await Press(first, "confirm"))!["row"]?["state"]);
        Assert.Equal("agents.desk.refused.stale", (string?)(await Press(second, "confirm"))!["refusal"]?["key"]);   // the name was taken meanwhile

        await DeskCall(page, "set_setting", new { repository = "r", setting = "push", value = "yes" });   // a draft: no card
        var apply = (await DeskCall(page, "apply_setup", new { repository = "r" })).Card!;
        await DeskCall(page, "set_setting", new { repository = "r", setting = "generated", value = "dist/**" });   // the plan moved
        Assert.Equal("agents.desk.refused.stale", (string?)(await Press(apply, "confirm"))!["refusal"]?["key"]);
        Assert.False(File.Exists(Path.Combine(repo.Folder, "daoris.json")));
    }

    /// <summary>One tool call of the desk's agent a turn: what the agent heard of it, and the card it made where it made one.</summary>
    static async Task<(string Heard, JsonNode? Card)> DeskCall(Page page, string tool, object fields)
    {
        var from = page.Changes.Count;
        Assert.Null((await page.PressAsync("composer/desk", "say", new { words = $"stub:tool {tool} {JsonSerializer.Serialize(fields)}" }))["refusal"]);
        await page.ChangeAsync("the desk's turn ended", c => c["upsert"]!.AsArray().Any(r => (string?)r!["id"] == "composer/desk" && (string?)r["state"] == "Idle"), from);
        var rows = (await page.OpenAsync("desk"))["rows"]!.AsArray().OrderBy(r => (string?)r!["id"], StringComparer.Ordinal).ToList();
        return ((string)rows.Last(r => (string?)r!["shape"] == "SaidAgent")!["title"]!["authored"]!, rows.LastOrDefault(r => (string?)r!["shape"] == "Card" && (string?)r["state"] == "NeedsYou"));
    }

    [Fact]
    public async Task The_desk_reads_who_builds_and_who_reviews_with_their_modes_the_declaration_and_the_accounts_and_the_set_up_offers_the_reader_families_by_name()
    {
        using var home = new Home();
        await using var page = new Page(home);
        var repo = home.NewRepo();
        var (build, reader) = (CastRoles.All[0], CastRoles.All[1]);
        File.WriteAllText(Path.Combine(home.Folder, "work", "casting.json"), $$"""{"roles":[{"role":"{{build}}","place":"machine/r","agent":"claude-code","account":"any","mode":"ask"},{"role":"{{reader}}","place":"machine","agent":"codex-acp","account":"any","model":"m"}]}""");
        File.WriteAllText(Path.Combine(repo.Folder, "daoris.json"), """{"gates":[{"name":"syntax","run":"node --check a.js"}],"delivery":{"readers":{"families":["openai"]}}}""");
        repo.Git("add", "-A");
        repo.Git("commit", "-q", "-m", "declare");
        foreach (var step in new[] { new[] { "account", "add", "claude-code", "a" }, ["account", "sign-in", "a"], ["repo", "add", "r", repo.Folder] }) await page.Runtime.PressAsync(step, page.Runtime.Seat.Owner, CancellationToken.None);
        await page.OpenShowingAsync("desk", "composer/desk");

        // Read-only tools: what a set-up question needs, read now, and no card is made.
        var (setup, card) = await DeskCall(page, "read_setup", new { repository = "r" });
        Assert.Null(card);
        Assert.All(new[] { $"{build}: claude-code, any account, mode ask, cast at r", $"{reader}: codex-acp, any account, model m, mode own, cast at the machine", "gates: syntax (node --check a.js)", "readers: openai" },
            said => Assert.Contains(said, setup));
        Assert.Contains("a: claude-code", (await DeskCall(page, "read_accounts", new { })).Heard);

        // The readers are picked among the families of the agents this home knows, each by its name, never typed.
        var setUp = await page.OpenShowingAsync("repository/r", "setup/r/readers");
        var readers = Row(setUp, "setup/r/readers")!;
        Assert.Equal(("setup/r/readers/openai", 0), ((string?)readers["form"]!["initial"], (int)readers["form"]!["lines"]!));
        Assert.Equal("host.setup.family.anthropic", (string?)Row(setUp, "setup/r/readers/anthropic")!["title"]!["words"]!["key"]);
        Assert.Null((await page.PressAsync("setup/r/generated", "set", new { value = "dist/**" }))["refusal"]);
        var apply = Row(await page.OpenShowingAsync("repository/r", "the plan to apply", r => (string?)r["id"] == "setup/r/apply" && r["acts"]!.AsArray().Count > 0), "setup/r/apply")!;
        Assert.Null((await page.PressAsync("setup/r/apply", "apply", (long)apply["version"]!))["refusal"]);
        var steps = (await page.OpenShowingAsync("repository/r", "the steps Apply took", r => (string?)r["id"] == "step/r/05"))["rows"]!.AsArray().Where(r => (string?)r!["kind"] == "step").ToList();
        Assert.All(steps.Where(s => (string?)s!["detail"]?["words"]?["key"] == "host.setup.step.skipped"), s => Assert.Equal("Idle", (string?)s!["state"]));   // a skipped step says so once, with no mark beside it
        Assert.Equal(3, steps.Count(s => (string?)s!["detail"]?["words"]?["key"] == "host.setup.step.skipped"));
    }
}
