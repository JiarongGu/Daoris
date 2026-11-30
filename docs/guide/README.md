# The Daoris guide

The reference behind [the README](../../README.md): the doctrine CLI's commands, the manifest and the layers of doctrine.
Every command is offline and needs no service and no runtime dependency.

## Install

Every command runs as npm's `daoris`, at a pinned version (`<version>` below):

```sh
npx daoris@<version> init     # write daoris.json (and a .gitattributes if none), report available packs
npx daoris@<version> sync     # materialize the doctrine, write daoris.lock
npx daoris@<version> check    # the gate: offline, exit 1 on drift
```

The canon ships inside the package, so pinning the package pins the doctrine. In this repository,
`node src/Daoris.Cli/bin/daoris.mjs` stands for `npx daoris@<version>`. Exit codes: 0 clean, 1 policy (drift, stale,
missing, a refusal), 2 tool error.

## Commands

| Command | What it does |
|---|---|
| `analyze [packs]` | What adopting would do here: collisions, duplicates under another name, the projected always-loaded budget. Writes nothing; `--json` for an agent |
| `init` | Writes a core-only `daoris.json`, a `.gitattributes` pinning LF where there is none, and names the packs and the repository's own documents |
| `sync` | Writes the packs' rules into the region of `AGENTS.md`, knowledge and skills into `.claude/`, the index `.claude/INDEX.md` and `daoris.lock`. `--dry-run` prints the plan; `--force` discards a local edit, a collision or an edited retirement, and each is named |
| `check` | Drift, missing files, stale packs, index and roster freshness, links, a `CLAUDE.md` that hides the brief, declared documents and their ceilings. Exit 1 on a failure; the core budget is reported and fails only where declared failing |
| `upstream <file>` / `--all` | Proposes a locally-edited canonical file to the canon. Outside the canon's own checkout it prints a request's words and writes nothing; inside it, it writes the edit into `canon/` |
| `status` | Packs, drift, local files, keeps, and what a newer canon would change, file by file; the canon's notes between the lock's version and this one's. `--json` for an agent |
| `reconcile` | A brief of every difference from the canon for the repository's own session: adopt (`sync`), keep with a reason in `kept`, or propose upstream. Writes nothing |
| `doctor` | Local documents that restate a canonical one under another name. Advisory, never fails |

A lock written by a newer canon is refused by `sync`, `upstream` and `reconcile`, naming `npx daoris@<that version>`.

## The manifest

```json
{
  "source": "daoris@<version>",
  "packs": ["dotnet-library"],
  "coreBudget": { "words": 4500, "fails": false },
  "kept": { "rules/<name>.md": { "reason": "<why>", "canon": "<sha256 of the canon file>" } },
  "documents": { "backlog": "TASKS.md", "decisions": "docs/decisions", "brief": { "words": 1300, "fails": true } }
}
```

`documents` binds the roles the canon names (`router`, `areas`, `backlog`, `decisions`, `archive`, `fixes`, `changelog`,
`gates`, and others) to paths; `sync` renders them as the region's *Where things are* list and `check` holds the paths and
the ceilings. A key no daoris reads now (`harness`, `rooms`, `switchedOff`, `domain`, `remote`) is refused.

`daoris.lock` is generated, one entry per materialized document with its pack, canonical path, version and content hash,
the file whose region holds it for a rule, and the digest of the canon it was written from. Both files are tracked.

## Three layers

- **Core**: universal workflow rules and discovery skills, in every repository.
- **Packs**: stack-specific sets, named in the manifest.
- **Local**: the repository's own documents, never synced or touched, indexed as `(local)`.

The tier is the location: the always-loaded rules land in a region of `AGENTS.md`, which every agent reads (`sync` writes
no `CLAUDE.md`; one with text of its own and no `@AGENTS.md` import hides the brief, and `check` fails on it); knowledge is
read on demand from `.claude/knowledge/`; a skill is invoked by name from `.claude/skills/<name>/SKILL.md`. Every vendored
file carries a provenance line naming where it came from and `daoris upstream`; the lock's hash catches an edit either way,
and `daoris reconcile` is where the repository keeps it, with its reason, or proposes it.

`sync` refuses, without `--force`, a file you edited, a file you wrote before adopting, and a file retired upstream that you
improved. A file `daoris.json` keeps is never written, `--force` included.
