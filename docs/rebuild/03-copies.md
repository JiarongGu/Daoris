# Wave 2: unit 3 (Copies) with the kernel's second slice

Purpose: give a piece of work a bounded working copy of its repository, keep what it leaves until it is safe to lose,
take every git act the product makes, and say by content whether a change is on a line. Ceiling: Copies 9,000 / 7,000
lines, the kernel's second slice inside the kernel's 8,000 / 6,000; tests at most 0.7 of production (the owner: only the
tests that are needed). Builders read this note and `03-copies-harvest.md`; never the reference area.

## Kernel, slice 2

```csharp
public sealed class FactLog<T>                          // one append-only JSON-lines file per stream, in the store's folder
{
    public FactLog(string folder, string stream, IClock clock);
    public long Append(T fact);                          // written and flushed before it returns; returns its sequence
    public IReadOnlyList<(long Seq, DateTimeOffset At, T Fact)> Read(long after = 0);
    public TState Fold<TState>(TState seed, Func<TState, T, TState> step);   // a state is always a fold, never stored
}

public sealed class Leases                             // the machine queue: places of a kind, first asked first served
{
    public Leases(FileStore store, IClock clock);
    public Task<Lease> TakeAsync(string kind, int places, string holder, string reason, CancellationToken ct);
    public IReadOnlyList<LeaseView> Of(string kind);    // held and waiting, each with holder, reason, since and place
}
public sealed class Lease : IAsyncDisposable { public string Kind { get; } public string Holder { get; } }
```

A lease records its holder's process and start time; one whose holder is gone is freed at the next take. Waits are
persisted, so a restart keeps each wait's place.

## Copies: the contract

```csharp
public sealed record RepoId(string Value);
public sealed record CopyRequest(RepoId Repo, string Branch, string Base, string Holder);
public sealed record CopyLease(string Id, RepoId Repo, string Branch, string Path);   // Path goes to the agent, never to a row
public sealed record SaveId(string Value);
public enum Landing { Landed, NotLanded, Unknown }
public sealed record Proof(Landing Answer, string How, string LineTip, IReadOnlyList<string> ConflictPaths);

public interface ICopies
{
    Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct);   // waits in the repository's queue, its reason visible
    Task<SaveId> SaveAsync(CopyLease copy, CancellationToken ct);
    Task ReturnAsync(CopyLease copy, CancellationToken ct);                   // saves first if anything is unsaved, then frees
    Task<CopyLease> RestoreAsync(SaveId save, string holder, CancellationToken ct);
    Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct);
    IRowSource Rows { get; }                                                  // kind `copy` (09-rows.md)
}
```

Delivery's land acts (merge into a line, push) are added here in wave 3 as new members: Copies stays the only caller of
git.

## Inside

- **Git in-process, the git program only for the network** (the owner's direction). Local acts (refs, ancestry, trees,
  commits, worktrees and their locks, switching, saving through a private index, the merge proof) use the LibGit2Sharp
  library in-process: no process per act, and no hooks run. The library is checked against each repository first and
  refuses what it cannot handle (a non-SHA-1 object format, replace refs, unusual config) with the reason; no library
  exception leaves the contract. The `git` program runs only for fetch, push and pull, which need credential helpers and
  remote protocols: no shell, no window, UTF-8, a timeout and a tree kill on every call, `-c core.longpaths=true`, and
  every repository-locating `GIT_*` variable dropped. One writer per repository at a time.
- **Slots.** Worktrees of the one repository at fixed paths `<copies root>/<repo>/k-<n>`, never moved. One keeper per
  repository takes, resets, saves, returns and removes. A slot is made only when a take waits and the repository is under
  its declared `max`, its byte budget and the machine's disk floor; otherwise the take waits, first asked first served,
  with its reason. A leased slot is `git worktree lock`ed and unlocked when returned.
- **Reset in place.** A free slot is switched with `git switch -C <branch> <base>`, hooks held off; ignored files (built
  dependencies) stay, so git rewrites only differing files.
- **Save.** The head pinned under `refs/daoris/saves/<id>`, and every tracked change and untracked file not ignored
  committed through a private index (the tree's own index and files untouched). Refused, with the reason, while a merge,
  rebase, cherry-pick, revert or bisect is open, or for nested repositories and links. Restore makes the branch at the
  saved head and writes the saved files; the index is not restored, the files are, proved by hash.
- **Removal is link-safe.** A slot is deleted by the keeper's own walk: reparse points are unlinked first and never
  followed, then files, then `git worktree prune`. `git worktree remove` is never called (it follows junctions on Windows
  and deletes their targets). Nothing unsaved is ever removed.
- **Proof by content.** Ancestry first; then the library's in-memory merge of the candidate into the line
  (`MergeCommits`): landed if the result is the line's own tree, not landed if it differs, unknown with the conflict paths
  on a conflict. A failed read is unknown.
  Unknown never counts as landed anywhere.
- **Crash safety.** Every keeper act appends its intent and its end to the repository's fact log; at start the keeper
  folds the log, reads `git worktree list` and the slot folders, and reconciles: a half-made slot is removed, a slot
  whose holder is gone is saved then freed, an unknown folder is saved then removed.
- **Rows.** Kind `copy`, one per slot: Idle (free), Working (leased, Detail the branch), Waiting (a take queued: its
  reason and place), NeedsYou (a save refused, with why); acts `remove` on a free slot (confirm). Words in
  `src/Daoris.Copies/Words.json`, English and Chinese.

## Behaviours to prove (tests first, through the contract, on scratch repositories under `_fixtures/`)

1. Take makes a slot when none is free and under the limits, reuses a free one by resetting it, and waits first come
   first served when at `max`; a waiter's reason and place show in its row.
2. Return saves anything unsaved (tracked changes and untracked files), then frees; a restore writes the same files
   (hash-equal) at the same head.
3. A save refuses an open merge or rebase with its reason.
4. Removal never deletes outside the slot: a junction inside it to a folder outside survives with its target's files.
5. `IsOnAsync`: an ancestor is landed; a cherry-pick and a squash on the line are landed; a change not on the line is
   not landed; a conflicting candidate is unknown with its paths.
6. A restart in the middle of a take, a save and a removal reconciles to a consistent set of slots.
7. The fact log folds back what was appended across a restart; a lease whose holder died is freed.

## Slices

1. Kernel slice 2 (fact log, leases); the git runner; the proof. 
2. Slots: take, reset, save, return, restore, link-safe removal, the queue, the limits, reconciling, the rows.

The cut-over records the census and the unit's row; there is no old code left in the repository to delete.
