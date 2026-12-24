using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>What Git alone changes in a repository. A reference has a lock, a log and the person's hooks, a checkout its registration and filters, and two sides
/// that both moved the renames Git finds and the merge drivers the repository names.</summary>
public sealed class RepositoryChanges(GitPrograms git, string folder)
{
    static string Absent(string commit) => new('0', commit.Length);

    public Task InitAsync(string branch, CancellationToken ct) => git.TextAsync(folder, ct, "init", "--quiet", "-b", branch);

    /// <summary>Only where nothing has the name. A <paramref name="mark"/> in its log says whose it is.</summary>
    public Task CreateAsync(string reference, string commit, CancellationToken ct, string? mark = null) => git.TextAsync(folder, ct,
        ["update-ref", "--no-deref", .. mark is null ? Array.Empty<string>() : ["--create-reflog", "-m", mark], reference, commit, Absent(commit)]);

    /// <summary>What its log says last.</summary>
    public Task<string> MarkAsync(string reference, CancellationToken ct) => git.TextAsync(folder, ct, "reflog", "show", "-1", "--format=%gs", reference);

    /// <summary>Only while it stands at that commit.</summary>
    public Task DeleteAsync(string reference, string commit, CancellationToken ct) => git.TextAsync(folder, ct, "update-ref", "--no-deref", "-d", reference, commit);

    /// <summary>Moves one reference while it and another both stand where they did, in one transaction.</summary>
    public Task MoveAsync(string reference, string from, string to, (string Reference, string Commit) beside, CancellationToken ct) => git.FeedAsync(folder,
        $"verify {beside.Reference}\0{beside.Commit}\0update {reference}\0{to}\0{from}\0", ct, "update-ref", "--no-deref", "--stdin", "-z");

    /// <summary>A locked checkout at a free path, of a branch or detached at a commit. Its registration keeps the whole path: Git's setting for a relative one
    /// marks the repository so that an older Git refuses it. Without its <paramref name="files"/> it waits for <see cref="Checkout.WriteAsync"/>.</summary>
    public Task AddCheckoutAsync(string path, string at, bool detached, string reason, CancellationToken ct, bool files = true) =>
        // The repository's own hook starts in the new checkout, and what it asks of Git there is asked of that folder.
        git.TextAsync(folder, ct, ["-c", "worktree.useRelativePaths=false", .. git.Told(path, path), "worktree", "add", "--quiet", "--lock", "--reason", reason,
            .. files ? Array.Empty<string>() : ["--no-checkout"], .. detached ? ["--detach"] : Array.Empty<string>(), path, at]);

    /// <summary>Forgets a checkout. Git refuses one that still holds changes.</summary>
    public async Task RemoveCheckoutAsync(string path, bool locked, CancellationToken ct)
    {
        if (locked) await git.TextAsync(folder, ct, "worktree", "unlock", path);
        await git.TextAsync(folder, ct, "worktree", "remove", path);
    }

    public async Task<bool> IsCheckedOutAsync(string reference, CancellationToken ct) =>
        (await git.TextAsync(folder, ct, "worktree", "list", "--porcelain", "-z")).Split('\0').Contains($"branch {reference}");

    /// <summary>What two commits come to from a common one, and the paths where they conflict. No file is touched.</summary>
    public async Task<(string Tree, string[] Conflicts)> MergeAsync(string basis, string one, string other, CancellationToken ct)
    {
        var (code, output) = await git.AnswerAsync(folder, ct, "merge-tree", "--write-tree", "--name-only", "--no-messages",
            "-z", $"--merge-base={basis}", one, other);
        var fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length == 0 || fields[0].Length != one.Length || !fields[0].All(char.IsAsciiHexDigit) ||
            (code == 0) != (fields.Length == 1)) throw new IOException("Git returned an incomplete merge result.");
        return (fields[0], fields[1..]);
    }
}
