# Map: which repository depends on which, with evidence (design 40, slices 1a and 1b)

Purpose: the workspace's repositories rely on one another (a web app on an API's client package, a game on an engine's
asset format, a compose file on an image). Today the owner holds that by hand. The Map unit knows it, says on what
evidence, and says where it did not look. It reads files at the main line's commit and runs nothing.

Orca has no repository or code dependency analysis (`docs/entries/orca-index.md`): there is nothing to take; this is
ours. The old product's rule is kept (an edge stands on evidence, never on a pointer or a similar name), none of its code.

## The model

- **Surface**: a kind and a key. The workspace starts with `package`, `api`, `schema`, `config`, `infra` and adds the kinds
  its registered repositories declare. A game can add `asset` and `save`. A key is plain text (`npm/shop-client`,
  `nuget/Shop.Client`, `image/shop-api`); a package's key begins with its ecosystem so two ecosystems never collide; keys compare ignoring case.
- **Half**: a repository provides a surface or consumes one. A reader reports only halves. Each carries its **evidence**:
  the repository, the file's path, the line, the commit read, the file's blob id, and the source (`declared`, or the
  reader's name). Evidence holds locations, never contents; a configuration reader would report keys, never values.
- **Edge**: one matcher joins halves by kind and key into consumer, provider and surface. Two repositories joined through
  two surfaces are two edges. A repository never depends on itself.
- **Rung** (the kind of evidence, never a number), strongest first: `pinned` (the owner holds it), `declared` (a half
  comes from a repository's own declaration), `resolved` (both halves read from files, the same key), `inferred` (a looser rule a later reader may add; no starter reader makes one, since similar names never make an edge). Suggested and observed rungs come with the agents'
  findings and the landing history.
- **Unmatched consume**: a consume no provider answers is kept and shown, since it is an outside dependency or a missed edge. A consume that several other repositories provide is shown as ambiguous, with its candidates, and joined to none.
- **Coverage**, per repository: the commit read and when, which readers ran and how many files each read successfully (including zero), the files a
  reader claimed and could not read, the file types no reader understands (a count
  each), the files skipped under excluded paths, what a reader saw and could not turn into a key (a note), and whether the last refresh could not read the repository, and why. "Not analysed" never looks
  like "none".

## Where halves come from

Readers are in-house, over the platform's JSON and XML readers; no package is added.

| Reader | Provides | Consumes | Misses |
|---|---|---|---|
| `npm` (`package.json`) | `package npm/<name>` | each of `dependencies`, `devDependencies`, `peerDependencies`, `optionalDependencies` | a lockfile's transitive packages; a workspace's folders |
| `dotnet` (`*.csproj`, `*.fsproj`, `*.vbproj`) | `package nuget/<PackageId, else AssemblyName, else file name>` | each `PackageReference`; a `ProjectReference` whose path leaves the repository, as `nuget/<project file name>` | central versions' own packages; `packages.config`; imports and conditions; `$(MSBuildProjectName)` reads as the file's name, any other `$(...)` is a note, never a key |
| `compose` (`docker-compose*.y(a)ml`, `compose*.y(a)ml`) | `infra image/<image, else service>` of a service with `build` | `infra image/<image>` of a service with an `image` and no `build` (tag and digest cut; an image written with a `${VAR}` is a note, not a key) | a Dockerfile's `FROM`; anchors, merge keys and flow style |
| `openapi` (`openapi`/`swagger` `.json`, `.yaml`, `.yml`) | `api <info.title>` | nothing: who calls an API is declared, or found by a later reader | a spec under another name |
| `declared` (`daoris.json`) | its `provides` | its `consumes` | whatever the repository does not declare |

YAML is read as the smallest subset these two files need: block mappings by indent, scalars, `#` comments. A file that
uses more is reported unreadable in coverage, never half-read as "none".

A repository declares what no reader can see in its own `daoris.json`, so it travels and versions with the code (D349):

```json
"map": { "kinds": ["asset", "save"] },
"provides": [{ "kind": "asset", "key": "terrain-bundle" }],
"consumes": [{ "kind": "schema", "key": "save-format" }]
```

The Map takes the union of `map.kinds` from the committed declarations before it reads `provides` and `consumes`. A kind
one repository adds is available to every registered repository. The Map reports an invalid kind list in coverage and
still applies that declaration's exclusions. A surface also needs a key and a kind from the workspace's list. Delivery
and the doctrine ignore these keys.
`map.exclude` adds folder paths to the default exclusions `node_modules`, `vendor`, `bin`,
`obj`, `_fixtures`, `test/fixtures` and `examples`, each at any depth; the files under them are counted in coverage, not read.

## Freshness

Copies stays the one git caller. It gains one port, `ISnapshots`, read in-process by libgit2 through `SlotGit.OpenTrusted`, as the rest of
Copies reads (no git process starts): the commit a line stands at, the files and blob ids at a commit, and a blob's text. The Map reads the
repository's line at its declared name (`main` where none is declared).

- A **refresh** opens the repository, reads the line's tip, lists its files with blob ids and reads only the files a reader claims whose blob
  differs from the one kept, whose reader's version changed, or that could not be read before (all of them where the workspace's kinds
  changed). It drops deleted files and reads new ones. A refresh of one repository also revisits the others if its declaration changes the
  workspace's kinds. It lists a whole tree where needed, so it runs on few triggers.
- A **check** (`CheckAsync`, and the first step of a refresh) notices that the line moved: the files whose blob differs from the one read, or
  that are gone, are marked stale in the snapshot, which says a refresh is due. A **query asks git for nothing**: it works out the
  edges from the kept halves, marks the stale ones and says the line moved. Edges are never stored.
- **Triggers** are the Host's start, registration, a session's end in Work, `daoris map refresh [repository]`, and the
  repository's *Refresh* button. One batch runs at a time and at most one waits behind it. The waiting batch merges
  requests by repository or reads the whole workspace when a trigger asks for it. The refresh runs in the desktop process.
- A repository that cannot be read (its folder gone, no main line, git refusing) is recorded in its coverage with the reason, scrubbed of machine
  paths, and every other repository is read all the same; `map refresh` lists it as not read. A background failure is shown, never dropped.
- The kept state is one snapshot per repository in the home's `map` folder and in memory. It holds the halves each file gave,
  the readers' versions, the repository's map options, and the kinds used to read it. Refresh rebuilds snapshots that lack the map
  options. Older builds over a rebuilt snapshot are unsupported.

## The owner's corrections

Facts in a FactLog of the home (`map/corrections`), never edits to derived data: add an edge (a reason, no evidence
needed), suppress one (it stays in the answer as "suppressed, still found"), pin one (it holds the `pinned` rung and says
"pinned, no evidence now" when the files stop showing it), restore (back to what analysis says). Each fact keeps who and
why; the fold per edge is its last act. A rebuild of the snapshot never touches them.

## Queries and the tool

`Uses(repo)`, `UsedBy(repo)`, `Between(consumer, provider)` (the edge's page: both halves' evidence), `Coverage(repo)`,
`Consumers(surface)`, `Unmatched(repo)` and `Ambiguous(repo)`. The assistant's `read_dependencies` gives her a
repository's uses and users with evidence and rung, unmatched and ambiguous consumes, and coverage. The report and
the window's `MapRows` read the same match and overlay.

## Dependencies in the window

From Settings, Repositories, open a repository to see its *Dependencies* section. *Uses* and *Used by* name the other
repository, the surface kind and key, the rung and freshness. Unmatched and ambiguous consumes have their own rows.
An ambiguous row names the candidate providers. Coverage gives the commit, when it was read, the readers and their
counts, skipped and unread files, and the reason for a failed read. A repository that has yet to be analysed says so.

An edge opens in place on both halves and its correction history. Each half names its repository, relative file path,
line, commit, source and freshness. *Add a dependency* takes another registered repository, a workspace kind, a key
and a reason. Open an edge to pin, suppress or restore it where the overlay allows the act. Each correction requires
a reason and answers with what it did. A suppressed edge that analysis still finds remains visible, labelled
*Suppressed, still found*. *Refresh* reads the repository again and reports the outcome.

Views brings the Map's rows into the repository's main pane. The page uses its section, disclosure and composer to draw
them. The Map chooses the rows and judges every correction. English and Chinese catalogues word the chrome.

## Later slices

The list is the first repository map surface. Graph drawing comes later, along with cross-repository ordering (slice 2),
file-grain import reads and the context pack (3), impact at review (4), command probes and observed edges.
