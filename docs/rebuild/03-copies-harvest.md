# Harvest sheet, unit 3 Copies (old product at 3b3378f7a6). Cites: R: = local/reference/ path; FL = docs/FIX-LOG.md id; Dnnn = docs/decisions

> **History (2026-12-19).** The facts read out of the old Copies code; that code is not in the solution. Current truth: [note 49](49-layer-5.md#copies); facts found only here stay here.

## Git on Windows
- Every git call carries `-c core.longpaths=true` on its own command line (a tree's prefix is longer than the root's; without it files past 260 chars read as deleted or "Filename too long"). R:src/Daoris.Desktop/Daoris.Desktop.Driver/Workplace/GitRuns.cs:40-43
- A session's agent git needs the same via the environment (GIT_CONFIG_COUNT scope), always, no pre-read of the person's config (that read cost a git start per start). FL "2026-11-?? long paths" lines 2942-2957 (Spawning.Shell, GitLongPaths.Hand)
- Git for Windows `cmd\git.exe` is a launcher that spawns `bin\git.exe` (100-700 ms extra per start). Start the real git directly with the launcher's env (MSYSTEM unset or PATH repair order breaks `sh`, hooks and `!` aliases); only when the layout is unmistakable, else go through the launcher. R:Workplace/GitForWindows.cs:6-27
- That rule has twins (the CLI's gitforwindows.ts, devkit GitStart.cs) with table-for-table tests; change together. Same file :13-26
- Process start: no shell, no window (CreateNoWindow), UTF-8 stdout and stderr, working dir = the act's folder. GitRuns.cs:28-37
- A git binary is chosen per machine (system, managed pinned MinGit, or a named file); the "git in use" is file path plus last-write ticks, so an updated git is another git for caches and stamps. GitRuns.cs:55-66; R:docs/areas/git-and-remotes.md:381-383
- Builder worktrees set GIT_DIR/GIT_WORK_TREE; tests and tools that spawn git must drop repository-locating GIT_* variables or reach the real .git. FL REVIEW2 (2026-11-02, line 1419)
- Reads of a tree an agent writes in must pass `--no-optional-locks` (status, diff refresh the index and take index.lock, failing the agent's `git add`/commit). Census over every status and diff. FL REVIEWLOCK1 (line 4096)
- A stale 0-byte `.git/index.lock` held a promotion 1 h 45 min; git's own lock files are named in the refusal, never removed by Daoris. FL QUEUELOCK1 (line 2229); R:git-and-remotes.md:184
- Scheduler: 4 gits at once, 3 for background and waiting-outside; per repository 2 background reads; writes pass nothing queued ahead, never share; queue per repo by class (person, step, background). R:git-and-remotes.md:358-362
- A refusal from the scheduler (stalled, going, depth) is a git failure with a reason, never an exception. :369-374
- Leaked place slots: `Process.HasExited` on a just-disposed handle throws COMException (E_HANDLE) not InvalidOperationException; one escape skipped `Free` and after the bound every git queued forever (driver stalled 2-6 min after each start). Treat any ExternalException as exited, free in a finally. FL line 720 (2026-11-12)
- A git whose descendant (hook, textconv) holds its pipe answers 2 s after its exit (PipeGrace); a git outliving its kill is counted apart and its repo answers `stalled`. git-and-remotes.md:369-374
- Lazy fetch off where a repo has a promisor (GIT_NO_LAZY_FETCH, proved once). :376
- One class table of git commands: read, write, or drop (puts a branch tip at risk); an unrowed command counts as a drop; census holds every literal start to a row. :373
- A library (LibGit2Sharp) answers plain reads (refs, merge-bases, rev-parse HEAD, worktree list) with refusals to git for non-SHA-1, replacements, pack rewrite, odd config; a fault ends the process so a lease file per call marks "died inside" repos. Cheap but optional for the rebuild. :398-420
- A test must not set GIT_DIR on the shared test process; fixture repos live in ignored scratch and a leaked fixture once registered a worktree on the real repo. FL line 662, 1407; SCRATCHLEAK1 line 5584 (a linked worktree's `.git` is a file, so "walk up to .git dir" roots in the main checkout)
- Hosted git tests opening a listener on all interfaces raised a firewall prompt per new tree path; bind loopback. FL FIREWALL1 line 5156

## Working copies
- Worktrees of the one repository (not clones); the agent's conversation and git's worktree links name a tree by absolute path, so a tree is never moved (`git worktree move` rejected). D172 pt 6; FL line 4049-4060
- Slots: a few fixed-path worktrees named `k-<n>` per repository, one keeper makes, leases, resets, parks, removes; made only when a request waits, under maximum and budget and above the drive floor, else the request queues with a visible reason and place. D371 pt 2; R:docs/areas/driving.md:289-310
- Slot count = min(configured max, budget / measured average slot bytes, machine budget narrowing). Over budget trim free slots: outputs, then dependencies, then LRU; never a leased one. D371 pt 5; R:Workplace/Slots/SlotRoom.cs
- One drive floor `keep.floor` for the whole machine; the second floor first built beside it was deleted. D371 note 2026-11-28
- Reset in place: `git switch -c <new branch>` in a free slot, hooks held, ignored files never overwritten, so git rewrites only differing files. Each kept item has a key (lockfile SHA-256, toolchain command output); equal keeps, different refreshes; unreadable key file or failing tool counts as moved. Weekly pass and changed key build from scratch. D371 pt 4; driving.md:304-308
- A clean removes only ignored tops the rules let go, never following a link; a local path or an unnamed one stays. driving.md:308
- Save before any clean: pin head under a kept ref, commit staged, unstaged and untracked-not-ignored files plus declared work paths via private indexes (tree's own index and files never written); refuses unresolved index, merge/rebase/cherry-pick/revert/bisect, submodule git folders, assume-unchanged or skip-worktree paths, links, nested repos, names with a line break. Record holds per-file SHA-256, bytes, blob. D371 pt 3; driving.md:255-262
- Restore: make a tree in an empty folder, apply the save, each file written by `unpack-file`, prove head, index and every file identical by hash, else remove what it made. Trial 2026-11-29: two copies of 12,270 and 12,255 files restored identical. D371 notes; driving.md:262-266
- Removal gate: keep while a quest served is open or taken, save ref gone or commits missing, head/index/any listed file differs from the save, or an ignored file only the tree has is unnamed as work. driving.md:268-272
- Take claims are compare-and-set on the row read; any refused, thrown or stopped move puts the slot back on its row's branch or holds it stuck, never free with another line's files. driving.md:291-297
- Waits are first-asked-first-served and persisted (a restart keeps each wait, its place and reason); a take stuck for its own reason steps aside and counts ahead of none; a wait unasked 15 min leaves. driving.md:300-310
- Lease names the quest until the record opens, then the session; a return reads the work the run left (the landing reads it) and the tidy returns a lease only once no session holds its line. driving.md:313-326
- Crash safety: journal intent before acting, completion after, each step repeatable; at start reconcile journal, slot folders, git's worktree list, live sessions; a dead holder is parked, an unknown folder saved then removed. D371 pt 7
- Parking: idle session saved, slot freed, resumes into old or any slot via seeded resume. D371 pt 6
- Processes of a lease run in one job object, ended before any file is touched. D371 pt 7
- Why slots: free space fell 101 to 20 GB in 12 days with the owner away; nine ways to make a tree, fourteen to remove; none removed a finished session's tree while its quest was open, commits landed under other ids or uncommitted files existed; removed trees sat 14 days in `.tidied`; a `tree remove` left a 1.6 GB folder. D371 evidence
- A built kept-slot pool (3,100 lines) connected to nothing for ten rounds; the lack was invariants (save before clean, budget, floor, one owner). D371 rejected list
- Copy-on-write clones on a ReFS Dev Drive: not the route (saves bytes of a copy, not its install and build); optional accelerator behind the same lease. D371
- Hard-link clones count once in the byte walk (PlacesWalk); ledger per repository per day: bytes written, copies made, reused, removed, p50/p95 take-to-ready, saves pending, free space beside the floor. driving.md:278-285; D371 pt 9
- Declared in one rules file per repository (kept items by kind with keys, work paths, `slots` min, max, budget, park time); absent `slots` entry = a tree per session (temporary second way). D371 pt 10
- Warm side trees (check slots under data home ~7.5 GB, integration trees, replays) were counted as history and copied whole by the update probe: no tree under the data folder. D371 evidence, pt 8
- Tidy removed a tree by moving it aside whole into `.tidied`, never by git delete; the purge never follows a link. FL TREELINK1 line 5708-5718 (TIDIEDLINK1)
- DANGER: Git for Windows `worktree remove --force` (even unforced) follows a junction and deletes the target outside the tree (git 2.53.0.windows.3; npm link and workspace junctions). Remove link-safe: unlink reparse points first, never let git delete a folder holding one. FL TREELINK1 line 5710-5718
- Empty-folder cleanup and any scan must skip reparse points and reject a linked root. FL TREELEFTLINK1 line 2291
- A merge tool's prune took a running session's tree (clean worktree on a branch at main's tip reads "merged"); a tree is locked (`worktree lock`) while a session holds it, and a finished one must unlock or it stays forever. FL DOGFOOD1 line 5252-5262; TREELOCK2 line 3844; TREELOCK1 line 5097-5107
- Stale-lock open: `worktree unlock` can fail under load; the open then says "git would not let go of the lock". FL line 2071
- An opening's undo or removal naming a branch must verify the tip it judged: judged by name then `branch -D` lost commits made in between; delete with the expected id. FL SQUASHTIDY1c line 8563-8575
- Shared dependency links (junction into the checkout for read or write) are read off the entry, never through it; a foreign link is a standing of its own. R:Workplace/Deps/TreeShares.cs:3-16
- Tests: slots' takes, returns, line ends run on an in-memory repository; real git only where the subject is the disk (outputs set aside, hooks, nested repos). R:git-and-remotes.md:480-483

## Proof that a change is on a line
- Never by commit ids alone: ancestry, then a squash whose tree is the branch's, then every changed file reading the same on the line, then replay by patch id (`git log --cherry-mark --right-only`). R:git-and-remotes.md:500-504; FL LANDSYNC3 line 7359
- Merge-tree proof (D371 final): landed iff merging the line into the save leaves the line's tree unchanged; a whitespace-only or merge-resolution change reads NOT landed; conflict = unknown with the paths (content may have landed under an earlier line). driving.md:271-277
- Answers landed, unlanded or unknown with evidence; unknown never counts as landed anywhere (a hold, a refusal, a kept save): LANDEDUNKNOWN1. D371 note; driving.md:276
- A proof is a port chosen by the repository's declared landing kind (local merge-tree today; hosted PR merged state, release, pin move later). Only code marks landed, never an agent's word. D371 note 2026-11-28
- A squash of two sessions' work matches neither tree form (its tree holds the other's work, shared files differ): needed a third form, merging the branch adds nothing; ask it only if the line moved since the merge base (45 vs 39 git-start ceiling broke a test). FL SQUASHSEEN1 line 3473, SQUASHSEEN1b line 3442
- Replayed (cherry-picked) landings gave commits new ids: sessions were told to rebase onto work already there; the walk judges beyond the cut by patch ids. FL REVIEWLANDED1 line 3351, LANDSYNC3 line 7359
- A replay that conflicts only in generated or backlog files (TASKS rows archived) must not send the session to rebase, nor resurrect archived rows. FL LANDBACKLOG1 line 4547, ROWRESURRECT1 line 31
- A proof read that fails is Unread: never held, never not-held; the caller keeps what it would keep for either and says so. R:Workplace/ContentProof.cs:6-12
- Hold the compared commit and ref in the proof; delete only against that id. ContentProof.cs:18-23; FL SQUASHTIDY1c
- LINEEND1 in the fix log is NOT a CRLF fault: it ended a declined quest's line (a tidy admission test red, FL line 437-452). No CRLF-specific fix was found for copies; the CLI pins LF (R:src/Daoris.Cli lineendings.ts, "the LF pin").
- Compare "changed names" a landing needs with one shared id-keyed reader (`ls-tree -r -z`, `cat-file --batch`, `grep` of ids); an id names the same object across writes so these may be cached, but HEAD, refs, index, worktree reads never. R:git-and-remotes.md:386-391

## Other things that went wrong
- Opening tree writes at a queue of tens of background reads waited behind them: opening asks pass background reads only. git-and-remotes.md:362-366
- Review's status could take a session tree's index lock mid-write: REVIEWLOCK1 (above).
- A session's tree removal when the tree left the old home root: every prefix test accepted only one root after a layout move. FL line 4049 (HOMELAYOUT)
- The check-start sampler counted other checkouts and worktrees as load; machine room must count them. FL line 285
- Gate tree registered in the real repository from a fixture run with inherited GIT_DIR. FL REVIEW2 line 1419
- Daoris's own commits named no maker so a queue refused a replayed branch. FL DAORISMAKER1 line 1811
