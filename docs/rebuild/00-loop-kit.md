# Wave 0: the loop kit

The rebuild (D4, `ROADMAP.md`) landed outside the product's own delivery until 2026-12-20; from that day this
repository's work goes through the product, and `tools/land.ts` is the land command its declaration names, which Delivery
runs on a person's press, with `--push`. The steward's own `node tools/land.ts <branch> --push` remains for work not yet
run through the product. This note is the first slice of unit 11: the
few tools the steward and its builders land with. Everything here is run by Node 26 as written (`node tools/x.ts`; the
worktree helpers are `.mjs`), with no package beyond Node's own modules.

## Where new code grows

- New .NET projects live in `src/Daoris.<Unit>/`, with unit and integration tests in `tests/Daoris.<Unit>.Tests/`
  and end-to-end tests in `tests/Daoris.<Unit>.E2E.Tests/` (D18). The kernel and the HAL contracts are in `src/Core/`, and a package that
  others can use without the host is in `src/Packages/`, each with its tests under the same folder of `tests/` ([note 140](140-packages.md)). Each joins `Daoris.Rebuild.slnx` when its layer
  is built. The page is `src/Daoris.Page/`.
- New projects reference no old project. They import `src/Rebuild.props` and share the root `Directory.Build.props`.
- The units, their paths and their ceilings are declared once, in `tools/units.json`:

```json
{
  "units": [
    { "id": "kernel", "references": [], "paths": ["src/Core/Daoris.Kernel/"], "tests": ["tests/Core/Daoris.Kernel.Tests/"], "ceiling": { "production": 8000, "tests": 6000 } }
  ],
  "cutOvers": [{ "unit": "agents", "at": "<commit>", "total": 1637000 }]
}
```

## Tests for new code

Write tests first. Cover each verb and outcome through its contract and use tables for pure judges. Avoid testing
private members, durations or a second copy of the same behaviour.

**Unit tests** form the bulk of each suite and use stand-ins for programs, files, browsers and clocks.
**Integration tests** cover real dependencies such as Windows, Git, .NET or a headless browser, and the
[checks](#toolsrebuild-checksts) select both tiers by changed inputs and dependencies.
**End-to-end tests** start the desktop and exercise its main window in `.E2E.Tests` projects, only with `--e2e`
or with `--all` at a step's end.

xunit runs the tests of one class in series and up to three classes side by side, so each subject is a class of its own
and its file carries the class's name. A run that its caller's own timeout ended still prints `Passed!` over the tests it
had reached. It finished only if it exited 0 without `Test Run Aborted`; a filter that matches no test exits 0 too.

## `tools/size-census.ts`

Counts the lines of `.cs`, `.ts`, `.tsx` and `.mjs` files (every line, comments and blanks included) under each unit's
paths, production and tests apart. The kit's test directory `tools/rebuild/` includes its shared fixture.
Prints one row a unit (lines against ceiling) and the repository total over `src`,
`tests` and `tools`. A unit over either ceiling, or whose tests pass `ceiling.ratio` times its production (12-05: tests
grow with the code, never faster), is printed `OVER` and stops nothing: the ceilings are the look-back's signal (12-07:
no hard limits). With `--cut-over <unit>` it fails when the repository total is not below the last recorded cut-over's
total, and on success appends the new cut-over to `tools/units.json`.

## `tools/references-census.ts`

The census checks project references against each unit's list in `tools/units.json`. A project outside the solution
may still name a project removed from both the tree and the unit list until its layer rewrites it (D20).

## `tools/sleeps-census.ts`

Counts `Task.Delay`, `Thread.Sleep` and real timers (`PeriodicTimer`, `System.Threading.Timer`, `System.Timers.Timer`) in the `.cs`
files git tracks under each unit's test folders, and compares the count with `sleeps` in `tools/units.json`. Exit 1 when
the count is above it or the ceiling is not recorded; the ceiling is lowered by hand when the count falls. A test waits on
the event it means, never on time.

