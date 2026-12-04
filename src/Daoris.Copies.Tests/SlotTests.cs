using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Kernel.Tests;
using Xunit;

namespace Daoris.Copies.Tests;

public class SlotTests
{
    static readonly RepoId Id = new("r");

    [Fact]
    public async Task A_holder_that_takes_the_same_branch_again_is_given_the_slot_it_holds_and_never_a_second()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var first = await copies.TakeAsync(new CopyRequest(Id, "work", "main", "session"), CancellationToken.None);
        rig.Machine.Disk = 1;   // no new slot is made now: a second would wait for the one there is
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        var again = await copies.TakeAsync(new CopyRequest(Id, "work", "main", "session"), bound.Token);

        Assert.Equal((first.Id, first.Path), (again.Id, again.Path));
        await copies.ReturnAsync(again, CancellationToken.None);   // one return frees it: nothing else holds it
        await copies.TakeAsync(new CopyRequest(Id, "other", "main", "next"), bound.Token);
    }

    /// <summary>A scratch repository (the line `main`, `dep` ignored) with the slots' root and fact-log folder beside it.</summary>
    sealed class Rig : IDisposable
    {
        public readonly Scratch Scratch = new();
        public readonly Repo Repo;

        public Rig()
        {
            Repo = new Repo(Scratch);
            Repo.Commit(".gitignore", "dep\n", "ignore");
            Repo.Commit("a.txt", "one\n", "base");
            Scheduler = new Scheduler(Machine, Clock);
        }

        /// <summary>What the machine reads, which a test sets, and the one scheduler the copies ask.</summary>
        public readonly TestMachine Machine = new();
        public readonly FakeClock Clock = new();
        public readonly Scheduler Scheduler;

        public string Root => Scratch.Sub("copies");
        public string State => Scratch.Sub("state");

        /// <summary>A new instance over the same folders: what a restart is.</summary>
        Copies? open;

        /// <summary>A new instance over the same folders: what a restart is. The one before lets go of its lock, as a dead process does.</summary>
        public Copies Open(bool keepPrevious = false, Action<int>? whileMaking = null)
        {
            if (!keepPrevious) open?.Dispose();
            return open = new(new CopiesOptions(_ => Repo.Folder, Root, State, Clock) { Scheduler = Scheduler, WhileMaking = whileMaking });
        }

        public List<string> Worktrees() => Repo.Git("worktree", "list", "--porcelain").Split('\n')
            .Where(l => l.StartsWith("worktree ")).Select(l => Path.GetFullPath(l[9..].Trim())).ToList();

        public void Dispose()
        {
            open?.Dispose();
            Scratch.Dispose();
        }
    }

    static CancellationToken Guard() => new CancellationTokenSource(TimeSpan.FromSeconds(120)).Token;
    static CopyRequest Req(string branch) => new(Id, branch, "main", "test:" + branch);   // a holder asks one take at a time: the scheduler names a wait by its holder
    static Task<CopyLease> Take(Copies c, string branch) => c.TakeAsync(Req(branch), Guard());
    static string Sha(string folder) => Repo.GitIn(folder, true, "rev-parse", "HEAD").Trim();
    static string Branch(string folder) => Repo.GitIn(folder, true, "rev-parse", "--abbrev-ref", "HEAD").Trim();
    static string In(CopyLease lease, params string[] parts) => Path.Combine([lease.Path, .. parts]);
    static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    internal static void Junction(string link, string target)
    {
        var info = new ProcessStartInfo("cmd") { RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var a in new[] { "/c", "mklink", "/J", link, target }) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(30_000) && process.ExitCode == 0, "mklink /J failed");
    }

    /// <summary>Reads the rows until the set satisfies <paramref name="done"/>; a snapshot arrives first, so state set before is seen.</summary>
    static async Task<List<Row>> Until(Copies copies, Func<IReadOnlyCollection<Row>, bool> done)
    {
        var rows = new Dictionary<string, Row>();
        await foreach (var change in copies.Rows.Watch(Guard()))
        {
            if (change is Upserted u) rows[u.Row.Id] = u.Row; else if (change is Removed r) rows.Remove(r.Id);
            if (done(rows.Values)) return [.. rows.Values.OrderBy(r => r.Id)];
        }
        throw new InvalidOperationException("the rows never matched");
    }

    [Fact]
    public async Task A_copy_carries_the_untracked_files_the_repository_declares_from_its_main_checkout_and_nothing_else()
    {
        using var rig = new Rig();
        rig.Repo.Commit("daoris.json", """{ "copies": { "carry": ["dep/patterns.txt", "a.txt", "../outside.txt", "dep/absent.txt"] } }""", "declare");
        Directory.CreateDirectory(Path.Combine(rig.Repo.Folder, "dep"));
        File.WriteAllText(Path.Combine(rig.Repo.Folder, "dep", "patterns.txt"), "private");
        File.WriteAllText(Path.Combine(rig.Repo.Folder, "a.txt"), "edited in main, not committed");
        File.WriteAllText(Path.Combine(rig.Scratch.Sub(""), "outside.txt"), "beyond the repository");
        var copies = rig.Open();

        var a = await Take(copies, "work-a");

        Assert.Equal("private", File.ReadAllText(In(a, "dep", "patterns.txt")));   // ignored in main, so carried
        Assert.Equal("one\n", File.ReadAllText(In(a, "a.txt")));   // a tracked file is the branch's, never carried over it
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(a.Path)!, "outside.txt")));
        Assert.False(File.Exists(In(a, "dep", "absent.txt")));
        Assert.Equal("", Repo.GitIn(a.Path, true, "status", "--porcelain").Trim());   // nothing carried shows as a change
    }

    [Fact]
    public async Task A_declared_file_reached_through_a_link_or_tracked_though_ignored_is_never_carried()
    {
        using var rig = new Rig();
        var outside = rig.Scratch.Sub("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "beyond the repository");
        Directory.CreateDirectory(Path.Combine(rig.Repo.Folder, "dep"));
        File.WriteAllText(Path.Combine(rig.Repo.Folder, "dep", "kept.txt"), "tracked");
        rig.Repo.Git("add", "-f", "dep/kept.txt");   // tracked though the ignore rules match it
        rig.Repo.Commit("daoris.json", """{ "copies": { "carry": ["dep/link/secret.txt", "dep/kept.txt"] } }""", "declare");
        Junction(Path.Combine(rig.Repo.Folder, "dep", "link"), outside);
        File.WriteAllText(Path.Combine(rig.Repo.Folder, "dep", "kept.txt"), "edited in main");
        var copies = rig.Open();

        var a = await Take(copies, "work-a");

        Assert.False(File.Exists(In(a, "dep", "link", "secret.txt")));
        Assert.Equal("tracked", File.ReadAllText(In(a, "dep", "kept.txt")));
    }

    [Fact]
    public async Task HeadOf_reads_the_commit_a_held_copy_stands_on_and_refuses_a_copy_that_was_returned()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var a = await Take(copies, "work-a");
        Assert.Equal(Sha(a.Path), await copies.HeadOfAsync(a, Guard()));
        File.WriteAllText(In(a, "b.txt"), "two\n");
        Repo.GitIn(a.Path, true, "add", "-A");
        Repo.GitIn(a.Path, true, "commit", "-q", "-m", "work");
        var made = Sha(a.Path);
        Assert.Equal(made, await copies.HeadOfAsync(a, Guard()));

        await copies.ReturnAsync(a, Guard());
        var refused = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.HeadOfAsync(a, Guard()));
        Assert.Equal(CopyRefusedException.NotHeld, refused.Reason.Key);
    }

    [Fact]
    public async Task Another_call_on_the_repository_completes_while_a_new_slot_is_being_made()
    {
        using var rig = new Rig();
        using var making = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var copies = rig.Open(whileMaking: n => { if (n == 2) { making.Set(); release.Wait(TimeSpan.FromSeconds(60)); } });
        var a = await Take(copies, "work-a");

        var b = Take(copies, "work-b");   // no slot is free: the second is made, and held open
        Assert.True(await Task.Run(() => making.Wait(TimeSpan.FromSeconds(30))), "the second slot was never begun");
        var head = await copies.HeadOfAsync(a, Guard()).WaitAsync(TimeSpan.FromSeconds(10));   // the gate is free meanwhile
        var making_ = (await Until(copies, rows => rows.Any(r => r.Id == "r/k-2"))).Single(r => r.Id == "r/k-2");
        Assert.Equal((RowState.Working, "work-b"), (making_.State, making_.Subject));
        Assert.Equal(Sha(a.Path), head);
        Assert.False(b.IsCompleted);

        release.Set();
        Assert.NotEqual(a.Path, (await b).Path);
    }

    [Fact]
    public async Task A_make_that_fails_leaves_no_slot_reserved_and_the_next_take_is_given_the_first_number()
    {
        using var rig = new Rig();
        var copies = rig.Open();

        var refused = await Assert.ThrowsAnyAsync<Exception>(() => copies.TakeAsync(new CopyRequest(Id, "work", "no-such-base", "test:work"), Guard()));

        Assert.IsType<CopyRefusedException>(refused);
        Assert.Empty(rig.Worktrees().Skip(1));
        Assert.False(Directory.Exists(Path.Combine(rig.Root, "r", "k-1")));
        Assert.Equal("k-1", Path.GetFileName((await Take(copies, "work")).Path));
    }

    [Fact]
    public async Task Two_takes_at_once_get_two_slots_made_one_after_the_other()
    {
        using var rig = new Rig();
        using var begun = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int active = 0, most = 0;
        var copies = rig.Open(whileMaking: _ =>
        {
            var now = Interlocked.Increment(ref active);
            most = Math.Max(most, now);
            begun.Set();
            release.Wait(TimeSpan.FromSeconds(60));
            Interlocked.Decrement(ref active);
        });

        var a = Take(copies, "work-a");
        Assert.True(await Task.Run(() => begun.Wait(TimeSpan.FromSeconds(30))), "the first slot was never begun");
        var b = Take(copies, "work-b");
        await Until(copies, rows => rows.Any(r => r.State == RowState.Waiting)).WaitAsync(TimeSpan.FromSeconds(10));   // the second waits for the make ahead of it
        release.Set();

        Assert.NotEqual((await a).Path, (await b).Path);
        Assert.Equal(1, most);
    }

    [Fact]
    public async Task A_take_behind_a_make_is_judged_on_the_disk_after_that_make_and_is_refused_with_the_disk_words_past_its_patience()
    {
        using var rig = new Rig();
        using var making = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var copies = rig.Open(whileMaking: n => { if (n == 2) { making.Set(); release.Wait(TimeSpan.FromSeconds(60)); } });
        await Take(copies, "work-a");   // its size is what a new slot is judged on
        var b = Take(copies, "work-b");
        Assert.True(await Task.Run(() => making.Wait(TimeSpan.FromSeconds(30))), "the second slot was never begun");
        var c = Take(copies, "work-c");
        await Until(copies, rows => rows.Any(r => r.State == RowState.Waiting)).WaitAsync(TimeSpan.FromSeconds(10));
        rig.Machine.Disk = 1;   // the second slot took what room there was
        release.Set();
        await b;

        var started = rig.Clock.Now;
        var waiting = (await Until(copies, rows => rows.Any(r => r.WaitsOn?.Words?.Key == MachineWords.WaitsDisk))).Single(r => r.State == RowState.Waiting);
        Assert.Equal(started + TimeSpan.FromMinutes(15), waiting.Deadline);
        rig.Clock.Now += TimeSpan.FromMinutes(16);
        rig.Scheduler.Look();
        Assert.Equal(MachineWords.WaitsDisk, (await Assert.ThrowsAsync<CopyRefusedException>(() => c)).Reason.Key);
    }

    [Fact]
    public async Task A_tidy_while_a_slot_is_being_made_leaves_the_slots_own_branch_and_completes()
    {
        using var rig = new Rig();
        using var making = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var copies = rig.Open(whileMaking: n => { if (n == 2) { making.Set(); release.Wait(TimeSpan.FromSeconds(60)); } });
        await Take(copies, "work-a");
        var b = Take(copies, "work-b");
        Assert.True(await Task.Run(() => making.Wait(TimeSpan.FromSeconds(30))), "the second slot was never begun");
        rig.Repo.Git("branch", "k-2", "main");   // what the library makes at the start of a worktree

        var kept = await copies.TidyAsync(Id, "main", [], [], Guard()).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(kept);
        Assert.Contains("k-2", rig.Repo.Git("branch", "--list", "k-2"));
        rig.Repo.Git("branch", "-D", "k-2");   // the make goes on as the library would have it
        release.Set();
        await b;
    }

    [Fact]
    public async Task A_make_that_fails_and_cannot_clean_up_leaves_the_slot_gone_and_the_makes_own_failure_is_the_one_raised()
    {
        using var rig = new Rig();
        FileStream? held = null;
        var copies = rig.Open(whileMaking: n =>
        {
            var entry = Path.Combine(rig.Repo.Folder, ".git", "worktrees", $"k-{n}");
            Directory.CreateDirectory(entry);
            File.WriteAllText(Path.Combine(entry, "gitdir"), Path.Combine(rig.Root, "r", $"k-{n}", ".git"));
            held = new FileStream(Path.Combine(entry, "gitdir"), FileMode.Open, FileAccess.Read, FileShare.None);   // the clean-up cannot read it
            throw new InvalidOperationException("the make failed");
        });
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Take(copies, "work"));
            held!.Dispose();
            await Assert.ThrowsAsync<InvalidOperationException>(() => Take(copies, "again").WaitAsync(TimeSpan.FromSeconds(10)));   // no reservation stays to block the next make
        }
        finally { held?.Dispose(); }
    }

    [Fact]
    public async Task Take_makes_a_slot_reuses_a_free_one_in_place_and_queues_first_come_first_served()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var line = rig.Repo.Git("rev-parse", "main").Trim();

        var a = await Take(copies, "work-a");
        Assert.Equal(("work-a", line), (Branch(a.Path), Sha(a.Path)));
        Directory.CreateDirectory(In(a, "dep"));
        File.WriteAllText(In(a, "dep", "built.txt"), "built");
        await copies.ReturnAsync(a, Guard());

        var b = await Take(copies, "work-b");
        Assert.Equal(a.Path, b.Path);
        Assert.Equal("work-b", Branch(b.Path));
        Assert.True(File.Exists(In(b, "dep", "built.txt")), "ignored files stay through a reset");

        rig.Machine.Disk = 1;   // the drive reads a byte free: no new slot is made, and a free one is still taken
        var c = Take(copies, "work-c");
        var d = Take(copies, "work-d");
        var waiting = (await Until(copies, rows => rows.Count(r => r.State == RowState.Waiting) == 2)).Where(r => r.State == RowState.Waiting).ToList();
        var byPlace = waiting.ToDictionary(r => r.Detail!.Words!.Args!["place"]);
        Assert.Contains("work-c", byPlace["1"].Title.Authored);
        Assert.Contains("work-d", byPlace["2"].Title.Authored);
        Assert.Equal(MachineWords.WaitsDisk, byPlace["1"].WaitsOn!.Words!.Key);
        Assert.Equal(CopyWords.WaitsAhead, byPlace["2"].WaitsOn!.Words!.Key);

        Assert.False(c.IsCompleted);
        await copies.ReturnAsync(b, Guard());
        var lc = await c;
        Assert.Equal(a.Path, lc.Path);
        await Until(copies, rows => rows.Count(r => r.State == RowState.Waiting) == 1);
        Assert.False(d.IsCompleted);
        await copies.ReturnAsync(lc, Guard());
        Assert.Equal("work-d", Branch((await d).Path));
    }

    [Fact]
    public async Task A_new_slot_waits_on_a_short_disk_with_that_reason_and_is_made_when_the_drive_reads_room()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var a = await Take(copies, "work-a");   // the first slot is made, and its size is what the next is judged on
        rig.Machine.Disk = 1;
        var blocked = Take(copies, "next");
        var rows = await Until(copies, r => r.Any(x => x.State == RowState.Waiting));
        Assert.Equal(MachineWords.WaitsDisk, rows.Single(r => r.State == RowState.Waiting).WaitsOn!.Words!.Key);

        rig.Machine.Disk = long.MaxValue;
        rig.Scheduler.Look();
        Assert.NotEqual(a.Path, (await blocked).Path);
    }

    [Fact]
    public async Task Takes_waiting_on_a_full_disk_are_all_refused_at_one_patience_counted_from_each_takes_own_ask_and_each_row_shows_its_deadline()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        await Take(copies, "work-a");   // the one slot, held; its size is what a new one is judged on
        rig.Machine.Disk = 1;
        var started = rig.Clock.Now;
        var takes = new[] { "work-b", "work-c", "work-d", "work-e" }.Select(b => Take(copies, b)).ToList();
        var waiting = (await Until(copies, rows => rows.Count(r => r.State == RowState.Waiting) == 4)).Where(r => r.State == RowState.Waiting).ToList();
        Assert.All(waiting, r => Assert.Equal(started + TimeSpan.FromMinutes(15), r.Deadline));

        rig.Clock.Now += TimeSpan.FromMinutes(16);   // one patience, not four
        rig.Scheduler.Look();
        foreach (var take in takes) Assert.Equal(MachineWords.WaitsDisk, (await Assert.ThrowsAsync<CopyRefusedException>(() => take)).Reason.Key);
    }

    [Fact]
    public async Task A_free_slot_is_taken_whatever_the_disk_reads()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var a = await Take(copies, "work-a");
        await copies.ReturnAsync(a, Guard());
        rig.Machine.Disk = 0;
        Assert.Equal(a.Path, (await Take(copies, "work-b")).Path);
    }

    [Fact]
    public async Task A_second_new_slot_is_judged_on_the_size_of_the_first_the_tree_estimate_no_longer_applies()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(Path.Combine(rig.Repo.Folder, "dep"));
        File.WriteAllBytes(Path.Combine(rig.Repo.Folder, "dep", "big.bin"), new byte[200_000]);   // ignored: the tree estimate counts it, a made slot does not hold it
        var copies = rig.Open();
        await Take(copies, "work-a");
        rig.Machine.Disk = 50_000;   // room for what the first slot took, none for the estimate
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        var second = await copies.TakeAsync(Req("work-b"), bound.Token);

        Assert.True(Directory.Exists(second.Path));
    }

    [Fact]
    public async Task Nothing_caps_the_slots_a_fourth_is_made()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var paths = new List<string>();
        foreach (var branch in new[] { "work-a", "work-b", "work-c", "work-d" }) paths.Add((await Take(copies, branch)).Path);
        Assert.Equal(4, paths.Distinct().Count());
    }

    [Fact]
    public async Task Return_saves_what_is_unsaved_and_leaves_the_slot_clean()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var a = await Take(copies, "work-a");
        File.WriteAllText(In(a, "c.txt"), "committed in the slot\n");
        Repo.GitIn(a.Path, true, "add", "-A");
        Repo.GitIn(a.Path, true, "commit", "-q", "-m", "work");
        File.WriteAllText(In(a, "a.txt"), "edited\n");
        Directory.CreateDirectory(In(a, "new"));
        File.WriteAllText(In(a, "new", "u.txt"), "untracked\n");
        Directory.CreateDirectory(In(a, "dep"));
        File.WriteAllText(In(a, "dep", "ignored.txt"), "ignored\n");

        await copies.ReturnAsync(a, Guard());
        Assert.Single(rig.Repo.Git("for-each-ref", "--format=%(refname)", "refs/daoris/saves").Split((char)10, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("", Repo.GitIn(a.Path, true, "status", "--porcelain").Trim());
    }

    [Fact]
    public async Task A_return_refuses_an_open_merge_a_rebase_and_a_link_with_its_reason()
    {
        using var rig = new Rig();
        rig.Repo.Git("switch", "-q", "-c", "other");
        rig.Repo.Commit("a.txt", "theirs\n", "theirs");
        rig.Repo.Git("switch", "-q", "main");
        rig.Repo.Commit("a.txt", "ours\n", "ours");
        var copies = rig.Open();
        var a = await Take(copies, "work-a");

        Repo.GitIn(a.Path, false, "merge", "other");
        var merge = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.ReturnAsync(a, Guard()));
        Assert.Equal((CopyWords.RefusedOperation, "merge"), (merge.Reason.Key, merge.Reason.Args!["operation"]));
        var needs = (await Until(copies, rows => rows.Any(r => r.State == RowState.NeedsYou))).Single();
        Assert.Equal(CopyWords.RefusedOperation, needs.Detail!.Words!.Key);
        Repo.GitIn(a.Path, true, "merge", "--abort");

        File.WriteAllText(In(a, "a.txt"), "mine\n");
        Repo.GitIn(a.Path, true, "commit", "-q", "-am", "mine");
        Repo.GitIn(a.Path, false, "rebase", "other");
        var rebase = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.ReturnAsync(a, Guard()));
        Assert.Equal("rebase", rebase.Reason.Args!["operation"]);
        Repo.GitIn(a.Path, true, "rebase", "--abort");

        var link = In(a, "shared");
        Junction(link, rig.Scratch.Sub("outside"));
        var refused = await Assert.ThrowsAsync<CopyRefusedException>(() => copies.ReturnAsync(a, Guard()));
        Assert.Equal((CopyWords.RefusedLink, "shared"), (refused.Reason.Key, refused.Reason.Args!["path"]));
        Directory.Delete(link);
        await copies.ReturnAsync(a, Guard());
    }

    [Fact]
    public async Task Removing_a_slot_never_deletes_what_a_link_inside_it_points_to()
    {
        using var rig = new Rig();
        var outside = rig.Scratch.Sub("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "kept");
        var copies = rig.Open();
        var a = await Take(copies, "work-a");
        Junction(In(a, "dep"), outside);
        await copies.ReturnAsync(a, Guard());

        var slot = (await Until(copies, rows => rows.Any(r => r.State == RowState.Idle))).Single();
        Assert.Equal(CopyWords.RefusedVerb, (await copies.Rows.PressAsync(new Press(slot.Id, "delete", null), Guard())).Refusal!.Key);
        var answer = await copies.Rows.PressAsync(new Press(slot.Id, "remove", null), Guard());
        Assert.NotNull(answer.Row);
        Assert.False(Directory.Exists(a.Path));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(outside, "keep.txt")));
        Assert.DoesNotContain(Path.GetFullPath(a.Path), rig.Worktrees());
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_a_take_a_save_and_a_removal_leaves_consistent_slots()
    {
        using var rig = new Rig();
        var log = new FactLog<SlotFact>(Path.Combine(rig.State, "r"), "slots", new SystemClock());
        var folder = Path.Combine(rig.Root, "r", "k-1");

        // a take cut off after the slot was begun and half made
        log.Append(new SlotFact("make", 1, SlotFact.Intent));
        Repo.GitIn(rig.Repo.Folder, true, "worktree", "add", "--detach", folder);
        var one = await Take(rig.Open(), "work-a");
        Assert.Equal([Path.GetFullPath(rig.Repo.Folder), Path.GetFullPath(one.Path)], rig.Worktrees());

        // a restart while the slot is leased and holds unsaved work: saved, then freed and unlocked
        File.WriteAllText(In(one, "dirty.txt"), "keep me");
        var restarted = rig.Open();
        var idle = await Until(restarted, rows => rows.Any(r => r.State == RowState.Idle));
        Assert.Single(idle);
        var save = rig.Repo.Git("for-each-ref", "--format=%(refname)", "refs/daoris/saves").Trim();
        Assert.Equal("keep me", rig.Repo.Git("show", save + ":dirty.txt"));
        Assert.DoesNotContain("locked", rig.Repo.Git("worktree", "list", "--porcelain"));

        // a removal cut off after it began and took a file: finished, with the worktree registration
        log.Append(new SlotFact("remove", 1, SlotFact.Intent));
        File.Delete(In(one, "a.txt"));
        var again = await Take(rig.Open(), "work-b");
        Assert.Equal([Path.GetFullPath(rig.Repo.Folder), Path.GetFullPath(again.Path)], rig.Worktrees());
        Assert.Equal("one\n", File.ReadAllText(In(again, "a.txt")));
    }

    [Fact]
    public async Task A_second_keeper_on_the_same_root_refuses_while_the_first_lives()
    {
        using var rig = new Rig();
        var first = rig.Open();
        await Take(first, "work-a");
        var second = rig.Open(keepPrevious: true);
        var refused = await Assert.ThrowsAsync<CopyRefusedException>(() => Take(second, "work-b"));
        Assert.Equal(CopyWords.RefusedKeeper, refused.Reason.Key);
        first.Dispose();
        Assert.Equal("work-b", Branch((await Take(second, "work-b")).Path));
    }

    [Fact]
    public async Task A_start_leaves_a_plain_repository_and_a_junction_named_like_a_slot_untouched_and_shows_them()
    {
        using var rig = new Rig();
        var outside = rig.Scratch.Sub("outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "kept");
        var plain = Path.Combine(rig.Root, "r", "k-8");
        Directory.CreateDirectory(plain);
        Repo.GitIn(plain, true, "init", "-q");
        File.WriteAllText(Path.Combine(plain, "mine.txt"), "mine");
        Junction(Path.Combine(rig.Root, "r", "k-9"), outside);

        var rows = await Until(rig.Open(), r => r.Count == 2);
        Assert.All(rows, r => Assert.Equal((RowState.NeedsYou, CopyWords.Stranger), (r.State, r.Detail!.Words!.Key)));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(plain, "mine.txt")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(outside, "keep.txt")));
        Assert.True(Directory.Exists(Path.Combine(plain, ".git")));
        Directory.Delete(Path.Combine(rig.Root, "r", "k-9"));
    }

    [Fact]
    public async Task A_slots_removal_leaves_another_worktrees_registration_of_the_same_name_standing()
    {
        using var rig = new Rig();
        var elsewhere = rig.Scratch.Sub("elsewhere");
        Repo.GitIn(rig.Repo.Folder, true, "worktree", "add", "--detach", Path.Combine(elsewhere, "k-1"));
        var entry = Path.Combine(rig.Repo.Folder, ".git", "worktrees", "k-1", "gitdir");
        var kept = File.ReadAllText(entry);
        // the slot cannot be made over that name; the cleanup of the failed make must not take the other's entry
        await Assert.ThrowsAsync<CopyRefusedException>(() => Take(rig.Open(), "work-a"));
        Assert.Equal(kept, File.ReadAllText(entry));
        Assert.Contains(Path.GetFullPath(Path.Combine(elsewhere, "k-1")), rig.Worktrees());
    }

    [Fact]
    public async Task Taking_an_existing_branch_name_keeps_the_commits_the_branch_held()
    {
        using var rig = new Rig();
        var copies = rig.Open();
        var a = await Take(copies, "work-a");
        File.WriteAllText(In(a, "c.txt"), "work\n");
        Repo.GitIn(a.Path, true, "add", "-A");
        Repo.GitIn(a.Path, true, "commit", "-q", "-m", "work");
        var work = Sha(a.Path);
        await copies.ReturnAsync(a, Guard());

        var again = await Take(copies, "work-a");
        Assert.NotEqual(work, Sha(again.Path));
        Assert.NotEmpty(rig.Repo.Git("for-each-ref", "--contains", work, "--format=%(refname)", "refs/daoris/saves").Trim());
    }

    [Fact]
    public void Every_word_the_unit_names_is_in_the_catalogue_in_both_languages_and_no_other()
    {
        var assembly = typeof(Copies).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(CopyWords).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, catalogue.Keys.Order());
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
            Assert.False(string.IsNullOrWhiteSpace(texts["en"]), key);
        }
    }
}
