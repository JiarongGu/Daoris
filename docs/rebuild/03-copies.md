# Wave 2: unit 3 (Copies) with the kernel's second slice

Purpose: give a piece of work a bounded working copy of its repository, keep what it leaves until it is safe to lose,
take every git act the product makes, and say by content whether a change is on a line. Ceiling: Copies 9,000 / 7,000
lines, the kernel's second slice inside the kernel's 8,000 / 6,000; tests at most 0.7 of production (root: only the
tests that are needed). Builders read this note and `03-copies-harvest.md`; never the reference area.

## Kernel, slice 2

```csharp
public sealed class FactLog<T>                          // one append-only JSON-lines file per stream, in the store's folder
{
    public FactLog(string folder, string stream, TimeProvider clock);
    public long Append(T fact);                          // written and flushed before it returns; returns its sequence
    public IReadOnlyList<(long Seq, DateTimeOffset At, T Fact)> Read(long after = 0);
    public TState Fold<TState>(TState seed, Func<TState, T, TState> step);   // a state is always a fold, never stored
}

public sealed class Scheduler                          // the machine's one in-memory queue (`30-scheduler.md`): what may run now
{
    public Scheduler(IMachine machine, TimeProvider clock, FileStore? costs = null);
    public Task<AdmissionLease> TakeAsync(AdmissionRequest ask, CancellationToken ct);   // a check or a copy by the measure, or a key: one holder at a time, first asked first served
    public IReadOnlyList<Standing> Of(string key);      // under a key: the holder and those waiting, each with since and position
}
public sealed class AdmissionLease : IAsyncDisposable { }
```

Nothing of the scheduler is stored but what each work cost; a host that ends takes its processes with it, and each owner asks again, passing the time it first asked so
a place under a key is kept.

## Copies: the contract

```csharp
public sealed record RepoId(string Value);
public sealed record CopyRequest(RepoId Repo, string Branch, string Base, string Holder);
public sealed record CopyLease(string Id, RepoId Repo, string Branch, string Path);   // Path goes to the agent, never to a row
public enum Landing { Landed, NotLanded, Unknown }
public sealed record Proof(Landing Answer, string How, string LineTip, IReadOnlyList<string> ConflictPaths);

public interface ICopies
{
    Task<CopyLease> TakeAsync(CopyRequest request, CancellationToken ct);   // waits in the repository's queue, its reason visible
    Task ReturnAsync(CopyLease copy, CancellationToken ct);                   // saves first if anything is unsaved, then frees
    Task<Proof> IsOnAsync(RepoId repo, string candidate, string line, CancellationToken ct);
    IRowSource Rows { get; }                                                  // kinds `copy`, `fact` and `change` (09-rows.md)
}
```

Delivery's land acts (merge into a line, push) are added here in wave 3 as new members: Copies stays the only caller of
git. So is the address a route's plugin is told (`RemoteAsync`, D388): `origin`'s push URL, read in-process, with any user,
password or token, its query and its fragment left out (`https://user:token@host/x?t=1` is `https://host/x`, `git@host:x` is `host:x`;
the host part runs to the first `/`, since a password may hold a `#` or a `?`); a repository with none, one whose remote is a path on this
machine, or one that keeps an `@` once its user-info is cut (user-info it cannot tell apart from the path), is refused with why, so a plugin never
gets a machine path or a secret. And so is a route's look at its line (`FetchLineAsync`): `origin`'s line fetched by the network git and the
line here fast-forwarded to it, its checkout following as a merge's does; a line level or ahead is left, and one that diverged is never moved but
refused with why. A repository with no `origin` has nothing to fetch.

What a repository holds at a commit is read through one more port, `ISnapshots` (the map, `33-map.md`), which Copies implements beside `ICopies`: `TipAsync` (the commit a
local branch stands at, null where there is none), `FilesAsync` (every file of the commit's tree with its blob id) and `TextAsync` (a blob's text, refused past 2 MiB), all in-process and from
no checkout, each refusing a name that is no commit or blob.

A builder's own tools (`05-lines.md`, *Daoris's own tools*) act on its held copy through members of this contract too, each refusing a copy not held:
`StatusAsync`, `DiffAsync` and `LogAsync` read it in-process under the keeper's gate (paths relative to the copy, taken literally; options fixed, so no
index fallback, output file, external diff or pager exists to ask for); `CommitAsync` commits everything changed on its branch beside Save, with no hook and
the same refusals plus an empty change and a copy off its branch, by the repository's own identity read from its own config through the copy, else Daoris's, never the machine's global one (`CommitIdentity`, the one source of every commit Daoris makes: a save, a merge, Apply's commit); and `ScriptAsync` runs a script of the copy under Node's
permission model, outside the gate, writing none of the places the ruler guards at the copy's top (`CopyPaths.Guarded`, the one list both read), and none
while a link in the copy leads out of it, with `node:sqlite` off, a preload refusing the calls on other processes, and a Node resolved once and no older
than `LeastNode` (`05-lines.md`). The reads, like a commit, open the copy only where the library can be trusted with it (`SlotGit.OpenTrusted`). What they hand back is bounded by `ToolOutput`.

