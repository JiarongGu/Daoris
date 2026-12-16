using System.Text;
using Daoris.Hal;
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
    readonly SqliteStore record = new(":memory:");
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(20));
    readonly List<ProgramIo> runs = [];
    Microkernel kernel = null!;
    Task services = null!;
    CopyClient client = null!;
    string? fail, setup, switched;
    string ignored = "";
    bool dirty, branchGone;
    Func<Task>? beforeMove;
    FilePath admin;
    CancellationToken Until => bound.Token;
    DateTimeOffset By => clock.Now + FakeClock.Lease;

    public async Task InitializeAsync()
    {
        files.CreateFolder(FilePath.Parse("/work/.git/worktrees"));
        await Open();
    }

    async Task Open(long budget = 1024)
    {
        kernel = Microkernel.Open(record, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);
        var processes = new FakeProcesses(files)
        {
            Clock = clock,
            RequiredEnvironment = new Dictionary<string, string> { ["git_dir"] = "/work/other", ["GIT_INDEX_FILE"] = "/work/index" },
        };
        processes.Register("git", Git);
        processes.Register("prepare", async (io, ct) =>
        {
            setup = Encoding.UTF8.GetString(await files.ReadAsync(io.WorkingFolder / "settings", ct) ?? []);
            return 0;
        });
        var hal = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), files, processes, null, 2, FakeClock.Lease, clock, Until);
        var platform = hal.RunAsync();
        var copies = await CopiesService.OpenAsync(kernel.Attach(kernel.Members[1]), "/agent-home", budget, FakeClock.Lease, clock, Until);
        services = Task.WhenAll(platform, copies.RunAsync());
        client = new(kernel.Attach(kernel.Members[2]));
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
    Task<CopyReturn> Give(CopyLease copy) => client.ReturnAsync(copy.Id, By, Until).WaitAsync(Until);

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
        Assert.Contains(Tip, add.Arguments);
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
        ignored = "settings\0other\0node_modules/cache\0";
        await Write(copy.Path + "/other", "unique");
        fail = "update-ref";
        var waiting = await Give(copy);
        Assert.Contains("failed", waiting.Pending);
        Assert.NotNull(await files.StatAsync(FilePath.Parse(copy.Path)));
        Assert.DoesNotContain(runs, r => r.Arguments.Contains("remove"));
        await Close();
        fail = null;
        await Open();
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
        var done = await Give(copy);
        Assert.Null(done.Pending);
        Assert.Equal($"refs/daoris/saves/{copy.Id}", done.Save);
        Assert.Equal(["other"], done.AtRisk);
        Assert.Contains(runs, r => r.Arguments.Contains("-d") && r.Arguments.Contains("refs/heads/" + copy.Branch) && r.Arguments.Contains(Tip));
    }

    [Fact]
    public async Task A_lock_names_its_path_and_another_occupant_cannot_inherit_the_pending_removal()
    {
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

    [Fact]
    public async Task A_nested_repository_cannot_be_deleted_on_the_strength_of_a_gitlink()
    {
        var copy = await Take();
        dirty = true;
        var nested = FilePath.Parse(copy.Path) / "nested/.git";
        files.CreateFolder(nested);
        var result = await Give(copy);
        Assert.Contains("nested", result.Pending);
        Assert.NotNull(await files.StatAsync(nested));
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
    public async Task An_ignored_folder_is_compared_file_by_file_without_counting_generated_output()
    {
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
        Assert.Null(done.Pending);
        Assert.Equal(["config/different"], done.AtRisk);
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
        Assert.Equal($"refs/daoris/saves/{copy.Id}", done.Save);
    }

    [Fact]
    public async Task Restart_after_move_only_retires_the_original_registration_and_keeps_the_return_report()
    {
        var copy = await Take();
        ignored = ".env\0";
        await Write(copy.Path + "/.env", "local");
        fail = "remove";
        var first = await Give(copy);
        Assert.NotNull(first.Pending);
        Assert.Null(await files.StatAsync(FilePath.Parse(copy.Path)));
        await Close();
        fail = null;
        await Open();
        var done = await Give(copy);
        Assert.Null(done.Pending);
        Assert.Equal([".env"], done.AtRisk);
        Assert.Null(await files.StatAsync(admin));
    }

    [Fact]
    public async Task An_interrupted_branch_delete_needs_no_second_delete_when_the_ref_is_already_gone()
    {
        var copy = await Take();
        fail = "-d";
        Assert.NotNull((await Give(copy)).Pending);
        branchGone = true;
        Assert.Null((await Give(copy)).Pending);
        Assert.Single(runs, r => r.Arguments.Contains("-d"));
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
    public async Task A_copy_that_would_cross_the_budget_is_removed_before_it_is_ever_handed_out()
    {
        await Close();
        await Open(1);
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take());
        Assert.Equal(0, (await client.UsageAsync(By, Until)).Bytes);
        Assert.Contains(runs, r => r.Arguments.Contains("remove"));
    }

    Task Write(string path, string text) => files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text)).AsTask();

    // Only git changes the registration. The fake sees the same argv, pipes, working folder and environment as the real program.
    async Task<int> Git(ProgramIo io, CancellationToken killed)
    {
        runs.Add(io);
        var args = io.Arguments.ToArray();
        while (args[0] == "-c") args = args[2..];
        if (fail is not null && args.Contains(fail))
        {
            await io.Error.WriteAsync("failed"u8.ToArray(), killed);
            return 1;
        }
        var output = "";
        switch (args)
        {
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
                output = switched ?? (made.Contains("--detach") ? "HEAD" : made[^3]);
                break;
            case ["rev-parse", ..]:
                output = args.Contains("HEAD") && runs.Any(r => r.Arguments.Contains("--detach")) ? Earlier : Tip;
                break;
            case ["ls-tree", ..]: output = "daoris.json"; break;
            case ["show", ..]:
                output = """{"copies":{"carry":["settings","source","../outside"],"setup":["prepare"]}}""";
                break;
            case ["check-ignore", ..]: return args[^1] == "settings" ? 0 : 1;
            case ["ls-files", ..] when args.Contains("--ignored"):
                output = ignored;
                if (beforeMove is not null) await beforeMove();
                break;
            case ["ls-files", ..] when args.Contains("--stage"):
                if (await files.StatAsync(io.WorkingFolder / "nested/.git") is not null)
                    output = $"160000 {Tip} 0\tnested\0";
                break;
            case ["status", ..]: output = dirty ? "?? file\0" : ""; break;
            case ["show-ref", "--verify", "--quiet", ..]: return branchGone ? 1 : 0;
            case ["write-tree", ..] or ["commit-tree", ..]: output = Earlier; break;
            case ["merge-base", ..] or ["worktree", "list" or "unlock", ..] or ["update-ref", ..] or
                 ["ls-files", ..] or ["add", ..] or ["read-tree", ..] or ["check-ref-format", ..]: break;
            default: throw new InvalidOperationException(string.Join(' ', args));
        }
        await io.Output.WriteAsync(Encoding.UTF8.GetBytes(output), killed);
        return 0;
    }
}
