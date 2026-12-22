using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

sealed class Worktrees(Programs programs, RecordWrites writes)
{
    static string Admin(CopyLease copy) => $"{copy.Repository.TrimEnd('/')}/.git/worktrees/{copy.Id}";
    static string Reason(CopyLease copy) => $"daoris/{copy.Id}";
    static string Branch(string name) => $"refs/heads/{name}";
    static string Absent(CopyLease copy) => new('0', copy.Commit.Length);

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

    // A fresh home restarts the record's numbers, so a name can meet a branch an earlier home kept.
    // Take the first name no branch holds, alone or as a folder; MakeAsync still creates it only where none exists.
    public async Task<string> UnusedAsync(string repo, string name, CancellationToken ct)
    {
        var branch = name;
        for (var n = 2; await programs.Git(repo, ct, "for-each-ref", "--count=1", "--format=%(refname)", Branch(branch)) != ""; n++)
            branch = $"{name}.{n}";
        return branch;
    }

    public async Task<string> MakeAsync(CopyLease copy, CancellationToken ct)
    {
        if (copy.Repository.Length == 0)
        {
            Programs.Check(await programs.Hal.CreateFolderAsync(copy.Path, writes.Deadline, cancel: ct));
            using var files = await programs.OpenAsync(copy.Path, ct);
            return (await files.StatAsync(""))?.Identity ?? throw new IOException($"No folder at {copy.Path}");
        }
        // A worktree add -b can fail after creating the branch. Give even that first step
        // an owner recoverable from Git, without adopting a branch at the same commit.
        if (copy.Branch is { } branch)
            await programs.Git(copy.Repository, ct, "update-ref", "--no-deref", "--create-reflog", "-m", Reason(copy),
                Branch(branch), copy.Commit, Absent(copy));
        string[] target = copy.Branch is null ? ["--detach", copy.Path, copy.Commit] : [copy.Path, copy.Branch];
        await programs.Git(copy.Repository, ct, ["-c", "worktree.useRelativePaths=false", "worktree", "add", "--quiet", "--lock",
            "--reason", Reason(copy), .. target]);
        return await VerifyAsync(copy, null, ct);
    }

