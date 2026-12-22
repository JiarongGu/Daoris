# Wave 0: the loop kit

The rebuild (D4, `ROADMAP.md`) landed outside the product's own delivery until 2026-12-20; from that day this
repository's work goes through the product, and `tools/land.ts` is the land command its declaration names, which Delivery
runs on a person's press, with `--push`. The steward's own `node tools/land.ts <branch> --push` remains for work not yet
run through the product. This note is the first slice of unit 11: the
few tools the steward and its builders land with. Everything here is run by Node 26 as written (`node tools/x.ts`; the
worktree helpers are `.mjs`), with no package beyond Node's own modules.

## Where new code grows

- New .NET projects live in `src/Daoris.<Unit>/`, with unit and integration tests in `tests/Daoris.<Unit>.Tests/`
  and end-to-end tests in `tests/Daoris.<Unit>.E2E.Tests/` (D18). Each joins `Daoris.Rebuild.slnx` when its layer
  is built. The page is `src/Daoris.Page/`.
- New projects reference no old project. They import `src/Rebuild.props` and share the root `Directory.Build.props`.
- The units, their paths and their ceilings are declared once, in `tools/units.json`:

```json
{
  "units": [
    { "id": "kernel", "references": [], "paths": ["src/Daoris.Kernel/"], "tests": ["tests/Daoris.Kernel.Tests/"], "ceiling": { "production": 8000, "tests": 6000 } }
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
The Windows job test verifies the CPU caps Daoris sets. The operating system enforces them under load.
**End-to-end tests** start the desktop and exercise its main window in `.E2E.Tests` projects, only with `--e2e`
or with `--all` at a step's end.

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
braces or brackets alone dropped). Every run of 8 normalised lines found in two places, two files or one file 8 or more
lines apart, is reported; overlapping runs of one pair of places merge into one block, printed as its places
(`file:line-line`) and its length. At 7 the files' `using` and `import` headers begin to match; at 8 every block is
repeated logic. `tools/duplicates.json` lists the accepted pairs by both files and an anchor (a hash of the block's first
normalised line, so it survives the file shifting), each with a one-line reason. Exit 1 on a block the list does not
hold, and on an entry that no longer occurs, so the list shrinks with the code. A red is fixed by extracting the shared
shape, never by adding to the list: the list is for duplicates that are right by design. The debt the gate started with,
the units' row sources repeating one feed, left it when the rows came to be made in one place, `Daoris.Views`.

## `tools/rebuild-checks.ts`

Run `node tools/rebuild-checks.ts --plan` to see each step and suite with the reason it runs or skips. Planning
uses the same selection as execution and takes no lock, starts no checks and writes no filter, verdict or receipt.
Use `--dir <checkout>` to inspect or check a different tree.

The default check and the land select unit and integration suites by files changed since the merge base with
`main`. Uncommitted and untracked files count, and a rename counts under both names. The selector in
`tools/rebuild-checks.ts` resolves parent directories and treats both separators alike in project paths and
changed files. On Windows it ignores case.

- A .NET test project takes its own folder, the files and patterns it includes (linked source, resources and test
  data), including links in directly imported props such as [the test charter](../../tests/Wiring.props),
  and the same inputs of every project reached through `ProjectReference`. A missing project contributes
  just its folder. A kernel change travels out through its consumers. A desktop-only change leaves the inner layers alone.
- `page-tests` takes `src/Daoris.Page/`, the capture helper `tools/timed.mjs` and the inputs of
  `Daoris.Views.Generator`, including Views and its dependencies.
- `kit-tests` takes `tools/`, including the censuses' configuration in `tools/units.json`, and the six project files
  the lean-build suite evaluates or builds (Kernel, Capture, Desktop, Host, and the Kernel and Desktop tests). Its planted project
  exercises both `src/Banned.props` and `src/BannedSymbols.txt` among the shared inputs.
- The real Git test in `Daoris.Copies.Windows.Tests` runs for changes to Copies, Hal or the test's own
  files, including its linked fixture. A kernel or shared build change alone runs the ordinary in-memory
  Copies suite. The separate `Daoris.Land.Windows.Tests` real Git test runs on changes
  to the landing code in Copies or Delivery, `tools/land.ts`, Hal or that test project.
  The real process in `Daoris.Plugins.Windows.Tests` runs for changes to Plugins, Hal or
  that test project. The committed tree in `Daoris.Map.Windows.Tests` runs for changes to
  Map, Copies, Hal or that test project. The shared [Git fixture](../../tests/Daoris.Copies.Windows.Tests/GitFixture.cs)
  selects Copies, Land and Map on Windows. All four suites follow their linked test inputs, including
  [Scratch.cs](../../tests/Daoris.Testing/Scratch.cs). With no change list or with `--all`, all these suites run.

Every ordinary suite runs when the solution, `src/xunit.runner.json`, a `.runsettings` file or a shared build
input changes. Shared build inputs are `Directory.Build.props`, `Directory.Packages.props`, `src/*.props`,
`tests/*.props`, `src/BannedSymbols.txt` and `global.json`. A build can succeed even when a change to host
timeouts or runtime assets breaks a test run. An unavailable change list (including no merge base) also selects
every ordinary suite. Projects ending in `.E2E.Tests` always require an explicit request. Add `--e2e` to run
them alongside the usual selection, or `--all` to run every suite at a layer's end.

The steps below run in order, stopping at the first red. Each prints its wall time. Only the `test` step
compares its time with the 300 s target. Steps with missing inputs are skipped.

1. `build` runs `dotnet build Daoris.Rebuild.slnx -warnaserror --disable-build-servers`, so no build server outlives the check.
   When `DOTNET_PROCESSOR_COUNT` names a positive worker count, build, test and the lean output checks also pass it to MSBuild as `-m:N`.
2. `test` runs `dotnet test --no-build --disable-build-servers` on the solution or one solution filter for a partial selection. Projects
   run side by side. An empty selection starts no test host. The time account names every skipped project and why.
   After a run, green or red, it reads only that run's trx files under `_fixtures/test-timing/`. It shows wall time
   against the target, each project's run (slowest first, including hosts that ended without results) and the ten
   slowest tests. These times are signals only.
3. The page runs `page-version` (the Shenora version), `page` (the compiler), `layers` and, when selected, `page-tests`.
4. The censuses cover size, references, sleeps and duplicates.
5. `decisions` runs `tools/decision-status.ts --check`.
6. `doctrine` runs `daoris check` from the solution's build (D6) and requires `passed names:`.
7. When selected, `kit-tests` runs `node --test tools/rebuild/`. Its timeout is fifteen minutes, including the builds that exercise output layout.

A run writes one line to `local/land/verdicts.jsonl` with the commit, steps, wall time and verdict.

Two full runs together slow each other more than twice over, so a run takes a lock first and a second waits for it
(`tools/receipt.ts`; the lock is `daoris-checks/run.lock` in the repository's common git directory, holding pid and
branch). The wait prints whose lock it is and is bounded by `DAORIS_CHECKS_WAIT_MS` (default 20 minutes), after which the
run stops; a lock whose pid is gone is taken over, and so is a lock file that stays unreadable past 10 s (one waiter at a time
takes over under a guard file, reads the lock again inside it and removes it only if it is the stale one it judged, so a fresh lock is never deleted; a takeover
that cannot be done waits out the deadline like a live holder). Windows may reuse a
dead holder's pid for another program. In that case the lock waits out its bound and then says so.

A green run that began and ended on a clean worktree with the same tree writes a receipt in
`daoris-checks/receipts/<tree hash>.json` in the common Git directory. The receipt records the tree, the merge
base used for the diff, whether this was a full run, the checks' version, time, branch and each step's time. The version
hashes the tools and carried files, so a new private name forces a run. The writer renames a complete file into
place. An unreadable receipt counts as none. A selective run needs a nonempty diff to write a receipt.
A full run needs only the merge base to identify the comparison, even on a clean main.

The check and a fast-forward land reuse a receipt only for the same tree, version and base. The base matters
because moving `main` can expose a deletion relative to the new base even when the branch tree stays identical.
A green `--all` covers the ordinary checks and a fast-forward land from that base. A selective run cannot
satisfy `--all`. `--recheck` forces a fresh run. An explicit `--e2e` also runs fresh because the default selection omits windows.
Orca's index covers profile locks and has no equivalent for check receipts.

## `tools/land.ts <branch>`

Lands one branch on `main` in the main checkout:

1. Refuses unless the main checkout is on `main` with nothing uncommitted, takes the same lock mechanism under its own file (`daoris-checks/land.lock`; a land already running refuses at once, a dead one's is taken over; it does not wait for a builder's checks, which hold `run.lock`), and the branch has a worktree (found by
   `git worktree list --porcelain`).
2. In ordinary mode rebase onto `main` if the branch lacks it. On conflict abort the rebase and name the files.
3. Refuses a commit on the branch above `main` whose message lacks a `Co-Authored-By:` line, naming it.
4. On a fast-forward with a matching receipt as above, says when the receipt was made. Otherwise, including after
   a rebase or with `--recheck`, runs `tools/rebuild-checks.ts --dir <worktree> --recheck`. Red refuses the land
   with the step and its log path.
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
the candidate tree and the main head before and after checks. Refuse configuration changes.
Replace step 5 with `git update-ref --no-deref refs/heads/main <commit> <head>` so even a
rewind to another ancestor loses the comparison. Only after success refresh the index
and checkout with `git read-tree -u -m <head> <commit>`. Report a checkout that needs
attention without resetting files or moving the ref again.
There is no rebase or waiver in this mode. A push follows only if the declared command carries `--push`, which the tool accepts once, anywhere, in either form; any other extra argument is refused. This repository declares `node tools/land.ts --push` and keeps `delivery.autoLand` off.

## Tests

`tools/rebuild/*.test.ts` and `*.test.mjs` (the worktree helpers', and `lean-bin.test.mjs`, which evaluates the repository's own projects with and without an `OS` variable, and builds Capture (only with none, into a fresh artifacts folder) and checks its output, bounds every staged path (150 from the tree root, room for a copy root of 100) and publishes the host, so a break in `src/LeanBin.props` fails the kit) with `node:test`: the census on a fixture tree under `_fixtures/` (a unit over its ceiling
is marked and passes; `--cut-over` refuses a total that did not fall; a block two files share is reported unless listed, and a listed
one gone fails), land's refusals (a dirty main, a commit without the line, a
conflict) on a scratch repository made under `_fixtures/`, the time account read from trx text, and the test step's
selection (the changed paths in, the projects that run out). Each test registers its fresh scratch folder for
removal before setup continues. The cleanup runs on success and failure. No test waits on time.

## Out of this slice

Deleting the merge tool and the old gates, and rewriting the brief's *This repository* section, landed after Daoris's
in-flight work on this repository was wound down; `daoris.gates.json` folded into `daoris.json` with the doctrine (D6).