## `tools/duplicates-census.ts`

Finds code the units hold twice, so a near-copy is caught the day it appears. It reads the production files the size
census counts and normalises each line (trimmed, whitespace collapsed; blank lines, comment-only lines and lines of
braces or brackets alone dropped). It omits C# namespace and static imports but counts resource acquisition.
Every run of 8 normalised lines found in two places, two files or one file 8 or more
lines apart, is reported; overlapping runs of one pair of places merge into one block, printed as its places
(`file:line-line`) and its length. At 7 the files' `using` and `import` headers begin to match; at 8 every block is
repeated logic. `tools/duplicates.json` lists the accepted pairs by both files and an anchor (a hash of the block's first
normalised line, so it survives the file shifting), each with a one-line reason. Exit 1 on a block the list does not
hold, and on an entry that no longer occurs, so the list shrinks with the code. A red is fixed by extracting the shared
shape, never by adding to the list: the list is for duplicates that are right by design. The debt the gate started with,
the units' row sources repeating one feed, left it when the rows came to be made in one place, `Daoris.Views`.

## `tools/rebuild-checks.ts`

Use `node tools/rebuild-checks.ts --help` or `-h` for the options. Help and invalid arguments return before a checkout is read.
Run `node tools/rebuild-checks.ts --plan` to see what a run would do and why. Planning uses the same selection as a
run. It takes no lock, starts no check and writes nothing. Use `--dir <checkout>` to plan or check a different tree.
[Note 81](81-checkwork.md) says why the work is kept by suite.

A **suite** is the smallest thing with a verdict of its own: the build of one project, the tests of one project, the
page's tests, one test file of the tools, or one check of the whole tree. It runs when a file it reads differs from
where the branch left `main` and no earlier run was green on what those files hold now. Uncommitted and untracked
files count, and a rename counts under both names. Parent directories are resolved and both separators are alike in
project paths and changed files. On Windows case is ignored.

- **A project's build** reads its own folder, the files and patterns it includes (linked source, resources and test
  data), including links in directly imported props such as [the test charter](../../tests/Wiring.props), and the same
  inputs of every project reached through `ProjectReference`. It also reads what MSBuild, NuGet and the compiler look
  for above a project: the solution, `.props`, `.targets`, `.rsp` and `.runsettings` files at the root and directly in
  `src/` and `tests/`, `.editorconfig`, `nuget.config`, `global.json`, `src/BannedSymbols.txt` and
  `src/xunit.runner.json`. The desktop's build compiles the page, which is the page's type check.
- **A project's tests** read what its build reads. A kernel change travels out through its consumers. A desktop-only
  change leaves the inner layers alone.
- **The four suites that start real programs** follow the code that meets those programs and their own tests,
  including the linked [Git fixture](../../tests/Daoris.Copies.Windows.Tests/GitFixture.cs) and
  [Scratch.cs](../../tests/Daoris.Testing/Scratch.cs). `Daoris.Copies.Windows.Tests` runs for Hal and Copies,
  `Daoris.Land.Windows.Tests` for Hal and the landing code in Copies, `Daoris.Map.Windows.Tests` for Hal, Copies and
  Map, and `Daoris.Plugins.Windows.Tests` for Hal and Plugins. Their builds follow everything they link.
- **`page-tests`** reads `src/Daoris.Page/`, the components' source and what its tests import. One of those tests holds the page to its layers.
- **`documents-tests`** reads `packages/documents/`, and **`ui-tests`** the components' source and their own tests.
- **A tool's test file** reads what it imports, however far, and `package.json`. A file it opens or starts itself shows
  in no import, so the test names it in a `// reads:` line.
- **The checks of the whole tree** (`page-version`, the four censuses, `decisions` and `doctrine`) run for any change.

