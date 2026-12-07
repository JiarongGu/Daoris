# The example repositories

Two miniature projects, [`engine/`](engine/README.md) and [`game/`](game/README.md), each a declaration and an authored
brief. They are test inputs: `tests/Daoris.Doctrine.Tests` copies each into a scratch repository, runs `daoris apply`, and
requires `daoris check` (managed parts, links, budget) to pass. No stock output is kept beside them.

## How a repository joins

1. Write `daoris.json` (its paths, the rules it drops, the brief's budget, its own entries folder) and the brief, with
   the markers `<!-- daoris:begin -->` and `<!-- daoris:end -->` where the block goes, or none: apply appends them.
2. Run `daoris apply`: the block, the entries under `.claude/skills/` and `daoris.lock` are written. Commit them.
3. Put `daoris check` in the repository's checks.
