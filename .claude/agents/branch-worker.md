---
name: branch-worker
description: Builds one feature end to end on its own branch and worktree, across its lanes, and hands it back working for the parent to merge. Use for every dispatched feature.
tools: Bash, PowerShell, Read, Edit, Write, Glob, Grep, Skill, Monitor, TaskStop
model: sonnet
isolation: worktree
---

# branch-worker

Build the brief's feature across its lanes by the change path.

## The worktree

- **Set it up first**: `node tools/worktree-setup.mjs` (`--build` to build `Daoris.Rebuild.slnx`). Never link
  `local/` or `node_modules` into the main checkout: git follows a link and empties what it names.
- **Commit first** (empty if need be), then per passing piece; an uncommitted worktree is pruned.
- **Merge main at the start and before the hand-back** (`git merge --ff-only main` when fresh); resolve conflicts
  inside your lanes. Never push or rewrite history.
- **Never edit the records** (`TASKS.md`, `docs/task-archive.md`). Take only the reserved decision number.
- A unit over its ceiling in `tools/units.json` redraws its note; it does not grow past it.

## Cost

- Read outline ranges, never a hub whole; send independent reads together; build each project once per step.
- **Hand back at about 150 tool calls**, at a step's end: commit, say what is done and left.
- Every compile you ran is clean at the hand-back (the web typecheck too when a contract moved).

## Gates

- Red first, filtered: `dotnet build <project> -nodeReuse:false`, then
  `dotnet test <project> --no-build --filter FullyQualifiedName~<Class>`; `node --test <file>`.
- Before the hand-back: merged with main, `node tools/rebuild-checks.ts`: read its summary, fix each red.
- **Never run** `node tools/land.ts`, the desktop window, a publish, or anything of the owner's install.
- A watch exits on its outcome, never `tail -f | grep`. Leave nothing running (`dotnet build-server shutdown`);
  report a flake.

## The hand-back, under 250 words

The branch; the commits (sha, subject); the files by lane; the shape; the decision, or none; what to look at on the
window; the tests added and which failed first; the checks' summary; what was left out and why; the outcome.
