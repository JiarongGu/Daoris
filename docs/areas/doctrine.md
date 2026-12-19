# Doctrine (`src/Daoris.Doctrine`)

The executable `daoris`: two commands that install and check what a session started in a repository's checkout reads.
It gives help a session cannot derive (where things are, what to read when) in the fewest words, and no rules (D39).
This document is its contract (2026-12-19); the slice that built it, its cut-over and its reasons are
`docs/rebuild/12-doctrine.md` and D6. Ceilings in `tools/units.json`; the canon's content is counted apart and stays under 900
lines, which no check enforces, so read the total when an entry is added.

## The contract

- **What it is.** A console executable (`daoris.dll` with its launcher), C#, framework-dependent on the .NET 10 runtime,
  with no package it fetches and no service. The canon (`canon/entries/*.md`) is embedded in it as resources. Of the
  solution's production projects only Capture references it, for the private-name scan (`Checks.PrivateNameScan`);
  `tools/rebuild-checks.ts` runs the built `daoris check`.
- **What it reads in `daoris.json`.** `paths` (name to path: router, areas, backlog, decisions, archive, fixes,
  changelog, declaration), `brief` (`path`, default `AGENTS.md`, and `words`), `names` (`list`, default
  `local/sensitive-patterns.txt`, and `exclude`) and `entries` (a folder of the repository's own entries). Before
  anything else, apply rewrites the old form (`gates`, `delivery.readers`) as one `checks` list, and stops where both
  stand.
- **`daoris apply`** writes the block ("Where things are" from `paths`, then "Read when", one line per stock and local
  entry) between `<!-- daoris:begin -->` and `<!-- daoris:end -->` in the brief, each stock entry to
  `.claude/skills/<name>/SKILL.md` (front matter `name`, `description` its `when`), and `daoris.lock` last. It names
  each file as it writes or removes it and ends `applied: …` or `unchanged: …`; a stop writes nothing, prints a
  `stopped:` line per cause and exits 1. Each write is atomic, and a second run over its own output changes nothing.
- **`daoris apply --plan`** writes nothing: a `write <digest> <path>` or `remove <path>` line each (relative, the lock
  last), or the `stopped:` lines and exit 1.
- **`daoris check [managed|names|links|budget …] [--message <file>]`**, all four by default: a line per check,
  `passed`, `failed` or `not run`, with any further findings indented beneath it, and exit 1 on a failure (2 on a usage error). `managed`: every managed part matches the
  lock and the canon's version. `names`: the private-name scan (its built-in shapes and the untracked list, over tracked
  files and, with `--message`, the pending commit message). `links`: each relative link in a tracked Markdown file
  resolves. `budget`: the brief's words against `brief.words`, not run where none is declared.

## Where to start

- `Program.cs`: the command line (`Cli.Run`, which tests call with a root, a canon and a writer).
- `Apply.cs`: `Plan.Of` computes every write, removal and conflict before anything is written; `daoris apply` and
  `daoris check managed` both read the plan.
- `Checks.cs`: `names` (shapes, the untracked list, tracked files), `links`, `budget`, `managed`.
- `Canon.cs`: the canon, from the executable's resources (`canon/entries/*.md`) or a folder, as tests do.
  Its version is a digest of its content: a changed canon is a new version with nothing to bump.
- `Declaration.cs`: the sections of `daoris.json` this unit reads. `checks`, `delivery` and `copies` in the same file belong to
  Delivery, Copies and `tools/worktree-setup.mjs`.

## How it behaves

- The block between the markers is generated; every byte outside it is the repository's. The first run creates the markers
  after the existing text. The managed parts are the block, `.claude/skills/<name>/SKILL.md` per stock entry, and each is
  recorded in `daoris.lock` with a SHA-256 of its text (line endings normalised). The block is "Where things are" and
  "Read when": the canon holds entries and no rules (D39).
- A managed part that differs from the lock and from what apply would write stops apply before any write. The edit moves
  into the authored text or a local entry (the `entries` folder in `daoris.json`, listed in the block, not copied); the
  managed part is deleted; apply restores it. An emptied block or a deleted file is not an edit.
- A stock entry the canon dropped is removed only while it still matches the lock; an edited one stays, is said so, and is
  no longer managed.
- `check names` fails when its list (`names.list`, default `local/sensitive-patterns.txt`, kept out of git) is missing.

## Adding to it

| Adding | Place | Proof |
|---|---|---|
| A stock entry | `canon/entries/<name>.md` (at most 60 lines, front matter `name` and `when`) | the examples test adopts the canon |
| A check | a method in `Checks.cs`, its name in `Checks.All` | a test in `DoctrineTests.cs` |

Run `daoris apply` in this repository after a canon change and commit what it writes. Tests: `dotnet test
tests/Daoris.Doctrine.Tests`.
