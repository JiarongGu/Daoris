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
        readonly Signal arrived = new();
        int n;

        public Page(Home home)
        {
            Home = home;
            Runtime = HostRuntime.Start(home.Folder, Profile(home), Opened.Add);
            var bus = new EventBus();
            subscription = bus.SubscribeToModule(ViewsModule.Name, message =>
            {
                lock (changes) changes.Add(JsonSerializer.SerializeToNode((JsonElement)message.Payload!)!);
                arrived.Tell();
                return Task.CompletedTask;
            });
            Module = new ViewsModule(Runtime.OwnerSurface, bus);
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
            JsonNode? found = null;
            await arrived.UntilAsync(() => Task.FromResult((found = Changes.Skip(from).FirstOrDefault(accept)) is not null),
                () => "the page never saw: " + what + "; it saw: " + string.Join("\n", Changes.Select(c => c.ToJsonString())));
            return found!;
        }

        public async ValueTask DisposeAsync()
        {
            Module.Dispose();
            subscription.Dispose();
            await Runtime.DisposeAsync();
        }
    }

    static JsonNode? WaitingQuestion(JsonNode snapshot) =>
        snapshot["rows"]!.AsArray().FirstOrDefault(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou");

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
    public async Task The_provider_list_adds_an_account_in_a_home_of_Daoris_s_own_or_in_the_machine_s_and_lists_no_agent_held_by_a_key_configured_elsewhere()
    {
        using var home = new Home();
        await using var page = new Page(home);
        new Daoris.Kernel.FileStore(home.Folder).Write("toolchain", new Dictionary<string, Daoris.Drivers.ToolEntry> { ["claude-code"] = new("@example/adapter", "1.0.0", Path.Combine(home.Folder, "no-such-adapter")) });   // installed (its program starts nowhere: only the add and the press are looked at)
        var studio = await page.OpenShowingAsync("settings/accounts", "provider/claude-code");
        var list = Row(studio, "composer/account")!;
        Assert.Equal("Providers", (string?)list["shape"]);
        Assert.Equal(["provider/claude-code", "provider/codex-acp", "provider/gemini-cli"], list["children"]!.AsArray().Select(c => (string?)c).Order());   // Gemini's key is pasted on its row
        Assert.Equal(["sign-in", "use-machine", "update"], Row(studio, "provider/claude-code")!["acts"]!.AsArray().Select(a => (string?)a!["verb"]));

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

    /// <summary>One tool call of the assistant a turn: what the agent heard of it.</summary>
    static async Task<string> AssistantCall(Page page, string tool, object fields) => await AssistantHeard(page, await AssistantSay(page, $"stub:tool {tool} {JsonSerializer.Serialize(fields)}"));

    /// <summary>Her session between turns: waiting for a word, its part parked.</summary>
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

    /// <summary>What the agent heard of the turn, once it ended: her session read again at each change of her session or her story until a new answer of hers stands and she is idle.</summary>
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

    static async Task Root(Page page, params string[] words) => await page.Runtime.PressAsync(words, page.Runtime.OwnerSurface.Root, Patience.Token);

    static bool Note(JsonNode? r) => ((string?)r?["title"]?["authored"])?.StartsWith("A session you opened has ended", StringComparison.Ordinal) == true;

    [Fact]
    public async Task A_fresh_home_spends_no_turn_on_her_before_anyone_speaks_and_her_session_waits_for_no_account()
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
    public async Task Root_s_words_while_she_works_are_queued_on_her_session_and_a_stopped_turn_holds_until_root_speaks_and_words_withdrawn_never_reach_her()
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
        Assert.True(cut["refusal"] is null, cut["refusal"]?.ToJsonString());   // root stops her turn from her session

        var stopped = await page.OpenShowingAsync($"session/{sid}", "the stop held", r => (string?)r["id"] == $"line/{sid}" && (string?)r["waitsOn"]?["words"]?["key"] == "lines.waits.stopped");
        Assert.DoesNotContain(stopped["rows"]!.AsArray(), r => (string?)r!["kind"] == "word" && (string?)r["title"]?["authored"] == "withdrawn-word");   // taken back: no word of it stands
        Assert.True(!stopped["rows"]!.AsArray().Any(r => (string?)r!["shape"] == "SaidAgent" && ((string?)r["title"]?["authored"])?.Contains("withdrawn-word") == true), string.Join(" | ", stopped["rows"]!.AsArray().Where(r => ((string?)r!["id"])!.StartsWith("story/")).Select(r => r!.ToJsonString())));   // and she answered nothing of it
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
