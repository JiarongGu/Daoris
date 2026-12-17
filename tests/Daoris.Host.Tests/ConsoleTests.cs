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
        using var output = new StringWriter();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        var lines = output.ToString().TrimEnd().Split('\n');
        var human = string.Join('\n', lines[..^6]);
        Assert.Contains("Enter a role", human);
        Assert.Contains("请输入角色", human);
        Assert.Contains(folder.Text, human);
        Assert.Contains("views.started {session}", human);
        Assert.DoesNotContain("retryable", human);
        var replies = lines[^6..].Select(line => JsonElement.Parse(line).GetProperty("data")).ToArray();
        Assert.All(replies[..3], data => Assert.True(data.TryGetProperty("refusal", out _)));
        Assert.Equal("views.badFolder", Reason(replies[3]));
        Assert.Equal("views.needRole", Reason(replies[4]));
        Assert.Contains("#choice", human);
        Assert.Contains(Rows(replies[5]), r => r.GetProperty("kind").GetString() == "task" &&
            r.GetProperty("text").GetString()!.Contains("views.started {session}"));
        using var held = home.TakeLock(); // EOF completed the drain.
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
        using var output = new StringWriter();
        Assert.Equal(0, await ConsoleSeat.ServeAsync(serve, () => host, input, output, TextWriter.Null, bound.Token));
        var lines = output.ToString().TrimEnd().Split('\n');
        var press = JsonElement.Parse(lines[^1]);
        Assert.False(string.IsNullOrEmpty(press.GetProperty("operationId").GetString()));
        var check = Assert.Single(press.GetProperty("data").GetProperty("inherited").GetProperty("checks").EnumerateArray());
        var human = string.Join('\n', lines[..^1]);
        Assert.Contains(check.GetProperty("name").GetString()!, human);
        Assert.Contains(check.GetProperty("run").GetString()!, human);
        Assert.DoesNotContain("retryable", human);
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
        readonly Queue<JsonElement> events = [];

        public async Task<JsonElement> Ask(object command, string? key = null)
        {
            In.Lines.Writer.TryWrite(JsonSerializer.Serialize(command, Messages.Json));
            while (true)
            {
                var line = await Out.Lines.Reader.ReadAsync(token);
                if (line.TryGetProperty("reply", out _))
                {
                    if (key is not null) Assert.Equal(key, line.GetProperty("operationId").GetString());
                    return line.GetProperty("data");
                }
                events.Enqueue(line);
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
                if (!events.TryDequeue(out var line)) line = await Out.Lines.Reader.ReadAsync(token);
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
    public async Task Console_status_is_available_while_the_first_snapshot_is_still_replaying()
    {
        await StartSession(await Interactive());
        await Written(TurnRan);
        await Quit();
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = Connect();
        await folding.Task.WaitAsync(bound.Token);
        var status = await client.Ask(new { command = "status" });
        Assert.False(status.GetProperty("ready").GetBoolean());
        replay.SetResult();
        var open = await client.Ask(new { command = "open", place = "home" });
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
        var ask = $"ask/{card.GetProperty("seq")}";
        var version = card.GetProperty("version").GetInt64();
        var answer = new { answer = "once" };
        Assert.Equal("views.stale", Reason(await client.Press(ask, "answer", answer, version + 1)));
        Assert.True((await client.Press(ask, "answer", answer, version)).TryGetProperty("sequence", out _));
        await client.Event("change", c => c.GetProperty("change").GetProperty("upsert").EnumerateArray()
            .Any(r => r.TryGetProperty("text", out var text) && text.GetString()!.Contains("ready")));
        Assert.True((await client.Press("home", "load")).TryGetProperty("load", out _));
        failures = 2;
        await client.Press("home", "start", new { role = "builder", folder = "/work/other", text = "restart" });
        await client.Event("status", status => status.TryGetProperty("restart", out _) && !status.GetProperty("ready").GetBoolean());
        var replayed = await client.Event("open", data => data.GetProperty("status").GetProperty("stream").GetInt64() == 2);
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
        var row = "task/" + (await client.Press("home", "open", Draft)).GetProperty("taskId");
        await client.Press(row, "note", new { text = "words" });
        var record = await client.Press(row, "record", new { repository = "lib", limit = 1 });
        Assert.True(record.GetProperty("history").TryGetProperty("cursor", out _));
        Assert.Equal("tasks.changed", Reason(await client.Press(row, "land", new { command = "ignored" }, version: 1)));
        await Disconnect(client);
    }
}