## Inside

- **Git in-process, the git program only for the network** (root’s direction). Local acts (refs, ancestry, trees,
  commits, worktrees and their locks, switching, saving through a private index, the merge proof) use the LibGit2Sharp
  library in-process: no process per act, and no hooks run. The library is checked against each repository first and
  refuses what it cannot handle (a non-SHA-1 object format, replace refs, unusual config) with the reason; no library
  exception leaves the contract. The `git` program runs only for fetch, push and pull, which need credential helpers and
  remote protocols: no shell, no window, UTF-8, a timeout and a tree kill on every call, `-c core.longpaths=true`, and
  every repository-locating `GIT_*` variable dropped. One act at a time per repository under the keeper's gate, and, outside it, one make of a new slot at a time.
- **Slots.** Worktrees of the one repository at fixed paths `<copies root>/<repo>/k-<n>`, never moved. One keeper per
  repository takes, resets, saves, returns and removes. A free slot is always taken. A slot is made only when a take finds none free and no make is running, and then
  only where the scheduler admits a `copy` ask (a take behind a make asks once that make has ended, so the drive it reads already holds that slot): the drive's free space against what the last slot of the repository took, and no fixed count of slots (the old `max` and disk floor
  are gone); a drive that stays short past `CopiesOptions.Patience` refuses the take with the disk words. The new slot's number is reserved under the gate (marked, so no take picks it) and its worktree is made outside it, so no other call on the repository waits on a clone; the gate takes it again to lease it, and a make that fails frees the number and removes the half folder. A restart finds a reservation as a half-made slot in the fact log and removes it. A slot being made has a row, *Making a copy* (Working, its taker's branch the subject), and its own branch `k-<n>` counts as held, so a tidy leaves it. A leased slot is locked (as `git worktree lock` does) and unlocked when returned. The queue of takes is the keeper's own, in
memory: a take that finds one ahead of it waits behind, first asked first served, and a wait lives only as long as its caller's task, so a restart ends every wait and each caller asks again. The head
of the queue shows the scheduler's reason (`machine.waits.disk`), the others "ahead" and their place; the head wakes when a slot is returned, when a make ends or fails, and when the scheduler admits it, with no timer of its own. Creation is `CopiesOptions` (`Locate`, `Root`, `State`, `Scheduler`, `Patience`);
a repository name is a plain name, so a path never comes from a caller.
- **Reset in place.** A free slot is detached at `<base>` by a forced checkout and the branch is made there (`switch -C`), through
  the library, so no hook can run; ignored files (built dependencies) stay and only differing files are rewritten. A slot is freed
  clean: after its save the tracked changes are discarded, untracked files removed (ignored stay) and the head detached, so a free
  slot never carries a holder's files and its branch name can be made in another slot.
- **What a copy carries.** At each take, the files the repository declares under `copies.carry` in `daoris.json` (at the
  main checkout's head) are copied from the main checkout into the slot: files git does not keep that the checks need, such as a
  private-name list. Only a path inside the repository that git ignores is carried, so a carried file is never a change to save or
  land; one the main checkout lacks is skipped. The land tool and the worktree setup carry the same list by the same rule (`tools/worktree-setup.mjs`), and a carried file stays in a free slot until the next take writes it again.
- **Save.** `refs/daoris/saves/<id>` names a commit, made with no hook, whose parent is the head (so the ref pins the head) and
  whose tree is the head's with every tracked change and untracked file not ignored written into it. The tree is built apart in
  memory (`TreeDefinition`), which is the private index: the slot's own index and files are untouched. The commit's message names
  the branch. Refused, with the reason, while a merge,
  rebase, cherry-pick, revert or bisect is open, or for nested repositories and links. A save is written by return, settle, switch and discard; nothing restores one yet.
- **Removal is link-safe.** A slot is deleted by the keeper's own walk: reparse points are unlinked first and never
  followed, then files, then the worktree's registration is forgotten (what `git worktree prune` does: the library's own prune leaves it standing, so the
  keeper deletes the registry folder, only once the slot's folder is gone). `git worktree remove` is never called (it follows
  junctions on Windows and deletes their targets). Nothing unsaved is ever removed: a whole slot is saved before it goes, so a write that came after its holder
  left is kept. A folder the system will not let go (a file in use) leaves the slot unusable, said in its row with *Remove* offered again, never free and never
  handed out; the next start removes it again.
- **Proof by content.** Ancestry first; then the library's in-memory merge of the candidate into the line
  (`MergeCommits`): landed if the result is the line's own tree, not landed if it differs, unknown with the conflict paths
  on a conflict. A failed read is unknown.
  Unknown never counts as landed anywhere.
