# Doctrine (`src/Daoris.Doctrine`)

The executable `daoris`: two commands that install and check what every session in a repository reads. Design and reasons:
`docs/rebuild/12-doctrine.md`, D6. Ceiling 1,500 / 800 lines in `tools/units.json`; the canon's content is counted apart.

## Where to start

- `Program.cs`: the command line (`Cli.Run`, which tests call with a root, a canon and a writer).
- `Apply.cs`: `Plan.Of` computes every write, removal and conflict before anything is written; `daoris apply` and
  `daoris check managed` both read the plan.
- `Checks.cs`: `names` (shapes, the untracked list, tracked files), `links`, `budget`, `managed`.
- `Canon.cs`: the canon, from the executable's resources (`canon/rules.md`, `canon/entries/*.md`) or a folder, as tests do.
  Its version is a digest of its content: a changed canon is a new version with nothing to bump.
- `Declaration.cs`: the sections of `daoris.json` this unit reads. `checks`, `delivery` and `copies` in the same file belong to
  Delivery, Copies and `tools/worktree-setup.mjs`.

## How it behaves

- The block between the markers is generated; every byte outside it is the repository's. The first run creates the markers
  after the existing text. The managed parts are the block, `.claude/skills/<name>/SKILL.md` per stock entry, and each is
  recorded in `daoris.lock` with a SHA-256 of its text (line endings normalised). The block is "Where things are" and
  "Read when"; it has a Rules heading only while `canon/rules.md` holds rules, and it holds none (D39).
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
