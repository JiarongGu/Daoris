using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

sealed class Worktrees(Programs programs, RecordWrites writes)
{
    static string Admin(CopyLease copy) => $"{copy.Repository.TrimEnd('/')}/.git/worktrees/{copy.Id}";
    static string Reason(CopyLease copy) => $"daoris/{copy.Id}";
    static string Branch(string name) => $"refs/heads/{name}";

    public async Task<string> ResolveAsync(string repo, string branch, string? commit, CancellationToken ct)
    {
        if (await Stat($"{repo.TrimEnd('/')}/.git", ct) is not { Folder: true, Link: false })
            throw new ArgumentException($"Expected the main checkout at {repo}");
        await programs.Git(repo, ct, "check-ref-format", Branch(branch));
        var tip = await programs.Git(repo, ct, "rev-parse", "--verify", "--end-of-options", $"{Branch(branch)}^{{commit}}");
        if (commit is null) return tip;
        if (commit.Length != tip.Length || !commit.All(char.IsAsciiHexDigit) ||
            !await programs.Matches(repo, ct, "merge-base", "--is-ancestor", commit, tip))
            throw new ArgumentException($"{commit} is not a commit on {branch}");
        return commit.ToLowerInvariant();
    }

    public async Task<string> MakeAsync(CopyLease copy, CancellationToken ct)
    {
        string[] mode = copy.Branch is { } branch ? ["-b", branch] : ["--detach"];
        await programs.Git(copy.Repository, ct, ["-c", "worktree.useRelativePaths=false", "worktree", "add", "--lock",
            "--reason", Reason(copy), .. mode, copy.Path, copy.Commit]);
        var identity = await VerifyAsync(copy, null, ct);
        await CheckoutFiles.PrepareAsync(programs, copy, ct);
        if (await programs.Git(copy.Path, ct, "rev-parse", "--abbrev-ref", "HEAD") != (copy.Branch ?? "HEAD"))
            throw new IOException("Setup switched the checkout to a different branch");
        if (await programs.Git(copy.Path, ct, "rev-parse", "HEAD") != copy.Commit)
            throw new IOException("Setup moved the checkout from the requested commit");
        return await VerifyAsync(copy, identity, ct);
    }

    async Task<FileEntry?> Stat(string path, CancellationToken ct)
    {
        var stat = await programs.Hal.StatAsync(path, writes.Deadline, cancel: ct);
        Programs.Check(stat);
        return stat.Value;
    }

    public async Task<bool> PresentAsync(string path, CancellationToken ct) => await Stat(path, ct) is not null;

    static async Task<string> Read(ILease lease, string file, CancellationToken ct) =>
        Encoding.UTF8.GetString(await lease.ReadAsync(file, ct) ?? []).TrimEnd('\r', '\n').Replace('\\', '/');

    // The registration and the checkout must point at each other. The lock binds them to this reservation.
    public async Task<string> VerifyAsync(CopyLease copy, string? expected, CancellationToken ct)
    {
        using var work = await programs.OpenAsync(copy.Path, ct);
        using var admin = await programs.OpenAsync(Admin(copy), ct);
        if (await work.StatAsync("") is not { Link: false, Identity: { } id } || expected is not null && id != expected ||
            await admin.StatAsync("") is not { Link: false } ||
            await work.StatAsync(".git") is not { Link: false, Folder: false } ||
            await Read(work, ".git", ct) != $"gitdir: {Admin(copy)}" ||
            await Read(admin, "gitdir", ct) != $"{copy.Path}/.git" ||
            await Read(admin, "locked", ct) != Reason(copy))
            throw new IOException($"Checkout identity changed at {copy.Path}");
        if (await admin.StatAsync("index.lock") is not null) throw new IOException($"Git lock at {Admin(copy)}/index.lock");
        return id;
    }

    // Git stages a nested repository as one commit id, leaving its files and objects behind.
    async Task CheckNestedAsync(string path, string index, CancellationToken ct)
    {
        var entries = await programs.WithIndex(path, index, ct, "ls-files", "--stage", "-z");
        foreach (var entry in entries.Split('\0'))
        {
            if (!entry.StartsWith("160000 ", StringComparison.Ordinal)) continue;
            var nested = entry[(entry.IndexOf('\t') + 1)..];
            if (await PresentAsync($"{path}/{nested}/.git", ct))
                throw new IOException($"A save cannot keep the repository inside {nested}");
        }
    }

