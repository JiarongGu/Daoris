using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Tests;

public sealed class CopiesTests : IAsyncLifetime
{
    static readonly string Tip = new('a', 40), Earlier = new('b', 40);
    static readonly CopyRequest Ask = new("/work", "T1", "main");
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly Record record = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(20));
    readonly List<ProgramIo> runs = [];
    FakeProcesses processes = null!;
    Microkernel kernel = null!;
    Handle caller = null!;
    Task services = null!;
    CopyClient client = null!;
    string? fail, setup, switched, warning, appears;
    IReadOnlyDictionary<string, string>? setupEnvironment;
    static readonly Dictionary<string, string> Handed = new() { ["PATH"] = "/tools", ["USERPROFILE"] = "/profile", ["LOCALAPPDATA"] = "/profile/local" };
    readonly Dictionary<string, string> branches = [];
    readonly Dictionary<string, string> saves = [];
    string ignored = "", declared = "settings";
    bool dirty, conflict, lostSave;
    Func<FilePath, Task>? duringSetup;
    Func<Task>? beforeMove;
    FilePath admin;
    CancellationToken Until => bound.Token;
    DateTimeOffset By => clock.Now + FakeClock.Lease;

    sealed class Record : Kernel.Tests.CommitStore
    {
        public Action? HandedOff;
        public override void Commit(Changes changes)
        {
            base.Commit(changes);
            if (changes.Messages.Any(m => m.Message.Kind == "copies.held@1")) HandedOff?.Invoke();
        }
    }

    public async Task InitializeAsync()
    {
        files.CreateFolder(FilePath.Parse("/work/.git/worktrees"));
        await Open();
    }

    Handle delivery = null!;
    async Task Open(long budget = 1024, bool work = false)
    {
        var owner = work ? Attrs.None.With("service", "work") : Attrs.None;
        kernel = Microkernel.Open(record, clock, new([Attrs.None, Attrs.None, owner, Attrs.None.With("service", "delivery")],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);
        processes = new FakeProcesses(files)
        {
            Clock = clock,
            RequiredEnvironment = new Dictionary<string, string> { ["git_dir"] = "/work/other", ["GIT_INDEX_FILE"] = "/work/index" },
        };
        processes.Register("git", Git);
        processes.Register("prepare", async (io, ct) =>
        {
            setup = Encoding.UTF8.GetString(await files.ReadAsync(io.WorkingFolder / "settings", ct) ?? []);
            setupEnvironment = io.Environment;
            if (duringSetup is not null) await duringSetup(io.WorkingFolder);
            return 0;
        });
        var hal = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, processes, null, 2, FakeClock.Lease, clock, Until);
        var platform = hal.RunAsync();
        var copies = await CopiesService.OpenAsync(kernel.Attach(kernel.Members[1]), "/agent-home", budget, FakeClock.Lease, clock, Until, new(Handed));
        services = Task.WhenAll(platform, copies.RunAsync());
        caller = kernel.Attach(kernel.Members[2]);
        delivery = kernel.Attach(kernel.Members[3]);
        client = new(caller);
    }

    async Task Close()
    {
        await kernel.DisposeAsync().AsTask().WaitAsync(Until);
        await services.WaitAsync(Until);
    }

    public async Task DisposeAsync()
    {
        await Close();
        record.Dispose();
        bound.Dispose();
    }

    Task<CopyLease> Take(string task = "T1") => client.TakeAsync(Ask with { Task = task }, task, By, Until).WaitAsync(Until);

    [Fact]
    public async Task Changes_use_the_reserved_base_and_refuse_a_moved_checkout_or_a_different_patch_between_pages()
    {
        var copy = await Take();
        Task<CopyPage> Read(CopyRead query) => client.BrowseAsync(new(copy.Path, copy.Id, null, "main", query), By, Until);
        var query = new CopyRead("source", Mode: "changes");
        patchText = "+one\n-" + new string('x', 24000) + "\n+" + new string('y', 48000);
        var first = await Read(query);
        Assert.Equal(copy.Commit, first.Base);
        Assert.Contains(runs, run => run.WorkingFolder.Text == copy.Path && run.Arguments.Contains("diff") &&
            run.Arguments.Contains(copy.Commit) && run.Arguments.Contains(query.Path) && run.Environment["GIT_OPTIONAL_LOCKS"] == "0");
        Assert.NotNull(first.Next);
        Assert.EndsWith("\n", first.Text);
        var next = query with { Offset = first.Next.Value, Stamp = first.Stamp };
        Assert.Equal(patchText, first.Text + (await Read(next)).Text);
        patchText = "-" + patchText[1..];
        Assert.Equal("changed", (await Read(next)).Issue);
        switched = "main";
        Assert.Equal("changed", (await Read(new("source"))).Issue);
    }

    string patchText = "patch";

    [Fact]
    public async Task An_oversized_patch_line_cannot_be_sent_as_separate_fragments()
    {
        patchText = "+" + new string('x', 65536) + "\n";
        var page = await client.BrowseAsync(new("/work", null, null, null, new("a", Mode: "changes")), By, Until);
        Assert.Equal("large", page.Issue);
        Assert.Null(page.Next);
    }

    [Fact]
    public async Task A_page_continues_across_utf8_but_never_into_a_replacement_or_missing_file()
    {
        var root = FilePath.Parse("/work/copy");
        var request = new CopyRead("note.md");
        var file = root / request.Path;
        var text = string.Concat(Enumerable.Repeat("枝🌳", 19000));
        Task<CopyPage> Read(CopyRead read) => client.BrowseAsync(new(root.Text, null, null, null, read), By, Until);
        files.CreateFolder(root);
        await Write(file.Text, text);
        var first = await Read(request);
        Assert.NotNull(first.Next);
        var next = request with { Offset = first.Next.Value, Stamp = first.Stamp };
        var joined = first.Text;
        for (var page = first; page.Next is { } offset;)
        {
            Until.ThrowIfCancellationRequested();
            page = await Read(next with { Offset = offset });
            joined += page.Text;
        }
        Assert.Equal(text, joined);
        await files.DeleteAsync(root, tree: true, Until);
        files.CreateFolder(root);
        await Write(file.Text, text);
        var changed = await Read(next);
        Assert.Null(changed.Text);
        Assert.Equal("changed", changed.Issue);
        await files.DeleteAsync(file, ct: Until);
        Assert.Equal("missing", (await Read(request)).Issue);
        await Write(file.Text, text + "\nline two");
        Assert.Equal("line two", (await Read(request with { Line = 2 })).Text);
        Assert.Equal("line", (await Read(request with { Line = 3 })).Issue);
    }

    [Theory]
    [InlineData("file", "text.md")]
    [InlineData("preview", "image.png")]
    public async Task Browse_delivers_the_page_only_to_its_caller_and_records_the_reference(string mode, string name)
    {
        const string content = "Only the inspecting window needs these bytes.";
        await Write("/work/" + name, content);
        var replies = new List<Message>();
        record.Writing = changes => replies.AddRange(changes.Messages.Select(m => m.Message).Where(m => m.Kind == CopiesService.Done));
        var page = await client.BrowseAsync(new("/work", null, null, null, new(name, Mode: mode)), By, Until);
        var payload = mode == "file" ? content : Convert.ToBase64String(Encoding.UTF8.GetBytes(content));
        Assert.Contains(payload, page.Text ?? page.Image);
        var recorded = Assert.Single(replies);
        Assert.DoesNotContain(payload, recorded.Body);
        Assert.Contains(page.Stamp!, recorded.Body);
    }

    [Theory]
    [InlineData("bad\0\nvisible", 2)]
    [InlineData("visible", 1)]
    public async Task A_line_link_or_first_page_cannot_skip_binary_bytes(string text, int line)
    {
        await Write("/work/blob", line == 2 ? text : text + new string('x', 70000) + "\0");
        var page = await client.BrowseAsync(new("/work", null, null, null, new("blob", Line: line)), By, Until);
        Assert.Equal("binary", page.Issue);
    }

    async Task<CopyReturn> Give(CopyLease copy)
    {
        await client.ReturnAsync(copy.Id, By, Until).WaitAsync(Until);
        // Usage is serialized behind the cleanup attempt. Read the report that a restart will see.
        await client.UsageAsync(By, Until).WaitAsync(Until);
        var last = record.Broadcasts(copy.Id, "", long.MaxValue).Last(r => CopiesService.Member.Publications.Contains(r.Message.Message.Kind));
        using var fact = JsonDocument.Parse(last.Message.Message.Body);
        return Assert.IsType<CopyReturn>(fact.RootElement.GetProperty("return").Deserialize<CopyReturn>(JsonSerializerOptions.Web));
    }

    [Fact]
    public async Task A_key_replays_one_locked_branch_and_only_the_declared_ignored_file_reaches_setup()
    {
        await Write("/work/settings", "carried");
        await Write("/work/source", "never overwrite");
        var copy = await Take();
        Assert.Equal(("daoris/T1", Tip, "carried"), (copy.Branch, copy.Commit, setup));
        Assert.Equal(copy, await Take());
        var add = Assert.Single(runs, r => r.Arguments.Contains("add") && r.Arguments.Contains("worktree"));
        Assert.Contains("--lock", add.Arguments);
        Assert.Contains(copy.Branch, add.Arguments);
        Assert.Contains(runs, r => r.Arguments.Contains(Tip) && r.Arguments.Any(a => a.EndsWith(copy.Branch!, StringComparison.Ordinal)));
        Assert.All(runs, r =>
        {
            Assert.Contains("core.longpaths=true", r.Arguments);
            Assert.DoesNotContain(r.Environment.Keys, k => k.Equals("GIT_DIR", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("GIT_INDEX_FILE", r.Environment.Keys);
        });
        Assert.All(runs.Where(r => r.Arguments.Contains("rev-parse")), r => Assert.Equal("0", r.Environment["GIT_OPTIONAL_LOCKS"]));
        Assert.Equal("source", Encoding.UTF8.GetString((await files.ReadAsync(FilePath.Parse(copy.Path) / "source"))!));
    }

    [Fact]
    public async Task Setup_runs_with_the_profile_folders_the_host_handed_over_and_git_with_its_path_alone()
    {
        await Take();
        Assert.All(Handed, variable => Assert.Equal(variable.Value, setupEnvironment![variable.Key]));
        Assert.All(runs, git => Assert.Equal(["PATH"], git.Environment.Keys.Where(Handed.ContainsKey)));
        Assert.All(runs, git => Assert.Equal("/tools", git.Environment["PATH"]));
    }

    [Fact]
    public async Task A_detached_task_reads_the_branch_tip_without_creating_a_writer_branch()
    {
        var copy = await client.TakeAsync(Ask with { Detached = true }, "read", By, Until).WaitAsync(Until);
        Assert.Null(copy.Branch);
        Assert.Equal(Tip, copy.Commit);
        Assert.Contains(runs, r => r.Arguments.Contains("--detach") && r.Arguments.Contains(Tip));
        Assert.Null((await Give(copy)).Pending);
    }

    [Fact]
    public async Task Cancellation_after_commit_cannot_hide_the_lease_from_its_caller()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Until);
        record.HandedOff = cancel.Cancel;
        var copy = await client.TakeAsync(Ask, "handoff", By, cancel.Token).WaitAsync(Until);
        Assert.True(cancel.IsCancellationRequested);
        Assert.Null((await Give(copy)).Pending);
    }

    [Fact]
    public async Task A_take_queued_before_restart_cannot_create_a_checkout_for_a_dead_holder()
    {
        await Close();
        await using (var waiting = Microkernel.Open(record, clock, new([Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease))
        {
            var maker = waiting.Attach(waiting.Members[0]);
            await maker.SendAdmittedAsync(new(CopiesService.Take, Ask.Task)
            {
                Request = true, Deadline = By, Key = $"{CopiesService.Take}/{Ask.Task}",
                Body = JsonSerializer.Serialize(Ask, JsonSerializerOptions.Web),
            }).WaitAsync(Until);
        }
        await Open();
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Empty(branches);
    }

    [Fact]
    public async Task A_task_checkout_survives_the_Work_consumer_until_the_task_returns_it()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        await Write(copy.Path + "/progress", "first pass");
        await Close();
        await Open(work: true);
        var path = FilePath.Parse(copy.Path);
        Assert.Equal("first pass", Encoding.UTF8.GetString((await files.ReadAsync(path / "progress"))!));
        Assert.Null((await Give(copy)).Pending);
        Assert.Null(await files.StatAsync(path));
    }

    [Fact]
    public async Task Recovery_returns_a_lease_with_no_surviving_holder_and_saves_its_work()
    {
        var copy = await Take();
        dirty = true;
        await Close();
        await Open();
        Assert.Null(await files.StatAsync(admin));
        Assert.Contains(record.Broadcasts(copy.Id, "", long.MaxValue), row => row.Message.Message.Kind == "copies.returning@1");
        Assert.NotNull((await Give(copy)).Save);
        Assert.Contains($"refs/heads/{copy.Branch}", branches.Keys);
    }

    [Fact]
    public async Task An_ended_holder_releases_only_its_own_copy()
    {
        var live = await Take();
        var child = (await caller.SendAdmittedAsync(new(Kinds.ConsumerOpen, "holder") { Body = "{}" })).Made!.Value;
        await using var holder = kernel.Attach(child);
        var proof = await new CopyClient(holder).ProofAsync(Ask, Earlier, "proof", By, Until);
        await caller.SendAdmittedAsync(new(Kinds.ConsumerEnd, "holder") { Body = JsonSerializer.Serialize(new { consumer = child }) });
        await client.UsageAsync(By, Until);
        Assert.Null(await files.StatAsync(FilePath.Parse(proof.Path)));
        Assert.NotNull(await files.StatAsync(FilePath.Parse(live.Path)));
    }

    [Fact]
    public async Task Inspection_requires_the_same_held_detached_commit_with_no_index_or_file_changes()
    {
        var proof = await client.ProofAsync(Ask, Earlier, "inspect", By, Until);
        async Task<bool> Clean()
        {
            var answer = await caller.CallAsync(new("copies.inspect@1", proof.Id)
            {
                Request = true, Deadline = By, Body = JsonSerializer.Serialize(new { head = Tip }),
            }, cancel: Until);
            var message = Assert.IsType<Stored>(answer.Reply).Message;
            Assert.Equal(CopiesService.Done, message.Kind);
            return JsonElement.Parse(message.Body).GetProperty("clean").GetBoolean();
        }
        Assert.True(await Clean());
        dirty = true;
        Assert.False(await Clean());
        dirty = false;
        switched = "main";
        Assert.False(await Clean());
        switched = null;
        await Give(proof);
        Assert.False(await Clean());
    }

    [Fact]
    public async Task Proof_pins_an_ancestor_and_return_never_deletes_the_builders_branch()
    {
        var proof = await client.ProofAsync(Ask, Earlier, "check", By, Until).WaitAsync(Until);
        Assert.Equal(Earlier, proof.Commit);
        Assert.Contains(runs, r => r.Arguments.Contains("--detach") && r.Arguments.Contains(Earlier));
        var result = await Give(proof);
        Assert.Null(result.Pending);
        Assert.Null(result.Save);
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("-d"));
        Assert.Null(await files.StatAsync(FilePath.Parse(proof.Path)));
    }

    [Fact]
    public async Task Failed_save_keeps_the_checkout_and_restart_finishes_the_return_with_its_evidence()
    {
        var copy = await Take();
        dirty = true;
        await Write("/work/settings", "same");
        await Write(copy.Path + "/settings", "same");
        ignored = "settings\0node_modules/cache\0";
        fail = "update-ref";
        var waiting = await Give(copy);
        Assert.Contains("failed", waiting.Pending);
        Assert.Equal(waiting.Pending, Assert.Single((await client.UsageAsync(By, Until)).Returns).Pending);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("remove"));
        await Close();
        fail = null;
        await Open();
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
        var done = await Give(copy);
        Assert.Null(done.Pending);
        var saved = Assert.Single((await client.UsageAsync(By, Until)).Returns);
        Assert.Equal(done.Save, saved.Save);
        Assert.Null(saved.Pending);
        Assert.StartsWith($"refs/daoris/saves/{copy.Id}/", done.Save);
        Assert.Empty(done.AtRisk);
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("-d"));
    }

    [Fact]
    public async Task A_lock_names_its_path_and_another_occupant_cannot_inherit_the_pending_removal()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        var indexLock = admin / "index.lock";
        await Write(indexLock.Text, "held");
        Assert.Contains(indexLock.Text, (await Give(copy)).Pending);
        Assert.NotNull(await files.StatAsync(indexLock));
        await files.DeleteAsync(indexLock);
        var path = FilePath.Parse(copy.Path);
        beforeMove = async () =>
        {
            await files.MoveAsync(path, FilePath.Parse("/agent-home/aside"));
            files.CreateFolder(path);
        };
        Assert.NotNull((await Give(copy)).Pending);
        Assert.NotNull(await files.StatAsync(path));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("remove"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_nested_repository_survives_even_when_status_ignores_the_submodule(bool changed)
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        dirty = changed;
        var nested = FilePath.Parse(copy.Path) / "nested/.git";
        files.CreateFolder(nested);
        var result = await Give(copy);
        Assert.Contains("nested", result.Pending);
        Assert.NotNull(await files.StatAsync(nested));
    }

    [Theory]
    [InlineData("conflict")]
    [InlineData("status")]
    [InlineData("ls-files")]
    [InlineData("add")]
    [InlineData("save")]
    public async Task An_incomplete_snapshot_records_why_the_checkout_must_stay(string cause)
    {
        var copy = await Take();
        dirty = cause != "status";
        conflict = cause == "conflict";
        lostSave = cause == "save";
        warning = cause;
        var result = await Give(copy);
        Assert.Contains(cause, result.Pending, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("remove"));
    }

    [Fact]
    public async Task A_return_has_already_answered_when_the_save_begins()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        bool? answered = null;
        beforeMove = () =>
        {
            answered = record.Ending(record.Broadcasts(0, long.MaxValue).Last(m => m.Kind == CopiesService.Return).Seq) != null;
            return Task.CompletedTask;
        };
        Assert.Null((await Give(copy)).Pending);
        Assert.True(answered);
    }

    [Fact]
    public async Task A_subfolder_of_a_checkout_cannot_leave_a_worktree_registered_against_its_parent()
    {
        files.CreateFolder(FilePath.Parse("/work/sub"));
        await Assert.ThrowsAsync<CopyRefusedException>(() => client.TakeAsync(Ask with { Repository = "/work/sub" }, "sub", By, Until));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("add"));
    }

    [Fact]
    public async Task A_setup_that_switches_branches_at_the_same_commit_cannot_hand_out_the_wrong_checkout()
    {
        switched = "other";
        var why = await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Contains("branch", why.Message);
        Assert.Equal(0, (await client.UsageAsync(By, Until)).Bytes);
    }

    [Fact]
    public async Task A_replacement_with_the_original_git_file_is_never_cleanup_for_a_failed_setup()
    {
        duringSetup = async path =>
        {
            var aside = FilePath.Parse("/agent-home/aside");
            await files.MoveAsync(path, aside);
            files.CreateFolder(path);
            await files.MoveAsync(aside / ".git", path / ".git");
            await Write((path / "mine").Text, "replacement");
        };
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        await Close();
        await Open();
        Assert.NotNull(await files.StatAsync(FilePath.Parse("/agent-home/copies") / admin.Name / "mine"));
    }

    [Fact]
    public async Task Setup_cancellation_leaves_cleanup_its_own_deadline()
    {
        duringSetup = _ =>
        {
            clock.Now += FakeClock.Lease * 0.91;
            return Task.CompletedTask;
        };
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Equal(0, (await client.UsageAsync(By, Until)).Bytes);
        Assert.Null(await files.StatAsync(admin));
    }

    [Fact]
    public async Task An_ignored_folder_is_compared_file_by_file_without_counting_generated_output()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        var path = FilePath.Parse(copy.Path);
        files.CreateFolder(path / "config/node_modules");
        files.CreateFolder(FilePath.Parse("/work/config"));
        await Write("/work/config/same", "abc");
        await Write("/work/config/different", "abc");
        await Write(copy.Path + "/config/same", "abc");
        await Write(copy.Path + "/config/different", "def");
        await Write(copy.Path + "/config/node_modules/dep", "generated");
        ignored = "config/\0";
        var done = await Give(copy);
        Assert.Equal(["config/different"], done.AtRisk);
        Assert.NotNull(done.Pending);
        Assert.NotNull(await files.StatAsync(path / "config/different"));
    }

    [Fact]
    public async Task A_blocked_move_cannot_let_a_stale_snapshot_destroy_later_edits()
    {
        var copy = await Take();
        var blocked = FilePath.Parse(copy.Path + ".trash");
        files.CreateFolder(blocked);
        Assert.NotNull((await Give(copy)).Pending);
        dirty = true;
        await Write(copy.Path + "/file", "added during the hold");
        await files.DeleteAsync(blocked);
        var done = await Give(copy);
        Assert.Null(done.Pending);
        Assert.StartsWith($"refs/daoris/saves/{copy.Id}/", done.Save);
    }

    [Fact]
    public async Task A_retry_cannot_unregister_a_repository_with_submodule_history()
    {
        var copy = await Take();
        fail = "remove";
        Assert.NotNull((await Give(copy)).Pending);
        fail = null;
        files.CreateFolder(admin / "modules");
        Assert.Contains("modules", (await Give(copy)).Pending);
        Assert.NotNull(await files.StatAsync(admin / "modules"));
    }

    [Fact]
    public async Task Restart_after_move_only_retires_the_original_registration_and_keeps_the_return_report()
    {
        var copy = await Take();
        dirty = true;
        fail = "remove";
        var first = await Give(copy);
        Assert.NotNull(first.Pending);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
        await Close();
        fail = null;
        await Open();
        var done = await Give(copy);
        Assert.Null(done.Pending);
        Assert.NotNull(first.Save);
        Assert.Equal(first.Save, done.Save);
        Assert.Null(await files.StatAsync(admin));
    }

    [Fact]
    public async Task Failed_add_leaves_only_its_own_branch_to_retire_even_if_cleanup_was_interrupted()
    {
        fail = "add";
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Contains("refs/heads/daoris/T1", branches.Keys);
        await Close();
        fail = null;
        await Open();
        Assert.Empty(branches);
        Assert.Contains(runs, r => r.Arguments.Contains("-d") && r.Arguments.Contains(Tip));
    }

    [Theory]
    [InlineData("daoris/T1.2", "refs/heads/daoris/T1")]
    [InlineData("daoris/T1.3", "refs/heads/daoris/T1", "refs/heads/daoris/T1.2")]
    [InlineData("daoris/T1.2", "refs/heads/daoris/T1/x")]
    public async Task A_take_beside_branches_an_earlier_home_left_makes_the_first_free_name_and_leaves_them_untouched(
        string expected, params string[] left)
    {
        // A fresh home restarts the record's numbers, so its task ids can name a branch an earlier home kept.
        foreach (var branch in left) branches.Add(branch, "an earlier home");
        var copy = await Take();
        Assert.Equal(expected, copy.Branch);
        Assert.Contains($"refs/heads/{copy.Branch}", branches.Keys);
        var add = Assert.Single(runs, r => r.Arguments.Contains("add") && r.Arguments.Contains("worktree"));
        Assert.Equal(copy.Branch, add.Arguments[^1]);
        Assert.All(left, branch => Assert.Equal("an earlier home", branches[branch]));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("-d"));
    }

    [Fact]
    public async Task A_branch_made_between_the_check_and_the_create_refuses_the_take_and_the_next_take_passes_it()
    {
        const string raced = "refs/heads/daoris/T1";
        appears = raced;
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Equal("another writer", branches[raced]);
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("-d"));
        Assert.Equal("daoris/T1.2", (await client.TakeAsync(Ask, "again", By, Until).WaitAsync(Until)).Branch);
        Assert.Equal("another writer", branches[raced]);
    }

    [Fact]
    public async Task Each_save_clears_abandoned_private_indexes_and_its_own_even_on_failure()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        dirty = true;
        ignored = "local-only\0";
        await Write(copy.Path + "/local-only", "mine");
        string Index() => runs.Last(r => r.Arguments.Contains("read-tree")).Environment["GIT_INDEX_FILE"];
        Assert.NotNull((await Give(copy)).Save);
        var first = Index();
        Assert.Null(await files.StatAsync(FilePath.Parse(first)));
        await Write(first, "stale");
        await Write(first + ".lock", "interrupted");
        await Write((admin / "index").Text, "staged");
        warning = "add";
        Assert.Contains("add", (await Give(copy)).Pending);
        Assert.NotEqual(first, Index());
        foreach (var leftover in new[] { first, first + ".lock", Index() })
            Assert.Null(await files.StatAsync(FilePath.Parse(leftover)));
        Assert.NotNull(await files.StatAsync(admin / "index"));
    }

    [Fact]
    public async Task Retrying_a_save_never_replaces_its_predecessor()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        dirty = true;
        ignored = ".unique\0";
        await Write(copy.Path + "/.unique", "local");
        var first = await Give(copy);
        Assert.NotNull(first.Pending);
        await files.DeleteAsync(FilePath.Parse(copy.Path) / ".unique");
        ignored = "";
        var next = await Give(copy);
        Assert.Null(next.Pending);
        Assert.NotEqual(first.Save, next.Save);
        foreach (var save in new[] { first.Save, next.Save })
        {
            Assert.NotNull(save);
            Assert.Equal(Earlier, saves.GetValueOrDefault(save));
        }
    }

    [Fact]
    public async Task A_consumer_copy_is_returned_whole_with_its_ignored_output_and_carried_files_when_it_is_given_back()
    {
        await Write("/work/settings", "carried");
        ignored = "settings\0";
        var copy = await Take();
        ignored = "settings\0bin/\0";
        files.CreateFolder(FilePath.Parse(copy.Path + "/bin"));
        await Write(copy.Path + "/bin/out", "build output");
        await Write(copy.Path + "/settings", "changed");
        var result = await Give(copy);
        Assert.Null(result.Pending);
        Assert.Empty(result.AtRisk);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task A_consumer_copy_with_ignored_output_and_carried_files_is_removed_when_its_consumer_ends()
    {
        await Write("/work/settings", "carried");
        ignored = "settings\0";
        var child = (await caller.SendAdmittedAsync(new(Kinds.ConsumerOpen, "holder") { Body = "{}" })).Made!.Value;
        await using var holder = kernel.Attach(child);
        var proof = await new CopyClient(holder).ProofAsync(Ask, Earlier, "proof", By, Until);
        ignored = "settings\0bin/\0";
        files.CreateFolder(FilePath.Parse(proof.Path + "/bin"));
        await Write(proof.Path + "/bin/out", "build output");
        await Write(proof.Path + "/settings", "changed");
        await caller.SendAdmittedAsync(new(Kinds.ConsumerEnd, "holder") { Body = JsonSerializer.Serialize(new { consumer = child }) });
        await client.UsageAsync(By, Until);
        Assert.Null(await files.StatAsync(FilePath.Parse(proof.Path)));
    }

    [Fact]
    public async Task A_consumer_copy_with_ignored_output_and_carried_files_is_removed_at_the_next_open_after_a_restart()
    {
        await Write("/work/settings", "carried");
        ignored = "settings\0";
        var copy = await Take();
        ignored = "settings\0bin/\0";
        files.CreateFolder(FilePath.Parse(copy.Path + "/bin"));
        await Write(copy.Path + "/bin/out", "build output");
        await Close();
        await Open();
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
        Assert.Null((await Give(copy)).Pending);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task A_repository_inside_ignored_output_is_returned_with_a_consumer_copy_and_kept_with_a_task_copy(bool task, bool returned)
    {
        if (task) { await Close(); await Open(work: true); }
        var copy = await Take();
        ignored = "node_modules/\0";
        var nested = FilePath.Parse(copy.Path) / "node_modules/pkg/.git";
        files.CreateFolder(nested);
        var result = await Give(copy);
        Assert.Equal(returned, result.Pending is null);
        Assert.Equal(returned, await files.StatAsync(nested) is null);
    }

    [Fact]
    public async Task A_consumer_copy_still_stays_pending_for_a_populated_submodule()
    {
        var copy = await Take();
        files.CreateFolder(FilePath.Parse(copy.Path) / "nested/.git");
        var result = await Give(copy);
        Assert.Contains("nested", result.Pending);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task What_a_task_copy_was_brought_is_kept_across_a_restart()
    {
        await Close();
        await Open(work: true);
        await Write("/work/settings", "carried");
        ignored = "settings\0";
        var copy = await Take();
        await Write(copy.Path + "/settings", "changed since");
        await Close();
        await Open(work: true);
        var result = await Give(copy);
        Assert.Null(result.Pending);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task A_set_up_folder_past_the_listing_budget_is_one_entry_so_a_writer_file_in_it_is_not_at_risk()
    {
        await Close();
        await Open(1 << 20, work: true);
        ignored = "bin/\0";
        duringSetup = async path =>
        {
            files.CreateFolder(path / "bin");
            for (var i = 0; i <= 5000; i++) await Write((path / $"bin/out{i}").Text, "set-up output");
        };
        var copy = await Take();
        await Write(copy.Path + "/bin/mine", "writer's work");
        var result = await Give(copy);
        Assert.Null(result.Pending);
    }

    [Fact]
    public async Task Set_up_folders_each_under_the_listing_limit_keep_a_writer_file_beside_them_at_risk()
    {
        await Close();
        await Open(1 << 20, work: true);
        ignored = "bin/\0obj/\0";
        duringSetup = async path =>
        {
            files.CreateFolder(path / "bin");
            files.CreateFolder(path / "obj");
            for (var i = 0; i < 3000; i++)
            {
                await Write((path / $"bin/out{i}").Text, "set-up output");
                await Write((path / $"obj/out{i}").Text, "set-up output");
            }
        };
        var copy = await Take();
        await Write(copy.Path + "/obj/mine", "writer's work");
        ignored = "bin/\0obj/\0";
        var result = await Give(copy);
        Assert.Contains("Ignored files outside the save", result.Pending);
        Assert.Equal(["obj/mine"], result.AtRisk);
    }

    [Fact]
    public async Task A_task_copy_keeps_a_file_its_writer_made_with_its_reason()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        ignored = "mine\0";
        await Write(copy.Path + "/mine", "writer's work");
        var result = await Give(copy);
        Assert.Contains("Ignored files outside the save", result.Pending);
        Assert.Equal(["mine"], result.AtRisk);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task Carried_files_and_set_up_output_alone_do_not_keep_a_task_copy()
    {
        await Close();
        await Open(work: true);
        await Write("/work/settings", "carried");
        ignored = "settings\0";
        duringSetup = async path =>
        {
            ignored = "settings\0bin/\0";
            files.CreateFolder(path / "bin");
            await Write((path / "bin/out").Text, "set-up output");
        };
        var copy = await Take();
        await Write(copy.Path + "/settings", "changed since");
        var result = await Give(copy);
        Assert.Null(result.Pending);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task A_file_the_writer_adds_to_a_folder_the_set_up_made_stays_at_risk()
    {
        await Close();
        await Open(work: true);
        ignored = "bin/\0";
        duringSetup = async path =>
        {
            files.CreateFolder(path / "bin");
            await Write((path / "bin/out").Text, "set-up output");
        };
        var copy = await Take();
        await Write(copy.Path + "/bin/mine", "writer's work");
        var result = await Give(copy);
        Assert.Contains("Ignored files outside the save", result.Pending);
        Assert.Equal(["bin/mine"], result.AtRisk);
    }

    [Fact]
    public async Task Set_up_output_beside_a_carried_file_in_an_ignored_folder_does_not_keep_a_task_copy()
    {
        await Close();
        await Open(work: true);
        declared = "cfg/settings";
        files.CreateFolder(FilePath.Parse("/work/cfg"));
        await Write("/work/cfg/settings", "carried");
        ignored = "cfg/\0";
        duringSetup = path => Write((path / "cfg/generated").Text, "set-up output");
        var copy = await Take();
        var result = await Give(copy);
        Assert.Null(result.Pending);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task A_carried_file_in_an_ignored_folder_does_not_hide_the_writers_files_there()
    {
        await Close();
        await Open(work: true);
        declared = "cfg/settings";
        files.CreateFolder(FilePath.Parse("/work/cfg"));
        await Write("/work/cfg/settings", "carried");
        ignored = "cfg/\0";
        var copy = await Take();
        await Write(copy.Path + "/cfg/mine", "writer's work");
        var result = await Give(copy);
        Assert.Contains("Ignored files outside the save", result.Pending);
        Assert.Equal(["cfg/mine"], result.AtRisk);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
    }

    [Fact]
    public async Task A_proof_must_name_a_commit_reachable_from_its_source_branch()
    {
        fail = "merge-base";
        await Assert.ThrowsAsync<CopyRefusedException>(() => client.ProofAsync(Ask, Earlier, "other", By, Until));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("add"));
    }

    [Fact]
    public async Task Growth_counts_at_the_next_request_and_a_refused_creation_frees_the_queue()
    {
        var copy = await Take();
        var held = (await client.UsageAsync(By, Until)).Bytes;
        await Write(copy.Path + "/output", new string('x', 1024));
        var usage = await client.UsageAsync(By, Until);
        Assert.Equal(held + 1024, usage.Bytes);
        var full = await Assert.ThrowsAsync<CopyRefusedException>(() => Take("T2"));
        Assert.Contains(usage.Bytes.ToString(), full.Message);
        Assert.Contains(usage.Budget.ToString(), full.Message);
        Assert.Null((await Give(copy)).Pending);
        fail = "add";
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take("T3"));
        fail = null;
        Assert.Equal("daoris/T4", (await Take("T4")).Branch);
    }

    [Fact]
    public async Task A_task_copy_that_fails_before_it_is_held_is_returned_whole_even_with_set_up_output()
    {
        await Close();
        await Open(1, work: true);
        ignored = "out.txt\0";
        duringSetup = path => Write((path / "out.txt").Text, "set-up output");
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Equal(0, (await client.UsageAsync(By, Until)).Bytes);
        Assert.Contains(runs, r => r.Arguments.Contains("remove"));
    }

    [Fact]
    public async Task A_copy_that_would_cross_the_budget_is_removed_before_it_is_ever_handed_out()
    {
        await Close();
        await Open(1);
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Equal(0, (await client.UsageAsync(By, Until)).Bytes);
        Assert.Contains(runs, r => r.Arguments.Contains("remove"));
    }

    Task Write(string path, string text) => files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text)).AsTask();

    static readonly string Change = new('c', 40), Content = new('d', 40);
    string? changed, merged, conflicting;

    [Fact]
    public async Task Stopping_preparation_ends_the_git_process_that_owns_the_merge()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = "src/a";
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Until);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var killed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        holdMerge = async token =>
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token, Until);
            started.TrySetResult();
            try { await new TaskCompletionSource().Task.WaitAsync(wait.Token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { killed.TrySetResult(); throw; }
        };
        var preparing = new CopyClient(delivery).PrepareAsync(copy.Id, Change, Tip, new([], []), "cancel", By, stop.Token);
        await started.Task.WaitAsync(Until);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparing);
        await killed.Task.WaitAsync(Until);
    }

    Func<CancellationToken, Task>? holdMerge;
    string? basis;
    Dictionary<string, string>? entries;

    const string Generated = "docs/decisions/README.md";

    // An entry is the blob a revision holds at the generated path; "" is absence.
    // The line has moved when its entry differs from the merge base's.
    [Theory]
    [InlineData("a", "a", "t", false, false)]   // only the task changed it: the task's entry
    [InlineData("a", "a", "", false, false)]    // only the task deleted it
    [InlineData("a", "a", "t", true, false)]    // the line moved elsewhere, not here: the task's entry
    [InlineData("a", "a", "", true, false)]     // the line moved elsewhere, the task deleted it: absence
    [InlineData("", "", "t", false, false)]     // only the task added it: the task's entry
    [InlineData("", "", "t", true, false)]      // the line moved elsewhere, the task added it: the task's entry
    // Only the line changed it: the line's entry. Real Git lists such a path only when it carries an edit across a rename,
    // which is why the fake has to force it into the diff. When the line has not moved, its head and the merge base are one key.
    [InlineData("a", "l", "a", true, true)]
    [InlineData("a", "", "a", true, true)]      // only the line deleted it
    [InlineData("a", "l", "t", true, true)]     // both changed it: the line's entry
    [InlineData("a", "", "t", true, true)]      // the line deleted it, the task changed it: absence
    [InlineData("a", "l", "", true, true)]      // the task deleted it, the line changed it: the line's entry
    [InlineData("a", "", "", true, true)]       // both deleted it: both changed it, the line's absence
    public async Task A_generated_path_takes_the_lines_entry_only_when_the_line_changed_it(
        string before, string line, string task, bool moved, bool takesLine)
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = Generated;
        merged = moved ? "moved" : null;
        var mergeBase = Tip;
        basis = mergeBase;
        entries = new() { [mergeBase] = before, [moved ? Earlier : Tip] = line, [Change] = task };
        var result = await new CopyClient(delivery).PrepareAsync(copy.Id, Change, moved ? Earlier : Tip, new([Generated], []), "prepare", By, Until);
        var updated = runs.Where(r => r.Arguments.Contains("update-index")).ToList();
        Assert.Equal(takesLine, updated.Count > 0);
        if (takesLine) Assert.Equal(line == "", updated.Any(r => r.Arguments.Contains("--force-remove")));
        if (takesLine && line != "") Assert.Contains(updated, r => r.Arguments.Contains(line));
        if (!moved) Assert.DoesNotContain(runs, r => r.Arguments.Contains("commit-tree"));
        Assert.True(result.State == "ready", result.State + ": " + result.Reason);
    }

    // Git can list a generated path as a conflict while the line's entry is still the merge base's (a rename's destination,
    // an add the line has no entry for): the line changed nothing there, so the task's entry stands, as it does without a conflict.
    [Theory]
    [InlineData("", "", "t")]
    [InlineData("a", "a", "t")]
    [InlineData("a", "a", "")]
    public async Task A_conflicted_generated_path_the_line_left_as_it_was_keeps_the_tasks_entry(string before, string line, string task)
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = Generated;
        merged = "moved";
        conflicting = Generated;
        basis = Tip;
        entries = new() { [Tip] = before, [Earlier] = line, [Change] = task };
        var result = await new CopyClient(delivery).PrepareAsync(copy.Id, Change, Earlier, new([Generated], []), "prepare", By, Until);
        Assert.True(result.State == "ready", result.State + ": " + result.Reason);
        var updated = runs.Single(r => r.Arguments.Contains("update-index"));
        Assert.Equal(task == "", updated.Arguments.Contains("--force-remove"));
        if (task != "") Assert.Contains(task, updated.Arguments);
    }

    [Fact]
    public async Task A_changed_task_tip_reports_movement_before_preparation()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = "src/a";
        var result = await new CopyClient(delivery).PrepareAsync(copy.Id, Earlier, Tip, new([], []), "prepare", By, Until);
        Assert.Equal("moved", result.State);
    }

    [Fact]
    public async Task An_identical_result_before_launch_is_nothing_to_land_even_with_a_different_candidate()
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = "src/a";
        merged = "landed";
        var proof = await new CopyClient(delivery).PrepareAsync(copy.Id, Change, Earlier, new([], []), "already", By, Until);
        Assert.Equal("notLanded", proof.State);
        Assert.Null((await Give(copy)).Pending);
        Assert.Contains("refs/heads/" + copy.Branch, branches.Keys);
    }

    [Theory]
    [InlineData("daoris.json", "person")]
    [InlineData("daoris.lock", "person")]
    [InlineData("", "notLanded")]
    [InlineData("src/a", "ready")]
    public async Task Configuration_and_empty_patches_are_never_prepared(string path, string expected)
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = path;
        var land = new CopyClient(delivery);
        var result = await land.PrepareAsync(copy.Id, Change, Tip, new(["*.lock"], []), "prepare", By, Until);
        Assert.Equal(expected, result.State);
        if (expected == "person") Assert.Contains(path, result.Paths);
    }

    [Theory]
    [InlineData("landed")]
    [InlineData("unknown")]
    [InlineData("notLanded")]
    public async Task Only_a_content_proof_authorizes_removing_the_same_tip_after_return(string outcome)
    {
        await Close();
        await Open(work: true);
        var copy = await Take();
        changed = "src/a";
        var land = new CopyClient(delivery);
        var ready = await land.PrepareAsync(copy.Id, Change, Tip, new([], []), "prepare", By, Until);
        Assert.Equal("ready", ready.State);
        merged = outcome;
        var proof = await land.LandedAsync(copy.Id, Change, Tip, "proof", By, Until);
        Assert.Equal(outcome, proof.State);
        if (outcome == "landed") Assert.Equal("content", JsonSerializer.SerializeToElement(proof, JsonSerializerOptions.Web).GetProperty("proof").GetString());
        if (outcome == "unknown") Assert.Equal(["src/a b"], proof.Paths);
        Assert.Contains("refs/heads/" + copy.Branch, branches.Keys);
        await Close();
        await Open(work: true);
        Assert.Null((await Give(copy)).Pending);
        Assert.Equal(outcome != "landed", branches.ContainsKey("refs/heads/" + copy.Branch));
        if (outcome == "landed") Assert.Contains(runs, r => r.Arguments.Contains("-d") && r.Arguments.Contains(Change));
    }

    // Only git changes the registration. The fake sees the same argv, pipes, working folder and environment as the real program.
    async Task<int> Git(ProgramIo io, CancellationToken killed)
    {
        runs.Add(io);
        var args = io.Arguments.ToArray();
        while (args[0] == "-c") args = args[2..];
        if (warning == args[0]) await io.Error.WriteAsync(Encoding.UTF8.GetBytes($"warning: {warning} could not open directory"), killed);
        if (fail is not null && (args.Contains(fail) || fail == "add" && args.Contains("-d")))
        {
            await io.Error.WriteAsync("failed"u8.ToArray(), killed);
            return 1;
        }
        var output = "";
        var code = 0;
        switch (args)
        {
            case ["hash-object", ..]: return await processes.HashObject(io, killed);
            case ["rev-parse", ..] when changed is not null && !args.Contains("--abbrev-ref") && !args[^1].StartsWith("refs/daoris/", StringComparison.Ordinal):
                var value = args[^1];
                output = value.Contains("daoris/T1") || value == "HEAD" ? Change :
                    value.Contains("refs/heads/main") ? merged is null ? Tip : Earlier :
                    value.StartsWith(Change, StringComparison.Ordinal) && changed != "" ? Content : Tip;
                break;
            case ["merge-base", "--is-ancestor", ..] when changed is not null: return 1;
            case ["merge-base", ..] when changed is not null: output = basis ?? Tip; break;
            case [.., "ls-tree", _, var rev, "--", var entryPath] when entries is not null:
                output = entries.GetValueOrDefault(rev, "") is { Length: > 0 } sha ? $"100644 blob {sha}\t{entryPath}" : "";
                break;
            case [.., "update-index", _] or [.., "update-index", _, _] or [.., "update-index", _, _, _] or ["update-index", ..]: break;
            case ["diff", ..] when changed is not null: output = changed.Length == 0 ? "" : changed + "\0"; break;
            case ["merge-tree", ..]:
                if (holdMerge is not null) await holdMerge(killed);
                code = merged == "unknown" || conflicting is not null ? 1 : 0;
                output = (merged == "landed" || changed == "" ? Tip : Content) + "\0" + (code == 1 ? (conflicting ?? "src/a b") + "\0" : "");
                break;
            case ["worktree", "add", .., var place, _]:
                var slot = FilePath.Parse(place);
                admin = FilePath.Parse("/work/.git/worktrees") / slot.Name;
                files.CreateFolder(admin);
                files.CreateFolder(slot);
                await Write((slot / ".git").Text, $"gitdir: {admin}\n");
                await Write((admin / "gitdir").Text, $"{slot}/.git\n");
                await Write((admin / "locked").Text, args[Array.IndexOf(args, "--reason") + 1]);
                await Write((slot / "source").Text, "source");
                break;
            case ["worktree", "remove", ..]:
                await files.DeleteAsync(admin, true, killed);
                break;
            case ["rev-parse", "--abbrev-ref", "HEAD"]:
                var made = runs.Last(r => r.Arguments.Contains("worktree") && r.Arguments.Contains("add")).Arguments;
                output = switched ?? (made.Contains("--detach") ? "HEAD" : made[^1]);
                break;
            case ["rev-parse", ..] when args[^1].StartsWith("refs/daoris/saves/", StringComparison.Ordinal):
                if (!saves.TryGetValue(args[^1].Split('^')[0], out var saved)) return 1;
                output = lostSave ? Tip : saved;
                break;
            case ["rev-parse", ..]:
                output = args.Contains("HEAD") && runs.LastOrDefault(r => r.Arguments.Contains("--detach")) is { } detached
                    ? detached.Arguments[^1] : Tip;
                break;
            case ["patch-id", ..]:
                await io.Input.CopyToAsync(Stream.Null, killed);
                output = "patch id";
                break;
            case ["diff", ..]: output = patchText; break;
            case ["ls-tree", ..]: output = "daoris.json"; break;
            case ["show", ..]:
                output = $$$"""{"copies":{"carry":["{{{declared}}}","source","../outside"],"setup":["prepare"]}}""";
                break;
            case ["check-ignore", ..]: return args[^1] == declared ? 0 : 1;
            case ["ls-files", ..] when args.Contains("--ignored"):
                output = ignored;
                if (beforeMove is not null) await beforeMove();
                break;
            case ["ls-files", ..] when args.Contains("--stage"):
                if (await files.StatAsync(io.WorkingFolder / "nested/.git") is not null)
                    output = $"H 160000 {Tip} 0\tnested\0";
                break;
            case ["ls-files", ..] when args.Contains("--unmerged"):
                if (conflict) output = $"100644 {Tip} 1\tfile\0";
                break;
            case ["status", ..]: output = dirty ? "?? file\0" : ""; break;
            case ["show-ref", "--verify", "--quiet", ..]: return branches.ContainsKey(args[^1]) ? 0 : 1;
            case ["for-each-ref", .., var pattern]:
                output = string.Join('\n', branches.Keys.Where(k => k == pattern || k.StartsWith(pattern + "/", StringComparison.Ordinal)));
                if (appears == pattern) (branches[pattern], appears) = ("another writer", null);
                break;
            case ["update-ref", ..] when args.Contains("--create-reflog"):
                // Git refuses a branch beside a ref inside its name or a ref its name holds.
                if (branches.Keys.Any(k => k.StartsWith(args[^3] + "/", StringComparison.Ordinal) || args[^3].StartsWith(k + "/", StringComparison.Ordinal)))
                    return 1;
                return branches.TryAdd(args[^3], args[Array.IndexOf(args, "-m") + 1]) ? 0 : 1;
            case ["reflog", ..]: output = branches.GetValueOrDefault(args[^1]) ?? ""; break;
            case ["update-ref", ..] when args.Contains("-d"): branches.Remove(args[^2]); break;
            case ["update-ref", .., var reference, var target, var expected] when reference.StartsWith("refs/daoris/saves/", StringComparison.Ordinal):
                if (saves.GetValueOrDefault(reference, new string('0', Tip.Length)) != expected) return 1;
                saves[reference] = target;
                break;
            case ["update-ref", "--no-deref", "--stdin", "-z"]: await io.Input.CopyToAsync(Stream.Null, killed); break;
            case ["update-ref", ..]: return 1;
            case ["read-tree", ..]:
                if (io.Environment.TryGetValue("GIT_INDEX_FILE", out var index)) await Write(index, "private");
                break;
            case ["write-tree", ..] or ["commit-tree", ..]: output = Earlier; break;
            case ["merge-base", ..] or ["worktree", "list" or "unlock", ..] or
                 ["ls-files", ..] or ["add", ..] or ["check-ref-format", ..]: break;
            default: throw new InvalidOperationException(string.Join(' ', args));
        }
        await io.Output.WriteAsync(Encoding.UTF8.GetBytes(output), killed);
        return code;
    }
}
