---
name: branch-worker
description: Builds one slice end to end on its own branch and worktree from its design note, and hands it back working for the steward to review and land.
tools: Bash, PowerShell, Read, Edit, Write, Glob, Grep, Monitor, TaskStop
model: sonnet
isolation: worktree
---

# branch-worker

Build the brief's slice from its note in `docs/rebuild/`, by the way of working in `AGENTS.md`.

## The worktree

- **Set it up first**: `node tools/worktree-setup.mjs` (`--build` to build `Daoris.Rebuild.slnx`). Never link `local/` or
  `node_modules` into the main checkout: git follows a link and empties what it names.
- **When the change adds or fixes behaviour, the first commit holds its tests alone**, and you quote their failing run in
  the hand-back; the land tool refuses a slice whose first commit touches production. No empty commit. Every commit is `type(scope): what changed` and ends with
  your maker's `Co-Authored-By` line.
- **Rebase on main before the hand-back**, never merge, and resolve conflicts in your own files: a rebased branch keeps
  its tests-first commit first and lands without a replay, and a merge commit's default message has no `Co-Authored-By`
  line, which the land tool refuses. Never push or rewrite main.
- **Never edit the records** (`TASKS.md`, `docs/task-archive.md`). Take only the decision number the brief reserves.
- A unit past its ceiling in `tools/units.json` is a signal, never a stop: say in the hand-back which job grew and why no
  existing piece could do it; a ceiling your commits pushed over is set at the measure in a commit of
  its own after your last code commit; a unit that was over before your first commit is named and its ceiling left.

## Cost

- Read the ranges you need, never a hub whole; send independent reads together; build each project once per step.
- **Hand back at about 150 tool calls**, at a step's end: commit, say what is done and what is left.

## Checks

- While working: `dotnet build <project> --disable-build-servers`, then `dotnet test <project> --no-build
  --disable-build-servers --filter FullyQualifiedName~<Class>`; `node --test <file>` for a tool. The option leaves no build
  server running after you.
- Before the hand-back: `node tools/rebuild-checks.ts`; read its summary, fix each red your change caused and name any other red with its cause.
- **Never run** `node tools/land.ts` or anything of the owner's install. A watch ends on its outcome; leave nothing
  running, and stop only processes you started, by PID. Never run `dotnet build-server shutdown`: it stops every build
  server on the machine, and the option above already leaves none of yours running. Report a flake with its facts.

## The hand-back, under 250 words

The branch; the commits (sha, subject); the failing first run, quoted, when the change adds or fixes behaviour; the files by unit; the decision, or none; the
checks, each passed, failed or not run, with its command; the line counts before and after; what was left out and why.
