using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>One file as `git status` has it: its two-letter state, `??` where Git does not track it and `!!` where it ignores it. A folder ends in a slash.</summary>
public readonly record struct FileState(string State, string Path)
{
    public bool Untracked => State == "??";
    public bool Ignored => State == "!!";
}

/// <summary>One entry of the index. A stage other than 0 is one side of a conflict, and with <see cref="Skipped"/> Git takes the file's word unread.</summary>
public readonly record struct IndexEntry(string Path, string Mode, int Stage, bool Skipped)
{
    public bool Submodule => Mode == "160000";
}

public enum Untracked { No, Folders, Files }

/// <summary>The files checked out in a folder, and its index. They go through the repository's filters and settings before they are compared, so Git reads
/// them, started in that folder by the system that keeps it. A scan that passed anything over is refused.</summary>
public sealed class Checkout(GitPrograms git, string folder)
{
    readonly GitPrograms git = git.OnFiles;

    // No program of the person's shapes it, a path is relative to the folder and a rename is both of its paths.
    internal static readonly string[] Plain = ["--relative", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames"];

    /// <summary>What is not as the last commit has it, a rename by its new name. With <paramref name="ignored"/> exactly where each ignore starts, also beside
    /// a new file, which `ls-files --ignored --directory` passes over; a rename is then two files. What the repository says to overlook of its submodules is
    /// overlooked only where the caller asks.</summary>
    public async Task<IReadOnlyList<FileState>> StatusAsync(Untracked untracked, CancellationToken ct, bool ignored = false, bool overlook = false)
    {
        var listed = await git.TextAsync(folder, ct, ["status", "--porcelain=v1", "-z", .. ignored ? ["--no-renames"] : Array.Empty<string>(),
            $"--untracked-files={untracked switch { Untracked.No => "no", Untracked.Folders => "normal", _ => "all" }}",
            .. overlook ? Array.Empty<string>() : ["--ignore-submodules=none"], .. ignored ? ["--ignored=matching"] : Array.Empty<string>()]);
        var files = new List<FileState>();
        var rows = listed.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < rows.Length; i++)
        {
            files.Add(new(rows[i][..2], rows[i][3..]));
            // The path a rename or copy came from follows it.
            if (rows[i].AsSpan(0, 2).IndexOfAny('R', 'C') >= 0) i++;
        }
        return files;
    }

    // "H 100644 id 0", a tab and the path. Lowercase and S mean assume-unchanged and skip-worktree.
    public async Task<IReadOnlyList<IndexEntry>> IndexAsync(CancellationToken ct) =>
        [.. (await git.TextAsync(folder, ct, "ls-files", "-v", "--stage", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry =>
            entry.IndexOf('\t') is > 0 and var tab && entry[..tab].Split(' ') is [[var tag], var mode, _, var stage] && int.TryParse(stage, out var side)
                ? new IndexEntry(entry[(tab + 1)..], mode, side, char.IsAsciiLetterLower(tag) || tag == 'S') : throw new IOException($"Invalid Git index entry: {entry}"))];

    /// <summary>Every file Git tracks here or would.</summary>
    public async Task<string[]> KeptAsync(CancellationToken ct) =>
        (await git.TextAsync(folder, ct, "ls-files", "-z", "--cached", "--others", "--exclude-standard")).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Of these paths, only the ignored ones. Tracked files stay out even where a pattern matches.
    /// One NUL-delimited exchange covers the entire list. Git exits with one where nothing matched.</summary>
    public async Task<IReadOnlyList<string>> IgnoredAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0) return [];
        var input = System.Text.Encoding.UTF8.GetBytes(string.Join('\0', paths) + '\0');
        List<string> matches = [];
        await git.EntriesAsync(folder, matches.Add, input, true, ct, "check-ignore", "--stdin", "-z");
        return matches;
    }

    /// <summary>The files Git does not track or ignore, or the one named if it is such a file.</summary>
    public Task UntrackedAsync(string? path, Action<string> each, CancellationToken ct) => git.ShowAsync(folder, each, null, ct,
        ["ls-files", "-z", "--others", "--exclude-standard", "--", .. path is null ? Array.Empty<string>() : [path]]);

    /// <summary>The tracked files that differ from a commit, with the lines added and removed, none for one that is not text.</summary>
    public Task ChangesAsync(string basis, Action<(string Path, int? Added, int? Removed)> each, CancellationToken ct) =>
        git.ShowAsync(folder, line => each(Counted(line)), null, ct, ["diff", .. Plain, "--numstat", "-z", basis, "--"]);

    /// <summary>One file's change since a commit, or all of one Git does not track.</summary>
    public Task PatchAsync(string basis, string path, bool untracked, Action<ReadOnlyMemory<byte>> chunk, CancellationToken ct) => git.ShowAsync(folder, null, chunk, ct,
        untracked ? ["diff", "--no-index", .. Plain, "--", "/dev/null", path] : ["diff", .. Plain, basis, "--", path]);

    // "added, removed, path", with a dash for each count of a file that is not text. The path is last and may hold a tab.
    internal static (string Path, int? Added, int? Removed) Counted(string line) => line.Split('\t', 3) is [var added, var removed, var path]
        ? (path, int.TryParse(added, out var more) ? more : null, int.TryParse(removed, out var fewer) ? fewer : null) : throw new InvalidDataException();

    /// <summary>The tree that is staged, and the tree of every file here Git does not ignore. The index stays as it is.</summary>
    public async Task<(string Staged, string Files)> SnapshotAsync(string registration, CancellationToken ct)
    {
        var staged = await git.TextAsync(folder, ct, "write-tree");
        return (staged, await PrivateIndex.UseAsync(git, folder, registration, async index =>
        {
            await index(["read-tree", staged]);
            await index(["add", "-A", "--", "."]);
            return await index(["write-tree"]);
        }, ct));
    }

    /// <summary>Removes what a snapshot cut short left in the checkout's <paramref name="registration"/>.</summary>
    public Task ClearAsync(string registration, CancellationToken ct) => PrivateIndex.ClearAsync(git, registration, ct);

    /// <summary>Whether the files here can follow a move from one commit to another. Learned while the branch still stands where it did.</summary>
    public async Task CheckFollowsAsync(string from, string to, CancellationToken ct)
    {
        // read-tree takes a file for a changed one by its time alone, and a program or another system's Git can leave another time on the same bytes.
        await git.TextAsync(folder, ct, "update-index", "-q", "--refresh");
        await git.TextAsync(folder, ct, "read-tree", "-n", "-u", "-m", from, to);
    }

    public Task FollowAsync(string from, string to, CancellationToken ct) => git.TextAsync(folder, ct, "read-tree", "-u", "-m", from, to);

    /// <summary>Writes the files of the commit the checkout is on, and its index, where it was added without them. The repository's own hook starts after.</summary>
    public Task WriteAsync(CancellationToken ct) => git.TextAsync(folder, ct, "checkout", "--quiet", "--force", "--no-recurse-submodules");

    /// <summary>Makes the index hold a commit's files, and writes none of them.</summary>
    public Task StageAsync(string commit, CancellationToken ct) => git.TextAsync(folder, ct, "read-tree", commit);
}
