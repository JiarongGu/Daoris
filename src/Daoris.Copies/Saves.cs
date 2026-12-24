using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>What a checkout held when it was given back, as commits nothing else moves. Deleting it needs one of these, verified.</summary>
sealed record Save(string Head, string? Staged, string? Tree, string Commit, CopyReturn Result);

sealed class Saves(Folders folders, Registration registration, GitPrograms git, RepositoryCalls repositories, RecordWrites writes)
{
    // Neither a conflict nor a file Git was told to skip can be certified by a scan.
    internal static async Task CheckIndexAsync(Folders folders, GitPrograms git, string path, CancellationToken ct)
    {
        using var work = await folders.OpenAsync(path, ct);
        foreach (var entry in await new Checkout(git, path).IndexAsync(ct))
        {
            if (entry.Stage != 0) throw new IOException($"Unresolved conflict in the index at {path}");
            if (entry.Skipped) throw new IOException($"Git skips a tracked file at {path}: {entry.Path}");
            if (entry.Submodule && await work.StatAsync(entry.Path) is { Folder: true, Link: false } && (await work.ListAsync(entry.Path)).Count != 0)
                throw new IOException($"A save cannot keep the submodule inside {entry.Path}");
        }
    }

    // A consumer's copy is returned whole: nothing ignored in it is anyone's work. A task's copy keeps its writer's
    // ignored files, not the ones Copies carried in or the set-up made (brought), nor what a build says it wrote.
    public async Task<Save> SaveAsync(CopyLease copy, bool owned, string[] brought, CancellationToken ct, Save? before = null, bool aside = false)
    {
        var path = aside ? Folders.Trash(copy) : copy.Path;
        var files = new Checkout(git, path);
        await registration.CheckModulesAsync(copy, ct);
        // Saves are serialized. Even a clean retry can follow a crash during read-tree or add.
        await files.ClearAsync(Registration.Of(copy), ct);
        if (owned)
        {
            using var work = await folders.OpenAsync(path, ct);
            await CheckoutFiles.CheckNestedAsync(work, ct);
        }
        await CheckIndexAsync(folders, git, path, ct);
        var head = await repositories.AskAsync(path, r => r.CommitAsync("HEAD", ct), ct);
        var state = await files.StatusAsync(Untracked.Files, ct, ignored: owned);
        string? staged = null, tree = null;
        // The status goes by the index. Where another clock dates that it can pass over an edit, so there every file is read.
        var known = await registration.OneClockAsync(copy, ct);
        if (!known || state.Any(file => !file.Ignored)) (staged, tree) = await files.SnapshotAsync(Registration.Of(copy), ct);
        if (!known && staged == tree && tree == await repositories.AskAsync(path, r => r.TreeAsync(head, ct), ct)) (staged, tree) = (null, null);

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
            await new RepositoryChanges(git, path).CreateAsync(reference, saved, ct);
        }
        var risk = !owned ? [] : await CheckoutFiles.AtRiskAsync(folders, files, copy, path, [.. state.Where(file => file.Ignored).Select(file => file.Path)], brought, ct);
        if (reference is not null && await repositories.AskAsync(path, r => r.CommitAsync(reference, ct), ct) != saved)
            throw new IOException($"Could not verify the save at {reference}");
        return new(head, staged, tree, saved, new(copy.Id, reference, risk,
            risk.Length == 0 ? null : $"Ignored files outside the save at {path}"));

        Task<string> Commit(string tree, string? second = null) =>
            repositories.AddAsync(path, Registration.Of(copy), r => r.AddCommitAsync(tree, second is null ? [head] : [head, second],
                $"Daoris save for {copy.Task}", Worktrees.By(writes.Clock), ct), ct);
    }
}
