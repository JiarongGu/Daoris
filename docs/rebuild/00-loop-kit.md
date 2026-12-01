# Wave 0: the loop kit

The rebuild (D379, `ROADMAP.md`) lands outside the product's own delivery. This note is the first slice of unit 11: the
few tools the steward and its builders land with. Everything here is TypeScript run by Node 26 as written
(`node tools/x.ts`), with no package beyond Node's own modules.

## Where new code grows

- New .NET projects live in `src/Daoris.<Unit>/` (`Daoris.Kernel`, `Daoris.Agents`, `Daoris.Copies`, `Daoris.Delivery`,
  `Daoris.Lines`, `Daoris.Work`, `Daoris.Knowledge`, `Daoris.Desktop`, `Daoris.Views`), each with its tests beside it in
  `src/Daoris.<Unit>.Tests/`, all in one solution, `Daoris.Rebuild.slnx`, at the root. The page is `src/Daoris.Page/`.
- New projects reference no old project and import nothing from `src/Daoris.Desktop`, `src/Daoris.Service`,
  `src/Daoris.Web`, `src/Daoris.Contracts`, `src/Daoris.Ports` or `src/Daoris.Adapters`. They use the root
  `Directory.Build.props` only if it holds nothing an old project needs; otherwise `src/Rebuild.props` is theirs.
- The units, their paths and their ceilings are declared once, in `tools/units.json`:

```json
{
  "units": [
    { "id": "kernel", "paths": ["src/Daoris.Kernel/"], "tests": ["src/Daoris.Kernel.Tests/"], "ceiling": { "production": 8000, "tests": 6000 } }
  ],
  "cutOvers": [{ "unit": "agents", "at": "<commit>", "total": 1637000 }]
}
```

## `tools/size-census.ts`

Counts the lines of `.cs`, `.ts`, `.tsx` and `.mjs` files (every line, comments and blanks included) under each unit's
paths, production and tests apart. Prints one row a unit (lines against ceiling) and the repository total over `src` and
`tools`. Exit 1 when a unit is over either ceiling. With `--cut-over <unit>` it also fails when the repository total is
not below the last recorded cut-over's total, and on success appends the new cut-over to `tools/units.json`.

## `tools/sleeps-census.ts`

Counts `Task.Delay`, `Thread.Sleep` and real timers (`PeriodicTimer`, `System.Threading.Timer`, `System.Timers.Timer`) in the `.cs`
files git tracks under each unit's test folders, and compares the count with `sleeps` in `tools/units.json`. Exit 1 when
the count is above it or the ceiling is not recorded; the ceiling is lowered by hand when the count falls. A test waits on
the event it means, never on time.

## `tools/rebuild-checks.ts`

The check set for one landing, in order, stopping at the first red, each step's wall time printed, the whole under five
minutes:

1. `dotnet build Daoris.Rebuild.slnx -warnaserror` when the solution exists;
2. `dotnet test Daoris.Rebuild.slnx --no-build` when it holds a test project;
3. `node tools/size-census.ts`, `node tools/references-census.ts` and `node tools/sleeps-census.ts`;
4. the private-name scan: `daoris check names`, the doctrine executable from the solution's build (D381); it passes only when it says so;
5. `node --test tools/rebuild/` (the kit's own tests).

It takes `--dir <checkout>` (default the current one) and writes a one-line verdict to
`local/land/verdicts.jsonl`: commit, steps, wall, green or the red step.

## `tools/land.ts <branch>`

Lands one branch on `main` in the main checkout:

1. Refuses unless the main checkout is on `main` with nothing uncommitted, and the branch has a worktree (found by
   `git worktree list --porcelain`).
2. In the branch's worktree: `git rebase main`; on conflict, `git rebase --abort` and refuse, naming the files.
3. Refuses a commit on the branch above `main` whose message lacks a `Co-Authored-By:` line, naming it.
4. Runs `tools/rebuild-checks.ts --dir <worktree>`; red refuses with the step and its log path.
5. In the main checkout: `git merge --ff-only <branch>`. With `--push`, `git push origin main`.
6. Prints the landed range and the census rows.

Every git call has a deadline; output goes to `local/land/<branch>.log`. `--dry-run` stops after step 4.

## Tests

`tools/rebuild/*.test.ts` with `node:test`: the census on a fixture tree under `_fixtures/` (a unit over its ceiling
fails; `--cut-over` refuses a total that did not fall), land's refusals (a dirty main, a commit without the line, a
conflict) on a scratch repository made under `_fixtures/`. No test waits on time.

## Out of this slice

Deleting the merge tool and the old gates, and rewriting the brief's *This repository* section, landed after Daoris's
in-flight work on this repository was wound down; `daoris.gates.json` folded into `daoris.json` with the doctrine (D381).
