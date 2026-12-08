# Wave 0: the loop kit

The rebuild (D379, `ROADMAP.md`) lands outside the product's own delivery. This note is the first slice of unit 11: the
few tools the steward and its builders land with. Everything here is run by Node 26 as written (`node tools/x.ts`; the
worktree helpers are `.mjs`), with no package beyond Node's own modules.

## Where new code grows

- New .NET projects live in `src/Daoris.<Unit>/` (`Daoris.Kernel`, `Daoris.Drivers`, `Daoris.Copies`, `Daoris.Delivery`,
  `Daoris.Sessions`, `Daoris.Work`, `Daoris.Knowledge`, `Daoris.Desktop`, `Daoris.Views`), each with its tests apart in
  `tests/Daoris.<Unit>.Tests/` (D410), all in one solution, `Daoris.Rebuild.slnx`, at the root. The page is `src/Daoris.Page/`.
- New projects reference no old project and import nothing from `src/Daoris.Desktop`, `src/Daoris.Service`,
  `src/Daoris.Web`, `src/Daoris.Contracts`, `src/Daoris.Ports` or `src/Daoris.Adapters`. They use the root
  `Directory.Build.props` only if it holds nothing an old project needs; otherwise `src/Rebuild.props` is theirs.
- The units, their paths and their ceilings are declared once, in `tools/units.json`:

```json
{
  "units": [
    { "id": "kernel", "references": [], "paths": ["src/Daoris.Kernel/"], "tests": ["tests/Daoris.Kernel.Tests/"], "ceiling": { "production": 8000, "tests": 6000 } }
  ],
  "cutOvers": [{ "unit": "agents", "at": "<commit>", "total": 1637000 }]
}
```

## `tools/size-census.ts`

Counts the lines of `.cs`, `.ts`, `.tsx` and `.mjs` files (every line, comments and blanks included) under each unit's
paths, production and tests apart. Prints one row a unit (lines against ceiling) and the repository total over `src`,
`tests` and `tools`. Exit 1 when a unit is over either ceiling, or its tests over `ceiling.ratio` times its production (a cap set at the
measure, 12-05: tests may grow with the code, never faster). With `--cut-over <unit>` it also fails when the repository total is
not below the last recorded cut-over's total, and on success appends the new cut-over to `tools/units.json`.

## `tools/sleeps-census.ts`

Counts `Task.Delay`, `Thread.Sleep` and real timers (`PeriodicTimer`, `System.Threading.Timer`, `System.Timers.Timer`) in the `.cs`
files git tracks under each unit's test folders, and compares the count with `sleeps` in `tools/units.json`. Exit 1 when
the count is above it or the ceiling is not recorded; the ceiling is lowered by hand when the count falls. A test waits on
the event it means, never on time.

## `tools/duplicates-census.ts`

Finds code the units hold twice, so a near-copy is caught the day it appears. It reads the production files the size
census counts and normalises each line (trimmed, whitespace collapsed; blank lines, comment-only lines and lines of
braces or brackets alone dropped). Every run of 8 normalised lines found in two places, two files or one file 8 or more
lines apart, is reported; overlapping runs of one pair of places merge into one block, printed as its places
(`file:line-line`) and its length. At 7 the files' `using` and `import` headers begin to match; at 8 every block is
repeated logic. `tools/duplicates.json` lists the accepted pairs by both files and an anchor (a hash of the block's first
normalised line, so it survives the file shifting), each with a one-line reason. Exit 1 on a block the list does not
hold, and on an entry that no longer occurs, so the list shrinks with the code. A red is fixed by extracting the shared
shape, never by adding to the list: the list is for duplicates that are right by design. The debt the gate started with,
the units' row sources repeating one feed, left it when the feed moved into the kernel (`RowFeed`, `09-rows.md`).

## `tools/rebuild-checks.ts`

The check set for one landing, in order, stopping at the first red, each step's wall time printed, the whole under five
minutes (`steps` in the file is the list; a step whose input does not exist is skipped):

1. `build`: `dotnet build Daoris.Rebuild.slnx -warnaserror`;
2. `test`: `dotnet test --no-build` when the solution holds a test project, writing a trx file a project to the run's
   own folder under `_fixtures/test-timing/` (earlier runs' folders removed first, as far as they will go, and never
   read). It runs every project but the test projects of a unit `onChange` in `tools/units.json` names (the frozen
   programs and the whole-stack suites, owner 12-08: the slow suites off the land) where the branch changed nothing the
   project builds from since its merge base with main (uncommitted and untracked files counted): its own folder, its
   unit's paths and tests, and what its `.csproj` takes, each file it links and the folder of each project it references
   (the stub agent among them; a referenced project's own references are not followed). The selection is one solution
   filter over `Daoris.Rebuild.slnx`, written in the run's folder, so the projects still run side by side; with nothing
   to skip it is the solution itself. A change elsewhere runs no on-change suite: the kernel, a build input every
   project shares (a props or targets file, `src/BannedSymbols.txt`, `global.json`), which the build step judges, and
   `tools/units.json`, which every slice's ceiling commit changes and the censuses read (owner 12-09). The test settings
   every project shares (`src/xunit.runner.json`, a `.runsettings` file), the solution's project list, `--all`, or no
   merge base with main run every project. After it, green or red, the time account, a signal and never a limit: the step's
   wall time against the five-minute target, each project's run, slowest first (a project whose test host ended before
   any result is named with no results), the ten slowest tests, and each test project skipped with its unit and why;