    public async Task<(CopyReturn Result, string Head)> SaveAsync(CopyLease copy, CancellationToken ct)
    {
        var path = copy.Path;
        var head = await programs.Git(path, ct, "rev-parse", "HEAD");
        var dirty = await programs.Git(path, ct, "status", "--porcelain=v1", "-z", "--untracked-files=all");
        var saved = head;
        if (dirty.Length > 0)
        {
            // A second parent keeps staged content that a subsequent edit or deletion would hide.
            // Use a private index so a failed save never rewrites the user's staging area.
            var index = $"{Admin(copy)}/daoris-index";
            var conflicts = await programs.Git(path, ct, "ls-files", "--unmerged", "-z");
            var staged = conflicts.Length == 0 ? await programs.Git(path, ct, "write-tree") : null;
            await programs.WithIndex(path, index, ct, "read-tree", staged ?? head);
            await programs.WithIndex(path, index, ct, "add", "-A", "--", ".");
            await CheckNestedAsync(path, index, ct);
            var tree = await programs.WithIndex(path, index, ct, "write-tree");
            var second = staged is null || staged == tree ? null : await Commit(staged);
            saved = await Commit(tree, second);
        }

        string? reference = null;
        if (dirty.Length > 0 || head != copy.Commit)
        {
            reference = $"refs/daoris/saves/{copy.Id}";
            await programs.Git(path, ct, "update-ref", reference, saved);
        }
        var risk = await CheckoutFiles.AtRiskAsync(programs, copy, ct);
        return (new(copy.Id, reference, risk), head);

        Task<string> Commit(string tree, string? second = null) =>
            programs.Git(path, ct, ["-c", "user.name=Daoris", "-c", "user.email=daoris@daoris.invalid", "commit-tree", tree,
                "-p", head, .. second is null ? Array.Empty<string>() : new[] { "-p", second }, "-m", $"Daoris save for {copy.Task}"]);
    }

    public async Task RemoveAsync(CopyLease copy, string identity, string head, CancellationToken ct)
    {
        var path = copy.Path;
        var trash = $"{path}.trash";
        if (await PresentAsync(path, ct))
        {
            await VerifyAsync(copy, identity, ct);
            Programs.Check(await programs.Hal.MoveAsync(path, trash, writes.Deadline, cancel: ct));
        }
        if (await Stat(trash, ct) is { } aside)
        {
            if (aside.Link || aside.Identity != identity) throw new IOException($"Different folder at {trash}");
            Programs.Check(await programs.Hal.DeleteAsync(trash, writes.Deadline, recursive: true, cancel: ct));
        }
        // Only unregister the exact, now missing checkout. Never prune somebody else's worktree.
        var repo = copy.Repository;
        if (await PresentAsync(Admin(copy), ct))
        {
            using var admin = await programs.OpenAsync(Admin(copy), ct);
            var reason = await Read(admin, "locked", ct);
            if (await admin.StatAsync("index.lock") is not null) throw new IOException($"Git lock at {Admin(copy)}/index.lock");
            if (await Read(admin, "gitdir", ct) != $"{path}/.git" || reason != "" && reason != Reason(copy) || await PresentAsync(path, ct))
                throw new IOException($"Different registration at {path}");
            if (reason != "") await programs.Git(repo, ct, "worktree", "unlock", path);
            await programs.Git(repo, ct, "worktree", "remove", path);
        }
        // A crash after deleting the ref can leave only the completion fact outstanding.
        if (copy.Branch is not { } branch || !await programs.Matches(repo, ct, "show-ref", "--verify", "--quiet", Branch(branch))) return;
        var list = await programs.Git(repo, ct, "worktree", "list", "--porcelain", "-z");
        if (list.Split('\0').Contains($"branch {Branch(branch)}")) throw new IOException($"{branch} is checked out elsewhere");
        await programs.Git(repo, ct, "update-ref", "-d", Branch(branch), head);
    }
}
