# The example repositories

Two miniature projects, [`engine/`](engine/README.md) and [`game/`](game/README.md), each a complete adopter of the
doctrine and tracked in full (manifest, lock, synced doctrine), so they read as examples and run as fixtures. Both take
the `family` pack, for a product of several repositories; `game` builds on `engine`.

## How a project joins

Four steps, run by the project's own agent; the person says "join" at the start and reviews the diff at the end:

1. `daoris init` writes the manifest, names the available packs and what the project already owns.
2. `daoris sync` materializes the canon: the always-loaded rules into `AGENTS.md`, knowledge and skills under `.claude/`,
   the generated index and the lock. The project's own documents are untouched and listed `(local)`.
3. `daoris check` is the offline gate: drift, staleness, index freshness, the always-loaded budget. Wire it into the
   project's own verification.
4. `daoris reconcile` decides each later difference from the canon: adopt it, keep the local text with a reason, or
   propose it upstream.

## How it is proven

`node src/Daoris.Cli/bin/daoris.mjs check`, run in each example, holds both to current, clean doctrine: a canon change that
forgot to re-sync them fails there, as it does for this repository's own `.claude/`. The examples sync in the same commit
as the canon change.
