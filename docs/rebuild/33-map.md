# Map: which repository depends on which, with evidence (design 40, slice 1a)

Purpose: the workspace's repositories rely on one another (a web app on an API's client package, a game on an engine's
asset format, a compose file on an image). Today the owner holds that by hand. The Map unit knows it, says on what
evidence, and says where it did not look. It reads files at the main line's commit and runs nothing.

Orca has no repository or code dependency analysis (`docs/entries/orca-index.md`): there is nothing to take; this is
ours. The old product's rule is kept (an edge stands on evidence, never on a pointer or a similar name), none of its code.

## The model

- **Surface**: a kind and a key. The kinds are an open list the workspace extends (`MapOptions.Kinds`); the starter set is
  `package`, `api`, `schema`, `config`, `infra`. A game adds `asset`, `save`. A key is plain text (`npm/shop-client`,
  `nuget/Shop.Client`, `image/shop-api`); a package's key begins with its ecosystem so two ecosystems never collide; keys compare ignoring case.
- **Half**: a repository provides a surface or consumes one. A reader reports only halves. Each carries its **evidence**:
  the repository, the file's path, the line, the commit read, the file's blob id, and the source (`declared`, or the
  reader's name). Evidence holds locations, never contents; a configuration reader would report keys, never values.
- **Edge**: one matcher joins halves by kind and key into consumer, provider and surface. Two repositories joined through
  two surfaces are two edges. A repository never depends on itself.
- **Rung** (the kind of evidence, never a number), strongest first: `pinned` (the owner holds it), `declared` (a half
  comes from a repository's own declaration), `resolved` (both halves read from files, the same key), `inferred` (a
  looser rule: for an image, the last path segment of its name). Suggested and observed rungs come with the agents'
  findings and the landing history.
- **Unmatched consume**: a consume no provider answers is kept and shown, since it is an outside dependency or a missed edge.
- **Coverage**, per repository: the commit read and when, which readers ran and how many files each read, the files a
  reader claimed and could not read, and the file types no reader understands (a count each). "Not analysed" never looks
  like "none".

## Where halves come from

Readers are in-house, over the platform's JSON and XML readers; no package is added.

| Reader | Provides | Consumes | Misses |
|---|---|---|---|
| `npm` (`package.json`) | `package npm/<name>` | each of `dependencies`, `devDependencies`, `peerDependencies`, `optionalDependencies` | a lockfile's transitive packages; a workspace's folders |
| `dotnet` (`*.csproj`, `*.fsproj`, `*.vbproj`) | `package nuget/<PackageId, else AssemblyName, else file name>` | each `PackageReference`; a `ProjectReference` whose path leaves the repository, as `nuget/<project file name>` | central versions' own packages; `packages.config`; imports and conditions |
| `compose` (`docker-compose*.y(a)ml`, `compose*.y(a)ml`) | `infra image/<image, else service>` of a service with `build` | `infra image/<image>` of a service with an `image` and no `build` (tag and digest cut) | a Dockerfile's `FROM`; anchors, merge keys and flow style |
| `openapi` (`openapi`/`swagger` `.json`, `.yaml`, `.yml`) | `api <info.title>` | nothing: who calls an API is declared, or found by a later reader | a spec under another name |
| `declared` (`daoris.json`) | its `provides` | its `consumes` | whatever the repository does not declare |

YAML is read as the smallest subset these two files need: block mappings by indent, scalars, `#` comments. A file that
uses more is reported unreadable in coverage, never half-read as "none".

A repository declares what no reader can see in its own `daoris.json`, so it travels and versions with the code (D349):

```json
"provides": [{ "kind": "asset", "key": "terrain-bundle" }],
"consumes": [{ "kind": "schema", "key": "save-format" }]
```

Delivery's declaration and the doctrine's both ignore keys they do not know, so neither changed; the Map reads and refuses
its own two keys (an entry with no key, or of a kind the workspace has not listed, makes the file unreadable in coverage,
with the reason).

## Freshness

Copies stays the one git caller. It gains one port, `ISnapshots`: the commit a line stands at, the files and blob ids at a
commit, and a blob's text. The Map reads the repository's line at its declared name (`main` where none is declared).

- A **refresh** reads the line's commit, lists its files with blob ids, and reads only the files a reader claims whose blob
  differs from the one it kept (a file gone is dropped). Nothing changed is a comparison of two commit ids.
- A kept half is **stale** while its file's blob at the line's tip is not the one it was read at: a query checks the tip
  first (cheap), marks those halves stale, and says so, until the next refresh.
- Refreshes run when a repository is registered, at the Host's start, when a line moves (a landing) and on demand
  (`daoris map refresh [repository]`). No daemon, no watcher.
- The derived state is a snapshot per repository in the home's `map` folder and in memory. Deleting it loses nothing: the
  next refresh reads it again.

## The owner's corrections

Facts in a FactLog of the home (`map/corrections`), never edits to derived data: add an edge (a reason, no evidence
needed), suppress one (it stays in the answer as "suppressed, still found"), pin one (it holds the `pinned` rung and says
"pinned, no evidence now" when the files stop showing it), restore (back to what analysis says). Each fact keeps who and
why; the fold per edge is its last act. A rebuild of the snapshot never touches them.

## Queries and the tool

`Uses(repo)`, `UsedBy(repo)`, `Between(consumer, provider)` (the edge's page: both halves' evidence), `Coverage(repo)`,
`Consumers(surface)` and `Unmatched(repo)`. The assistant is served `read_dependencies` beside her other read tools: one
repository's uses and users with evidence and rung, its unmatched consumes and its coverage; it changes nothing. The
window's rows (slice 1b) come from the same queries.

## What is in this slice, what is not

In: the unit, the model, the four readers and the declared one, freshness by blob, the corrections, the queries, the tool,
the Copies port, the Host's wiring, two worked fixtures (a web stack of three repositories, a game of two).
The workspace's own kinds are an option of the unit (`MapOptions.Kinds`); the Host passes the starter set until the settings row of slice 1b lets the owner add kinds.
Later, in order: the window's rows (1b); cross-repository ordering (slice 2); file-grain import reads and the context pack
(3); impact at review (4); command probes and observed edges.
