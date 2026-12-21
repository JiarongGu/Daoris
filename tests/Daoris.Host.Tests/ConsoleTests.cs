using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Daoris.Views;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    static readonly string[] serve = ["serve", "--seat", "console"];
    sealed record Line(string? Reply, string? Event, string? OperationId, JsonElement Data);

    // A human response can span several lines. Preserve whole writes even
    // when the next command receives its JSON reply first.
    sealed class Transcript : StringWriter
    {
        public readonly Channel<Line> Lines = Channel.CreateUnbounded<Line>();
        public override Task WriteLineAsync(string? line) => line?.StartsWith('{') == true
            ? Lines.Writer.WriteAsync(JsonSerializer.Deserialize<Line>(line, Messages.Json)!).AsTask() : base.WriteLineAsync(line);
    }

    async Task<(string Human, List<Line> Replies)> Script(string lines)
    {
        using var input = new StringReader(lines);
        using var output = new Transcript();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        List<Line> replies = [];
        while (output.Lines.Reader.TryRead(out var line)) replies.Add(line);
        return (output.ToString(), replies);
    }

    [Fact]
    public async Task Console_requires_an_explicit_seat_before_opening_the_home_or_reading_a_line()
    {
        foreach (var args in new string[][] { [], ["serve"], ["serve", "--seat", "desktop"], [.. serve, "extra"] })
        {
            using var input = new StringReader("press home start role=builder folder=/work text=hello");
            using var error = new StringWriter();
            Assert.NotEqual(0, await ConsoleSeat.ServeAsync(args, () => throw new Xunit.Sdk.XunitException("opened"),
                input, TextWriter.Null, error, bound.Token));
            Assert.Contains("--seat console", error.ToString());
            Assert.Equal('p', (char)input.Peek());
        }
    }

    [Fact]
    public async Task Console_translates_only_people_words_and_recovers_after_bad_lines_and_unknown_places()
    {
        var folder = FilePath.Parse("/work/枝 条");
        await files.CreateFolderAsync(folder);
        var window = await Interactive();
        await Press(window, "home", "open", new { title = "views.started {session}", repository = "lib",
            folder = "/work", branch = "next", role = "builder", brief = "test" });
        await Quit();
        var (human, lines) = await Script("""
            language en
            press home start #first
            language zh-Hans
            press home start #second
            press home folder #choice path="/work/枝 条"
            press home select #visit
            open home
            {"command":"press","actor":"other","row":"home","verb":"open"}
            {broken
            {"command":"open","place":"session/missing"}
            {"command":"press","row":"home","verb":"folder","payload":{"path":"/work/missing"}}
            {"command":"press","row":"home","verb":"start"}
            {"command":"open","place":"home"}
            """);
        var responses = human.Split('\n');
        Assert.Contains("Enter a role", Assert.Single(responses, line => line.StartsWith("#first ")));
        Assert.Contains("请输入角色", Assert.Single(responses, line => line.StartsWith("#second ")));
        Assert.Contains(folder.Text, human);
        Assert.Contains("views.started {session}", human);
        Assert.DoesNotContain("retryable", human);
        var replies = lines.ToLookup(line => line.Reply, line => line.Data);
        Assert.Equal(3, replies["error"].Count());
        Assert.All(replies["error"], data => Assert.Equal("console.invalid", Reason(data)));
        Assert.Equal(["views.badFolder", "views.needRole"], replies["press"].Select(Reason).Order());
        Assert.Contains("#choice", human);
        Assert.Contains(Rows(Assert.Single(replies["open"])), r => r.GetProperty("kind").GetString() == "task" &&
            r.GetProperty("text").GetString()!.Contains("views.started {session}"));
        using var held = home.TakeLock(); // EOF completed the drain.
    }

    [Fact]
    public async Task Console_refuses_bad_folder_input_definitively_and_keeps_the_press_key()
    {
        var client = Connect();
        foreach (var payload in new object?[] { null, new { path = 3 }, new { path = "relative" } })
        {
            var reply = await client.Press("home", "folder", payload);
            Assert.False(reply.GetProperty("retryable").GetBoolean());
            Assert.Equal("console.path", Reason(reply));
        }
        await Disconnect(client);
    }

    [Fact]
    public async Task Console_replies_in_JSON_even_to_scalars()
    {
        var (human, lines) = await Script("null\nfalse\ntrue\n-4.1e2\n0\n\"open\"\n[]\n{\"command\":\"quit\"}");
        Assert.Empty(human);
        Assert.Equal([.. Enumerable.Repeat("error", 7), "quit"], lines.Select(line => line.Reply));
    }

    [Fact]
    public void Console_translates_casting_diagnostics_without_translating_names()
    {
        var reply = new PressReply(Casting: [new("roles.resolve", "accounts.noDriver", "roles.resolve", false,
            [new("accounts.noDriver", "accounts.signedOut")])]);
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var catalogue = new Catalogue(language);
            var verdict = JsonElement.Parse(new ConsoleLayout(catalogue).Print("press", reply, null)).GetProperty("casting")[0];
            Assert.Equal(catalogue["accounts.noDriver"], verdict.GetProperty("problem").GetString());
            Assert.Equal(catalogue["roles.resolve"], verdict.GetProperty("saveProblem").GetString());
            Assert.Equal("roles.resolve", verdict.GetProperty("account").GetString());
            var model = verdict.GetProperty("models")[0];
            Assert.Equal("accounts.noDriver", model.GetProperty("name").GetString());
            Assert.Equal(catalogue["accounts.signedOut"], model.GetProperty("unavailable").GetString());
        }
    }

    [Fact]
    public void Console_names_a_ready_task_s_hold_on_its_row_as_the_desktop_does()
    {
        var task = new BoardTask("lib", "builder", "brief", [], null, null, null, null, null)
        {
            Revision = 3, Branch = "next", Folder = "/work", Affected = ["lib"], Coverage = new("map.analysed"),
            Hold = new("views.land.missing"),
        };
        var row = new Row("task/1", "task", 3, new("views.entry.brief"), default, default, new(1))
            { Task = task, State = new("views.task.readyToLand"), Acts = ["land"] };
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var catalogue = new Catalogue(language);
            var printed = new ConsoleLayout(catalogue).Print("change", new WindowChange(1, new(1, [row], [])), null);
            Assert.Contains(catalogue["views.land.missing"], printed);
        }
    }

    [Fact]
    public void A_console_watch_says_a_session_is_quiet_and_since_when_in_each_language()
    {
        var progress = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var row = new Row("session/s", "session", 4, new("views.session"), progress, progress, new(4))
            { Detail = new("views.quiet"), Quiet = progress, Acts = ["stop"] };
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var catalogue = new Catalogue(language);
            var printed = new ConsoleLayout(catalogue).Print("change", new WindowChange(1, new(1, [row], [])), null);
            Assert.Contains(catalogue["views.quiet"], printed);
            Assert.NotEqual("views.quiet", catalogue["views.quiet"]);
            Assert.Contains("2026-12-01T09:00:00.0000000+00:00", printed);
        }
    }

    [Fact]
    public async Task Console_prints_the_seen_command_with_the_navigation_position_and_manual_mark()
    {
        var (window, _, row) = await InteractiveSession();
        await Press(window, row, "unread");
        await Press(window, row, "rename", new { text = "edited" });
        var header = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Text == "edited"));
        var nav = header.Navigation!;
        Assert.True(header.Version > nav.Position && nav.Marked.HasValue);
        var snapshot = window.Open(new("home")).Snapshot;
        var summary = new ConsoleLayout(new()).Print("open", new OpenReply(new(1, 1, true, [], null), snapshot, null), null);
        Assert.Contains($$"""press {{row}} seen @{{nav.Position}} {"mark":{{nav.Marked}}}""", summary);
    }

    [Fact]
    public async Task Console_previews_the_committed_checks_with_authored_names_in_either_format()
    {
        await files.CreateFolderAsync(FilePath.Parse("/work/.git"));
        programs.Register("git", async (io, ct) =>
        {
            var answer = io.Arguments.Contains("show") ? """{"checks":[{"name":"views.started","run":"check test"}]}"""
                : io.Arguments.Contains("ls-tree") ? "daoris.json" : "abc";
            await io.Output.WriteAsync(System.Text.Encoding.UTF8.GetBytes(answer), ct);
            return 0;
        });
        var (human, lines) = await Script("""
            press home requirements {"repository":"lib","folder":"/work","branch":"next"}
            {"command":"press","row":"home","verb":"requirements","payload":{"repository":"lib","folder":"/work","branch":"next"}}
            """);
        var press = Assert.Single(lines);
        Assert.Equal("press", press.Reply);
        Assert.False(string.IsNullOrEmpty(press.OperationId));
        var check = Assert.Single(press.Data.GetProperty("inherited").GetProperty("checks").EnumerateArray());
        Assert.Contains(check.GetProperty("name").GetString()!, human);
        Assert.Contains(check.GetProperty("run").GetString()!, human);
        Assert.DoesNotContain("retryable", human);
        var retry = PressCommand("home", "open", Draft, key: press.OperationId);
        var (extra, replies) = await Script(string.Join('\n', new ConsoleCommand[] { retry, new("status"), new("quit") }
            .Select(command => JsonSerializer.Serialize(command, Messages.Json))));
        Assert.Empty(extra);
        Assert.Equal(["press", "quit", "status"], replies.Select(r => r.Reply).Order());
        Assert.Equal("quit", replies.Last().Reply);
        Assert.Equal("views.operationConflict", Reason(replies.Single(r => r.Reply == "press").Data));
    }

    [Fact]
    public async Task Console_reports_a_held_home_even_with_no_line_to_read()
    {
        using var held = home.TakeLock();
        using var error = new StringWriter();
        Assert.NotEqual(0, await ConsoleSeat.ServeAsync(serve, () => host, new Client(bound.Token), TextWriter.Null, error, bound.Token)
            .WaitAsync(bound.Token));
        Assert.NotEmpty(error.ToString());
    }

    static string? Reason(JsonElement data) => data.GetProperty("refusal").GetProperty("words").GetProperty("key").GetString();
    static JsonElement.ArrayEnumerator Rows(JsonElement open) => open.GetProperty("snapshot").GetProperty("rows").EnumerateArray();
    static ConsoleCommand PressCommand(string row, string verb, object? payload = null, long version = 0, string? key = null) =>
        new("press", Row: row, Verb: verb, Version: version, OperationId: key ?? Guid.NewGuid().ToString(),
            Payload: JsonSerializer.SerializeToElement(payload, Messages.Json));

    // Preserve event order when a watch update overtakes the reply that caused it.
    sealed class Client(CancellationToken token) : TextReader
    {
        readonly Channel<string?> input = Channel.CreateUnbounded<string?>();
        public readonly Transcript Output = new();
        public readonly Queue<Line> Events = [];
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => input.Reader.ReadAsync(ct);
        public void Send(ConsoleCommand command) => input.Writer.TryWrite(JsonSerializer.Serialize(command, Messages.Json));

        public Task<JsonElement> Ask(ConsoleCommand command)
        {
            Send(command);
            return Reply(command.Command, command.OperationId);
        }

        public async Task<JsonElement> Reply(string expected, string? key = null)
        {
            while (true)
            {
                var line = await Output.Lines.Reader.ReadAsync(token);
                if (line.Event is not null) { Events.Enqueue(line); continue; }
                Assert.Equal(expected, line.Reply);
                if (key is not null) Assert.Equal(key, line.OperationId);
                return line.Data;
            }
        }

        public Task<JsonElement> Press(string row, string verb, object? payload = null, long version = 0, string? key = null) =>
            Ask(PressCommand(row, verb, payload, version, key));

        public async Task<T> Event<T>(string name, Func<T, bool>? match = null)
        {
            while (true)
            {
                if (!Events.TryDequeue(out var line)) line = await Output.Lines.Reader.ReadAsync(token);
                Assert.Null(line.Reply);
                if (line.Event != name) continue;
                var data = line.Data.Deserialize<T>(Messages.Json)!;
                if (match is null || match(data)) return data;
            }
        }

        public async Task<Permission> Run(string id, string text)
        {
            await Press("terminal/" + id, "run", new { text }, key: "tool");
            return Assert.Single((await Event<WindowStatus>("status", s => s.Asks.Count > 0)).Asks);
        }

        public Task<JsonElement> Answer(Permission card, string answer) =>
            Press($"ask/{card.Seq}", "answer", new { answer }, card.Version);
    }

    Client Connect()
    {
        quit.Dispose();
        quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var client = new Client(bound.Token);
        running = ConsoleSeat.ServeAsync(serve, () => host, client, client.Output, TextWriter.Null, quit.Token);
        return client;
    }

    async Task<Client> DuringReplay()
    {
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = Connect();
        await folding.Task.WaitAsync(bound.Token);
        return client;
    }

    async Task<string> StartSession(Client client)
    {
        var start = await client.Press("home", "start", new { role = "builder", folder = "/work", text = "build" });
        await Written(TurnRan);
        return start.GetProperty("session").GetString()!;
    }

    async Task<(Client Client, string Id, long Stream)> WatchTerminal()
    {
        await ConfigureTerminal("ask");
        var client = Connect();
        var first = (await client.Ask(new("watch", "home"))).Deserialize<OpenReply>(Messages.Json)!;
        var id = await StartSession(client);
        var change = await client.Event<WindowChange>("change");
        Assert.Equal(first.Status.Stream, change.Stream);
        Assert.Equal(first.Snapshot!.Seq + 1, change.Change.Seq);
        await client.Ask(new("open", "session/" + id));
        return (client, id, first.Status.Stream);
    }

    [Fact]
    public async Task Operation_keys_distinguish_local_controls_and_different_edits_on_the_same_bus_route()
    {
        var (window, _, row) = await InteractiveSession();
        Assert.Null((await Press(window, row, "pin", key: "edit")).Refusal);
        Assert.Equal("views.operationConflict", (await Press(window, row, "rename", new { text = "oops" }, "edit")).Refusal?.Words.Key);
        Assert.Null((await Press(window, "home", "disk", key: "sample")).Refusal);
        Assert.Equal("views.operationConflict", (await Press(window, "home", "open", Draft, "sample")).Refusal?.Words.Key);
        await Quit();
        window = await Open();
        Assert.Equal("views.operationConflict", (await Press(window, "home", "load", key: "edit")).Refusal?.Words.Key);
        Assert.Equal("views.operationConflict", (await Press(window, row, "mute", key: "edit")).Refusal?.Words.Key);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Console_watch_during_a_recovery_ask_remembers_the_place_tail_and_anchor(bool anchored)
    {
        var (question, _) = await InterruptQuestion();
        var client = await DuringReplay();
        var place = "session/" + question.Subject;
        var anchor = anchored ? place + "/turn/1" : null;
        var watch = (await client.Ask(new("watch", place, 1, Anchor: anchor))).Deserialize<OpenReply>(Messages.Json)!;
        Assert.False(watch.Status.Ready);
        Assert.Single(watch.Status.Asks);
        replay!.SetResult();
        var snapshot = (await client.Event<OpenReply>("open")).Snapshot!;
        Assert.Equal(place, snapshot.Place);
        var children = snapshot.Rows.Single(r => r.Id == "place/" + place).Children;
        Assert.Equal("place/" + place + "/earlier", children[0]);
        if (anchored) Assert.Equal(anchor, children[1]);
        else Assert.Single(children.Skip(1));
        await Disconnect(client);
    }

    [Fact]
    public async Task Console_status_is_available_while_the_first_snapshot_is_still_replaying()
    {
        await InteractiveSession();
        await Quit();
        var client = await DuringReplay();
        client.Send(new("open", "home"));
        var status = await client.Ask(new("status"));
        Assert.False(status.GetProperty("ready").GetBoolean());
        replay!.SetResult();
        var open = await client.Reply("open");
        Assert.Contains(Rows(open), r => r.GetProperty("kind").GetString() == "session");
        await Disconnect(client);
    }

    async Task Disconnect(Client client)
    {
        await client.Ask(new("quit"));
        await running.WaitAsync(bound.Token);
        Assert.Empty(client.Output.ToString());
    }

    [Fact]
    public async Task Console_and_window_replay_each_others_presses_context_and_evidence_with_the_original_keys()
    {
        var (window, id, row) = await InteractiveSession();
        await Press(window, row, "select");
        await Press(window, row, "rename", new { text = "views.started" });
        await Quit();
        var client = Connect();
        var restored = await client.Ask(new("evidence", "workspace"));
        Assert.Equal(row, restored.GetProperty("snapshot").GetProperty("place").GetString());
        Assert.Contains(Rows(restored), r => r.TryGetProperty("text", out var text) && text.GetString() == "views.started");
        var context = await client.Ask(new("context", Session: id));
        Assert.Contains(context.GetProperty("entries").EnumerateArray(), e => e.GetProperty("text").GetString() == "build");
        var draft = new { text = "first\n第二行" };
        var sent = await client.Press(row, "send", draft, key: "again");
        await client.Press(row, "pin");
        await Disconnect(client);
        window = await Open();
        Assert.Equal(sent.GetProperty("sequence").GetInt64(), (await Press(window, row, "send", draft, "again")).Sequence);
        var rows = window.Open(new("workspace")).Snapshot!.Rows;
        Assert.True(rows.Single(r => r.Id == row).Navigation!.Pinned);
        Assert.Equal(draft.text, Assert.Single(rows, r => r.Evidence.Entry?.OperationId == "again").Text);
    }

    static string? Attr(Daoris.Kernel.Stored row, string name) => (row.Message.Attrs[name] as Daoris.Kernel.Value.Text)?.V;

    // Note 53. The channel names the seat; a payload field of the same name is only a field.
    [Fact]
    public async Task Each_press_records_the_seat_it_came_through_and_no_payload_can_claim_another()
    {
        var (window, _, row) = await InteractiveSession();
        await Press(window, row, "send", new { text = "at the window", seat = "console" }, "desk");
        Assert.Equal("desktop", Attr(await Written(Say), "seat"));
        await Quit();
        var client = Connect();
        var steward = new { text = "at the console", seat = "desktop" };
        var sent = await client.Press(row, "send", steward, key: "steward");
        Assert.Equal("console", Attr(await Written(Say), "seat"));
        await Disconnect(client);
        window = await Open();
        // A retry from the window rejoins the console's send, which keeps the seat it came through.
        Assert.Equal(sent.GetProperty("sequence").GetInt64(), (await Press(window, row, "send", steward, "steward")).Sequence);
        Task<Row> Entry(string key) => Observe(window, rows => rows.SingleOrDefault(r => r.Evidence.Entry?.OperationId == key), row);
        Assert.Equal("views.entry.message", (await Entry("desk")).Words.Key);
        Assert.Equal("views.entry.console", (await Entry("steward")).Words.Key);
    }

    [Fact]
    public async Task The_console_s_answers_notes_and_redirections_carry_its_seat_beside_the_person_stamp()
    {
        var (client, id, _) = await WatchTerminal();
        var card = await client.Run(id, "tool \"print ready\"");
        await client.Answer(card, "once");
        var answer = await Written(ConfigurationService.Answer);
        Assert.Equal((Person, "console"), (Attr(answer, "author"), Attr(answer, "seat")));
        await client.Event<WindowChange>("change", c => c.Change.Upsert.Any(r => r.Receipt?.Author?.Key == "views.entry.console"));
        await client.Ask(new("open", "home"));
        var task = "task/" + (await client.Press("home", "open", Draft)).GetProperty("taskId").GetString();
        await client.Press(task, "note", new { text = "the steward's words" });
        var note = JsonElement.Parse((await Written("task.noted@1")).Message.Body);
        Assert.Equal((Person, "console"), (note.GetProperty("author").GetString(), note.GetProperty("seat").GetString()));
        var noted = await client.Event<WindowChange>("change", c => c.Change.Upsert.Any(r => r.Id == task && r.Task?.NoteCount == 1));
        var revision = noted.Change.Upsert.Single(r => r.Id == task).Task!.Revision;
        await client.Press(task, "redirect", new { subtree = false, text = "turn" }, revision);
        var redirect = JsonElement.Parse((await Written("task.noted@1")).Message.Body);
        Assert.Equal(("redirect", "console"), (redirect.GetProperty("action").GetString(), redirect.GetProperty("seat").GetString()));
        await Disconnect(client);
    }

    [Fact]
    public async Task The_console_hands_a_waiting_conversation_to_the_next_maker_in_place_and_names_both_models()
    {
        var settings = home.Path / Scope.Machine.File(grants: false);
        var text = Encoding.UTF8.GetString((await files.ReadAsync(settings))!);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes(text.Replace("""
            "cast": { "provider": "scripted" }
            """, """
            "cast": { "provider": "scripted", "next": [{ "provider": "second" }] }
            """)));
        // Let the first turn finish normally. The lifetime fixture's probe holds its process until it is killed.
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        driver = new("scripted", finish.Task, handsBack: false);
        var second = new Scripted("second", model: "second-model");
        host = WithDriver(policy.Backoff, second);
        var client = Connect();
        var id = await StartSession(client);
        var row = "session/" + id;
        Row Header(JsonElement open) => open.Deserialize<OpenReply>(Messages.Json)!.Snapshot!.Rows.Single(r => r.Id == row);
        Assert.DoesNotContain("move", Header(await client.Ask(new("watch", row))).Acts);
        Assert.Equal("views.stale", Reason(await client.Press(row, "move")));
        finish.SetResult();
        await Written(TurnEnded);
        await client.Event<WindowChange>("change", c => c.Change.Upsert.Any(r => r.Id == row && r.Acts.Contains("move")));
        Assert.Equal("views.done.move", (await client.Press(row, "move")).GetProperty("outcome").GetProperty("key").GetString());
        await Written(TurnRan);
        Assert.Equal(id, second.Starts.Single().Session);
        var update = await client.Event<WindowChange>("change", c => c.Change.Upsert.Any(r => r.Detail?.Key == "views.move.ran"));
        var handed = update.Change.Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.limit.handover", "views.move.ran", "scripted · model-that-ran", "second · second-model"),
            (handed.Words.Key, handed.Detail?.Key, handed.Detail?.Args?["from"], handed.Detail?.Args?["to"]));
        Assert.Equal("second", Header(await client.Ask(new("open", row))).Evidence.Resolved?.Provider);
        await Disconnect(client);
    }

    [Fact]
    public async Task Console_quit_detaches_a_pending_stop_and_its_key_can_rejoin_after_replay()
    {
        var client = Connect();
        var row = "session/" + await StartSession(client);
        client.Send(PressCommand(row, "stop", key: "held"));
        await driver.Interrupted.WaitAsync(bound.Token);
        client.Send(new("quit"));
        Assert.Equal("views.quitting", Reason(await client.Reply("press", "held")));
        await client.Reply("quit");
        await running.WaitAsync(bound.Token);
        var reopened = await Open();
        Assert.Equal("views.done.stop", (await Press(reopened, row, "stop", key: "held")).Outcome?.Key);
    }

    [Fact]
    public async Task A_waiting_press_does_not_block_an_answer_and_unwatch_stops_events()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await files.CreateFolderAsync(FilePath.Parse("/work/.git"));
        programs.Register("git", async (_, ct) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(ct).WaitAsync(bound.Token);
            return 1;
        });
        var (client, id, _) = await WatchTerminal();
        var card = await client.Run(id, "tool hang");
        client.Send(PressCommand("home", "requirements", new { folder = "/work", repository = "lib", branch = "next" }, key: "pending"));
        await entered.Task.WaitAsync(bound.Token);
        await client.Ask(new("unwatch"));
        client.Events.Clear();
        Assert.True((await client.Answer(card, "refuse")).TryGetProperty("sequence", out _));
        while ((await client.Ask(new("status"))).GetProperty("asks").GetArrayLength() != 0) { }
        release.SetResult();
        await client.Reply("press", "pending");
        await Disconnect(client);
        Assert.Empty(client.Events);
    }

    [Fact]
    public async Task Console_watch_follows_a_live_take_a_terminal_and_a_new_snapshot_after_host_replacement()
    {
        var (client, id, stream) = await WatchTerminal();
        var row = "session/" + id;
        await files.WriteWholeAsync(FilePath.Parse("/work/readme.md"), "# 枝"u8.ToArray());
        var page = await client.Press(row, "inspect", new { mode = "preview", path = "readme.md" });
        Assert.Equal("# 枝", page.GetProperty("page").GetProperty("text").GetString());
        var card = await client.Run(id, "tool \"print ready;hang\"");
        var covered = (await client.Ask(new("open"))).Deserialize<OpenReply>(Messages.Json)!.Snapshot!.Rows.Single(r => r.Id == row);
        Assert.Equal(["stop"], covered.Acts);
        foreach (var verb in new[] { "send", "interrupt" })
            Assert.Equal("views.stale", Reason(await client.Press(row, verb, new { text = "blocked" }, covered.Version)));
        Assert.Equal("views.stale", Reason(await client.Answer(card with { Version = card.Version + 1 }, "once")));
        Assert.True((await client.Answer(card, "once")).TryGetProperty("sequence", out _));
        bool restored = false, printed = false;
        await client.Event<WindowChange>("change", update =>
        {
            restored |= update.Change.Upsert.Any(r => r.Id == row && r.Acts.ToHashSet().SetEquals(["stop", "send", "interrupt"]));
            printed |= update.Change.Upsert.Any(r => r.Id == "terminal/" + id && r.Text?.Contains("ready") == true);
            return restored && printed;
        });
        Assert.True((await client.Press("home", "load")).TryGetProperty("load", out _));
        failures = 2;
        await client.Press("home", "start", new { role = "builder", folder = "/work/other", text = "restart" });
        await client.Event<WindowStatus>("status", s => s.Restart is not null && !s.Ready);
        var replayed = await client.Event<OpenReply>("open");
        Assert.True(replayed.Status.Stream > stream);
        Assert.Equal(row, replayed.Snapshot!.Place);
        Assert.Contains(replayed.Snapshot.Rows, r => r.Receipt is not null);
        await client.Ask(new("unwatch"));
        await Disconnect(client);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Console_registers_a_repository_through_the_settings_press_and_opens_a_task_from_its_name_alone()
    {
        await files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        await files.WriteWholeAsync(FilePath.Parse("/work/garden/daoris.json"), "{}"u8.ToArray());
        host = WithDriver(FakeClock.Lease);
        var client = Connect();
        const string scope = "repositories/garden";
        var read = (await client.Press("settings", "read", new { scope })).GetProperty("settings");
        var edit = new { scope, revision = read.GetProperty("revision"), replaces = read.GetProperty("hash"),
            text = """{"version":1,"repositoryFolder":"/work/garden","mainLine":"next"}""" };
        Assert.True((await client.Press("settings", "write", edit)).GetProperty("inForce").GetBoolean());
        var opened = await client.Press("home", "open", new { repository = "garden", title = "Plant", brief = "x", role = "builder" });
        Assert.NotNull(opened.GetProperty("taskId").GetString());
        var unknown = await client.Press("home", "open", new { repository = "nowhere", title = "Plant", brief = "x", role = "builder" });
        Assert.Contains("register", unknown.ToString(), StringComparison.OrdinalIgnoreCase);
        await Disconnect(client);
    }

    [Fact]
    public async Task The_console_reads_a_run_s_step_ins_by_seat_and_cause_from_the_record_through_the_same_door()
    {
        var client = Connect();
        await client.Ask(new("watch", "home"));
        var row = "task/" + (await client.Press("home", "open", Draft)).GetProperty("taskId");
        await client.Press(row, "note", new { text = "words" });
        var history = (await client.Press("home", "record", new { repository = "lib", kind = "stepIns" })).GetProperty("history");
        var entries = history.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("stepIn")).ToArray();
        Assert.Equal(["views.stepIn.open", "views.stepIn.note"], entries.Select(s => s.GetProperty("verb").GetProperty("key").GetString()));
        Assert.Equal(["views.cause.request", "views.cause.words"], entries.Select(s => s.GetProperty("cause").GetProperty("key").GetString()));
        Assert.Equal(2, history.GetProperty("counts").GetProperty("seats").GetProperty("console").GetInt32());
        Assert.Equal(1, history.GetProperty("counts").GetProperty("causes").GetProperty("words").GetInt32());
        await Disconnect(client);
    }

    [Fact]
    public async Task Console_forwards_structured_settings_casts_and_task_revisions_without_interpreting_the_payload()
    {
        driver = new("scripted") { Accounts = new("HOME", (_, _, _, _) => Task.FromResult(report)) };
        host = WithDriver(FakeClock.Lease);
        var client = Connect();
        var scope = "machine";
        var settings = (await client.Press("settings", "read", new { scope })).GetProperty("settings");
        var edit = new { scope, revision = settings.GetProperty("revision"), replaces = settings.GetProperty("hash"), text = Machine("day") };
        Assert.True((await client.Press("settings", "write", edit)).GetProperty("inForce").GetBoolean());
        var value = new RoleCast("builder", new("scripted", "asked", Account: "day"), []);
        var cast = await client.Press("accounts", "casting", new { scope, value });
        Assert.Equal("day", cast.GetProperty("casting")[0].GetProperty("account").GetString());
        await client.Ask(new("watch", "home"));
        var row = "task/" + (await client.Press("home", "open", Draft)).GetProperty("taskId");
        Assert.NotNull(Reason(await client.Press(row, "status", new { status = "abandoned" })));
        Assert.False((await client.Press(row, "note", new { text = "words" })).TryGetProperty("refusal", out _));
        var noted = await client.Event<WindowChange>("change", c => c.Change.Upsert.Any(r => r.Id == row && r.Task?.NoteCount == 1));
        var revision = noted.Change.Upsert.Single(r => r.Id == row).Task!.Revision;
        var query = new { repository = "lib", limit = 1 };
        Assert.Equal("tasks.changed", Reason(await client.Press(row, "record", query, revision - 1)));
        var record = await client.Press(row, "record", query, revision);
        Assert.True(record.GetProperty("history").TryGetProperty("cursor", out _));
        Assert.Equal("tasks.changed", Reason(await client.Press(row, "land", new { command = "ignored" }, version: 1)));
        await Disconnect(client);
    }
}
