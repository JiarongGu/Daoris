# examples/engine

The runtime half of the example pair: a complete miniature adopter, readable as an example and checked as a fixture.

What to look at:

- `daoris.json`: the manifest, with the `family` pack on top of the core.
- `.claude/rules/engine-mechanics.md`: the local tier, this repository's own rule, never synced and never touched, listed
  `(local)` in the generated index.
- everything else under `.claude/`: the canonical tier, materialized by `daoris sync` and pinned by `daoris.lock`. A canon
  change re-syncs these in the same commit.

See [`../README.md`](../README.md).
