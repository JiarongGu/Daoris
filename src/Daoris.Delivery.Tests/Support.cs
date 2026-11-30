using System.Diagnostics;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Delivery.Tests;

sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
}

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "delivery-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>A scratch repository driven by the plain git command line (the tests' fixture maker, not the unit's way).</summary>
sealed class Repo
{
    public string Folder { get; }

    public Repo(Scratch scratch)
    {
        Folder = scratch.Sub("repo");
        Directory.CreateDirectory(Folder);
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "t");
        Git("config", "user.email", "t@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Git("config", "core.autocrlf", "false");
    }

    public string Commit(string file, string text, string message) => CommitIn(Folder, file, text, message);

    public static string CommitIn(string folder, string file, string text, string message)
    {
        File.WriteAllText(System.IO.Path.Combine(folder, file), text);
        GitIn(folder, "add", "-A");
        GitIn(folder, "commit", "-q", "-m", message);
        return GitIn(folder, "rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] args) => GitIn(Folder, args);

    public static string GitIn(string folder, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(name);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
        return output;
    }
}

/// <summary>A scratch repository `r` on the line `main` (a base commit, and the declaration when given), the copies over it, and a delivery.</summary>
sealed class Rig : IDisposable
{
    public static readonly RepoId Id = new("r");
    public static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    public readonly Scratch Scratch = new();
    public readonly FakeClock Clock = new();
    public readonly Repo Repo;
    public readonly Daoris.Copies.Copies Slots;
    public Delivery Delivery;

    public Rig(string? declaration = null, int max = 3)
    {
        Repo = new Repo(Scratch);
        if (declaration is not null) Repo.Commit("daoris.gates.json", declaration, "declare");
        Repo.Commit("a.txt", "one\n", "base");
        Slots = new Daoris.Copies.Copies(new CopiesOptions(_ => Repo.Folder, Scratch.Sub("root"), Scratch.Sub("copies-state")) { Max = max });
        Delivery = Open();
    }

    public Leases Leases => new(new FileStore(Scratch.Sub("leases")), Clock);

    /// <summary>A delivery over the same folders: what a restart is.</summary>
    public Delivery Open() => Delivery = new Delivery(new DeliveryOptions(Slots, _ => Repo.Folder, Scratch.Sub("state"), Leases, Clock));

    /// <summary>Starts a run on a branch and commits one file in its copy, as the builder would; returns the commit.</summary>
    public async Task<(RunId Run, string Commit)> Build(string branch, string file, string text)
    {
        var run = await Delivery.StartAsync(Id, "quest " + branch, branch, Bound);
        return (run, Commit(branch, file, text));
    }

    /// <summary>One more commit in the copy that holds the branch.</summary>
    public string Commit(string branch, string file, string text)
    {
        var lines = Repo.Git("worktree", "list", "--porcelain").Split('\n');
        var at = Array.FindIndex(lines, l => l.Trim() == $"branch refs/heads/{branch}");
        var path = lines[..at].Last(l => l.StartsWith("worktree ", StringComparison.Ordinal))[9..].Trim();
        return Repo.CommitIn(path, file, text, "work on " + branch);
    }

    public async Task<List<RunFact>> Facts(RunId run, int count)
    {
        var facts = new List<RunFact>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var fact in Delivery.Watch(run, stop.Token))
            if (facts.Add2(fact).Count == count) break;
        return facts;
    }

    /// <summary>The first rows of the stream: the snapshot, whose size the caller knows.</summary>
    public async Task<List<Row>> Rows(int count)
    {
        var rows = new List<Row>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in Delivery.Rows.Watch(stop.Token))
            if (change is Upserted u && rows.Add2(u.Row).Count == count) break;
        return rows;
    }

    public void Dispose()
    {
        Slots.Dispose();
        Scratch.Dispose();
    }
}

static class ListExtensions
{
    public static List<T> Add2<T>(this List<T> list, T item) { list.Add(item); return list; }
}
