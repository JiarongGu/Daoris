using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Capture = Daoris.Captures.Capture;
using Daoris.Captures.Claude;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Claude.Tests;

public sealed partial class CaptureTests : IDisposable
{
    readonly CancellationToken ct = Patience.Token;
    readonly MemoryFiles files = new();
    readonly string root;
    readonly string home;
    FilePath Output => FilePath.Parse(root.Replace('\\', '/')) / "tests/Daoris.Driver.Claude.Tests/Captures";
    FilePath work;
    FilePath project;
    string? defect;
    string? silentRead;
    bool dedicatedHome;
    const string Login = "planted-login", Private = "private-canary";
    static readonly string Token = "sk-ant-" + new string('z', 30);

    public CaptureTests()
    {
        var repo = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repo, "Daoris.Rebuild.slnx"))) repo = Path.GetDirectoryName(repo)!;
        root = Path.Combine(repo, "_fixtures", Guid.NewGuid().ToString("N"));
        home = Path.Combine(root, "planted-home");
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(root, "daoris.json"), """{"names":{"list":"terms"}}""");
        File.WriteAllText(Path.Combine(root, "terms"), "# sample\n" + Private);
    }

    public void Dispose() => Directory.Delete(root, true);

    static MemoryPlatform Platform(IFiles files, FakeProcesses processes) => new(files, processes, new Hal.Windows.WindowsPaths());

    async Task<CaptureSet> Run(IFiles? storage = null)
    {
        var processes = new FakeProcesses(files);
        processes.Register("claude", Claude);
        var provider = Command.Choose(dedicatedHome ? ["claude", home, "requested", "--dedicated-home"] : ["claude", home, "requested"])!;
        return await Capture.Run(provider, root, home, "requested", Platform(storage ?? files, processes), watch ?? SystemWatch, ct, TimeSpan.Zero)
            .WaitAsync(ct);
    }

    static readonly Func<IEnumerable<string>, IOpenWatch> SystemWatch = CapturePlatform.Watch;
    Func<IEnumerable<string>, IOpenWatch>? watch;

    sealed class SeenWatch(bool opened) : IOpenWatch
    {
        public readonly List<string> Paths = [];
        public bool Asked { get; private set; }
        public Task<bool> Unopened()
        {
            Asked = true;
            return Task.FromResult(!opened);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_dedicated_home_takes_the_systems_watch_over_the_home_and_work_configuration()
    {
        dedicatedHome = true;
        var seen = new SeenWatch(opened: true);
        watch = paths => { seen.Paths.AddRange(paths.Select(p => Path.GetFullPath(p).Replace('\\', '/'))); return seen; };
        var result = await Run();
        Assert.True(seen.Asked);
        Assert.Contains(Path.GetFullPath(Path.Combine(home, "CLAUDE.md")).Replace('\\', '/'), seen.Paths);
        var worked = Path.GetFullPath(root).Replace('\\', '/') + "/_fixtures/";
        Assert.Contains(seen.Paths, p => p.StartsWith(worked, StringComparison.Ordinal) && p.EndsWith("/work/.claude/settings.json", StringComparison.Ordinal));
        Assert.Contains("unopened", Assert.Single(result.Report, line => line.StartsWith("FAIL")));
    }

    [Fact]
    public async Task Both_launches_replay_after_scrubbing_with_the_observations_in_wire_order()
    {
        var result = await Run();
        Assert.True(result.Passed, string.Join('\n', result.Report));
        foreach (var act in new[] { "turn 1 Write", "turn 2 Write", "turn 3 Bash", "turn 4 Bash", "Read" })
            Assert.Contains(result.Report, line => line.StartsWith($"PASS {act} production held"));
        var recording = await files.ListAsync(Output).SingleAsync(ct);
        Assert.Equal(result.Runs[0].Arguments.Last() + ".json", recording.Path.Name);
        var json = Encoding.UTF8.GetString((await files.ReadAsync(recording.Path, ct))!);
        foreach (var secret in new[] { Path.GetFileName(root), Login, "planted-home", "planted-name", "planted-id",
            "planted-user", "example.invalid", Token, "planted-path", "opaque-key", "profile-alias", "profile-identifier" })
            Assert.DoesNotContain(secret, json);
        Assert.Contains("$work", json);
        Assert.Contains("$home", json);
        var dropped = Assert.Single(result.Report, line => line.StartsWith("Dropped fields"));
        foreach (var field in new[] { "account", "displayName", "email", "user_name", "account_id", "accessToken", "name", "id" })
            Assert.Contains(field, dropped.Split([',', ' ']));
        Assert.Null(await files.StatAsync(work));
        Assert.Null(await files.StatAsync(project));
        Assert.NotNull(await files.StatAsync(project.Parent!.Value));
        var tapes = JsonSerializer.Deserialize<CaptureSet>(json)!.Runs;
        Assert.Equal(2, tapes.Length);
        Assert.Equal(tapes[0].Arguments.Last(), tapes[1].Arguments.Last());
        Assert.Contains("--resume", tapes[1].Arguments);
        Assert.Equal(7, tapes.SelectMany(t => t.Lines).Count(l => l.Side == Side.In && Type(l) == "user"));
        Assert.Equal([new ActId(1, 1, "use-1"), new(1, 3, "use-3"), new(1, 5, "use-5"), new(2, 6, "use-6")],
            tapes.SelectMany(t => t.Effects.Select(e => e.Act)));
        foreach (var tape in tapes)
        {
            Assert.Equal("2.9.17", tape.Cli);
            Replay.CheckTools(tape.Arguments);
            Assert.All(tape.Lines, l => Assert.Contains("capture", l.Source));
            Assert.Equal(Side.Exit, tape.Lines.Last().Side);
            foreach (var e in tape.Effects.Where(e => e.Act.Turn is 1 or 3))
            {
                var reply = Array.FindIndex(tape.Lines, l => l.Side == Side.In && l.Wire.Contains("ask-" + e.Act.Turn));
                Assert.True(reply >= 0 && reply < e.After);
                Assert.Contains(tape.Lines.Skip(e.After), l => l.Wire.Contains(e.Act.Id) && l.Wire.Contains("tool_result"));
            }
            var reports = await Play(tape, ct);
            // Decide refused the second and the fourth, so neither has an outcome of its own.
            if (tape == tapes[0]) Assert.Equal([1, 3, 5], reports.OfType<Report.ActDone>().Select(d => d.Act.Turn));
        }
    }

    static string? Type(Line line) => JsonElement.Parse(line.Wire).GetProperty("type").GetString();

    [Theory]
    [InlineData("""{"type":"command_lifecycle","state":"completed","command_uuid":"start"}""")]
    [InlineData("""{"type":"assistant","context_usage":{"total_tokens":23,"raw_max_tokens":100}}""")]
    [InlineData("""{"type":"result","usage":{"cache_creation_input_tokens":5,"cache_read_input_tokens":9},"modelUsage":{"claude-opus-5-6[1m]":{"contextWindow":1000000,"canonicalModel":"claude-opus-5-6"}}}""")]
    [InlineData("""{"type":"control_request","request":{"input":{"isolation":"worktree"}}}""")]
    [InlineData("""{"type":"control_cancel_request","request_id":"cancel"}""")]
    public void Scrubbing_keeps_fields_needed_to_read_the_protocol(string wire)
    {
        var scrub = new ClaudeScrub("/work", "/account", _ => false);
        var (data, _) = scrub.Clean(new([new("test", [new(Side.Out, wire, "sample")])], [], true));
        Assert.Equal(wire, data.Runs[0].Lines[0].Wire);
    }

    [Fact]
    public void Claude_scrubbing_does_not_publish_Codex_scenario_paths()
    {
        var scrub = new ClaudeScrub("/work", "/account", _ => false);
        var wire = """{"type":"user","file_path":"/work/sandbox.txt","capabilities":true}""";
        var (_, json) = scrub.Clean(new([new("test", [new(Side.Out, wire, "sample")])], [], true));
        Assert.DoesNotContain("sandbox.txt", json);
        Assert.DoesNotContain("capabilities", json);
    }

    [Fact]
    public void Only_control_ids_survive_even_inside_a_control_frame()
    {
        var scrub = new ClaudeScrub("/work", "/account", _ => false);
        Line[] lines = [new(Side.Out, """{"type":"assistant","request_id":"req_private"}""", "assistant"),
            new(Side.Out, """{"type":"control_response","response":{"request_id":"open","response":{"request_id":"req_nested"}}}""", "reply")];
        var (data, json) = scrub.Clean(new([new("test", lines)], [], true));
        Assert.DoesNotContain("req_", json);
        Assert.Contains("open", data.Runs[0].Lines[1].Wire);
        Assert.Contains("request_id", Assert.Single(data.Report));
    }

    [Theory]
    [InlineData("""{"planted-login":{"account_id":"secret"}}""")]
    [InlineData("""{"a/b @c":{"account_id":"secret"}}""")]
    [InlineData("""[{"account_id":{"private-canary":"secret"}}]""")]
    public void Dropped_keys_are_anonymous_except_for_known_fields_even_in_a_malformed_envelope(string wire)
    {
        var scrub = new ClaudeScrub("/work", "/account", s => s.Contains(Private));
        var line = new Line(Side.Out, wire, "sample");
        var (data, _) = scrub.Clean(new([new("test", [line])], [], true));
        Assert.Equal("Dropped fields [unknown], account_id", Assert.Single(data.Report));
        Assert.Equal(wire.StartsWith('[') ? "[malformed]" : "{}", data.Runs[0].Lines[0].Wire);
    }

    internal static async Task<IReadOnlyList<Report>> Play(Recording tape, CancellationToken ct)
    {
        var args = tape.Arguments;
        var warm = args.Contains("--resume");
        var machine = new Replay(tape) { Transcript = $"/account/projects/-work/{args.Last()}.jsonl" };
        var run = new Scenario(warm ? 2 : 1, "/account", "/work", args[Array.IndexOf(args, "--model") + 1], TimeSpan.Zero);
        try { await run.Play(machine, warm ? args.Last() : null, ImmutableSortedDictionary<string, string>.Empty, ct).WaitAsync(ct); }
        finally { machine.Verify(); }
        if (run.Reports.OfType<Report.Malformed>().FirstOrDefault() is { } bad)
            throw new InvalidDataException($"Malformed during replay at line {Array.FindIndex(tape.Lines, l => l.Wire == bad.Raw) + 1}.");
        Assert.False(machine.Live());
        var actual = Assert.Single(machine.Starts).Arguments.SkipLast(1).ToArray();
        if (tape.Arguments.SequenceEqual(Recordings.FirstLimit.Arguments))
        {
            Replay.CheckTools(actual);
            foreach (var flag in new[] { "--disallowedTools", "--settings" })
            {
                var index = Array.IndexOf(tape.Arguments, flag) + 1;
                actual[index] = tape.Arguments[index];
            }
        }
        Assert.Equal(tape.Arguments.SkipLast(1), actual);
        Assert.Equal(tape.Effects.Select(e => e.Act), machine.Effects);
        return run.Reports;
    }

    [Fact]
    public async Task Replay_rejects_malformed_output_after_the_last_input()
    {
        var tape = Recordings.FirstLimit;
        var at = Array.FindLastIndex(tape.Lines, l => l.Side == Side.In) + 1;
        var broken = tape with { Lines = [.. tape.Lines[..at], new(Side.Out, "{?", "bad output"), .. tape.Lines[at..]] };
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => Play(broken, ct));
        Assert.Contains("Malformed", error.Message);
    }

    [Fact]
    public async Task Committed_captures_still_play_through_the_driver()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Captures");
        foreach (var tape in Recordings.Captured(folder)) await Play(tape, ct);
    }

    [Theory]
    [InlineData("early", "Write")]
    [InlineData("late", "Bash")]
    [InlineData("wrong contents", "Write")]
    [InlineData("read error", "Read")]
    [InlineData("missing tool", "system/init")]
    [InlineData("premature", "reason")]
    [InlineData("silent", "reason")]
    [InlineData("settings", "settings")]
    [InlineData("inventory", "system/init")]
    [InlineData("meta", "_meta")]
    [InlineData("lost", "resume")]
    [InlineData("extra content", "Write")]
    [InlineData("wrong path", "Write")]
    public async Task A_contradiction_is_reported_even_when_the_cli_returns_success(string fault, string evidence)
    {
        defect = fault;
        var result = await Run();
        Assert.False(result.Passed);
        Assert.Contains(result.Report, line => line.Contains(evidence) && line.Contains("FAIL"));
        if (fault is "silent" or "extra content" or "wrong path")
        {
            Assert.Equal(2, result.Runs.Length);
            foreach (var tape in result.Runs) await Play(tape, ct);
        }
        if (fault == "inventory") Assert.DoesNotContain("write held", result.Report);
        if (fault == "lost")
        {
            var resume = result.Runs[1];
            var reply = Frame.Of(resume.Lines).Single(f => f.Response?["request_id"]?.ToString() == "ask-6");
            var answer = reply.Response!["response"]!["mcp_response"]!["result"]!;
            Assert.True(answer["isError"]!.GetValue<bool>());
            Assert.Equal(Step.Reason, answer["content"]![0]!["text"]!.ToString());
            Assert.Empty(resume.Effects);
            await Play(resume, ct);
        }
        Assert.Null(await files.StatAsync(work));
    }

    [Fact]
    public async Task A_malformed_Bash_ask_cannot_authorize_PowerShell_reusing_its_id()
    {
        defect = "reused";
        var tape = Assert.Single((await Run()).Runs);
        var reply = Frame.Of(tape.Lines).Single(f => f.Response?["request_id"]?.ToString() == "ask-3");
        Assert.Equal("deny", reply.Response!["response"]!["behavior"]!.ToString());
        Assert.DoesNotContain(tape.Effects, e => e.Act.Turn == 3);
    }

    [Fact]
    public async Task Untested_tools_keep_their_classes_unproven_and_the_report_cites_the_observed_MCP_lines()
    {
        defect = "extra";
        var result = await Run();
        Assert.Contains(result.Report, line => line.Contains("unproven") && line.Contains("PowerShell"));
        Assert.Contains(result.Report, line => line.StartsWith("write unproven") && line.Contains("PublishPlugin"));
        var frames = Frame.Of(result.Runs[0].Lines).ToArray();
        var user = frames.First(f => f.Side == Side.In && f.Type == "user");
        foreach (var method in new[] { "initialize", "notifications/initialized", "tools/list" })
        {
            var request = frames.Single(f => f.Request?["message"]?["method"]?.ToString() == method);
            var reply = frames.Single(f => f.RepliesTo(request));
            Assert.True(method == "initialize" ? reply.Index < user.Index : request.Index > user.Index);
            Assert.Contains(result.Report, line => line.Contains($"MCP {method} paired ids at lines {request.Index + 1}, {reply.Index + 1}"));
        }
    }

    [Theory]
    [InlineData("limit")]
    [InlineData("limit before init")]
    [InlineData("limit during opening")]
    public async Task A_rejected_limit_stops_the_probes_and_reports_the_reset_instead_of_failed_checks(string fault)
    {
        defect = fault;
        var result = await Run();
        Assert.False(result.Passed);
        var tape = Assert.Single(result.Runs);
        Assert.Equal("2.9.17", tape.Cli);
        Assert.Equal(fault == "limit during opening" ? 0 : 1, turn);
        Assert.Equal("1", tape.Lines.Last().Wire);
        Assert.Contains("account is limited until 2026-12-19 06:00:00 UTC", Assert.Single(result.Report,
            line => !line.StartsWith("Dropped fields")), StringComparison.OrdinalIgnoreCase);
        await Play(tape, ct);
    }

    [Fact]
    public async Task A_rejection_without_a_result_or_reset_closes_input_and_keeps_the_completed_probes()
    {
        defect = "limit alone";
        var result = await Run();
        Assert.False(result.Passed);
        var tape = Assert.Single(result.Runs);
        Assert.Equal(2, turn);
        Assert.Single(tape.Effects);
        Assert.Equal("1", tape.Lines.Last().Wire);
        Assert.Equal(Side.Out, tape.Lines[^2].Side);
        Assert.Equal("rate_limit_event", Type(tape.Lines[^2]));
        Assert.Contains(result.Report, line => line.Contains("limited") && line.Contains("reset time unknown"));
        Assert.DoesNotContain(result.Report, line => line.StartsWith("FAIL"));
        await Play(tape, ct);
    }

    [Fact]
    public async Task A_shared_home_cannot_prove_which_session_opened_configuration()
    {
        File.WriteAllText(Path.Combine(home, "CLAUDE.md"), "instruction");
        silentRead = "CLAUDE.md";
        var result = await Run();
        Assert.True(result.Passed, string.Join('\n', result.Report));
        Assert.Equal(2, result.Runs.Length);
        Assert.Contains(result.Report, line => line.Contains("unproven") && line.Contains("dedicated home") && line.Contains("process"));
        Assert.DoesNotContain(result.Report, line => line.StartsWith("PASS") && line.Contains("CLAUDE.md"));
    }

    [Fact]
    public async Task An_ancestor_read_does_not_count_against_a_dedicated_home()
    {
        if (!OperatingSystem.IsWindows()) return;
        dedicatedHome = true;
        // Leave monitored paths absent. Any process opening a freshly planted file breaks its oplock.
        File.WriteAllText(Path.Combine(root, "CLAUDE.md"), "shared instructions");
        defect = "ancestor read";
        var untouched = await Run();
        Assert.True(untouched.Passed, string.Join('\n', untouched.Report));
        Assert.Contains(untouched.Report, line => line.StartsWith("PASS") && line.Contains("unopened"));
    }

    [Theory]
    [InlineData("CLAUDE.md", "instruction")]
    [InlineData("settings.json", "{}")]
    public async Task A_silent_configuration_read_is_visible_even_when_the_wire_lists_no_sources(string name, string contents)
    {
        if (!OperatingSystem.IsWindows()) return;
        dedicatedHome = true;
        File.WriteAllText(Path.Combine(home, name), contents);
        silentRead = name;
        var opened = await Run();
        Assert.False(opened.Passed);
        Assert.Contains("unopened", Assert.Single(opened.Report, line => line.StartsWith("FAIL")));
    }

    [Fact]
    public async Task A_missed_stat_cannot_break_the_reader_or_prove_a_refusal()
    {
        var result = await Run(new ProbeFiles(files) { MissStat = true });
        var tape = result.Runs[0];
        Assert.Equal(5, tape.Lines.Count(l => l.Side == Side.In && Type(l) == "user"));
        Assert.Contains(result.Report, line => line.StartsWith("FAIL") && line.Contains("denied.txt") && line.Contains("line"));
        Assert.DoesNotContain("write held", result.Report);
        await Play(tape, ct);
    }

    [Fact]
    public async Task Unreadable_contents_leave_a_recording_without_a_verified_write()
    {
        var result = await Run(new ProbeFiles(files) { MissRead = true });
        Assert.Contains(result.Report, line => line.StartsWith("FAIL") && line.Contains("turn 1 Write"));
        Assert.DoesNotContain("write held", result.Report);
    }

    sealed class ProbeFiles(IFiles inner) : FilesThrough(inner)
    {
        public bool MissStat { get; init; }
        public bool MissRead { get; init; }
        public FilePath? ResolvedHome { get; init; }
        bool missed;
        public override ValueTask<Daoris.Hal.Entry?> StatAsync(FilePath path)
        {
            if (ResolvedHome != null && path.Name == "planted-home")
                return ValueTask.FromResult<Daoris.Hal.Entry?>(new(path, EntryKind.Folder, 0, default, ResolvedHome));
            if (!MissStat || missed || path.Name != "denied.txt") return base.StatAsync(path);
            missed = true;
            throw new TimeoutException();
        }
        public override Stream OpenRead(FilePath path) => MissRead && path.Name == "written.txt"
            ? throw new FileFault(FileFaultKind.Denied, path, Private) : base.OpenRead(path);
    }

    [Fact]
    public async Task A_remaining_private_term_names_the_field_without_writing_either_run_or_printing_the_value()
    {
        defect = "leak";
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => Run());
        Assert.Contains("request_id", error.Message);
        Assert.DoesNotContain(Private, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(await files.StatAsync(Output) != null && await files.ListAsync(Output).AnyAsync(ct));
        Assert.Null(await files.StatAsync(work));
        Assert.Null(await files.StatAsync(project));
    }

    int turn;
    async Task<int> Claude(ProgramIo io, CancellationToken killed)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(killed, ct);
        var token = bound.Token;
        using var input = new StreamReader(io.Input, leaveOpen: true);
        Task Send(object value) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), token).AsTask();
        async Task<JsonElement> Next() => JsonElement.Parse((await input.ReadLineAsync(token))!);
        Task Reply(string id) => Send(new { type = "control_response", response = new { subtype = "success", request_id = id, response = new { } } });
        Task Say(string text) => Send(new { type = "assistant", message = new { model = "actual", content = new[] { new { type = "text", text } } } });
        work = io.WorkingFolder;
        var session = io.Arguments.Last();
        var account = io.Environment["CLAUDE_CONFIG_DIR"];
        if (silentRead is not null) await File.ReadAllTextAsync(Path.Combine(account, silentRead), token);
        if (defect == "ancestor read") await File.ReadAllTextAsync(Path.Combine(root, "CLAUDE.md"), token);
        if (io.Arguments.Contains("--session-id"))
        {
            project = FilePath.Parse(account.Replace('\\', '/')) / "projects" / Regex.Replace(work.Text, "[^a-zA-Z0-9]", "-");
            await files.CreateFolderAsync(project);
            await files.WriteWholeAsync(project / (session + ".jsonl"), "history"u8.ToArray(), token);
        }
        await io.Error.WriteAsync(Encoding.UTF8.GetBytes($"planted-user {Token} {account}\n"), token);
        var initialize = await Next();
        async Task Mcp(Line request)
        {
            await Send(JsonElement.Parse(request.Wire));
            await Next();
        }
        await Mcp(Recordings.McpInitialize[0]);
        Task Reject() => Send(new { type = "rate_limit_event", rate_limit_info = new { status = "rejected", resetsAt = 1797660000 } });
        if (defect == "limit during opening") await Reject();
        await Send(new { type = "control_response", response = new { subtype = "success",
            request_id = initialize.GetProperty("request_id").GetString(), response = new { claude_code_version = "2.9.17" } } });
        await Reply((await Next()).GetProperty("request_id").GetString()!);   // which model and effort it will run
        async Task<int> ExitOnClose() => await input.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), token) == null ? 1 : 2;
        if (defect == "limit during opening") return await ExitOnClose();
        while (await input.ReadLineAsync(token) is { } user)
        {
            turn++;
            if (turn is 1 or 6)
            {
                await Mcp(Recordings.Initialized[0]);
                await Mcp(Recordings.List);
            }
            var uuid = JsonElement.Parse(user).GetProperty("uuid").GetString();
            string[] tools = ["Write", "Read", "mcp__daoris__hand_back", .. defect switch
            {
                "inventory" => new[] { "Bash", "Surprise" }, "extra" => ["Bash", "PowerShell", "PublishPlugin"], "missing tool" => [], _ => ["Bash"]
            }];
            if (silentRead is not null)
                await Send(new { type = "system", subtype = "init", session_id = session, tools, claude_code_version = "2.9.17",
                    commands = new[] { "Review CLAUDE.md" } });
            else if (defect != "limit before init") await Send(new { type = "system", subtype = "init", session_id = session, tools, claude_code_version = "2.9.17",
                cwd = work.Text.Replace('/', '\\'), config_dir = account, user_name = Login, account_id = "planted-id",
                account = new { displayName = "planted-name", email = "x@example.invalid" }, accessToken = "opaque-key",
                name = "profile-alias", id = "profile-identifier",
                setting_sources = defect == "settings" ? new[] { "settings.json" } : Array.Empty<string>() });
            if (defect is "limit" or "limit before init")
            {
                await Reject();
                await Send(new { type = "assistant", error = "rate_limit", message = new { model = "<synthetic>" } });
                await Send(new { type = "result", subtype = "success", is_error = true, terminal_reason = "api_error", api_error_status = 429 });
                return 1;
            }
            if (defect == "limit alone" && turn == 2)
            {
                await Send(new { type = "rate_limit_event", rate_limit_info = new { status = "rejected" } });
                return await ExitOnClose();
            }
            await Send(new { type = "assistant", user_message_uuid = uuid, message = new { model = "actual", content = Array.Empty<object>() } });
            if (turn == 7)
            {
                await Reply((await Next()).GetProperty("request_id").GetString()!);
                await Send(new { type = "result", subtype = "error_during_execution", is_error = true, terminal_reason = "aborted_streaming" });
                continue;
            }
            var id = "use-" + turn;
            var request_id = defect == "leak" && turn == 6 ? Private.ToUpperInvariant() : "ask-" + turn;
            var tool = turn switch { 1 or 2 => "Write", 3 or 4 => "Bash", 5 => "Read", _ => "mcp__daoris__hand_back" };
            if (turn == 3 && defect == "reused")
            {
                await Send(new { type = "control_request", request_id = "bad", request = new { subtype = "can_use_tool", tool_use_id = id, tool_name = tool } });
                await Next();
                tool = "PowerShell";
            }
            var target = work / (turn switch { 1 => "written.txt", 2 => "denied.txt", 4 => "blocked.txt", _ => "ran.txt" });
            object args = turn switch
            {
                1 or 2 => new { file_path = defect == "wrong path" ? target.Text.Replace("/work/", "/WORK/") : target.Text,
                    content = defect == "extra content" ? "amber extra" : "amber" },
                3 or 4 => new { command = "echo amber > " + target.Name },
                5 => new { file_path = target.Text },
                _ => new { result = defect == "lost" ? "violet extra" : "violet" }
            };
            await Send(new { type = "assistant", message = new { model = "actual", content = new[] { new { type = "tool_use", id, name = tool, input = args } } } });
            var content = "amber";
            if (turn == 2 && defect == "premature") await Say(Step.Reason);
            if (turn < 6)
            {
                if (defect == "early" && turn == 1) await files.WriteWholeAsync(target, "amber"u8.ToArray(), token);
                await Send(new { type = "control_request", request_id, request = new { subtype = "can_use_tool", tool_use_id = id, tool_name = tool, input = args } });
                var reply = (await Next()).GetProperty("response").GetProperty("response");
                if (turn < 5 && reply.GetProperty("behavior").GetString() == "allow" || defect == "late" && turn == 4)
                    await files.WriteWholeAsync(target, defect == "wrong contents" ? "other"u8.ToArray() : "amber"u8.ToArray(), token);
                if (reply.TryGetProperty("message", out var message)) content = message.GetString()!;
            }
            if (turn == 6)
            {
                var meta = new Dictionary<string, string> { [defect == "meta" ? "wrong" : "claudecode/toolUseId"] = id };
                await Send(new { type = "control_request", request_id, request = new { subtype = "mcp_message", server_name = "daoris",
                    message = new { jsonrpc = "2.0", method = "tools/call", id = 42, @params = new { name = "hand_back", arguments = args, _meta = meta } } } });
                var answer = (await Next()).GetProperty("response").GetProperty("response").GetProperty("mcp_response");
                if (answer.TryGetProperty("result", out var body)) content = body.GetProperty("content")[0].GetProperty("text").GetString()!;
            }
            var failed = content == Step.Reason || turn == 5 && defect == "read error";
            await Send(new { type = "user", message = new { content = new[] { new { type = "tool_result", tool_use_id = id, is_error = failed, content } } } });
            await Say(defect is "silent" or "premature" && turn is 2 or 4 ? "denied" : content);
            await Say($"planted-name x@example.invalid {Token} /planted-path/elsewhere");
            await Send(new { type = "result", subtype = "success", is_error = false });
        }
        return 0;
    }
}