Projects ending in `.E2E.Tests` always require an explicit request. Add `--e2e` to run them alongside the usual
selection, or `--all` to take every suite at a layer's end. An unavailable change list (including no merge base) selects
every other suite.

The steps run in this order, the quickest first:

1. `page-version` (the Shenora version), `census`, `references`, `sleeps`, `duplicates` and `decisions`
   (`tools/decision-status.ts --check`).
2. `build` runs `dotnet build -warnaserror --disable-build-servers` on one solution filter over the projects due, so no
   build server outlives the check. A project whose tests are due is built in this checkout even when another checkout
   proved that it compiles.
3. `doctrine` runs `daoris check` from that build (D6) and requires `passed names:`.
4. `test` runs `dotnet test --no-build --disable-build-servers` on one solution filter. Projects run side by side, and
   each is judged by its own trx file, so one red project costs the others nothing. The time account reads only that
   run's files under `_fixtures/test-timing/`. It shows wall time against the 300 s target, each project's run (slowest
   first, including hosts that ended without results) and the ten slowest tests. These times are signals only.
5. `page-tests` runs `node --test src/Daoris.Page/`.
6. `documents-tests` runs the source tests of [the document package](../../packages/documents/README.md), and `ui-tests` those of
   [the components](../../packages/ui/README.md).
7. `kit-tests` runs one process a test file, side by side.

When `DOTNET_PROCESSOR_COUNT` names a positive worker count, MSBuild gets it as `-m:N` and the node tests run no more
files at once than that.

A red step does not stop the next: one run names everything there is to mend. Only `doctrine` and `test` wait on the
build they run from. Every command's bound is twenty minutes, which guards a hang only. A run writes one line to
`local/land/verdicts.jsonl` with the commit, each step's time, the wall time and the verdict.

Two full runs together slow each other more than twice over, so a run takes a lock first and a second waits for it
(`tools/receipt.ts`; the lock is `daoris-checks/run.lock` in the repository's common git directory, holding pid and
branch). A run that waited plans again before it starts, so it does not repeat what the first one proved. A run with
nothing to do takes no lock. The wait prints whose lock it is and is bounded by `DAORIS_CHECKS_WAIT_MS` (default 20 minutes), after which the
run stops; a lock whose pid is gone is taken over, and so is a lock file that stays unreadable past 10 s (one waiter at a time
takes over under a guard file, reads the lock again inside it and removes it only if it is the stale one it judged, so a fresh lock is never deleted; a takeover
that cannot be done waits out the deadline like a live holder). Windows may reuse a
dead holder's pid for another program. In that case the lock waits out its bound and then says so.

A suite that was green writes a receipt in `daoris-checks/greens/<step>/<suite>.json` in the common Git directory,
which every worktree shares. Its key hashes what decided the verdict: the content of every file the suite reads, Node's
version and the runner with all it imports. For a check of the whole tree it also hashes every tool, the carried files
(a new private name forces a run) and which files Git does not track yet. Line endings are Git's to set and do not count. The same
tree under the same tools therefore has nothing left to run, on any branch and whether or not it is committed yet.

- The files are hashed again before a receipt is written. A suite whose files changed during the run gets none.
- A receipt counts for seven days, because an SDK can change under it unseen. An unreadable one counts as none.
- A suite passed over as unchanged since `main` has proved nothing. If `main` moves so that the branch does change what
  it reads, it runs.
- A detached checkout, as Delivery's proof is, accepts only what another detached checkout proved: a builder's checkout
  can hold ignored files that no commit carries. A branch accepts either's.
- `--recheck` runs the selected suites again. An explicit `--e2e` always opens the windows.

Orca's index covers profile locks and has no equivalent for check receipts.

## `tools/land.ts <branch>`

Lands one branch on `main` in the main checkout:

