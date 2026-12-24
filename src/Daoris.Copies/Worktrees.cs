using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>A checkout from its making to the end of its branch. Git makes, follows and forgets it, and <see cref="Registration"/> says it is still ours.</summary>
sealed class Worktrees(Folders folders, Registration registration, GitPrograms git, RepositoryCalls repositories, RecordWrites writes)
{
    /// <summary>Who makes a commit of Daoris's own.</summary>
    internal static (string Name, string Email, DateTimeOffset At) By(TimeProvider clock) => ("Daoris", "daoris@daoris.invalid", clock.GetLocalNow());

    internal static string Branch(string name) => $"refs/heads/{name}";
    RepositoryChanges Change(CopyLease copy) => new(git, copy.Repository);

    // A fresh home restarts the record's numbers, so a name can meet a branch an earlier home kept.
    // Take the first name no branch holds, alone or as a folder; MakeAsync still creates it only where none exists.
    public async Task<string> UnusedAsync(string repo, string name, CancellationToken ct)
    {
        var branch = name;
        for (var n = 2; (await repositories.AskAsync(repo, r => r.ReferencesAsync(Branch(branch), ct), ct)).Count > 0; n++)
            branch = $"{name}.{n}";
        return branch;
    }

    public async Task<string> MakeAsync(CopyLease copy, CancellationToken ct)
    {
        await folders.CreateAsync(Folders.Parent(copy.Path), ct);
        var elsewhere = await git.KeptElsewhereAsync(Folders.Parent(copy.Path), ct);
        var (identity, written) = await RegisterAsync(copy, copy.Commit, ct, files: !elsewhere);
        // The Git of the system that keeps the files writes them, once the checkout's link leads it to the repository.
        if (elsewhere)
        {
            await new Checkout(git, copy.Path).WriteAsync(ct);
            written = writes.Clock.GetTimestamp();
        }
        await SettleAsync(copy, written, ct);
        return identity;
    }

    /// <summary>Adds the checkout with its branch from a commit, bound to this reservation. Without its <paramref name="files"/> the caller brings them. Gives its identity
    /// and when Git had written it.</summary>
    public async Task<(string Identity, long Written)> RegisterAsync(CopyLease copy, string commit, CancellationToken ct, bool files = false)
    {
        // Only a checkout whose link the other system can follow is made for both. Any other stays as this system's Git makes it.
        if (await registration.ReachesAsync(copy, ct)) await CopySettings.WriteAsync(folders, git, repositories, copy, ct);
        // A worktree add -b can fail after creating the branch. Give even that first step
        // an owner recoverable from Git, without adopting a branch at the same commit.
        if (copy.Branch is { } branch) await Change(copy).CreateAsync(Branch(branch), commit, ct, Registration.Reason(copy));
        await Change(copy).AddCheckoutAsync(copy.Path, copy.Branch ?? commit, copy.Branch is null, Registration.Reason(copy), ct, files);
        var written = writes.Clock.GetTimestamp();
        return (await registration.ShareAsync(copy, await registration.VerifyAsync(copy, null, ct), ct), written);
    }

    // Git takes a file of the same length and the same second for unchanged, unless its index is no younger than the file. Where another clock dates the index and
    // is ahead, that never holds, and an edit in the second the files were written would stay out of the commit. So nobody gets them within that second.
    async Task SettleAsync(CopyLease copy, long written, CancellationToken ct)
    {
        if (await registration.OneClockAsync(copy, ct)) return;
        // Include a tick of the file clock. The time spent verifying the registration already counts.
        var left = TimeSpan.FromMilliseconds(1100) - writes.Clock.GetElapsedTime(written);
        if (left > TimeSpan.Zero) await Task.Delay(left, writes.Clock, ct);
    }

    public async Task CheckAsync(CopyLease copy, string identity, CancellationToken ct, bool reading = false)
    {
        if (await CheckoutAsync(copy, identity, ct) != copy.Commit)
            throw new IOException("The checkout moved from the requested commit");
        if (copy.Branch is null)
        {
            await Saves.CheckIndexAsync(folders, git, copy.Path, ct);
            if ((await new Checkout(git, copy.Path).StatusAsync(reading ? Untracked.Files : Untracked.No, ct)).Count != 0)
                throw new IOException($"Files changed in proof candidate {copy.Commit}");
        }
    }