- **Crash safety.** Every keeper act appends its intent and its end to the repository's fact log; at start the keeper
  folds the log, reads `git worktree list` and the slot folders, and reconciles: a half-made slot is removed, a slot
  whose holder is gone is saved then freed, an unknown folder is saved then removed. Only a folder this repository made is
  ever opened: its `.git` file points into this repository's `worktrees/` and that entry's `gitdir` points back at it, and it
  is not a link; any other `k-<n>` is a stranger, left as found and shown as a NeedsYou row. A registration is forgotten
  only when its `gitdir` names the slot being removed and no one else holds its lock.
- **One keeper across processes.** A keeper holds an exclusive lock file `<repo>.keeper` under the copies root, open for its
  life (its process id inside); a second keeper on the same root refuses with that holder named. `Copies` is disposable and
  lets go of the locks, as a dead process does.
- **A branch name taken again** never loses commits: when the existing branch holds commits the base does not reach, its tip
  is pinned under `refs/daoris/saves/<id>` (a save with no file changes, named in the take's end fact) before the branch is
  remade.
- **Accepted as designed.** File modes come from the head (Windows has no executable bit to keep); empty folders are not
  saved; ignored files stay with the slot between holders.
- **Rows.** Kind `copy`, one per slot: Idle (free), Working (leased, Detail the branch), Waiting (a take queued: its
  reason and place), NeedsYou (a save refused, or a removal that could not finish, with why); acts `remove` on a free or unusable slot (confirm). A leased slot is about its branch (`Subject`, the key a line
  is published under) and states, for the session's panes, `Fact` rows (a label and its value on one line, no state mark): class `folder` (which slot the copy is, `k-1`; a row carries no
  machine path, and where the desktop gave the unit an opener (`CopiesOptions.OpenFolder`) the row offers *Open folder*, `open-folder`, which the desktop answers by opening the slot's folder)
  and, read in-process from the copy against its base (what it was cut from where known, else the main checkout's head, from their merge base), one of class `commit` for each commit
  beyond it, oldest first, and one of class `file` for each file that differs, committed or not, untracked ones too, with the lines added and removed (`copies.file`, `+2 −1`; `copies.file.binary`
  for a file with no lines to count); git's rename detection makes a rename one file, `old → new`, and a deletion is listed with the lines it took away. What a landing
  brought is read from the commits alone, the line before it landed to after (`WorkOfAsync`), never from a copy, so a rebase, a merge of the line into the branch and a
  squash read alike; once a line has landed or stopped `TidyAsync` removes what Daoris made for it on the repository: each spare branch (a proof copy's, `prove/<run>`, whose
  work the line's branch keeps) whatever its tip, and the named branches (the line's) and the slots' own `k-<n>`, where no slot holds them, each only where Copies'
  proof finds its tip on the line, returning the named ones that stay; any other branch, one with unlanded work, and every slot stay (a free
  slot is bounded by the row's remove, and keeps its built files). The commits are read once for a head and a base and kept; the line counts are `PatchStats`, never a text patch. One timer for the source, not one
  for each watcher, reads the held copies again every four seconds, since their work changes in their folders with no word to the keeper; a keeper's act asks for a refresh off its own
  thread, and a reading is made outside the row lock. Words in
  `src/Daoris.Copies/Words.json`, English and Chinese.

## Behaviours to prove (tests first, through the contract, on scratch repositories under `_fixtures/`)

1. Take makes a slot when none is free and the scheduler admits it (a fourth is made, nothing caps the slots), reuses a free one by resetting it whatever the disk reads, and waits first come
   first served on a short drive; a waiter's reason and place show in its row.
2. Return saves anything unsaved (tracked changes and untracked files), then frees, leaving the slot clean.
3. A return refuses an open merge or rebase, and a link, with its reason.
4. Removal never deletes outside the slot: a junction inside it to a folder outside survives with its target's files.
5. `IsOnAsync`: an ancestor is landed; a cherry-pick and a squash on the line are landed; a change not on the line is
   not landed; a conflicting candidate is unknown with its paths.
6. A restart in the middle of a take, a save and a removal reconciles to a consistent set of slots.
7. The fact log folds back what was appended across a restart.

## Slices

1. Kernel slice 2 (fact log, the lease queue that `30-scheduler.md` replaced); the git runner; the proof. 
2. Slots: take, reset, save, return, link-safe removal, the queue, the limits, reconciling, the rows. Built: the
   keeper (`Keeper.cs`), its library acts (`SlotGit.cs`), its file walks (`SlotFiles.cs`), the facts and their fold
   (`SlotFacts.cs`) and the rows (`CopyRows.cs`, `Words.json`).

The cut-over records the census and the unit's row; there is no old code left in the repository to delete.