3. the page: `page-version` (the Shenora version), `page` (the compiler), `layers` (the layer check) and `page-tests`;
4. the censuses: `census` (size), `references`, `sleeps` and `duplicates`;
5. `decisions`: `tools/decision-status.ts --check`;
6. `doctrine`: `daoris check`, the doctrine executable from the solution's build (D381); it passes only when it says
   `passed names:`;
7. `kit-tests`: `node --test tools/rebuild/` (the kit's own tests).

It takes `--dir <checkout>` (default the current one) and `--all`, and writes a one-line verdict to
`local/land/verdicts.jsonl`: commit, steps, wall, green or the red step.

Two full runs together slow each other more than twice over, so a run takes a lock first and a second waits for it
(`tools/receipt.ts`; the lock is `daoris-checks/run.lock` in the repository's common git directory, holding pid and
branch). The wait prints whose lock it is and is bounded by `DAORIS_CHECKS_WAIT_MS` (default 20 minutes), after which the
run stops; a lock whose pid is gone is taken over, and so is a lock file that stays unreadable past 10 s (one waiter at a time
takes over under a guard file, reads the lock again inside it and removes it only if it is the stale one it judged, so a fresh lock is never deleted; a takeover
that cannot be done waits out the deadline like a live holder). Windows may reuse a
dead holder's pid for another program: that lock waits out its bound and then says so. A green run that began and ended
on a clean worktree with the same tree also writes a receipt,
`daoris-checks/receipts/<tree hash>.json` in the same place (shared by every worktree, never tracked, written whole and
then renamed, an unreadable one counts as none): tree, version (a hash of the tool files and of the files the repository
carries into a worktree, the private-name list, so a new private name forces a run), time, branch and each step's time. The
land merges the sha it judged, not the branch name. Orca's index holds nothing for this (it locks its windows'
profiles, it keeps no receipt of a check).

## `tools/land.ts <branch>`

Lands one branch on `main` in the main checkout:

1. Refuses unless the main checkout is on `main` with nothing uncommitted, takes the same lock mechanism under its own file (`daoris-checks/land.lock`; a land already running refuses at once, a dead one's is taken over; it does not wait for a builder's checks, which hold `run.lock`), and the branch has a worktree (found by
   `git worktree list --porcelain`).
2. In the branch's worktree: `git rebase main`; on conflict, `git rebase --abort` and refuse, naming the files.
3. Refuses a commit on the branch above `main` whose message lacks a `Co-Authored-By:` line, naming it.
4. Runs `tools/rebuild-checks.ts --dir <worktree>`, main's, or the branch's own where the branch changes them (its tool
   files differ from main's: main's would judge a rule the branch brings by the one it replaces); red refuses with the
   step and its log path. When the branch already held `main` (a fast-forward) and its tree has a receipt of the version
   of the checks that judge it, the run is skipped and the message says when the receipt was made; main moved, a
   rebase, a changed tool or `--recheck` run the checks. Then the branch's commit messages go through the private-name
   scan (`daoris check names --message`), whichever checks ran.
5. In the main checkout: `git merge --ff-only <branch>`. With `--push`, `git push origin main`.
6. Prints the landed range and the census rows.

Every git call has a deadline; output goes to `local/land/<branch>.log`. `--dry-run` stops after step 4.

## Tests

`tools/rebuild/*.test.ts` and `*.test.mjs` (the worktree helpers') with `node:test`: the census on a fixture tree under `_fixtures/` (a unit over its ceiling
fails; `--cut-over` refuses a total that did not fall; a block two files share is reported unless listed, and a listed
one gone fails), land's refusals (a dirty main, a commit without the line, a
conflict) on a scratch repository made under `_fixtures/`, the time account read from trx text, and the test step's
selection (the changed paths in, the projects that run out). No test waits on time.

## Out of this slice

Deleting the merge tool and the old gates, and rewriting the brief's *This repository* section, landed after Daoris's
in-flight work on this repository was wound down; `daoris.gates.json` folded into `daoris.json` with the doctrine (D381).