    public async Task<string> CheckoutAsync(CopyLease copy, string identity, CancellationToken ct)
    {
        await registration.VerifyAsync(copy, identity, ct);
        var (branch, commit) = await repositories.AskAsync(copy.Path, r => r.HeadAsync(ct), ct);
        if (branch != copy.Branch) throw new IOException("The checkout switched to a different branch");
        return commit ?? throw new IOException("The checkout is on no commit");
    }

    /// <summary>What a writer's checkout holds that its branch does not.</summary>
    public async Task<LeftOut> LeftAsync(CopyLease copy, string identity, string tip, CancellationToken ct)
    {
        await registration.VerifyAsync(copy, identity, ct);
        var on = (await repositories.AskAsync(copy.Path, r => r.HeadAsync(ct), ct)).Branch ?? "HEAD";
        // An untracked folder stays one entry.
        var files = (await new Checkout(git, copy.Path).StatusAsync(Untracked.Folders, ct)).ToLookup(file => file.Untracked, file => file.Path);
        return new(on == copy.Branch ? null : on, [.. files[false]], [.. files[true]], tip == copy.Commit);
    }

    public async Task UnregisterAsync(CopyLease copy, CancellationToken ct)
    {
        // Only unregister the exact, now missing checkout. Never prune somebody else's worktree.
        var (standing, locked) = await registration.LeftAsync(copy, ct);
        if (standing) await Change(copy).RemoveCheckoutAsync(copy.Path, locked, ct);
        await folders.RemoveAsync(CopySettings.Beside(copy.Path), ct);
        await registration.ForgetLinkAsync(copy, ct);
    }

    async Task<bool> StandsAsync(string repo, string branch, CancellationToken ct) =>
        (await repositories.AskAsync(repo, r => r.ReferencesAsync(Branch(branch), ct), ct)).Contains(Branch(branch));

    // Only an abandoned reservation can roll back branch creation. A handed-out branch belongs to Land.
    public async Task UndoReservationAsync(CopyLease copy, CancellationToken ct)
    {
        if (copy.Branch is not { } branch || !await StandsAsync(copy.Repository, branch, ct)) return;
        if (await Change(copy).MarkAsync(Branch(branch), ct) != Registration.Reason(copy)) return;
        await RetireAsync(copy, copy.Commit, ct);
    }

    public async Task RetireAsync(CopyLease copy, string tip, CancellationToken ct)
    {
        var branch = copy.Branch!;
        if (!await StandsAsync(copy.Repository, branch, ct)) return;
        if (await Change(copy).IsCheckedOutAsync(Branch(branch), ct)) throw new IOException($"{branch} is checked out elsewhere");
        await Change(copy).DeleteAsync(Branch(branch), tip, ct);
    }

    /// <summary>Moves the task's branch and its files to the merged commit while the destination stands where it was merged from. Where that moved, gives the
    /// commit it is at now.</summary>
    public async Task<string?> AdvanceAsync(CopyLease copy, string head, string from, string to, CancellationToken ct)
    {
        var files = new Checkout(git, copy.Path);
        await files.CheckFollowsAsync(from, to, ct);
        ct.ThrowIfCancellationRequested();
        // Pin both refs in one Git transaction. A destination rewind must
        // leave even the prepared task branch untouched. Finish checkout on stop.
        using var settle = new CancellationTokenSource(writes.Lease, writes.Clock);
        try { await new RepositoryChanges(git, copy.Path).MoveAsync(Branch(copy.Branch!), from, to, (Branch(copy.Source), head), settle.Token); }
        catch (IOException)
        {
            if (await repositories.ResolveAsync(copy.Repository, copy.Source, null, ct) is var latest && latest != head) return latest;
            throw;
        }
        await files.FollowAsync(from, to, settle.Token);
        await SettleAsync(copy, writes.Clock.GetTimestamp(), settle.Token);
        return null;
    }
}
