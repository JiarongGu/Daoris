using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Copies.Tests;

/// <summary>What a held copy tells of itself for the session rail: where it is and what it holds against its base, computed here and not by the window.</summary>
public class ChangeRowsTests
{
    static CancellationToken Guard() => Patience.Token;

    [Fact]
    public async Task A_held_copy_states_its_folder_its_commits_and_the_files_that_differ_from_its_base_with_their_counts_each_about_its_branch()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "one\n", "base");
        repo.Commit("old.txt", "same\n", "old");
        repo.Commit("gone.txt", "g\n", "gone");
        string? opened = null;
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("copies"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler(), OpenFolder = path => opened = path });
        var lease = await copies.TakeAsync(new CopyRequest(new RepoId("r"), "work", "main", "test"), Guard());
        Repo.GitIn(lease.Path, true, "config", "user.name", "t");
        File.WriteAllText(Path.Combine(lease.Path, "b.txt"), "x\ny\n");
        Repo.GitIn(lease.Path, true, "add", "-A");
        Repo.GitIn(lease.Path, true, "commit", "-q", "-m", "add b");
        File.WriteAllText(Path.Combine(lease.Path, "a.txt"), "uno\n");   // edited and not committed: the copy's work still
        File.WriteAllText(Path.Combine(lease.Path, "new.txt"), "p\nq\nr\n");   // never added: still the copy's work
        File.WriteAllBytes(Path.Combine(lease.Path, "pic.bin"), [0, 1, 2, 0, 255]);
        Repo.GitIn(lease.Path, true, "mv", "old.txt", "moved.txt");   // a rename is one file, and a deletion is listed
        File.Delete(Path.Combine(lease.Path, "gone.txt"));

        var seen = new Dictionary<string, Row>();   // the latest of each row: a row sent again is one row
        await foreach (var change in copies.Rows.Watch(Guard()))
        {
            if (change is Upserted u) seen[u.Row.Id] = u.Row;
            if (seen.Values.Count(r => r.Kind == "change" && r.Class == "file") == 6) break;
        }
        var rows = seen.Values.ToList();

        Assert.All(rows.Where(r => r.Kind is "fact" or "change"), r => Assert.Equal("work", r.Subject));
        var folder = rows.Single(r => r.Kind == "fact" && r.Class == "folder");
        Assert.All(rows, r => Assert.DoesNotContain(lease.Path, System.Text.Json.JsonSerializer.Serialize(r)));   // no row carries a machine path
        Assert.Equal((Shape.Fact, "copies.fact.folder.held"), (folder.Shape, folder.Detail!.Words!.Key));   // the copy's id is no row's text
        Assert.All(rows.Where(r => r.Kind is "fact" or "change"), r => Assert.Equal(Shape.Fact, r.Shape));
        var open = Assert.Single(folder.Acts);
        Assert.Equal("open-folder", open.Verb);
        Assert.Null((await copies.Rows.PressAsync(new Press(folder.Id, "open-folder", null), Guard())).Refusal);
        Assert.Equal(lease.Path, opened);
        Assert.Equal(["add b"], rows.Where(r => r.Class == "commit").Select(r => r.Title.Authored));
        var files = rows.Where(r => r.Class == "file" && r.Title.Authored != "pic.bin").ToDictionary(r => r.Title.Authored!, r => (r.Detail!.Words!.Key, r.Detail.Words.Args!["added"], r.Detail.Words.Args["removed"]));
        Assert.Equal(("copies.file", "2", "0"), files["b.txt"]);
        Assert.Equal(("copies.file", "1", "1"), files["a.txt"]);
        Assert.Equal(("copies.file", "3", "0"), files["new.txt"]);
        Assert.Equal((("copies.file", "0", "0"), ("copies.file", "0", "1")), (files["old.txt → moved.txt"], files["gone.txt"]));
        Assert.Equal("copies.file.binary", rows.Single(r => r.Class == "file" && r.Title.Authored == "pic.bin").Detail!.Words!.Key);
        Assert.Equal("work", rows.Single(r => r.Kind == "copy").Subject);
    }

    [Fact]
    public async Task A_watched_held_copy_is_read_again_a_beat_later_so_work_in_its_folder_that_told_the_keeper_nothing_shows()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit("a.txt", "one\n", "base");
        var clock = new FakeClock();
        using var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("copies"), scratch.Sub("state"), clock) { Scheduler = Quiet.Scheduler() });
        var lease = await copies.TakeAsync(new CopyRequest(new RepoId("r"), "work", "main", "test"), Guard());
        await using var watch = copies.Rows.Watch(Guard()).GetAsyncEnumerator();
        while (await watch.MoveNextAsync() && watch.Current is not Upserted { Row.Kind: "copy" }) { }   // the held copy as first read

        // The take and the watch's opening each queue a read of the keeper's own; the first edit is shown by one of those or by the first beat, and once it shows
        // nothing the keeper did is left to read the folder again: the second shows only by a beat.
        foreach (var edit in new[] { "early.txt", "late.txt" })
        {
            File.WriteAllText(Path.Combine(lease.Path, edit), "x\n");   // an agent's edit: nothing tells the keeper
            await clock.UntilWaiting(clock.Now + CopyRows.Poll, Guard());   // the beat is set on the units' clock
            clock.Now += CopyRows.Poll;
            while (await watch.MoveNextAsync() && (watch.Current is not Upserted { Row: { Class: "file", Title.Authored: var shown } } || shown != edit)) { }
        }
        Assert.Equal("copies.file", ((Upserted)watch.Current).Row.Detail!.Words!.Key);
    }
}
