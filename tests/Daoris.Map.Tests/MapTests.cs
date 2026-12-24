using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Kernel.Tests;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Map.Tests;

public sealed class MapTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly CancellationToken ct = Patience.Token;
    sealed class Record : CommitStore
    {
        sealed class Busy() : Exception("record busy");
        public Func<Message, bool>? Block;
        public override bool IsTransient(Exception failure) => failure is Busy || base.IsTransient(failure);
        public override void Commit(Changes changes)
        {
            if (changes.Messages.Any(m => Block?.Invoke(m.Message) == true)) throw new Busy();
            base.Commit(changes);
        }
    }
    readonly Record record = new();
    readonly Services services = new(HalService.Member, ConfigurationService.Member, RuntimeService.Member,
        MapService.Member, WindowAsks.Member);
    Microkernel bus = null!;
    Handle window = null!, map = null!, runtime = null!;
    Task[] running = [];
    Task serving = Task.CompletedTask;
    // Each look at a repository's main line, by name, in order.
    readonly System.Collections.Concurrent.ConcurrentQueue<string> tips = new();
    const string App = """{"dependencies":{"KIT":"1","other":"*","missing":"*"}}""";
    const string Kit = """{"name":"kit"}""";
    const string Declared = """{"consumes":[{"kind":"asset","key":"tiles"}]}""";
    const string Tiles = """{"map":{"kinds":["asset"]},"provides":[{"kind":"asset","key":"tiles"}]}""";
    const string Home = "/agent-home";

    async Task Put(string path, byte[] bytes)
    {
        var file = FilePath.Parse(path);
        await files.CreateFolderAsync(file.Parent!.Value);
        await files.WriteWholeAsync(file, bytes, ct);
    }

    // The stand-in serves Git's output by id. Only the ref lives in the watched folder.
    async Task<string> Commit(string name, params (string Path, string Text)[] entries)
    {
        async Task<string> Save(string text)
        {
            var data = Encoding.UTF8.GetBytes(text);
            var id = Convert.ToHexStringLower(SHA1.HashData(data));
            await Put($"/work/{name}/objects/{id}", data);
            return id;
        }
        var tree = new StringBuilder();
        foreach (var (path, text) in entries) tree.Append($"100644 blob {await Save(text)}\t{path}\0");
        var commit = await Save(tree.ToString());
        await Put($"/work/{name}/.git/refs/heads/release", Encoding.UTF8.GetBytes(commit + "\n"));
        return commit;
    }

    async Task<int> Git(ProgramIo io, CancellationToken killed)
    {
        var args = io.Arguments.ToArray();
        while (args[0] == "-c") args = args[2..];
        if (args[0] == "show-ref") tips.Enqueue(io.WorkingFolder.Name);
        if (args[0] == "cat-file")
        {
            using var input = new StreamReader(io.Input);
            foreach (var id in (await input.ReadToEndAsync(killed)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var blob = await files.ReadAsync(FilePath.Parse($"{io.WorkingFolder.Text}/objects/{id}"), killed);
                await io.Output.WriteAsync(Encoding.ASCII.GetBytes(blob is null ? $"{id} missing\n" : $"{id} blob {blob.Length}\n"), killed);
                if (args[^1] == "--batch" && blob is not null) await io.Output.WriteAsync((byte[])[.. blob, (byte)'\n'], killed);
            }
            return 0;
        }
        var path = args switch
        {
            ["show-ref", .., "refs/heads/release"] => $"{io.WorkingFolder.Text}/.git/refs/heads/release",
            ["ls-tree", .., var id] => $"{io.WorkingFolder.Text}/objects/{id}",
            _ => throw new InvalidOperationException(string.Join(" ", args)),
        };
        if (await files.ReadAsync(FilePath.Parse(path), killed) is not { } data) return 1;
        await io.Output.WriteAsync(data, killed);
        return 0;
    }

    public async Task InitializeAsync()
    {
        foreach (var name in new[] { "app", "lib", "one", "two", "away", "lost" })
        {
            var workspace = name == "away" ? "other" : "garden";
            await Put($"{Home}/settings/repositories/{name}.json", JsonSerializer.SerializeToUtf8Bytes(
                new { version = 1, repositoryFolder = "/work/" + name, mainLine = "release", workspace }));
            await Put($"/work/{name}/daoris.json", "{}"u8.ToArray());
            await files.CreateFolderAsync(FilePath.Parse($"/work/{name}/.git"));
        }
        await Put($"{Home}/settings/machine.json", """
            {"version":1,"defaults":{"harness":"restricted","cast":{"provider":"fake"}},"doors":{
             "read_dependencies":{"is":"tool","kind":"act.read_dependencies@1"},
             "refresh_dependencies":{"is":"tool","kind":"act.refresh_dependencies@1"}},
             "roles":{"reader":{"doors":{"read_dependencies":"allow","refresh_dependencies":"allow"}},"guest":{"doors":{"read_dependencies":false}}}}
            """u8.ToArray());
        await Commit("lib", ("package.json", Kit), ("daoris.json", Tiles));
        await Commit("away", ("package.json", Kit));
        foreach (var name in new[] { "one", "two" }) await Commit(name, ("package.json", """{"name":"other"}"""));
        await Commit("app", ("package.json", App), ("daoris.json", Declared), ("vendor/package.json", Kit),
            ("bad/package.json", "{"), ("doc.txt", "raw"), ("compose.yml", "services:\n  web:\n    image: $IMAGE"));
        bus = Microkernel.Open(record, clock, services.Charter, FakeClock.Retry, FakeClock.Lease);
        var members = services.Attach(bus);
        window = members["window"];
        map = members["map"];
        runtime = members["runtime"];
        var programs = new FakeProcesses(files);
        programs.Register("git", Git);
        var hal = await HalService.OpenAsync(members["hal"], files, programs, null, 2, FakeClock.Lease, clock, ct);
        running = [hal.RunAsync()];
        var config = await ConfigurationService.OpenAsync(members["config"], services, Home, FakeClock.Lease, clock,
            StringComparer.Ordinal, StringComparer.Ordinal, path => path, ct);
        running = [.. running, config.RunAsync()];
        await window.DeclareAndJoinAsync("scans", [MapProtocol.Scanned], fromStart: false, ct);
        await Start();
    }

    int Scans() => record.Broadcasts(0, long.MaxValue).Count(row => row.Kind == MapProtocol.Scanned);

    Task Open(string session, string? repository = null) => runtime.SendAdmittedAsync(new SessionFact.Opened(session, 1, "builder",
        repository is null ? new() : new("garden", repository), null, 1).ToMessage());
    Task Close(string session) => runtime.SendAdmittedAsync(new SessionFact.Closed(session, "done").ToMessage());

    async Task Restart()
    {
        await map.DisposeAsync();
        await serving.WaitAsync(ct);
        map = bus.Attach(map.Consumer);
        await Start();
    }

    async Task Start() => serving = (await MapService.OpenAsync(map, FakeClock.Lease, clock, ct)).RunAsync();

    public async Task DisposeAsync()
    {
        await map.DisposeAsync();
        await serving.WaitAsync(ct);
        await bus.DisposeAsync().AsTask().WaitAsync(ct);
        await Task.WhenAll(running).WaitAsync(ct);
        record.Dispose();
    }

    Task<Answer> Call(string name, object body, Handle? from = null, string? key = null) =>
        (from ?? window).CallAsync(new(Act(name), "caller")
        {
            Request = true, Deadline = clock.Now + FakeClock.Lease, Body = JsonSerializer.Serialize(body), Key = key,
        }, cancel: ct).WaitAsync(ct);

    async Task<JsonElement> Ask(string name, object body, string? key = null)
    {
        var reply = (await Call(name, body, key: key)).Reply!.Message;
        Assert.True(reply.Kind == Done, reply.Text);
        return JsonElement.Parse(reply.Text!);
    }

    Task<JsonElement> Report(string repository = "app") => Ask("read_dependencies", new { repository });
    Task<JsonElement> Refresh(string repository = "app") => Ask("refresh_dependencies", new { repository });
    static JsonElement[] List(JsonElement result, string name) => [.. result.GetProperty(name).EnumerateArray()];
    static object Correction(string action, string reason = "keep {raw}") =>
        new { repository = "app", provider = "lib", kind = "package", key = "npm/kit", action, reason };

    [Fact]
    public async Task One_workspace_matches_each_surface_once_and_shows_every_gap_in_coverage()
    {
        await Refresh();
        var report = await Report();
        var uses = List(report, "uses");
        Assert.Equal(["declared", "resolved"], uses.Select(e => e.GetProperty("rung").GetString()).Order());
        Assert.Equal(2, List(await Report("lib"), "usedBy").Length);
        Assert.Equal("npm/missing", Assert.Single(List(report, "unmatched")).GetProperty("surface").GetProperty("key").GetString());
        Assert.Equal(["one", "two"], List(Assert.Single(List(report, "ambiguous")), "candidates").Select(c => c.GetString()));
        var coverage = report.GetProperty("coverage");
        Assert.Equal(1, coverage.GetProperty("excluded").GetInt32());
        Assert.Equal(1, coverage.GetProperty("unread").GetProperty(".txt").GetInt32());
        Assert.Equal(1, coverage.GetProperty("readers").GetProperty("npm").GetInt32());
        Assert.Equal(0, coverage.GetProperty("readers").GetProperty("dotnet").GetInt32());
        Assert.Equal("bad/package.json", Assert.Single(List(coverage, "unreadable")).GetProperty("path").GetString());
        Assert.Single(List(coverage, "notes"));
        Assert.Contains("release", (await Report("lost")).GetProperty("coverage").GetProperty("failure").GetString());
        Assert.Contains(record.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
        var brief = await Ask("read_dependencies", new { repository = "app", brief = "Change tiles." });
        Assert.Equal(["app", "lib"], List(brief, "affected").Select(x => x.GetString()));
        Assert.Equal("tiles", Assert.Single(List(brief, "surfaces")).GetProperty("key").GetString());
        var other = await Ask("read_dependencies", new { repository = "app", brief = "Change npm/kit.client and atlas.tiles." });
        Assert.Empty(List(other, "surfaces"));
    }

    [Fact]
    public async Task An_unchanged_commit_needs_only_the_tip_and_reports_need_no_files()
    {
        await window.ReadAsync().WaitAsync(ct);
        Assert.Equal(["app", "away", "lib", "lost", "one", "two"], tips.Order()); // one startup batch after subscribing
        tips.Clear();
        var reads = new System.Collections.Concurrent.ConcurrentQueue<string>();
        files.ReadFile += path =>
        {
            if (path.Text.StartsWith("/work/lib/")) reads.Enqueue(path.Text);
        };
        await Refresh("lib");
        Assert.Equal(["lib"], tips); // a neighbour that never could be read wakes nobody
        Assert.DoesNotContain(reads, path => path.Contains("/objects/"));
        reads.Clear();
        await Report("lib");
        Assert.Empty(reads);
    }

    [Fact]
    public async Task A_close_looks_only_where_the_session_worked_and_rewrites_no_unchanged_evidence()
    {
        await Refresh("away");
        // A refresh asked for follows whatever a close began, and always records what it read.
        async Task<string[]> After(params string[] sessions)
        {
            tips.Clear();
            var before = Scans();
            foreach (var session in sessions) await Close(session);
            clock.Now = clock.Now.AddSeconds(1);
            Assert.Equal(clock.Now, (await Refresh("away")).GetProperty("at").GetDateTimeOffset());
            Assert.Equal(before + 1, Scans());
            return [.. tips.Distinct().Order()];
        }
        await Open("chat");
        await Open("elsewhere", "unregistered");
        Assert.Equal(["away"], await After("chat", "elsewhere"));
        foreach (var (session, repository) in new[] { ("s1", "app"), ("s2", "app"), ("s3", "lib") }) await Open(session, repository);
        Assert.Equal(["app", "away", "lib"], await After("s1", "s2", "s3"));
        Assert.Equal(["away"], await After("s1"));
    }

    [Fact]
    public async Task A_restart_checks_every_line_once_records_only_what_moved_and_remembers_who_works_where()
    {
        await Refresh();
        await Open("before", "app");
        await Restart();
        await Refresh("away");
        tips.Clear();
        var scans = Scans();
        await Close("before");
        await Refresh("away");
        Assert.Equal(["app", "away"], tips.Distinct().Order());
        Assert.Equal(scans, Scans());

        await map.DisposeAsync();
        await serving.WaitAsync(ct);
        var tip = await Commit("lib", ("package.json", Kit), ("daoris.json", Tiles), ("moved.txt", "offline"));
        scans = Scans();
        await Restart();
        Assert.Equal(tip, (await Refresh("lib")).GetProperty("commit").GetString());
        var written = record.Broadcasts(0, long.MaxValue).Where(row => row.Kind == MapProtocol.Scanned).Skip(scans)
            .SelectMany(row => JsonElement.Parse(record.Get(row.Seq)!.Message.Body).EnumerateArray())
            .Select(s => s.GetProperty("repository").GetProperty("name").GetString());
        Assert.Equal(["lib"], written.Distinct());
    }

    [Fact]
    public async Task Refresh_reuses_unchanged_blobs_and_propagates_kind_removal_and_deletions()
    {
        await Refresh();
        var edge = List(await Report(), "uses").Single(e => e.GetProperty("rung").GetString() == "resolved");
        var blob = Assert.Single(List(edge, "provided")).GetProperty("blob").GetString()!;
        var commit = await Commit("lib", ("package.json", Kit));
        var reads = new List<string>();
        files.ReadFile += path => { lock (reads) reads.Add(path.Text); };
        await Refresh("lib");
        var report = await Report();
        var kept = Assert.Single(List(report, "uses"));
        Assert.Equal(commit, Assert.Single(List(kept, "provided")).GetProperty("commit").GetString());
        Assert.Contains(List(report.GetProperty("coverage"), "unreadable"), f => f.GetProperty("path").GetString() == "daoris.json");
        lock (reads) Assert.DoesNotContain(reads, p => p.EndsWith(blob));
        await Commit("app", ("daoris.json", """{"map":{"kinds":42,"exclude":["nested"]}}"""), ("nested/package.json", Kit));
        await Refresh();
        Assert.Empty(List(await Report(), "uses"));
        Assert.Equal(1, (await Report()).GetProperty("coverage").GetProperty("excluded").GetInt32());
    }

    [Fact]
    public async Task A_main_line_move_refreshes_without_queries_or_a_session_and_failure_marks_kept_evidence_stale()
    {
        await Refresh();
        var tip = await Commit("app", ("package.json", App));
        while (!(await window.ReadAsync().WaitAsync(ct))!.Message.Message.Body.Contains(tip)) { }
        Assert.Equal(tip, (await Report()).GetProperty("coverage").GetProperty("commit").GetString());
        await files.DeleteAsync(FilePath.Parse("/work/app/.git/refs/heads/release"));
        Assert.Equal(Refused, (await Call("refresh_dependencies", new { repository = "app" })).Reply!.Message.Kind);
        var report = await Report();
        Assert.True(Assert.Single(List(Assert.Single(List(report, "uses")), "consumed")).GetProperty("stale").GetBoolean());
    }

    [Fact]
    public async Task A_busy_read_retries_off_the_reader_and_a_withdrawal_releases_the_next_batch()
    {
        await Refresh();
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var faults = 0;
        record.Block = message =>
        {
            if (message.Kind != HalProtocol.Stat || message.Subject != "/work/app/.git" || Interlocked.Increment(ref faults) > 2) return false;
            blocked.TrySetResult();
            return true;
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var first = window.CallAsync(new(MapProtocol.Refresh, "app")
        {
            Request = true, Key = "cut", Deadline = clock.Now + FakeClock.Lease, Body = """{"repository":"app"}""",
        }, cancel: stop.Token);
        await blocked.Task.WaitAsync(ct);
        var report = await Report();
        Assert.True(report.GetProperty("coverage").GetProperty("analysed").GetBoolean());
        var retry = clock.Now.AddMilliseconds(100);
        await clock.UntilWaiting(retry, ct);
        clock.Now = retry;
        await clock.UntilWaiting(retry.AddMilliseconds(100), ct);
        stop.Cancel();
        Assert.Equal(Kinds.Ended, (await first.WaitAsync(ct)).Word);
        await Refresh();
        Assert.Equal(3, faults);
    }

    [Fact]
    public async Task Corrections_have_one_author_and_survive_replay_and_a_loss_of_evidence()
    {
        await Refresh();
        Assert.Equal(Refused, (await Call("correct_dependency", Correction("pin", " "))).Reply!.Message.Kind);
        await Ask("correct_dependency", Correction("reject"), "same");
        await Ask("correct_dependency", Correction("reject"), "same");
        var rejected = await Ask("read_dependencies", new { repository = "app", brief = "npm/kit" });
        Assert.Equal(["app"], List(rejected, "affected").Select(x => x.GetString()));
        Assert.Contains(List(rejected, "uses"), e => e.GetProperty("status").GetString() == "suppressed");
        await Ask("correct_dependency", Correction("pin"));
        Assert.Equal(Refused, (await Call("correct_dependency", Correction("pin"))).Reply!.Message.Kind);
        await Restart();
        await Commit("app");
        await Refresh();
        var pinned = Assert.Single(List(await Report(), "uses"));
        Assert.Equal("pinnedNoEvidence", pinned.GetProperty("status").GetString());
        Assert.Equal(["person", "person"], List(pinned, "history").Select(h => h.GetProperty("by").GetString()));
        await Ask("correct_dependency", Correction("restore"));
        Assert.Empty(List(await Report(), "uses"));
        await Ask("correct_dependency", Correction("add"));
        Assert.Equal("added", Assert.Single(List(await Report(), "uses")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_failed_watch_marks_evidence_until_the_retry_covers_the_gap()
    {
        await Refresh();
        // Lose just this subscription. A failed write rolls back the whole kernel
        // batch, so wait for the next backoff before sending the manual refresh.
        await files.DeleteAsync(FilePath.Parse("/work/app/.git"), true, ct);
        while (!(await window.ReadAsync().WaitAsync(ct))!.Message.Message.Body.Contains("Branch watch")) { }
        await Commit("app", ("package.json", App));
        record.Block = m => m.Kind == HalProtocol.OpenWatch && m.Subject == "/work/app/.git";
        var reopen = clock.Now.AddSeconds(5);
        await clock.UntilWaiting(reopen, ct);
        clock.Now = reopen;
        var retry = reopen.AddSeconds(10);
        await clock.UntilWaiting(retry, ct);
        record.Block = null;
        var reply = (await Call("refresh_dependencies", new { repository = "app" })).Reply!.Message;
        Assert.Equal(Refused, reply.Kind);
        var report = await Report();
        var failure = report.GetProperty("coverage").GetProperty("failure").GetString();
        Assert.Contains("watch", failure, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("busy", failure, StringComparison.OrdinalIgnoreCase);
        Assert.True(Assert.Single(List(report, "uses")).GetProperty("stale").GetBoolean());
        var tip = await Commit("app", ("package.json", App), ("after.txt", "gap"));
        clock.Now = retry;
        while (!(await window.ReadAsync().WaitAsync(ct))!.Message.Message.Body.Contains(tip)) { }
        var recovered = await Report();
        Assert.Null(recovered.GetProperty("coverage").GetProperty("failure").GetString());
        Assert.False(Assert.Single(List(recovered, "uses")).GetProperty("stale").GetBoolean());
    }

    [Fact]
    public async Task A_watch_that_never_holds_is_opened_ever_less_often_and_one_that_held_starts_over()
    {
        await Refresh();
        foreach (var (held, wait) in new[] { (0, 5), (0, 10), (0, 20), (60, 5) })
        {
            clock.Now = clock.Now.AddSeconds(held);
            await files.DeleteAsync(FilePath.Parse("/work/app/.git"), true, ct);
            while (!(await window.ReadAsync().WaitAsync(ct))!.Message.Message.Body.Contains("Branch watch")) { }
            var tip = await Commit("app", ("package.json", App), ("again.txt", $"{held} {wait}"));
            var reopen = clock.Now.AddSeconds(wait);
            await clock.UntilWaiting(reopen, ct);
            clock.Now = reopen;
            while (!(await window.ReadAsync().WaitAsync(ct))!.Message.Message.Body.Contains(tip)) { }
        }
    }

    [Fact]
    public async Task A_refresh_waiting_through_a_workspace_move_cannot_read_the_new_registration()
    {
        await Refresh();
        await using var reader = await Agent("reader");
        record.Block = m => m.Kind == HalProtocol.Stat && m.Subject == "/work/app/.git";
        var refresh = Call("refresh_dependencies", new { repository = "app" }, reader);
        await clock.UntilWaiting(clock.Now.AddMilliseconds(100), ct);
        record.Block = null;
        await Put($"{Home}/settings/repositories/app.json", """
            {"version":1,"repositoryFolder":"/work/app","mainLine":"release","workspace":"other"}
            """u8.ToArray());
        var answer = (await refresh).Reply!.Message;
        Assert.Equal(Refused, answer.Kind);
        Assert.Contains("workspace", answer.Text);
        Assert.Contains("away", List(await Report(), "others").Select(r => r.GetString()));
    }

    [Fact]
    public async Task An_oversize_blob_is_unreadable_and_the_next_blob_still_arrives()
    {
        await Commit("app", ("large/package.json", App + new string(' ', 4 << 20)), ("small/package.json", App));
        var coverage = await Refresh();
        Assert.Equal(1, coverage.GetProperty("readers").GetProperty("npm").GetInt32());
        var problem = Assert.Single(List(coverage, "unreadable"));
        Assert.Equal("large/package.json", problem.GetProperty("path").GetString());
        Assert.Contains("limit", problem.GetProperty("why").GetString());
    }

    [Fact]
    public async Task The_correction_door_refuses_an_unqualified_package_with_a_reason()
    {
        var answer = (await Call("correct_dependency", new { repository = "app", provider = "lib", kind = "package",
            key = "kit", action = "add", reason = "contract" })).Reply!.Message;
        Assert.Equal(Refused, answer.Kind);
        Assert.Contains("ecosystem", answer.Text);
    }

    [Fact]
    public async Task A_report_pages_edges_and_locations_without_losing_selection_or_correction_targets()
    {
        var keys = Enumerable.Range(1, 31).Select(i => "item" + i).ToArray();
        var manifest = JsonSerializer.Serialize(new { dependencies = keys.ToDictionary(key => key, _ => "*") });
        await Commit("lib", [.. keys.Select(key => ($"{key}/package.json", JsonSerializer.Serialize(new { name = key })))]);
        await Commit("app", [.. keys.Select(key => ($"{key}/package.json", manifest))]);
        await Refresh("lib");
        await Refresh();
        var first = List(await Report(), "uses");
        Assert.InRange(first.Length, 1, keys.Length - 1);
        var second = await Ask("read_dependencies", new { repository = "app", page = 1, brief = "npm/item1" });
        var rest = List(second, "uses");
        string Key(JsonElement e) => e.GetProperty("key").GetProperty("surface").GetProperty("key").GetString()!;
        Assert.Equal(keys.Select(k => "npm/" + k).Order(), first.Concat(rest).Select(Key).Order());
        Assert.Equal(["app", "lib"], List(second, "affected").Select(n => n.GetString()));
        var more = await Ask("read_dependencies", new { repository = "app", locationPage = 1 });
        var locations = List(first[0], "consumed");
        Assert.InRange(locations.Length, 1, keys.Length - 1);
        Assert.Equal(keys.Length, locations.Concat(List(List(more, "uses")[0], "consumed"))
            .Select(l => l.GetProperty("path").GetString()).Distinct().Count());
        await Ask("correct_dependency", new { repository = "app", provider = "lib", kind = "package",
            key = Key(rest[0]), action = "pin", reason = "contract" });
    }

    async Task<Handle> Agent(string role, string workspace = "garden")
    {
        var answer = await window.CallAsync(new(ConfigurationService.Prepare, role)
        {
            Request = true, Deadline = clock.Now + FakeClock.Lease,
            Attrs = Attrs.None.With("role", role).With("attempt", 1).With("session", role + workspace).With("repository", "app").With("workspace", workspace),
        }, cancel: ct);
        return bus.Attach(Given.FromBody(answer.Reply!.Message.Body).Consumer!.Value);
    }

    [Fact]
    public async Task The_gate_scope_and_schema_apply_even_to_direct_calls()
    {
        await using var guest = await Agent("guest");
        await using var reader = await Agent("reader");
        await using var outside = await Agent("reader", "other");
        var query = new { repository = "app" };
        Assert.Equal(Kinds.Refused, (await Call("read_dependencies", query, guest)).Word);
        Assert.Equal(Kinds.Refused, (await Call("correct_dependency", Correction("pin"), reader)).Word);
        Assert.Equal(Done, (await Call("read_dependencies", query, reader)).Reply!.Message.Kind);
        Assert.Equal(Refused, (await Call("read_dependencies", query, outside)).Reply!.Message.Kind);
        foreach (var bad in new object[] { new { repository = "lib" }, new { repository = "app", extra = true }, new { } })
            Assert.Equal(Refused, (await Call("read_dependencies", bad, reader)).Reply!.Message.Kind);
    }
}
