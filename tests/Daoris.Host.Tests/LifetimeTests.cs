using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests() : WindowFixture(20, "/work"), IAsyncLifetime
{
    static readonly object Draft = new { repository = "lib", folder = "/work", branch = "next", title = "Repair", brief = "原文", role = "builder" };

    [Fact]
    public async Task A_window_continues_the_task_record_across_restart_at_the_original_boundary_and_opens_one_retrospective()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        Assert.Null((await Press(window, row, "note", new { text = "kept" })).Refusal);
        await Press(window, row, "note", new { text = "last" });
        var revision = (await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task?.NoteCount == 2))).Task!.Revision;
        async Task<Views.BoardPage> Page(long version, string? cursor = null, int? limit = 1) =>
            (await Press(window, row, "record", cursor is null
                ? new { repository = "lib", limit } : new { repository = "lib", limit, cursor }, version: version)).History!;
        var first = await Page(revision);
        var second = await Page(revision, first.Cursor);
        await Press(window, row, "note", new { text = "later" });
        await Quit();
        window = await Open();
        var restored = window.Open(new("home")).Snapshot!.Rows.Single(r => r.Id == row).Task!;
        var bookmark = restored.Bookmark!;
        Assert.True(restored.Revision > revision);
        Assert.Equal((revision, first.Start, second.Start, 1), (bookmark.Revision, bookmark.Previous, bookmark.Start, bookmark.Limit));
        var next = await Page(bookmark.Revision, bookmark.Start, bookmark.Limit);
        Assert.Equivalent(second, next, strict: true);
        Assert.Equal("kept", Assert.Single(next.Entries).Note!.Text);
        var tail = await Page(bookmark.Revision, next.Cursor, bookmark.Limit);
        Assert.Equal("last", Assert.Single(tail.Entries).Note!.Text);
        Assert.Null(tail.Cursor);
        Assert.Equivalent(first, await Page(bookmark.Revision, bookmark.Previous, bookmark.Limit), strict: true);
        var current = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Task?.Bookmark is { Previous: null } b && b.Start == first.Start));
        Assert.Null((await Press(window, row, "abandon", version: current.Task!.Revision)).Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("retrospective")));
        var query = new { repository = "lib", title = "Repair", role = "editor" };
        var opened = await Press(window, row, "retrospective", query, "review");
        Assert.NotNull(opened.TaskId);
        Assert.Equal(opened.TaskId, (await Press(window, row, "retrospective", query, "review")).TaskId);
    }

    [Fact]
    public async Task Only_offered_task_controls_reach_Work_and_a_retry_reads_the_original_ending()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        var task = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("abandon")));
        var version = task.Task!.Revision;
        Assert.NotNull((await Press(window, row, "status", new { status = "abandoned" }, version: version)).Refusal);
        Assert.NotNull((await Press(window, "home", "board", new { repository = "lib" })).Refusal);
        Assert.Equal("tasks.changed", (await Press(window, row, "abandon", version: version - 1)).Refusal?.Words.Key);
        var done = await Press(window, row, "abandon", key: "leave", version: version);
        Assert.Null(done.Refusal);
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && !r.Acts.Contains("abandon")));
        Assert.Equal(done, await Press(window, row, "abandon", key: "leave", version: version));
        Assert.NotNull((await Press(window, row, "claim")).Refusal);
    }

    [Fact]
    public async Task Two_window_steers_on_the_same_tree_commit_exactly_one_direction_on_every_row()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        // Keep Wait offered on the first child while its ordered sibling
        // remains an invalid target. Work must still reject the cycle.
        await Press(window, "home", "open", Draft);
        var parts = new[] { new { title = "One", brief = "first", role = "writer" }, new { title = "Two", brief = "last", role = "reader" } };
        Assert.Null((await Press(window, row, "split", new { children = parts, ordered = true })).Refusal);
        var parent = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Children.Count == 2));
        var cycle = await Press(window, parent.Children[0], "wait", new { tasks = new[] { parent.Children[1][5..] } });
        Assert.Equal("tasks.cycle", cycle.Refusal!.Words.Key);
        Task<Views.PressReply> Redirect(string text) =>
            Press(window, row, "redirect", new { subtree = true, text }, text, parent.Task!.Revision);
        var results = await Task.WhenAll(Redirect("first"), Redirect("second"));
        Assert.Equal("tasks.changed", Assert.Single(results, r => r.Refusal != null).Refusal!.Words.Key);
        var won = Assert.Single(results, r => r.Refusal == null);
        var current = await Observe(window, rows => rows.Count(r => r.Task?.Notes.Count == 1) == 3 ? rows : null);
        Assert.All(current.Where(r => r.Id == row || parent.Children.Contains(r.Id)), r =>
            Assert.Equal(won == results[0] ? "first" : "second", Assert.Single(r.Task!.Notes).Text));
    }

    [Theory]
    [InlineData("home", "start")]
    [InlineData("session/8", "send")]
    public void Conversations_deliver_files_with_the_words_even_without_a_task(string row, string verb)
    {
        var payload = JsonSerializer.SerializeToElement(new
        {
            role = "editor", folder = "/work", text = "Check",
            materials = new[] { new { name = "潮.csv", text = "1,中\r\n" }, new { name = "empty", text = "" } },
        });
        var (request, error) = Presses.Request(new(row, 1, verb, payload, "letter"), default);
        Assert.Null(error);
        Assert.Equal("Check\n\n[Material 潮.csv, version 1]\n1,中\r\n\n[End of material 潮.csv]" +
            "\n\n[Material empty, version 1]\n\n[End of material empty]", request!.Body);
    }

    [Fact]
    public void The_window_requests_landing_through_Work_with_only_the_displayed_task_and_revision()
    {
        var press = new Views.PressRequest("task/7", 21, "land", JsonSerializer.SerializeToElement(new { command = "other" }), "op");
        var (request, error) = Presses.Request(press, default);
        Assert.Null(error);
        Assert.Equal((Act("land"), "op", Value.Of("21")), (request!.Kind, request.Key, request.Attrs["tree"]));
        var field = Assert.Single(JsonElement.Parse(request.Body).EnumerateObject());
        Assert.Equal(("task", "7"), (field.Name, field.Value.GetString()));
    }

    [Theory]
    [InlineData("""{"repository":"lib","brief":"b","start":true}""", true)]
    [InlineData("repository=lib brief=b start=true", true)]
    [InlineData("repository=lib brief=b start=false", false)]
    [InlineData("repository=lib brief=b", false)]
    public void A_person_can_start_on_open_from_the_window_or_console(string fields, bool start)
    {
        var payload = ConsoleCommand.Parse("press home open " + fields).Command.Payload;
        var (request, error) = Presses.Request(new("home", 0, "open", payload, "op"), default);
        Assert.Null(error);
        Assert.Equal(start ? Value.Of("true") : null, request!.Attrs["start"]);
        Assert.Equal(["repository", "brief"], JsonElement.Parse(request.Body).EnumerateObject().Select(f => f.Name));
    }

    [Fact]
    public async Task The_draft_previews_Map_matches_for_the_brief_and_workspace_before_opening_a_task()
    {
        foreach (var name in new[] { "app", "lib" })
        {
            var file = home.Path / Scope.Repository(name).File(false);
            await files.CreateFolderAsync(file.Parent!.Value);
            await files.WriteWholeAsync(file, JsonSerializer.SerializeToUtf8Bytes(new
                { version = 1, repositoryFolder = "/work/" + name, mainLine = "next", workspace = "garden" }));
        }
        var window = await Interactive();
        var edge = new { repository = "app", provider = "lib", kind = "schema", key = "words", reason = "Keep {raw}" };
        Task<Views.PressReply> Add() => Press(window, "map/app", "add", edge, "edge");
        var added = await Add();
        Assert.Equal("map.done.add", added.Outcome?.Key);
        var corrected = JsonElement.Parse((await Written(Daoris.Map.MapService.Corrected)).Message.Body);
        Assert.Equal((Person, "desktop"), (corrected.GetProperty("by").GetString(), corrected.GetProperty("seat").GetString()));
        Assert.Equal(added.Sequence, (await Add()).Sequence);
        var row = await Observe(window, rows => rows.FirstOrDefault(r => r.Dependency?.Edge.Surface.Key == edge.key));
        Assert.Equal(edge.reason, Assert.Single(row.Dependency!.History).Reason);
        Task<Views.PressReply> Preview(string workspace) =>
            Press(window, "home", "impact", new { repository = "lib", workspace, text = "Edit words." });
        Assert.Equal(["lib", "app"], (await Preview("garden")).Impact!.Affected);
        Assert.Null((await Preview("other")).Impact);
        Assert.DoesNotContain(window.Open(new("home")).Snapshot!.Rows, r => r.Kind == "task");
    }

    [Fact]
    public void A_resume_waiting_for_its_own_helpers_uses_the_settling_words()
    {
        var reply = Presses.Reply(new("session/s", 2, "resume", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Attrs = Attrs.None.With("settling", "s") }), null, null, null));
        Assert.Equal("views.folderSettling", reply.Refusal?.Words.Key);
        Assert.Equal("s", reply.Refusal!.Words.Args!["session"]);
    }

    [Fact]
    public void A_refused_send_names_the_message_and_keeps_the_runtime_reason()
    {
        var reply = Presses.Reply(new("session/s", 2, "send", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Text = "closed" }), null, null, null));
        Assert.Equal("views.messageRefused", reply.Refusal?.Words.Key);
        Assert.Equal("closed", reply.Refusal?.Text);
        Assert.Equal(9, reply.Sequence);
    }

    [Fact]
    public void A_hand_over_asks_the_runtime_for_its_session_and_a_refusal_says_the_work_stays_where_it_was()
    {
        var (request, error) = Presses.Request(new("session/s", 2, "move", null, "op"), default);
        Assert.Null(error);
        Assert.Equal((Move, "s", "op", ""), (request!.Kind, request.Subject, request.Key, request.Body));
        var done = Presses.Reply(new("session/s", 2, "move", null, "op"),
            new(9, new(10, null, default, new(CarriedOut, "s")), null, null, null));
        Assert.Equal("views.done.move", done.Outcome?.Key);
        var refused = Presses.Reply(new("session/s", 2, "move", null, "op"),
            new(9, new(10, null, default, new(Refused, "s") { Text = "its role names no other agent",
                Attrs = Attrs.None.With("move", "none") }), null, null, null));
        Assert.Equal(("views.moveNone", null), (refused.Refusal?.Words.Key, refused.Refusal?.Text));
    }

    IPaths? paths;

    sealed class TestPlatform(LifetimeTests test) : IPlatform, IPaths
    {
        public IPaths Paths => test.paths ?? this;
        public IFiles Files => test.files;
        public IProcesses Processes => test.programs;
        public ILoad Load => test.load;
        public IReadOnlyDictionary<string, string> ProgramEnvironment { get; } =
            new Dictionary<string, string> { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile" };
        public StringComparer FolderComparer => StringComparer.OrdinalIgnoreCase;
        public string Portable(string text) => text.Replace(Path.DirectorySeparatorChar, '/');
        public FilePath FromSystem(string text) => FilePath.Parse(Portable(text));
        public string ToSystem(FilePath path) => path.Text.Replace('/', Path.DirectorySeparatorChar);
        public FilePath ResolveHome(string? folder) => folder is null ? FilePath.Parse("/portable/state") : FromSystem(Path.GetFullPath(folder));
        public string FolderKey(FilePath folder) => folder.Text.ToUpperInvariant();
        public IDisposable Hold(FilePath file)
        {
            Directory.CreateDirectory(ToSystem(file.Parent!.Value));
            return File.Open(ToSystem(file), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
    }

    readonly FakeClock clock = new();
    readonly FakeClock fileClock = new();
    MemoryFiles files = null!;
    Scripted driver = new("scripted", new TaskCompletionSource().Task, Scripted.Deaf, probe: true);
    readonly Channel<HostWindow> windows = Channel.CreateUnbounded<HostWindow>();
    readonly Channel<Stored> writes = Channel.CreateUnbounded<Stored>();
    readonly List<RestartRequired> faults = [];
    TaskCompletionSource? replay;
    TaskCompletionSource folding = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Policy policy = new(FakeClock.Retry);
    long? recovering;
    bool claimed, early, quitOnLeave;
    Action<Message>? committed;
    Answer? recovered;
    CancellationTokenSource quit = new();
    Task running = Task.CompletedTask;
    Home home = null!;
    HostRuntime host = null!;
    FakeProcesses programs = null!;
    FakeLoad load = null!;
    int failures;
    bool failAnswer;

    public async Task InitializeAsync()
    {
        files = new(fileClock);
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Daoris.Rebuild.slnx"))) root = Path.GetDirectoryName(root)!;
        home = Home.Resolve(new TestPlatform(this), Path.Combine(root, "_fixtures", $"host-{Guid.NewGuid():N}"));
        var settings = home.Path / Scope.Machine.File(grants: false);
        await files.CreateFolderAsync(settings.Parent!.Value);
        await files.WriteWholeAsync(settings, Encoding.UTF8.GetBytes("""
            { "version": 1, "doors": { "resume": { "kind": "kernel.take.resume", "is": "own" },
              "send": { "kind": "act.send@1", "is": "tool" },
              "edit": { "kind": "act.own.write@1", "is": "own" } },
              "roles": { "limited": { "harness": "restricted" }, "preview": {
                "askSeconds": 45, "doors": { "send": "ask" } } },
              "defaults": { "cast": { "provider": "scripted" }, "doors": { "resume": "ask", "edit": "ask" } } }
            """));
        await files.CreateFolderAsync(FilePath.Parse("/work"));
        await files.WriteWholeAsync(FilePath.Parse("/work/daoris.json"), "{}"u8.ToArray());
        var lib = home.Path / Scope.Repository("lib").File(false);
        await files.CreateFolderAsync(lib.Parent!.Value);
        await files.WriteWholeAsync(lib, """{"version":1,"repositoryFolder":"/work","mainLine":"next"}"""u8.ToArray());
        programs = new(files) { Clock = clock };
        programs.Register("git", programs.HashObject);
        load = new(files, clock);
        programs.Register("probe", (_, killed) => new TaskCompletionSource<int>().Task.WaitAsync(killed).WaitAsync(bound.Token));
        host = WithDriver(policy.Backoff);
    }

    HostRuntime WithDriver(TimeSpan lease, params Scripted[] others) =>
        new(home, [driver, .. others], policy, new(lease, FakeClock.Lease, FakeClock.Lease), clock, FakeClock.Retry)
            { OpenStore = path => new Record(this, path), Watch = watch => watch with { Row = read =>
            {
                if (read.Message.Message.Kind == Opened && replay is { Task.IsCompleted: false } held)
                {
                    folding.TrySetResult();
                    held.Task.Wait(bound.Token);
                }
                watch.Row(read);
            } } };

    Task<HostWindow> Interactive(Scripted? scripted = null)
    {
        driver = scripted ?? new("scripted", new TaskCompletionSource().Task, Scripted.Deaf, restrictable: false);
        host = WithDriver(FakeClock.Lease);
        return Open();
    }

    async Task<(HostWindow Window, string Id, string Row)> InteractiveSession()
    {
        var window = await Interactive();
        var id = await StartSession(window);
        await Written(TurnRan);
        var row = "session/" + id;
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
        return (window, id, row);
    }

    sealed class Record(LifetimeTests test, string path) : IStore
    {
        readonly SqliteStore store = new(path);
        public void Commit(Changes changes)
        {
            if (test.failAnswer && changes.Messages.Any(m => m.Message.Kind == ConfigurationService.Answer))
            {
                test.failAnswer = false;
                throw new IOException("busy");
            }
            if (test.failures > 0 && changes.Messages.Any(m => m.Message.Kind == ConfigurationService.Prepare))
            {
                test.failures--;
                throw new IOException("busy");
            }
            store.Commit(changes);
            foreach (var row in changes.Messages) test.committed?.Invoke(row.Message);
            if (test.recovering is not null && test.replay is { Task.IsCompleted: false } &&
                changes.Messages.Any(m => m.Message.Kind is "lease.open@1" or ConfigurationService.Loaded))
            {
                if (!test.claimed) test.early = true;
                test.clock.Now += test.policy.Backoff * 0.45;
            }
            if (test.quitOnLeave && changes.Messages.Any(m => m.Message.Kind == Kinds.GroupLeave && m.Message.Subject == Requests))
                test.quit.Cancel();
            if (changes.Taken.Any(t => t.Seq == test.recovering)) test.claimed = true;
            if (test.recovering is long seq && changes.Closed.TryGetValue(seq, out var end)) test.recovered = end;
            foreach (var message in changes.Messages) test.writes.Writer.TryWrite(message);
        }
        public Answer? Ending(long seq) => store.Ending(seq);
        public bool IsTransient(Exception e) => store.IsTransient(e);
        public Loaded Load() => store.Load();
        public Sent? Find(string key) => key == "lost" ? throw new IOException("record unavailable") : store.Find(key);
        public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(long after, long through)
        {
            var rows = store.Broadcasts(after, through);
            if (test.recovering is not null)
            {
                if (!test.claimed) test.early = true;
                test.clock.Now += TimeSpan.FromMilliseconds(3 * rows.Count);
            }
            return rows;
        }
        public Stored? Get(long seq) => store.Get(seq);
        public IRequestHistory History => store.History;
        public IReadOnlyList<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through) =>
            store.Broadcasts(subject, links, through);
        public void Dispose() { store.Dispose(); Assert.Equal(0, test.programs.Alive); }
    }

    async Task<HostWindow> Open(bool waitForReady = true)
    {
        quit.Dispose();
        quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        running = host.RunAsync(PressSeat.Desktop, w => windows.Writer.TryWrite(w), faults.Add, quit.Token);
        var window = await windows.Reader.ReadAsync(quit.Token);
        if (waitForReady) await window.Ready.WaitAsync(bound.Token);
        return window;
    }

    async Task Quit()
    {
        quit.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public async Task DisposeAsync()
    {
        replay?.TrySetResult();
        await Quit();
        quit.Dispose();
        bound.Dispose();
        if (Directory.Exists(home.Folder)) Directory.Delete(home.Folder, recursive: true);
    }

    async Task<Stored> Written(string kind)
    {
        while (true)
        {
            var row = await writes.Reader.ReadAsync(bound.Token);
            if (row.Message.Kind == kind) return row;
        }
    }

    Message Request(string kind, string subject) => new(kind, subject)
        { Request = true, Key = Guid.NewGuid().ToString(), Deadline = clock.Now + FakeClock.Lease };

    async Task<string> StartSession(HostWindow window, string folder = "/work")
    {
        var start = Request(Start, "work") with { Body = "build", Attrs = Attrs.None.With("role", "builder").With("folder", folder) };
        return (await window.CallAsync(start).WaitAsync(bound.Token)).Reply!.Message.Subject;
    }

    [Fact]
    public async Task The_first_ask_opens_the_cost_lease_and_the_window_follows_the_wait_to_its_grant()
    {
        load.MemoryAvailable = 0;
        var window = await Interactive();
        while (writes.Reader.TryRead(out var row))
            if (row.Message.Kind == "lease.open@1") Assert.NotEqual($"{home.Path.Text}/admission", row.Message.Subject);
        var first = await StartSession(window);
        Assert.EndsWith("/admission", (await Written("lease.open@1")).Message.Subject);
        await Written(TurnRan);
        var second = await StartSession(window, "/other");
        Task<Views.Words> Detail(string key) => Observe(window, rows =>
            rows.SingleOrDefault(r => r.Id == $"session/{second}" && r.Detail?.Key == key)?.Detail);
        Assert.Equal(first, (await Detail("views.room.memory")).Args!["behind"]);
        load.MemoryAvailable = load.MemoryTotal;
        await clock.UntilWaiting(clock.Now + Admission.AdmissionService.Beat, bound.Token);
        clock.Now += Admission.AdmissionService.Beat;
        await Detail("views.state.Working");
    }

    [Fact]
    public async Task The_file_editor_preserves_outside_sources_and_plugin_rules_and_refuses_to_insert_them()
    {
        const string scope = "workspaces/garden";
        var path = home.Path / Scope.Workspace("garden").File(false);
        await files.CreateFolderAsync(path.Parent!.Value);
        await files.WriteWholeAsync(FilePath.Parse("/work/limits.json"), """{"rules":{"act.pick@1":false}}"""u8.ToArray());
        await files.WriteWholeAsync(path, """
            {"version":1,"outsideRules":["/work/limits.json"],"plugins":{"fruit":{"folder":"/work","command":["run"],
             "tools":{"pick":{"description":"pick","input":{}}},"rules":{"act.cut@1":false}}}}
            """u8.ToArray());
        var window = await Interactive();
        async Task<Views.SettingsView> Read() =>
            (await Press(window, "settings", "read", new { scope, permissionRole = "preview" })).Settings!;
        var view = await Read();
        Assert.DoesNotContain("outsideRules", view.Text);
        Assert.DoesNotContain("rules", view.Text);
        Assert.Contains("/work/limits.json", view.Excluded.Single(s => s.Path == "outsideRules").Value);
        Assert.Contains("act.cut@1", view.Excluded.Single(s => s.Path == "plugins.fruit.rules").Value);
        Assert.Contains(view.Permissions!.Doors, d => d.Constraint && d.Source.Path == "plugins.fruit.rules.act.cut@1");
        Assert.Null(view.Settings.Single(r => r.Key == "plugins.fruit").Path);
        Task<Views.PressReply> Save(string text) => Press(window, "settings", "write",
            new { scope, revision = view.Revision, replaces = view.Hash, text });
        var draft = System.Text.Json.Nodes.JsonNode.Parse(view.Text)!;
        draft["outsideRules"] = new System.Text.Json.Nodes.JsonArray();
        Assert.NotNull((await Save(draft.ToJsonString())).Refusal);
        draft.AsObject().Remove("outsideRules");
        draft["plugins"]!["fruit"]!["rules"] = new System.Text.Json.Nodes.JsonObject();
        Assert.NotNull((await Save(draft.ToJsonString())).Refusal);
        Assert.NotNull((await Save("""{"version":1}""")).Refusal);
        draft["plugins"]!["fruit"]!.AsObject().Remove("rules");
        draft["defaults"] = new System.Text.Json.Nodes.JsonObject { ["askSeconds"] = 60 };
        Assert.True((await Save(draft.ToJsonString())).InForce);
        var after = await Read();
        Assert.Equal("60", after.Settings.Single(r => r.Key == "defaults.askSeconds").Effective.Value);
        var rules = after.Permissions!.Doors.Where(d => d.Constraint).Select(d => d.Source.File);
        Assert.Contains(view.Selected.File, rules);
        Assert.Contains("/work/limits.json", rules);
    }

    [Fact]
    public async Task A_repository_registered_from_Settings_is_in_force_at_once_and_opens_a_task_from_the_repository_alone()
    {
        await files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        await files.WriteWholeAsync(FilePath.Parse("/work/garden/daoris.json"), "{}"u8.ToArray());
        var window = await Interactive();
        const string scope = "repositories/garden";
        var read = (await Press(window, "settings", "read", new { scope })).Settings!;
        Task<Views.PressReply> Save(string text) => Press(window, "settings", "write",
            new { scope, revision = read.Revision, replaces = read.Hash, source = read.Text, path = new[] { "repositoryFolder" }, text });
        Assert.NotNull((await Press(window, "home", "open", new { repository = "garden", title = "Early", brief = "x", role = "builder" })).Refusal);
        Assert.NotNull((await Save("\"/work/missing\"")).Refusal);
        Assert.NotNull((await Save("\"/work\"")).Refusal);
        var saved = await Save("\"/work/garden\"");
        Assert.True(saved.InForce, saved.Refusal?.Text);
        var opened = await Press(window, "home", "open", new { repository = "garden", title = "Plant", brief = "x", role = "builder" });
        Assert.Null(opened.Refusal);
        Assert.NotNull(opened.TaskId);
        var refused = await Press(window, "home", "open", new { repository = "nowhere", title = "Plant", brief = "x", role = "builder" });
        Assert.Contains("register", refused.Refusal?.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_permission_draft_keeps_the_revision_of_the_explanation_across_files()
    {
        var window = await Interactive();
        var file = (await Press(window, "settings", "read", new
        {
            scope = "rooms/r", permissionRole = "preview", requestKind = "act.send@1",
        })).Settings!;
        Assert.Equal(Cell.Ask, file.Permissions!.Request!.Verdict);
        Assert.NotNull((await Press(window, "settings", "write", new
        {
            scope = file.Selected.Id, replaces = file.Hash, text = """{"version":1,"defaults":{"doors":{"send":"allow"}}}""",
        })).Refusal);
        var changed = await Press(window, "settings", "write", new
        {
            scope = file.Selected.Id, replaces = file.Hash, revision = file.Revision, source = """{"version":1}""",
            path = new[] { "doors", "post" }, kind = "declaration",
            text = """{"kind":"act.post@1","is":"tool","input":"{\u0022minimum\u0022:9007199254740993}"}""",
        });
        Assert.True(changed.InForce, changed.Refusal?.Text);
        var now = (await Press(window, "settings", "read", new { scope = file.Selected.Id })).Settings!;
        Assert.Contains("9007199254740993", now.Text);
        var stale = await Press(window, "settings", "write", new
        {
            scope = file.Permissions.Companion, replaces = "", revision = file.Revision, text = """{"version":1}""",
        });
        Assert.Equal("permissions.changed", stale.Refusal?.Words.Key);
        Assert.Contains(now.Revision, stale.Refusal?.Text);
    }

    [Fact]
    public async Task A_setting_press_edits_one_key_preserves_the_rest_and_keeps_its_original_hash_on_retry()
    {
        var window = await Interactive();
        var room = await Press(window, "settings", "read", new { scopeKind = "room", name = "study" });
        Assert.Equal("rooms/study", room.Settings?.Selected.Id);
        Assert.NotNull((await Press(window, "settings", "read", new { scopeKind = "workspace", name = "a/b" })).Refusal);
        const string scope = "machine";
        async Task<Views.SettingsView> Read() => (await Press(window, "settings", "read", new { scope })).Settings!;
        var start = await Read();
        var change = new { scope, replaces = start.Hash, revision = start.Revision, source = start.Text, path = new[] { "general", "theme" }, text = "\"dark\"" };
        var saved = await Press(window, "settings", "write", change, "save");
        Assert.True(saved.InForce);
        var now = await Read();
        Assert.Equal("dark", now.General.Theme);
        Assert.Equal(start.Settings.Single(r => r.Key == "roles.preview.askSeconds").Effective,
            now.Settings.Single(r => r.Key == "roles.preview.askSeconds").Effective);
        Assert.Equal(saved.Sequence, (await Press(window, "settings", "write", change, "save")).Sequence);
        Assert.Contains(now.Hash, (await Press(window, "settings", "write",
            new { scope, change.replaces, revision = now.Revision, change.source, change.path, change.text })).Refusal?.Text);
        var reset = new { scope, replaces = now.Hash, revision = now.Revision, source = now.Text, change.path, reset = true };
        Assert.True((await Press(window, "settings", "write", reset)).InForce);
        Assert.False((await Read()).Settings.Single(r => r.Key == "general.theme").Modified);
    }

    [Fact]
    public async Task Preview_carries_the_doors_answer_time_limit_steps_and_launch_guidance_on_the_wire()
    {
        var window = await Interactive();
        async Task<JsonElement> Preview(string role) =>
            JsonSerializer.SerializeToElement((await Press(window, "home", "preview", new { role })).Preview, Views.Messages.Json);
        var wire = await Preview("preview");
        Assert.Equal(["edit", "hand_back", "resume", "send", "status"], wire.GetProperty("doors").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(["send"], wire.GetProperty("asking").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(45, wire.GetProperty("askSeconds").GetInt32());
        Assert.Equal(["status.account", "status.agent", "status.wait"],
            wire.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("key").GetString()));
        var limited = await Preview("limited");
        Assert.Equal("views.needFullHarness", limited.GetProperty("missing").GetProperty("key").GetString());
    }

    [Fact]
    public async Task A_retained_result_survives_replay_but_an_older_same_size_replacement_is_refused()
    {
        var whole = new string('x', Policy.WholeResult + 1);
        // Keep the filesystem clock behind the committed fact, even after SQLite truncation.
        clock.Now += TimeSpan.FromSeconds(1);
        var window = await Interactive(new("scripted", acts: [ActClass.Run], output: whole));
        var row = "session/" + await StartSession(window);
        var outcome = await Written(ActOutcome);
        var kept = JsonElement.Parse(outcome.Message.Body).GetProperty("result").GetProperty("kept").GetString()!;
        await Quit();
        window = await Open();
        window.Open(new(row));
        Task<Views.PressReply> Read() => Press(window, row, "inspect", new { mode = "artifact", path = outcome.Seq.ToString() });
        Assert.Equal(whole, (await Read()).Page?.Text);
        await files.WriteWholeAsync(home.Path / kept, Encoding.UTF8.GetBytes(whole[..^1] + "y"));
        Assert.Equal("inspect.changed", (await Read()).Refusal?.Words.Key);
        fileClock.Now = clock.Now.AddTicks(1);
        await files.WriteWholeAsync(home.Path / kept, Encoding.UTF8.GetBytes(whole));
        Assert.Equal(whole, (await Read()).Page?.Text);
    }

    [Fact]
    public async Task File_evidence_uses_the_system_that_ran_the_turn_before_the_record_is_read()
    {
        paths = new MemoryPaths();
        var (window, _, row) = await InteractiveSession();
        window.Open(new(row));
        var id = new ActId(1, 1, "observed");
        driver.Current.Report(new Report.ActProposed(id, ActClass.Other, null, "list")
            { Files = [new(@"/work/draft\notes", 3), new("/WORK/other"), new("./todo")] });
        driver.Current.Report(new Report.ActDone(id, "saved"));
        var intent = Assert.IsType<SessionFact.ActIntended>(SessionFact.Read((await Written(ActIntent)).Message));
        Assert.Equal([@"draft\notes", "/WORK/other", "todo"], intent.Files!.Select(f => f.Path));
        // The inspector reads the window's fold. A committed outcome can still be ahead of that watch.
        await Observe(window, rows => rows.SingleOrDefault(r => r.Evidence.Intent?.Act == id && r.Evidence.Entry is not null), row);
        var index = (await Press(window, row, "inspect", new { mode = "index", path = "" })).Index!;
        var output = Assert.Single(index.Artifacts, o => o.Path == @"draft\notes" && o.Line == 3);
        await files.WriteWholeAsync(FilePath.Parse("/work") / output.Path!, "draft"u8.ToArray());
        var preview = await Press(window, row, "inspect", new { mode = "preview", path = output.Path });
        Assert.Equal("draft", preview.Page?.Text);
    }

    [Fact]
    public async Task Inspection_reads_only_the_open_session_and_rejects_a_replaced_folder()
    {
        var window = await Interactive();
        var root = FilePath.Parse("/work/session");
        await files.CreateFolderAsync(root);
        var row = $"session/{await StartSession(window, root.Text)}";
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
        window.Open(new(row));
        var request = new { mode = "preview", path = "readme.md", folder = "/work/ignored" };
        await files.WriteWholeAsync(root / "readme.md", "# 枝"u8.ToArray());
        var page = await Press(window, row, "inspect", request);
        Assert.Null(page.Refusal);
        Assert.Equal("# 枝", page.Page!.Text);
        var history = await Press(window, row, "inspect", new { mode = "committed", path = "" });
        Assert.Equal("inspect.noReservation", history.Refusal?.Words.Key);
        await files.MoveAsync(root, FilePath.Parse("/work/old"));
        await files.CreateFolderAsync(root);
        await files.WriteWholeAsync(root / "readme.md", "unrelated"u8.ToArray());
        Assert.Equal("inspect.changed", (await Press(window, row, "inspect", request)).Refusal?.Words.Key);
    }

    [Fact]
    public async Task A_busy_folder_names_the_session_in_the_windows_words()
    {
        var window = await Interactive();
        var id = await StartSession(window);
        var folder = "/WORK";
        var reply = await Press(window, "home", "start", new { role = "builder", folder, text = "more" });
        Assert.Equal("views.folderHeld", reply.Refusal?.Words.Key);
        Assert.Equal(id, reply.Refusal!.Words.Args!["session"]);
        Assert.Null(reply.Refusal.Text);
    }

    [Fact]
    public async Task A_direct_start_and_a_picked_folder_share_the_same_checkout()
    {
        var window = await Interactive();
        var picked = (await Press(window, "home", "folder")).Folder!;
        var folder = Path.Combine(picked, "chosen folder");
        var holder = await StartSession(window, $"{picked}/chosen folder");
        var reply = await Press(window, "home", "start", new { role = "builder", folder, text = "review" });
        Assert.Equal(holder, reply.Refusal?.Words.Args?["session"]);
    }

    [Fact]
    public async Task A_display_edit_replays_once_even_when_the_reply_was_lost_at_quit()
    {
        var (window, _, row) = await InteractiveSession();
        Assert.Null((await Press(window, row, "select")).Refusal);
        Assert.NotNull((await Press(window, row, "unpin")).Refusal);
        var original = await Press(window, row, "rename", new { text = "First" }, "rename");
        Assert.NotNull(original.Sequence);
        Assert.Null((await Press(window, row, "rename", new { text = "Second" })).Refusal);
        await Quit();
        var again = await Open();
        Assert.Equal(original.Sequence, (await Press(again, row, "rename", new { text = "First" }, "rename")).Sequence);
        var restored = again.Open(new("workspace")).Snapshot!;
        Assert.Equal(row, restored.Place);
        Assert.Equal("Second", restored.Rows.Single(r => r.Id == row).Text);
        Assert.NotNull((await Press(again, row, "seen", version: long.MaxValue)).Refusal);
    }

    [Fact]
    public async Task Start_and_send_rejoin_their_original_replies_after_quit()
    {
        var window = await Interactive();
        var folder = (await Press(window, "home", "folder")).Folder;
        var cancel = window.PressAsync(new("home", 1, "folder", null, "cancel"), () => Task.FromResult<string?>(null));
        Assert.Equal(new Views.PressReply(), await cancel.WaitAsync(bound.Token));
        var draft = new { role = "builder", folder, text = "build", workspace = "garden" };
        var preview = (await Press(window, "home", "preview", draft)).Preview!;
        Assert.Contains("cast.provider", preview.Origins.Keys);
        var start = await Press(window, "home", "start", draft, "start");
        var row = $"session/{start.Session}";
        await Written(TurnRan);
        Assert.Equal(("/work", preview.Cast.Provider), (driver.Starts.Single().Folder, driver.Describe().Provider));
        var send = await Press(window, row, "send", new { text = "queued" }, "send");
        Assert.Null(send.Refusal);
        await Quit();
        var again = await Open();
        Assert.Equal(start.Session, (await Press(again, "home", "start", draft, "start")).Session);
        Assert.Equal(send.Sequence, (await Press(again, row, "send", new { text = "queued" }, "send")).Sequence);
        var entry = Assert.Single(again.Open(new(row)).Snapshot!.Rows, r => r.Evidence.Entry?.Text == "queued");
        Assert.Equal("send", entry.Evidence.Entry!.OperationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_limit_card_shows_the_recorded_reset_or_probe(bool probe)
    {
        var (window, _, row) = await InteractiveSession();
        driver.Current.Report(new Report.LimitHit(Resets: probe ? null : clock.Now.AddMinutes(1)));
        driver.Current.End("limited");
        var wait = Assert.IsType<SessionFact.Waiting>(SessionFact.Read((await Written(Waiting)).Message));
        await Written(Reset);
        var card = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row)?.Limit);
        Assert.Equal((wait.Until, wait.Next, wait.Probe), (card.Until, card.Next, card.Probe));
    }

    [Fact]
    public void Instance_follows_the_systems_resolved_home()
    {
        Assert.Equal("/portable/state", Home.Resolve(home.Platform).Path.Text);
        var same = Home.Resolve(home.Platform, Path.Combine(home.Folder, "other", ".."));
        var other = Home.Resolve(home.Platform, Path.Combine(home.Folder, "other"));
        Assert.Equal(home.Instance, same.Instance);
        Assert.NotEqual(home.Instance, other.Instance);
    }

    [Fact]
    public void The_home_excludes_another_writer_even_between_stores()
    {
        using (home.TakeLock())
            Assert.Throws<IOException>(() => { using var other = Home.Resolve(home.Platform, home.Folder).TakeLock(); });
        using var again = home.TakeLock();
    }

    [Fact]
    public async Task Losing_the_service_reads_without_quitting_faults_the_host()
    {
        var window = await Open();
        // A lookup failure stops the kernel. Its ordinary reads end without throwing.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            window.CallAsync(Request(Start, "work") with { Key = "lost" }).WaitAsync(bound.Token));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => running.WaitAsync(bound.Token));
        running = Task.CompletedTask;
        Assert.Contains("stopped", failure.Message);
        Assert.True(window.Closing.IsCancellationRequested);
    }

    [Fact]
    public async Task One_writer_quits_mid_turn_and_the_next_open_continues_it()
    {
        var window = await Open();
        await Assert.ThrowsAsync<IOException>(() => host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token).WaitAsync(bound.Token));
        var id = await StartSession(window);
        await Written(TurnRan);
        Assert.Equal(1, programs.Alive);
        var context = await window.ContextAsync(new(id)).WaitAsync(bound.Token);
        Assert.Contains(context.Entries, entry => entry.Source == Runtime.Entry.Brief && entry.Text == "build");
        await Quit();
        Assert.Equal("the window is quitting", (await window.CallAsync(Request(Stop, id)).WaitAsync(bound.Token)).Reason);
        Assert.Equal("views.quitting", window.Open(new("home")).Refusal?.Words.Key);
        var again = await Open();
        Assert.Equal(id, (await Written(TurnRan)).Message.Subject);
        Assert.Equal(Runtime.Entry.Continue, driver.Turns.Last().Input.Kind);
        Assert.Contains(again.Open(new("home")).Snapshot!.Rows, r => r.Id == $"session/{id}");
    }

    [Fact]
    public async Task The_window_takes_a_waiting_ask_before_runtime_history_loads()
    {
        using (home.TakeLock())
        using (var store = new SqliteStore(Path.Combine(home.Folder, "record.db")))
        await using (var kernel = Microkernel.Open(store, clock, Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var members = Wiring.Core.Attach(kernel);
            var config = members[Services.Config];
            await WindowAsks.OpenAsync(members[Services.Window], PressSeat.Desktop, policy.Backoff, clock).WaitAsync(bound.Token);
            var cardRequest = await Views.Tests.GateCard.Question(kernel, config, clock);
            recovering = (await config.SendAdmittedAsync(cardRequest with { Key = "waiting" }).WaitAsync(bound.Token)).Seq;
        }
        var stream = await Open();
        var card = await stream.Asks.ReadAsync(bound.Token);
        Assert.Equal(recovering, card.Message.Seq);
        Assert.False(early, "Runtime history began before the window took the ask");
    }

    [Fact]
    public async Task A_failed_first_open_surfaces_the_error_and_leaves_the_first_sequence_available()
    {
        var stream = await Open();
        Assert.Throws<ArgumentException>(() => stream.Open(new("session/missing")));
        Assert.Equal(1, stream.Open(new("home")).Snapshot!.Seq);
    }

    [Theory]
    [InlineData(false, "hal")]
    [InlineData(false, WindowAsks.Group)]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public async Task Quit_or_the_start_deadline_stops_the_open_in_progress(bool quitting, string? declaring)
    {
        committed = message =>
        {
            if (declaring is null ? message.Kind != ConfigurationService.Loaded :
                message.Kind != Kinds.GroupCreate || message.Subject != declaring) return;
            if (quitting) quit.Cancel(); else clock.Now += policy.Backoff;
        };
        var start = host.RunAsync(PressSeat.Desktop, _ => quit.Cancel(), faults.Add, quit.Token);
        if (quitting) await start.WaitAsync(bound.Token);
        else await Assert.ThrowsAnyAsync<TimeoutException>(() => start.WaitAsync(bound.Token));
        while (writes.Reader.TryRead(out var row))
            if (declaring is null || row.Message.Kind == Kinds.GroupJoin)
                Assert.NotEqual(declaring ?? WindowAsks.Group, row.Message.Subject);
    }

    [Fact]
    public async Task Quit_during_the_last_configuration_join_prevents_rule_registration()
    {
        committed = m => { if (m is { Kind: Kinds.GroupJoin, Subject: ConfigurationService.Asks }) quit.Cancel(); };
        await host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token).WaitAsync(bound.Token);
        while (writes.Reader.TryRead(out var row)) Assert.NotEqual(Kinds.ConditionRegister, row.Message.Kind);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task A_committed_stop_is_answered_while_the_window_is_still_replaying(int leaseFactor)
    {
        // A registered repository costs a folder lease at every load, and this test counts the leases the stop recovery takes before the stop is claimed.
        await files.DeleteAsync(home.Path / Scope.Repository("lib").File(false));
        var window = await Open();
        var id = await StartSession(window);
        await Written(TurnRan);
        var part = new Message("note@1", id);
        await Task.WhenAll(Enumerable.Range(0, 1024).Select(_ => window.CallAsync(part))).WaitAsync(bound.Token);
        var stop = Request(Stop, id);
        var pending = window.CallAsync(stop);
        await driver.Interrupted.WaitAsync(bound.Token);
        await Quit();
        var original = await pending.WaitAsync(bound.Token);
        recovering = original.Seq;
        host = WithDriver(policy.Backoff * leaseFactor);
        var started = clock.Now;
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = Open();
        await folding.Task.WaitAsync(bound.Token);
        Assert.False(early, "A folder lease or history began before the stop was claimed");
        Assert.True(clock.Now - started > policy.Backoff);
        var answer = await Written(CarriedOut);
        Assert.Equal(CarriedOut, recovered?.Reply?.Message.Kind);
        Assert.Equal(original.Seq, answer.Message.Re);
        Assert.False(opening.IsCompleted);
        replay.TrySetResult();
        var reopened = await opening;
        var retry = await reopened.CallAsync(stop).WaitAsync(bound.Token);
        Assert.Equal(answer.Seq, retry.Reply?.Seq);
        var rejoined = await Press(reopened, $"session/{id}", "stop", key: stop.Key);
        Assert.Equal((original.Seq, "views.done.stop"), (rejoined.Sequence, rejoined.Outcome?.Key));
    }

    async Task<(Message Question, Answer Original)> InterruptQuestion()
    {
        var window = await Open();
        var id = await StartSession(window);
        var consumer = Assert.IsType<SessionFact.Opened>(SessionFact.Read((await Written(Opened)).Message)).Consumer;
        await Written(TurnRan);
        driver.Current.End("yielded");
        await Written(TurnEnded);
        var question = Request(WorkAsk, id) with { Body = "check", About = consumer };
        var pending = window.CallAsync(question);
        await Written(TurnRan);
        await Quit();
        return (question, await pending.WaitAsync(bound.Token));
    }

    [Fact]
    public async Task A_started_question_survives_quit_during_replay_and_again_with_its_permission_card_showing()
    {
        var (question, original) = await InterruptQuestion();
        var id = question.Subject;

        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = Open();
        await Written(ConfigurationService.Ask);
        quit.Cancel();
        await Written(Kinds.GroupLeave);
        replay.TrySetResult();
        await Quit();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        Assert.False(windows.Reader.TryPeek(out _));
        var shown = await Open();
        var old = await shown.Asks.ReadAsync(bound.Token);
        await Written(ConfigurationService.Ask);
        await Quit();
        await old.Closed.WaitAsync(bound.Token);
        Assert.Equal("views.quitting", shown.Open(new("home")).Refusal?.Words.Key);
        Assert.Equal("views.quitting", (await Press(shown, $"ask/{old.Message.Seq}", "answer", new { answer = "once" }, version: old.Version)).Refusal?.Words.Key);
        folding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var arriving = Open(waitForReady: false);
        await Written(ConfigurationService.Ask);
        await folding.Task.WaitAsync(bound.Token);
        clock.Now += policy.Backoff / 4;
        var again = await arriving;
        Assert.False(again.Ready.IsCompleted);
        Assert.Equal("views.replaying", again.Open(new("home")).Refusal?.Words.Key);
        var card = await again.Asks.ReadAsync(bound.Token);
        var permission = Views.Permission.Live(card);
        Assert.Equal(["resume"], permission.Doors);
        Assert.Equal(card.Message.Message.Deadline, permission.Deadline);
        Assert.Equal(card.Version, permission.Version);
        Assert.NotEqual(old.Version, card.Version);
        Task<Views.PressReply> Allow(WindowAsk ask) =>
            Press(again, $"ask/{ask.Message.Seq}", "answer", new { answer = "once" }, version: ask.Version);
        Assert.Equal("views.stale", (await Allow(old)).Refusal?.Words.Key);
        var refused = await Press(again, $"ask/{card.Message.Seq}", "answer", new { answer = "missing" }, version: card.Version);
        Assert.Equal("the ask did not offer that answer", refused.Refusal?.Text);
        Assert.True(refused.Retryable);
        failAnswer = true;
        Assert.True(await Allow(card) is { Retryable: true, Refusal.Text: "busy" });
        Assert.Null((await Allow(card)).Refusal);
        await Written(TurnRan);
        replay.TrySetResult();
        driver.Current.Text("checked");
        driver.Current.End("yielded");
        var result = await again.CallAsync(question).WaitAsync(bound.Token);
        Assert.Equal((original.Seq, "checked"), (result.Seq, result.Reply?.Message.Body));
        await Quit();
        string? word;
        using (var record = new SqliteStore(Path.Combine(home.Folder, "record.db")))
            word = record.Ending(old.Message.Seq)!.Word;
        var reopened = await Open();
        var receipts = reopened.Open(new($"session/{id}")).Snapshot!.Rows.Select(r => r.Receipt).OfType<Views.PermissionReceipt>();
        Assert.Equal(word, receipts.Single(r => r.Card.Seq == old.Message.Seq).Word);
        var receipt = receipts.Single(r => r.Card.Seq == card.Message.Seq);
        Assert.Equal(("views.allowedOnce", id), (receipt.Outcome.Key, receipt.Card.Session));
        Assert.NotNull(receipt.Card.Input);
    }

    [Fact]
    public async Task Open_during_the_restart_notice_reports_the_drain_before_the_next_replay()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource<Views.OpenReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        WindowFeed feed = null!;
        feed = new(status =>
        {
            if (status.Ready) ready.TrySetResult();
            if (status is { Stream: 1, Restart: not null }) draining.TrySetResult(feed.Open(new("home")));
        }, _ => { });
        running = feed.RunAsync(host, PressSeat.Desktop, quit.Token);
        await ready.Task.WaitAsync(bound.Token);
        failures = 2;
        await StartSession(feed.Current!);
        var reply = await draining.Task.WaitAsync(bound.Token);
        Assert.False(reply.Status.Ready);
        Assert.Equal("views.restarting", reply.Refusal?.Words.Key);
    }

    [Fact]
    public async Task A_restart_discovered_during_the_quit_drain_still_explains_the_loss()
    {
        var window = await Open();
        quitOnLeave = true;
        failures = 2;
        var id = await StartSession(window);
        await running.WaitAsync(bound.Token);
        Assert.Contains(id, Assert.Single(faults).Message);
        Assert.Equal("views.restarting", window.Open(new("home")).Refusal?.Words.Key);
        Assert.False(windows.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task Only_the_current_folder_press_keeps_a_choice_for_retry()
    {
        var picker = new FolderPicker();
        var picks = 0;
        Task<string?> Pick() => Task.FromResult<string?>((++picks).ToString());
        var first = await picker.Choose("a", Pick);
        Assert.Equal(first, await picker.Choose("a", Pick));
        Assert.NotEqual(first, await picker.Choose("b", Pick));
        Assert.NotEqual(first, await picker.Choose("a", Pick));
    }

    [Fact]
    public async Task A_restart_reports_the_loss_drains_Hal_and_accepts_the_pages_tail_on_a_new_stream()
    {
        var first = await Open();
        var picker = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choose = new Views.PressRequest("home", 1, "folder", null, "choose");
        var picking = first.PressAsync(choose, () => picker.Task);
        var id = await StartSession(first);
        var consumer = Assert.IsType<SessionFact.Opened>(SessionFact.Read((await Written(Opened)).Message)).Consumer;
        await Written(TurnRan);
        await Observe(first, rows => rows.SingleOrDefault(r => r.Id == $"session/{id}"));
        var place = new Views.OpenRequest($"session/{id}", 1);
        var before = first.Open(place).Snapshot!;
        var waiting = first.CallAsync(Request(WorkAsk, id) with { About = consumer, Body = "check" });
        driver.Current.Report(new Report.ActProposed(new(1, 1, "write"), ActClass.Write, null, "edit"));
        var card = await first.Asks.ReadAsync(bound.Token);
        Assert.True(Views.Permission.Live(card).DeliversRefusalReason);
        var visible = before.Rows.Single(r => r.Id == place.Place).Navigation!.Position;
        Assert.Null((await Press(first, place.Place, "seen", version: visible)).Refusal);
        Assert.False(card.Closed.IsCompleted);
        Task<Views.PressReply>? press = null;
        using var listener = first.Closing.Register(() =>
            press = Press(first, $"ask/{card.Message.Seq}", "answer", new { answer = "once" }, version: card.Version));
        failures = 2;
        var lost = await StartSession(first, "/other");
        var next = await windows.Reader.ReadAsync(bound.Token);
        var fault = Assert.Single(faults);
        Assert.Contains(lost, fault.Message);
        Assert.IsAssignableFrom<TimeoutException>(fault.InnerException);
        Assert.True(first.Closing.IsCancellationRequested);
        Assert.Equal("the window is restarting", (await waiting.WaitAsync(bound.Token)).Reason);
        Assert.Equal("views.restarting", (await press!.WaitAsync(bound.Token)).Refusal?.Words.Key);
        Assert.Equal("views.restarting", first.Open(place).Refusal?.Words.Key);
        await next.Ready.WaitAsync(bound.Token);
        var initial = next.Open(place).Snapshot!;
        Assert.True((await picking.WaitAsync(bound.Token)).Retryable);
        Task<Views.PressReply> Retry() => next.PressAsync(choose, () => throw new Exception("second picker")).WaitAsync(bound.Token);
        var joined = Retry();
        choose = choose with { OperationId = "fresh" };
        var fresh = Retry();
        picker.SetResult("/work");
        Assert.Equal("/work", (await joined).Folder);
        Assert.Equal("/work", (await fresh).Folder);
        Assert.Equal("/work", (await Retry()).Folder);
        Assert.Equal((before.Place, 1L), (initial.Place, initial.Seq));
        Assert.Contains(initial.Rows, r => r.Kind == "earlier");
        await next.CallAsync(Request(Say, id) with { Body = "more" }).WaitAsync(bound.Token);
        await next.Changed.WaitAsync(bound.Token);
        Assert.Equal(initial.Seq + 1, next.Paint()?.Seq);
    }
}