1. Takes the same lock mechanism under its own file (`daoris-checks/land.lock`; a land already running refuses at once, a dead one's is taken over; it does not wait for a builder's checks, which hold `run.lock`). Refuses unless the main checkout is on `main` with nothing uncommitted and the branch has a worktree (found by
   `git worktree list --porcelain`) with nothing uncommitted.
2. In ordinary mode rebase onto `main` if the branch lacks it. On conflict abort the rebase and name the files.
3. Refuses a commit on the branch above `main` whose message lacks a `Co-Authored-By:` line, naming it.
4. Runs `tools/rebuild-checks.ts --dir <worktree>`, which leaves out every suite with a receipt for this content. What
   the builder or the proof ran is not run again. After a rebase the suites that read both the branch's change and
   `main`'s run again, and the checks of the whole tree. `--recheck` is passed on. Red refuses the land with its log
   path. Then the branch's commit messages go through `daoris check names`, built first where this worktree has no
   build of it.
5. In the main checkout, `git merge --ff-only <checked commit>` lands the exact commit judged. With `--push`,
   `git push origin main` follows.
6. Prints the landed range and the census rows.

Every git call has a deadline; output goes to `local/land/<branch>.log`. `--dry-run` stops after step 4.

[Delivery](49-layer-5.md#land-after-all-pass) invokes expected-candidate mode with
`node tools/land.ts [declared arguments] <branch> --expected-candidate <commit> --expected-tree <tree> --expected-head <head> --line main`.
Supply the full ids together in that order. This mode runs the same checks. A standalone
invocation takes the same lock. Under Delivery the branch and `DAORIS_LAND_LOCK` must match
its live hold. The tool leaves that hold to Delivery through proof and outcome recording.
It requires a nonempty change and a clean fast-forward to the exact candidate. Verify both named branches, both checkouts,
the candidate tree and the main head before checks, and that both branches still stand there with nothing uncommitted after them.
Refuse configuration changes.
Replace step 5 with `git update-ref --no-deref refs/heads/main <commit> <head>` so even a
rewind to another ancestor loses the comparison. Only after success refresh the index
and checkout with `git read-tree -u -m <head> <commit>`. Report a checkout that needs
attention without resetting files or moving the ref again.
There is no rebase or waiver in this mode. A push follows only if the declared command carries `--push`, which the tool accepts once, anywhere, in either form; any other extra argument is refused. This repository declares `node tools/land.ts --push` and keeps `delivery.autoLand` off.

## Tests

`tools/rebuild/*.test.ts` and `*.test.mjs` with `node:test`. Each file runs alone as `node <file>`, names in a `// reads:`
line what it opens or starts itself, and registers its scratch folder under `_fixtures/` for removal before setup continues.
No test waits on time.

- The runner and the land are tested on real scratch repositories. Git makes one main checkout and worktree a file, and
  each case copies them. The commands they would start are answered by the test: no build, test host or check runs, and
  the case asserts which suites were asked for. One case asks the SDK whether it can read a filter. One runs both tools as
  programs, two runs at once and a land after them, and counts that the work was done once.
- The selection is a table: the changed paths in, the suites that run out. It also reads the real projects for the four
  boundaries.
- The censuses run on a fixture tree (a unit over its ceiling is marked and passes; `--cut-over` refuses a total that did
  not fall; a block two files share is reported unless listed, and a listed one gone fails). The time account is read from trx text.
- `lean-bin.test.mjs` and `bans.test.ts` start the SDK, whose behaviour is what they judge. The first asks every
  question of the repository's own projects in one MSBuild process: with and without an `OS` variable, what each would
  copy, that every staged path stays within 150 of the tree root (room for a copy root of 100), one planted build and the
  host's publish. A break in `src/LeanBin.props` fails it. The second plants a project under `src/Banned.props`.

## Out of this slice

Deleting the merge tool and the old gates, and rewriting the brief's *This repository* section, landed after Daoris's
in-flight work on this repository was wound down; `daoris.gates.json` folded into `daoris.json` with the doctrine (D6).