    public async Task<string[]> PrepareAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        var carried = await CheckoutFiles.PrepareAsync(programs, copy, ct);
        await CheckAsync(copy, identity, ct);
        return carried;
    }

    public async Task CheckAsync(CopyLease copy, string identity, CancellationToken ct, bool reading = false)
    {
        if (await CheckoutAsync(copy, identity, ct) != copy.Commit)
            throw new IOException("The checkout moved from the requested commit");
        if (copy.Branch is null)
        {
            await CheckIndexAsync(copy.Path, ct);
            if ((await Status(copy.Path, reading ? "all" : "no", ct)).Length != 0)
                throw new IOException($"Files changed in proof candidate {copy.Commit}");
        }
    }

    public async Task<string> CheckoutAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        await VerifyAsync(copy, identity, ct);
        if (await programs.Git(copy.Path, ct, "rev-parse", "--abbrev-ref", "HEAD") != (copy.Branch ?? "HEAD"))
            throw new IOException("The checkout switched to a different branch");
        return await programs.Git(copy.Path, ct, "rev-parse", "HEAD");
    }

    async Task<FileEntry?> Stat(string path, CancellationToken ct)
    {
        var stat = await programs.Hal.StatAsync(path, writes.Deadline, cancel: ct);
        Programs.Check(stat);
        return stat.Value;
    }

    public async Task<bool> PresentAsync(string path, CancellationToken ct) => await Stat(path, ct) is not null;

    async Task<string> Read(ILease lease, string file, CancellationToken ct)
    {
        var text = Encoding.UTF8.GetString(await lease.ReadAsync(file, ct) ?? []).TrimEnd('\r', '\n');
        return file == "locked" ? text : programs.Portable(text);
    }

    // The registration and the checkout must point at each other. The lock binds them to this reservation.
    public async Task<string> VerifyAsync(CopyLease copy, string? expected, CancellationToken ct, bool aside = false)
    {
        var path = aside ? Trash(copy) : copy.Path;
        using var work = await programs.OpenAsync(path, ct);
        if (copy.Repository.Length == 0)
            return (await work.StatAsync(""))?.Identity is { } room && room == expected ? room :
                throw new IOException($"A different folder is at {path}");
        using var admin = await programs.OpenAsync(Admin(copy), ct);
        if (await work.StatAsync("") is not { Link: false, Identity: { } id } || expected is not null && id != expected ||
            await admin.StatAsync("") is not { Link: false } ||
            await work.StatAsync(".git") is not { Link: false, Folder: false } ||
            await Read(work, ".git", ct) != $"gitdir: {Admin(copy)}" ||
            await Read(admin, "gitdir", ct) != $"{copy.Path}/.git" ||
            await Read(admin, "locked", ct) != Reason(copy))
            throw new IOException($"Checkout identity changed at {path}");
        if (await admin.StatAsync("index.lock") is not null) throw new IOException($"Git lock at {Admin(copy)}/index.lock");
        if (aside) await CheckModulesAsync(copy, admin);
        return id;
    }

    Task<string> Status(string path, string untracked, CancellationToken ct) =>
        programs.Git(path, ct, "status", "--porcelain=v1", "-z", $"--untracked-files={untracked}", "--ignore-submodules=none");

    async Task CheckIndexAsync(string path, CancellationToken ct)
    {
        if ((await programs.Git(path, ct, "ls-files", "--unmerged", "-z")).Length > 0)
            throw new IOException($"Unresolved conflict in the index at {path}");
        var entries = await programs.Git(path, ct, "ls-files", "-v", "--stage", "-z");
        using var work = await programs.OpenAsync(path, ct);
        foreach (var entry in entries.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            // Lowercase and S mean assume-unchanged and skip-worktree. Neither certifies the file on disk.
            if (char.IsAsciiLetterLower(entry[0]) || entry[0] == 'S')
                throw new IOException($"Git skips a tracked file at {path}: {entry}");
            if (!entry.StartsWith("H 160000 ", StringComparison.Ordinal)) continue;
            var name = entry[(entry.IndexOf('\t') + 1)..];
            if (await work.StatAsync(name) is { Folder: true, Link: false } && (await work.ListAsync(name)).Count != 0)
                throw new IOException($"A save cannot keep the submodule inside {name}");
        }
    }

    public sealed record Save(string Head, string? Staged, string? Tree, string Commit, CopyReturn Result);

    // Deinit empties the checkout but leaves the submodule's object database in the registration.
    static async Task CheckModulesAsync(CopyLease copy, ILease admin)
    {
        if (await admin.StatAsync("modules") is { Folder: true })
            throw new IOException($"A save cannot keep submodule commits in {Admin(copy)}/modules");
    }

    const string IndexPrefix = "daoris-index-";

    // Saves are serialized. Even a clean retry can follow a crash during read-tree or add.
    async Task ClearIndexesAsync(CopyLease copy, ILease admin, CancellationToken ct)
    {
        foreach (var (name, entry) in await admin.ListAsync())
        {
            if (entry.Folder || entry.Link || !name.StartsWith(IndexPrefix, StringComparison.Ordinal)) continue;
            var id = name[IndexPrefix.Length..];
            if (id.EndsWith(".lock", StringComparison.Ordinal)) id = id[..^5];
            if (Guid.TryParseExact(id, "N", out _))
                Programs.Check(await programs.Hal.DeleteAsync($"{Admin(copy)}/{name}", writes.Deadline, cancel: ct));
        }
    }

    // A consumer's copy is returned whole: nothing ignored in it is anyone's work. A task's copy keeps its writer's
    // ignored files, not the ones Copies carried in or the set-up made (brought).
    public async Task<Save> SaveAsync(CopyLease copy, bool owned, string[] brought, CancellationToken ct, Save? before = null)
    {
        var path = copy.Path;
        using var admin = await programs.OpenAsync(Admin(copy), ct);
        await CheckModulesAsync(copy, admin);
        await ClearIndexesAsync(copy, admin, ct);
        using var work = await programs.OpenAsync(path, ct);
        if (owned) await CheckoutFiles.CheckNestedAsync(work, ct);
        await CheckIndexAsync(path, ct);
        var head = await programs.Git(path, ct, "rev-parse", "HEAD");
        string? staged = null, tree = null;
        if ((await Status(path, "all", ct)).Length > 0)
        {
            staged = await programs.Git(path, ct, "write-tree");
            var index = $"{Admin(copy)}/{IndexPrefix}{Guid.NewGuid():N}";
            try
            {
                await programs.WithIndex(path, index, ct, "read-tree", staged);
                await programs.WithIndex(path, index, ct, "add", "-A", "--", ".");
                tree = await programs.WithIndex(path, index, ct, "write-tree");
            }
            finally { await ClearIndexesAsync(copy, admin, CancellationToken.None); }
        }

        string? reference = null;
        var saved = head;
        if (before is not null && (head, staged, tree) == (before.Head, before.Staged, before.Tree))
            (reference, saved) = (before.Result.Save, before.Commit);
        else if (tree is not null || head != copy.Commit)
        {
            // The second parent preserves staging even when a later edit or deletion hides it.
            var second = staged is null || staged == tree ? null : await Commit(staged);
            if (tree is not null) saved = await Commit(tree, second);
            reference = $"refs/daoris/saves/{copy.Id}/{Guid.NewGuid():N}";
            await programs.Git(path, ct, "update-ref", "--no-deref", reference, saved, Absent(copy));
        }
        var risk = owned ? await CheckoutFiles.AtRiskAsync(programs, copy, brought, ct) : [];
        if (reference is not null && await programs.Git(path, ct, "rev-parse", "--verify", $"{reference}^{{commit}}") != saved)
            throw new IOException($"Could not verify the save at {reference}");
        return new(head, staged, tree, saved, new(copy.Id, reference, risk,
            risk.Length == 0 ? null : $"Ignored files outside the save at {path}"));

        Task<string> Commit(string tree, string? second = null) =>
            programs.Git(path, ct, ["-c", "user.name=Daoris", "-c", "user.email=daoris@daoris.invalid", "commit-tree", tree,
                "-p", head, .. second is null ? Array.Empty<string>() : new[] { "-p", second }, "-m", $"Daoris save for {copy.Task}"]);
    }

    public static string Trash(CopyLease copy) => $"{copy.Path}.trash";

    public async Task MoveAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        await VerifyAsync(copy, identity, ct);
        Programs.Check(await programs.Hal.MoveAsync(copy.Path, Trash(copy), writes.Deadline, cancel: ct));
    }

    public async Task DeleteAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        Programs.Check(await programs.Hal.DeleteAsync(Trash(copy), writes.Deadline, recursive: true, cancel: ct, identity: identity));
    }

    public async Task UnregisterAsync(CopyLease copy, CancellationToken ct)
    {
        var path = copy.Path;
        // Only unregister the exact, now missing checkout. Never prune somebody else's worktree.
        var repo = copy.Repository;
        if (await PresentAsync(Admin(copy), ct))
        {
            using var admin = await programs.OpenAsync(Admin(copy), ct);
            await CheckModulesAsync(copy, admin);
            var reason = await Read(admin, "locked", ct);
            if (await admin.StatAsync("index.lock") is not null) throw new IOException($"Git lock at {Admin(copy)}/index.lock");
            if (await Read(admin, "gitdir", ct) != $"{path}/.git" || reason != "" && reason != Reason(copy) || await PresentAsync(path, ct))
                throw new IOException($"Different registration at {path}");
            if (reason != "") await programs.Git(repo, ct, "worktree", "unlock", path);
            await programs.Git(repo, ct, "worktree", "remove", path);
        }
    }

    // Only an abandoned reservation can roll back branch creation. A handed-out branch belongs to Land.
    public async Task UndoReservationAsync(CopyLease copy, CancellationToken ct)
    {
        var repo = copy.Repository;
        if (copy.Branch is not { } branch || !await programs.Matches(repo, ct, "show-ref", "--verify", "--quiet", Branch(branch))) return;
        if (await programs.Git(repo, ct, "reflog", "show", "-1", "--format=%gs", Branch(branch)) != Reason(copy)) return;
        await RetireAsync(copy, copy.Commit, ct);
    }

    public async Task RetireAsync(CopyLease copy, string tip, CancellationToken ct)
    {
        var repo = copy.Repository;
        var branch = copy.Branch!;
        if (!await programs.Matches(repo, ct, "show-ref", "--verify", "--quiet", Branch(branch))) return;
        var list = await programs.Git(repo, ct, "worktree", "list", "--porcelain", "-z");
        if (list.Split('\0').Contains($"branch {Branch(branch)}")) throw new IOException($"{branch} is checked out elsewhere");
        await programs.Git(repo, ct, "update-ref", "--no-deref", "-d", Branch(branch), tip);
    }
}
