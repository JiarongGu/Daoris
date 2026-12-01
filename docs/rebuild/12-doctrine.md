# Unit 10, rebuilt: the doctrine (D381)

Purpose: give every session in a repository what it cannot derive (who decides what, where things are, how work lands) in
the fewest words, and give the repository two commands that install and check it offline. It replaces `src/Daoris.Cli`
(TypeScript), `src/Daoris.Devkit` (C# gates), `canon/` as it stands, the packs, `examples/*` stock output and `.claude/`'s
copies. Ceiling 1,500 / 800 lines (from 6,500 / 3,500); the canon's content is counted apart and stays under 900 lines.

## Projects

`src/Daoris.Doctrine` (a console executable `daoris`, C#, built framework-dependent on the .NET 10 runtime; no package it fetches, no service) and
`src/Daoris.Doctrine.Tests`. The canon is embedded in the executable as resources from `canon/`. No project references its code; the host's build step builds it by an MSBuild call (not a project reference, so nothing of it lands in the root of the host or of the desktop, whose `Daoris.exe` its `daoris.exe` would be on a file system that ignores case) and carries that build (the `daoris` launcher, `daoris.dll`, `daoris.deps.json` and `daoris.runtimeconfig.json`) in `doctrine/` beside itself and whatever runs it, where a repository's set-up runs it (`16-setup.md`).

## The canon (`canon/`)

- `rules.md`: the always-read rules, the text below, about 300 words.
- `entries/<name>.md`: at most 60 lines each, front matter `name` and `when` (the moment it applies). About eight, each made
  from the files named, cut to the procedure: `leak-repair` (knowledge/leak-repair), `subagents` (the dispatch skill and
  knowledge/subagent-worktrees), `set-up-documents` (its skill; one template file at most), `reaching-in`, `test-worth`,
  `fresh-design-pass`, `model-decoupling`, `file-tools`. Nothing about one product's internals, no general engineering advice.
- `canon/CHANGELOG.md`, every pack and every other entry go to the reference area (`local/reference/canon/`, same paths).

The rules (the block's first part; the builder writes them as given):

> 1. Ask the owner only what the repository's risk policy puts to them; decide the rest, alone or with another agent, and
>    record why. A question says what it is, what yes and no do, and where to look. Work you cannot finish is reported as
>    given up, with what you tried.
> 2. Change only this repository. What another needs is a request to whoever works there, with the evidence.
> 3. No private names in tracked files or commit messages: machine paths, private repository, employer or customer names,
>    credentials. Report a committed leak at once (`leak-repair`).
> 4. Act on what you read now: read the tree before acting on a note or a memory. Report each check as passed, failed or
>    not run, with its command.
> 5. One way per job: a better way deletes the old one in the same change.
> 6. Write the test first and see it fail, then the code. In the same commit, rewrite each document sentence the change
>    made false. Write a decision only for a choice that rejected an alternative.
> 7. Land only the way this repository declares, after two agent reviews (wide and close, from different families where
>    two are ready). A red main line comes first.
> 8. Your done ends your turn, not the work: a failed check or review comes back to you.
> 9. Stop what you start, and only that: every wait has a deadline; remove a worktree you made.
> 10. Project facts live in the repository, never in an assistant's global memory. Scratch goes in the repository's ignored
>     folder.

## The declaration (`daoris.json`)

One file, authored: `paths` (name → path: router, decisions, backlog, archive, fixes, changelog, areas), `drop` (rule numbers a
repository leaves out), `brief` (`{ "path": "AGENTS.md", "words": 1300 }`), `names` (the private-name scan: the untracked list's
path, exclusions), `gates` and `delivery` and `copies` (moved from `daoris.gates.json` as they are; Delivery, Copies and the
tools read them from here), and `entries` (a folder of the repository's own entries, listed in the block beside the stock
ones). `daoris.gates.json` and the old `daoris.json` keys (`source`, `packs`, `coreBudget`, `documents`) end.

## The commands

- `daoris apply`: renders the block (rules minus `drop`, then "Where things are" from `paths`, then "Read when", one line per
  entry: stock and local) between `<!-- daoris:begin -->` and `<!-- daoris:end -->` in the brief, creating the markers on a
  first run and keeping every byte outside them; writes each entry to `.claude/skills/<name>/SKILL.md` (front matter
  `name`, `description` = its `when`); writes `daoris.lock` last (the canon version, a SHA-256 of the block and of each managed
  file). A managed part whose digest differs from the lock stops it before any write, naming the part and saying how to keep
  the edit (move it into the authored text or a local entry, then delete the managed part and apply again). A retired stock
  entry is removed only while it still matches the lock. Each write is atomic; a second run over its own output changes nothing.
- `daoris apply --plan`: what apply would do, with nothing written: `write <digest> <path>` (the SHA-256 of the text it would write) and `remove <path>` a line each (relative, the lock last), or a `stopped:` line per edited part and exit 1. `daoris apply` names each file in the same line as it writes or removes it.
- `daoris check [names|links|budget|managed]`, all by default: one line per check, passed / failed / not run, exit 1 on a
  failure. `managed`: every managed part matches the lock and the canon's version. `names`: the private-name scan, ported from
  the old gate (its built-in shapes, the untracked list, tracked files and the pending commit message; a missing list fails with
  how to write it). `links`: each relative link in a tracked Markdown file resolves. `budget`: the brief's words against
  `brief.words`.

`tools/rebuild-checks.ts` runs `daoris check` (built from the solution) in place of the devkit's `verify`.

## Behaviours to prove (tests first)

1. Apply into a bare repository writes the block, the entries and the lock; a second apply changes nothing.
2. Text outside the markers survives apply byte for byte; a dropped rule is absent.
3. An edited block or entry stops apply before any write and names it; after the edit moves out, apply restores it.
4. A canon update retires an entry that still matches the lock and keeps one that was edited, saying so.
5. `check names` fails on a planted machine path and on a term from the untracked list, and passes clean; a missing list fails.
6. `check links` fails on a link to a missing file; `check budget` fails over the ceiling.
7. The examples (`examples/engine`, `examples/game`: a declaration and an authored brief each, nothing generated) adopt in a
   test through the same command.

## The cut-over

Delete `src/Daoris.Cli`, `src/Daoris.Devkit`, the root `package.json` workspace entry for the CLI, the packs, the old canon
files, every `examples/*/.claude` and generated example file, and `.claude/knowledge`, `.claude/skills` and `.claude/INDEX.md`
as they stand; then run `daoris apply` here and commit what it writes. Move what leaves to `local/reference/` first, byte-checked.
Rewrite this repository's own text around the block in `AGENTS.md` ("This repository", "Read when") in the present tense,
and keep `canon-authoring` and `compatible-builds` as this repository's local entries if they still say something true.
`tools/units.json`: the `cli` unit becomes `doctrine` over `src/Daoris.Doctrine` with this ceiling.
