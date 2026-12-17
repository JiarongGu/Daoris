using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Kernel.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Map.Tests;

public sealed class MapTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly CancellationToken ct = Patience.Token;
    readonly SqliteStore record = new(":memory:");
    readonly Services services = new(HalService.Member, ConfigurationService.Member, MapService.Member, WindowAsks.Member);
    Microkernel bus = null!;
    Handle window = null!, map = null!;
    Task[] running = [];
    Task serving = Task.CompletedTask;
    int libTips;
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

    // Build loose Git objects in the in-memory tree. The checkout deliberately disagrees.
    async Task<string> Commit(string name, params (string Path, string Text)[] entries)
    {
        var git = $"/work/{name}/.git";
        async Task<string> Save(string type, byte[] content)
        {
            byte[] data = [.. Encoding.UTF8.GetBytes($"{type} {content.Length}\0"), .. content];
            var id = Convert.ToHexStringLower(SHA1.HashData(data));
            using var stream = new MemoryStream();
            using (var deflate = new ZLibStream(stream, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(data);
            await Put($"{git}/objects/{id[..2]}/{id[2..]}", stream.ToArray());
            return id;
        }
        async Task<string> Tree(string prefix)
        {
            var data = new List<byte>();
            foreach (var group in entries.Where(f => f.Path.StartsWith(prefix)).GroupBy(f => f.Path[prefix.Length..].Split('/')[0]))
            {
                var folder = group.First().Path != prefix + group.Key;
                var id = folder ? await Tree(prefix + group.Key + "/") : await Save("blob", Encoding.UTF8.GetBytes(group.Single().Text));
                data.AddRange(Encoding.UTF8.GetBytes((folder ? "40000 " : "100644 ") + group.Key + "\0"));
                data.AddRange(Convert.FromHexString(id));
            }
            return await Save("tree", [.. data]);
        }
        var commit = await Save("commit", Encoding.UTF8.GetBytes($"tree {await Tree("")}\n\nsample\n"));
        await Put($"{git}/refs/heads/release", Encoding.UTF8.GetBytes(commit + "\n"));
        return commit;
    }

    public async Task InitializeAsync()
    {
        foreach (var name in new[] { "app", "lib", "one", "two", "away", "lost" })
        {
            var workspace = name == "away" ? "other" : "garden";
            await Put($"{Home}/settings/repositories/{name}.json", JsonSerializer.SerializeToUtf8Bytes(
                new { version = 1, repositoryFolder = "/work/" + name, mainLine = "release", workspace }));
            await Put($"/work/{name}/daoris.json", "{}"u8.ToArray());
        }
        await Put($"{Home}/settings/machine.json", """
            {"version":1,"defaults":{"harness":"restricted","cast":{"provider":"fake"}},"doors":{
             "read_dependencies":{"is":"tool","kind":"act.read_dependencies@1"}},
             "roles":{"reader":{"doors":{"read_dependencies":"allow"}},"guest":{"doors":{"read_dependencies":false}}}}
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
        var hal = await HalService.OpenAsync(members["hal"], files, new FakeProcesses(files), null, 2, FakeClock.Lease, clock, ct);
        running = [hal.RunAsync()];
        var config = await ConfigurationService.OpenAsync(members["config"], services, Home, FakeClock.Lease, clock, ct);
        running = [.. running, config.RunAsync()];
        await window.DeclareAndJoinAsync("scans", [MapService.Scanned], fromStart: false, ct);
        files.ReadFile += path =>
        {
            if (path.Text == "/work/lib/.git/refs/heads/release") Interlocked.Increment(ref libTips);
        };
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
        Assert.DoesNotContain(record.Broadcasts(0, long.MaxValue), m => m.Kind == HalProtocol.Start);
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
        var reads = new System.Collections.Concurrent.ConcurrentQueue<string>();
        files.ReadFile += path =>
        {
            if (path.Text.StartsWith("/work/lib/.git/")) reads.Enqueue(path.Text);
        };
        await Refresh("lib");
        Assert.Equal(2, libTips); // one startup batch after subscribing and one requested refresh
        Assert.DoesNotContain(reads, path => path.Contains("/objects/"));
        reads.Clear();
        await Report("lib");
        Assert.Empty(reads);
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
        lock (reads) Assert.DoesNotContain(reads, p => p.EndsWith(blob[2..]));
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
        files.ReadFile += path =>
        {
            if (path.Text != "/work/app/.git/refs/heads/release" || Interlocked.Increment(ref faults) > 2) return;
            blocked.TrySetResult();
            throw new FileFault(FileFaultKind.Busy, path, "busy");
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var first = window.CallAsync(new(MapService.Refresh, "app")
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
        await map.DisposeAsync();
        await serving.WaitAsync(ct);
        map = bus.Attach(map.Consumer);
        await Start();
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
    public async Task The_gate_scope_and_schema_apply_even_to_direct_calls()
    {
        async Task<Handle> Agent(string role, string workspace = "garden")
        {
            var answer = await window.CallAsync(new(ConfigurationService.Prepare, role)
            {
                Request = true, Deadline = clock.Now + FakeClock.Lease,
                Attrs = Attrs.None.With("role", role).With("attempt", 1).With("session", role + workspace).With("repository", "app").With("workspace", workspace),
            }, cancel: ct);
            return bus.Attach(Given.FromBody(answer.Reply!.Message.Body).Consumer!.Value);
        }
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
