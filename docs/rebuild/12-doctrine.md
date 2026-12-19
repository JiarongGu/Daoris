# Unit 10, rebuilt: the doctrine (D6)

> **Contract moved (2026-12-19).** What the command is, what it reads and what each command does is
> [the doctrine's area document](../areas/doctrine.md). This note keeps the slice's purpose, the behaviours it proved and
> its cut-over.

Purpose: give every session in a repository help it cannot derive (where things are, what to read when) in the fewest
words, and no rules (D39), and give the repository two commands that install and check it offline. It replaced `src/Daoris.Cli`
(TypeScript), `src/Daoris.Devkit` (C# gates), `canon/` as it stood, the packs, `examples/*` stock output and `.claude/`'s
copies, under a ceiling of 1,500 / 800 lines (from 6,500 / 3,500); today's ceilings are in `tools/units.json`.

## Behaviours to prove (tests first)

1. Apply into a bare repository writes the block ("Where things are", "Read when"), the entries and the lock; a second apply changes nothing.
2. Text outside the markers survives apply byte for byte.
3. An edited block or entry stops apply before any write and names it; after the edit moves out, apply restores it.
4. A canon update retires an entry that still matches the lock and keeps one that was edited, saying so.
5. `check names` fails on a planted machine path and on a term from the untracked list, and passes clean; a missing list fails.
6. `check links` fails on a link to a missing file; `check budget` fails over the ceiling.
7. The examples (`examples/engine`, `examples/game`: a declaration and an authored brief each, nothing generated) adopt in a
   test through the same command.

## The cut-over (done)

Delete `src/Daoris.Cli`, `src/Daoris.Devkit`, the root `package.json` workspace entry for the CLI, the packs, the old canon
files, every `examples/*/.claude` and generated example file, and `.claude/knowledge`, `.claude/skills` and `.claude/INDEX.md`
as they stand; then run `daoris apply` here and commit what it writes. Move what leaves to `local/reference/` first, byte-checked.
Rewrite this repository's own text around the block in `AGENTS.md` ("This repository", "Read when") in the present tense,
and keep `canon-authoring` and `compatible-builds` as this repository's local entries if they still say something true.
`daoris.gates.json` and the old `daoris.json` keys (`source`, `packs`, `coreBudget`, `documents`) end; `gates`,
`delivery` and `copies` move into `daoris.json` as they are (`gates` later became `checks`).
`tools/units.json`: the `cli` unit becomes `doctrine` over `src/Daoris.Doctrine` with this ceiling.
