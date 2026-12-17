using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    static readonly string[] serve = ["serve", "--seat", "console"];

    // A human response can span several lines. Preserve whole writes even
    // when the next command receives its JSON reply first.
    sealed class Transcript : StringWriter
    {
        public readonly List<JsonElement> Replies = [];
        public override Task WriteLineAsync(string? line)
        {
            if (line?.StartsWith('{') != true) return base.WriteLineAsync(line);
            Replies.Add(JsonElement.Parse(line));
            return Task.CompletedTask;
        }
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
        using var input = new StringReader("""
            language en
            press home start
            language zh-Hans
            press home start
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
        using var output = new Transcript();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        var human = output.ToString();
        Assert.Contains("Enter a role", human);
        Assert.Contains("请输入角色", human);
        Assert.Contains(folder.Text, human);
        Assert.Contains("views.started {session}", human);
        Assert.DoesNotContain("retryable", human);
        var replies = output.Replies.ToLookup(line => line.GetProperty("reply").GetString(), line => line.GetProperty("data"));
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
        using var input = new StringReader("null\nfalse\ntrue\n-4.1e2\n0\n\"open\"\n[]\n{\"command\":\"quit\"}");
        using var output = new StringWriter();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        var names = output.ToString().TrimEnd().Split('\n').Select(line => JsonElement.Parse(line).GetProperty("reply").GetString());
        Assert.Equal([.. Enumerable.Repeat("error", 7), "quit"], names);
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
    public async Task Console_prints_the_seen_command_with_the_navigation_position_and_manual_mark()
    {
        var window = await Interactive();
        var row = "session/" + await StartSession(window);
        await Written(TurnRan);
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
        using var input = new StringReader("""
            press home requirements {"repository":"lib","folder":"/work","branch":"next"}
            {"command":"press","row":"home","verb":"requirements","payload":{"repository":"lib","folder":"/work","branch":"next"}}
            """);
        using var output = new Transcript();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        var press = Assert.Single(output.Replies);
        Assert.Equal("press", press.GetProperty("reply").GetString());
        Assert.False(string.IsNullOrEmpty(press.GetProperty("operationId").GetString()));
        var check = Assert.Single(press.GetProperty("data").GetProperty("inherited").GetProperty("checks").EnumerateArray());
        var human = output.ToString();
        Assert.Contains(check.GetProperty("name").GetString()!, human);
        Assert.Contains(check.GetProperty("run").GetString()!, human);
        Assert.DoesNotContain("retryable", human);
        var key = press.GetProperty("operationId").GetString()!;
        using var next = new StringReader(JsonSerializer.Serialize(new { command = "press", row = "home", verb = "open",
            operationId = key, payload = Draft }) + "\n" + """{"command":"status"}""" + "\n" + """{"command":"quit"}""");
        var replies = new Output();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, next, replies, TextWriter.Null, bound.Token));
        Assert.Equal(3, replies.Lines.Reader.Count);
        var results = new[] { await replies.Lines.Reader.ReadAsync(bound.Token), await replies.Lines.Reader.ReadAsync(bound.Token) };
        Assert.Equal("quit", (await replies.Lines.Reader.ReadAsync(bound.Token)).GetProperty("reply").GetString());
        var refused = results.Single(r => r.GetProperty("reply").GetString() == "press");
        Assert.Equal("views.operationConflict", Reason(refused.GetProperty("data")));
        Assert.Contains(results, r => r.GetProperty("reply").GetString() == "status");
    }

    [Fact]
    public async Task Console_reports_a_held_home_even_with_no_line_to_read()
    {
        using var held = home.TakeLock();
        using var error = new StringWriter();
        Assert.NotEqual(0, await ConsoleSeat.ServeAsync(serve, () => host, new Input(), TextWriter.Null, error, bound.Token)
            .WaitAsync(bound.Token));
        Assert.NotEmpty(error.ToString());
    }

    static string? Reason(JsonElement data) => data.GetProperty("refusal").GetProperty("words").GetProperty("key").GetString();
    static JsonElement.ArrayEnumerator Rows(JsonElement open) => open.GetProperty("snapshot").GetProperty("rows").EnumerateArray();

    sealed class Input : TextReader
    {
        public readonly Channel<string?> Lines = Channel.CreateUnbounded<string?>();
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => Lines.Reader.ReadAsync(ct);
    }

    sealed class Output : StringWriter
    {
        public readonly Channel<JsonElement> Lines = Channel.CreateUnbounded<JsonElement>();
        public override Task WriteLineAsync(string? line) => Lines.Writer.WriteAsync(JsonElement.Parse(line!)).AsTask();
    }

    // Events can precede the press reply that caused them. Keep them in wire order.
    sealed class Client(CancellationToken token)
    {
        public readonly Input In = new();
        public readonly Output Out = new();
        public readonly Queue<JsonElement> Events = [];

        public Task<JsonElement> Ask(object command, string? key = null)
        {
            var request = JsonSerializer.SerializeToElement(command, Messages.Json);
            In.Lines.Writer.TryWrite(request.GetRawText());
            return Reply(request.GetProperty("command").GetString()!, key);
        }

        public async Task<JsonElement> Reply(string expected, string? key = null)
        {
            while (true)
            {
                var line = await Out.Lines.Reader.ReadAsync(token);
                if (line.TryGetProperty("reply", out var name))
                {
                    Assert.Equal(expected, name.GetString());
                    if (key is not null) Assert.Equal(key, line.GetProperty("operationId").GetString());
                    return line.GetProperty("data");
                }
                Events.Enqueue(line);
            }
        }

        public async Task<JsonElement> Press(string row, string verb, object? payload = null, long version = 0, string? key = null)
        {
            var operationId = key ?? Guid.NewGuid().ToString();
            return await Ask(new { command = "press", row, verb, payload, version, operationId }, operationId);
        }

        public async Task<JsonElement> Event(string name, Func<JsonElement, bool> match)
        {
            while (true)
            {
                if (!Events.TryDequeue(out var line)) line = await Out.Lines.Reader.ReadAsync(token);
                var data = line.GetProperty("data");
                if (line.GetProperty("event").GetString() == name && match(data)) return data;
            }
        }
    }

    Client Connect()
    {
        if (quit.IsCancellationRequested)
        {
            quit.Dispose();
            quit = new();
        }
        var client = new Client(bound.Token);
        running = ConsoleSeat.ServeAsync(serve, () => host, client.In, client.Out, TextWriter.Null, quit.Token);
        return client;
    }

    [Fact]
    public async Task Operation_keys_distinguish_local_controls_and_different_edits_on_the_same_bus_route()
    {
        var window = await Interactive();
        var row = "session/" + await StartSession(window);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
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
        var window = await Open();
        var id = await StartSession(window);
        var consumer = Assert.IsType<SessionFact.Opened>(SessionFact.Read((await Written(Opened)).Message)).Consumer;
        await Written(TurnRan);
        driver.Current.End("yielded");
        await Written(TurnEnded);
        var pending = window.CallAsync(Request(WorkAsk, id) with { Body = "check", About = consumer });
        await Written(TurnRan);
        await Quit();
        await pending.WaitAsync(bound.Token);
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = Connect();
        await folding.Task.WaitAsync(bound.Token);
        var place = "session/" + id;
        var anchor = anchored ? place + "/turn/1" : null;
        var watch = await client.Ask(new { command = "watch", place, tail = 1, anchor });
        Assert.False(watch.GetProperty("status").GetProperty("ready").GetBoolean());
        Assert.Single(watch.GetProperty("status").GetProperty("asks").EnumerateArray());
        replay.SetResult();
        var snapshot = (await client.Event("open", _ => true)).GetProperty("snapshot");
        Assert.Equal(place, snapshot.GetProperty("place").GetString());
        var children = snapshot.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("id").GetString() == "place/" + place)
            .GetProperty("children").EnumerateArray().Select(c => c.GetString()).ToArray();
        Assert.Equal("place/" + place + "/earlier", children[0]);
        if (anchored) Assert.Equal(anchor, children[1]);
        else Assert.Single(children.Skip(1));
        await Disconnect(client);
    }

    [Fact]
    public async Task Console_status_is_available_while_the_first_snapshot_is_still_replaying()
    {
        await StartSession(await Interactive());
        await Written(TurnRan);
        await Quit();
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = Connect();
        await folding.Task.WaitAsync(bound.Token);
        client.In.Lines.Writer.TryWrite("""{"command":"open","place":"home"}""");
        var status = await client.Ask(new { command = "status" });
        Assert.False(status.GetProperty("ready").GetBoolean());
        replay.SetResult();
        var open = await client.Reply("open");
        Assert.Contains(Rows(open), r => r.GetProperty("kind").GetString() == "session");
        await Disconnect(client);
    }

    async Task Disconnect(Client client)
    {
        await client.Ask(new { command = "quit" });
        await running.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Console_and_window_replay_each_others_presses_context_and_evidence_with_the_original_keys()
    {
        var window = await Interactive();
        var id = await StartSession(window);
        await Written(TurnRan);
        var row = $"session/{id}";
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
        await Press(window, row, "select");
        await Press(window, row, "rename", new { text = "views.started" });
        await Quit();
        var client = Connect();
        var restored = await client.Ask(new { command = "evidence", place = "workspace" });
        Assert.Equal(row, restored.GetProperty("snapshot").GetProperty("place").GetString());
        Assert.Contains(Rows(restored), r => r.TryGetProperty("text", out var text) && text.GetString() == "views.started");
        var context = await client.Ask(new { command = "context", session = id });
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

    [Fact]
    public async Task Console_quit_detaches_a_pending_stop_and_its_key_can_rejoin_after_replay()
    {
        var client = Connect();
        var start = await client.Press("home", "start", new { role = "builder", folder = "/work", text = "build" });
        var row = "session/" + start.GetProperty("session").GetString();
        await Written(TurnRan);
        client.In.Lines.Writer.TryWrite(JsonSerializer.Serialize(new { command = "press", row, verb = "stop", operationId = "held" }));
        await driver.Interrupted.WaitAsync(bound.Token);
        client.In.Lines.Writer.TryWrite("""{"command":"quit"}""");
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
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted"},"doors":{"run":"ask"}}}
            """u8.ToArray());
        var client = Connect();
        await client.Ask(new { command = "watch", place = "home" });
        var id = (await client.Press("home", "start", new { role = "builder", folder = "/work", text = "build" })).GetProperty("session").GetString();
        await Written(TurnRan);
        await client.Ask(new { command = "open", place = "session/" + id });
        await client.Press("terminal/" + id, "run", new { text = "tool hang" });
        var card = (await client.Event("status", s => s.GetProperty("asks").GetArrayLength() > 0)).GetProperty("asks")[0];
        client.In.Lines.Writer.TryWrite("""
            {"command":"press","row":"home","verb":"requirements","operationId":"pending","payload":{"folder":"/work","repository":"lib","branch":"next"}}
            """);
        await entered.Task.WaitAsync(bound.Token);
        await client.Ask(new { command = "unwatch" });
        client.Events.Clear();
        var reply = await client.Press($"ask/{card.GetProperty("seq")}", "answer", new { answer = "refuse" }, card.GetProperty("version").GetInt64());
        Assert.True(reply.TryGetProperty("sequence", out _));
        while ((await client.Ask(new { command = "status" })).GetProperty("asks").GetArrayLength() != 0) { }
        release.SetResult();
        await client.Reply("press", "pending");
        await Disconnect(client);
        Assert.Empty(client.Events);
    }

    [Fact]
    public async Task Console_watch_follows_a_live_take_a_terminal_and_a_new_snapshot_after_host_replacement()
    {
        programs.Register("tool", Behaviour.Run);
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"doors":{"run":{"kind":"act.own.run@1","is":"own"}},
             "defaults":{"cast":{"provider":"scripted"},"doors":{"run":"ask"}}}
            """u8.ToArray());
        var client = Connect();
        var first = await client.Ask(new { command = "watch", place = "home" });
        var start = await client.Press("home", "start", new { role = "builder", folder = "/work", text = "build" });
        var id = start.GetProperty("session").GetString();
        var change = await client.Event("change", _ => true);
        Assert.Equal(first.GetProperty("snapshot").GetProperty("seq").GetInt64() + 1, change.GetProperty("change").GetProperty("seq").GetInt64());
        await Written(TurnRan);
        var row = "session/" + id;
        await client.Ask(new { command = "open", place = row });
        await files.WriteWholeAsync(FilePath.Parse("/work/readme.md"), "# 枝"u8.ToArray());
        var page = await client.Press(row, "inspect", new { mode = "preview", path = "readme.md" });
        Assert.Equal("# 枝", page.GetProperty("page").GetProperty("text").GetString());
        await client.Press("terminal/" + id, "run", new { text = "tool \"print ready;hang\"" }, key: "tool");
        var asking = await client.Event("status", status => status.GetProperty("asks").GetArrayLength() > 0);
        var card = asking.GetProperty("asks")[0];
        var covered = Rows(await client.Ask(new { command = "open" })).Single(r => r.GetProperty("id").GetString() == row);
        Assert.Equal(["stop"], covered.GetProperty("acts").EnumerateArray().Select(a => a.GetString()));
        foreach (var verb in new[] { "send", "interrupt" })
            Assert.Equal("views.stale", Reason(await client.Press(row, verb, new { text = "blocked" }, covered.GetProperty("version").GetInt64())));
        var ask = $"ask/{card.GetProperty("seq")}";
        var version = card.GetProperty("version").GetInt64();
        var answer = new { answer = "once" };
        Assert.Equal("views.stale", Reason(await client.Press(ask, "answer", answer, version + 1)));
        Assert.True((await client.Press(ask, "answer", answer, version)).TryGetProperty("sequence", out _));
        bool restored = false, printed = false;
        await client.Event("change", c =>
        {
            var updates = c.GetProperty("change").GetProperty("upsert").EnumerateArray();
            restored |= updates.Any(r => r.GetProperty("id").GetString() == row &&
                r.GetProperty("acts").EnumerateArray().Select(a => a.GetString()).ToHashSet().SetEquals(["stop", "send", "interrupt"]));
            printed |= updates.Any(r => r.TryGetProperty("text", out var text) && text.GetString()!.Contains("ready"));
            return restored && printed;
        });
        Assert.True((await client.Press("home", "load")).TryGetProperty("load", out _));
        failures = 2;
        await client.Press("home", "start", new { role = "builder", folder = "/work/other", text = "restart" });
        await client.Event("status", status => status.TryGetProperty("restart", out _) && !status.GetProperty("ready").GetBoolean());
        var replayed = await client.Event("open", _ => true);
        Assert.True(replayed.GetProperty("status").GetProperty("stream").GetInt64() > first.GetProperty("status").GetProperty("stream").GetInt64());
        Assert.Equal(row, replayed.GetProperty("snapshot").GetProperty("place").GetString());
        Assert.Contains(Rows(replayed), r => r.TryGetProperty("receipt", out _));
        await client.Ask(new { command = "unwatch" });
        await Disconnect(client);
        Assert.Equal(0, programs.Alive);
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
        await client.Ask(new { command = "watch", place = "home" });
        var row = "task/" + (await client.Press("home", "open", Draft)).GetProperty("taskId");
        Assert.NotNull(Reason(await client.Press(row, "status", new { status = "abandoned" })));
        Assert.False((await client.Press(row, "note", new { text = "words" })).TryGetProperty("refusal", out _));
        var noted = await client.Event("change", c => c.GetProperty("change").GetProperty("upsert").EnumerateArray()
            .Any(r => r.GetProperty("id").GetString() == row && r.GetProperty("task").GetProperty("noteCount").GetInt32() == 1));
        var revision = noted.GetProperty("change").GetProperty("upsert").EnumerateArray().Single(r => r.GetProperty("id").GetString() == row)
            .GetProperty("task").GetProperty("revision").GetInt64();
        var query = new { repository = "lib", limit = 1 };
        Assert.Equal("tasks.changed", Reason(await client.Press(row, "record", query, revision - 1)));
        var record = await client.Press(row, "record", query, revision);
        Assert.True(record.GetProperty("history").TryGetProperty("cursor", out _));
        Assert.Equal("tasks.changed", Reason(await client.Press(row, "land", new { command = "ignored" }, version: 1)));
        await Disconnect(client);
    }
}
