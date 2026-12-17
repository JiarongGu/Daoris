# Map: which repository depends on which, with evidence (design 40, slices 1a and 1b)

The workspace's repositories rely on one another. A web app uses an API's client package, a game an engine's
asset format, a compose file an image. [Map](49-layer-5.md#map) shows that relationship, its evidence and
where it did not look. Map reads commits with Git and runs none of a repository's code.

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
  two surfaces are two edges. Ignore a self-provider when counting external candidates. A consume
  provided only by its own repository creates no edge or gap.
- **Rung** (the kind of evidence, never a number), strongest first: `pinned` (a correction holds it), `declared` (a half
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
| `npm` (`package.json`) | `package npm/<name>` | each of `dependencies`, `devDependencies`, `peerDependencies`, `optionalDependencies` by name or explicit alias target (`npm:other@1` consumes `npm/other`) | a lockfile's transitive packages; a workspace's folders |
| `dotnet` (`*.csproj`, `*.fsproj`, `*.vbproj`) | `package nuget/<PackageId, else AssemblyName, else file name>` | each `PackageReference`; a `ProjectReference` whose path leaves the repository, as `nuget/<project file name>` | central versions' own packages; `packages.config`; imports and conditions; `$(MSBuildProjectName)` reads as the file's name, any other `$(...)` is a note, never a key |
| `compose` (`docker-compose*.y(a)ml`, `compose*.y(a)ml`) | `infra image/<image, else service>` of a service with `build` | `infra image/<image>` of a service with an `image` and no `build` (tag and digest cut; an image written with a `${VAR}` is a note, not a key) | a Dockerfile's `FROM`; anchors, merge keys and flow style |
| `openapi` (`openapi`/`swagger` `.json`, `.yaml`, `.yml`) | `api <info.title>` | nothing: who calls an API is declared, or found by a later reader | a spec under another name |
| `declared` (`daoris.json`) | its `provides` | its `consumes` | whatever the repository does not declare |

The YAML subset reads indented block mappings, scalars and `#` comments. It decodes double-quoted
escapes in keys and values before testing names or checking for duplicates. A file that
uses more is reported unreadable in coverage, never half-read as "none".

A repository declares what no reader can see in its own `daoris.json`, so it travels and versions with the code (D3):

```json
"map": { "kinds": ["asset", "save"] },
"provides": [{ "kind": "asset", "key": "terrain-bundle" }],
"consumes": [{ "kind": "schema", "key": "save-format" }]
```

The Map takes the union of `map.kinds` from the committed declarations before it reads `provides` and `consumes`. A kind
one repository adds is available to every registered repository. The Map reports an invalid kind list in coverage and
still applies that declaration's exclusions. A surface also needs a key and a kind from the workspace's list.
Declarations and corrections must give a package key as `ecosystem/name`, including for scoped names
such as `npm/@team/client`. Missing prefixes give a file issue or a refused correction with the reason. Delivery
and the doctrine ignore these keys.
`map.exclude` adds folder paths to the default exclusions `node_modules`, `vendor`, `bin`,
`obj`, `_fixtures`, `test/fixtures` and `examples`, each at any depth; the files under them are counted in coverage, not read.

## Freshness

Register a main checkout with `repositoryFolder` in its [repository settings](39-configuration.md#the-settings).
Use `mainLine` to override `main`. Optionally name a `workspace`. Repositories without one share the unnamed
workspace. Each workspace has its own kinds, candidates and edges. Configuration publishes the complete
registrations with each load and change. A missing checkout still has a registration and can show a failure.

Copies owns Git. Its [commit reads](../../src/Daoris.Copies/GitReader.cs) use the same
[program runner](../../src/Daoris.Copies/Programs.cs) and Hal start door as checkout work. Resolve the local
branch by name, stream the commit's NUL-delimited `git ls-tree` entries and read claimed blobs by id with
`git cat-file blob`. A scan accepts up to 32 MiB of tree output, 4 MiB per blob and 64 KiB of diagnostics per
command. Report a tree failure against the repository and an oversized blob against its file.
A linked worktree with a `.git` file is not a main checkout.
Neither the checked-out branch nor an uncommitted manifest can supply evidence.

- A **refresh** opens the repository, reads the line's tip, lists its files with blob ids and reads only the files a reader claims whose blob
  differs from the one kept, whose reader's version changed, or that could not be read before.
  It drops deleted files and reads new ones. Evidence for an unchanged blob carries the new commit.
  An unchanged, fully read tip needs no new tree listing. A change to the workspace's kinds reinterprets
  every member's declaration. The other readers use fixed kinds.
- A **report or a row asks git for nothing**: it works out the edges from the kept halves. Edges are never stored.
- **Triggers** include host start, changed registrations, session close, a Hal watch of the branch and
  packed refs, and the [refresh door](49-layer-5.md#map) behind the window button. Recheck after opening
  a watch. A failed open or lost subscription marks evidence stale with the reason, even if an
  explicit scan succeeds. Every open has a lease deadline. Retry after five seconds, doubling
  the interval up to one minute until the watch opens or the registration ends. Recheck the
  tip on recovery to cover moves during the gap. One batch runs while the next collects names.
- A failed repository reports the reason in coverage. Other repositories still refresh. Earlier evidence
  stays visible as stale. A first failure has no commit. An unanalysed repository has no successful counts.
- Each `map.scanned@1` batch replaces the named snapshots in the fold. Keep the halves by file, blob,
  reader and version, the options, kinds and coverage in the kernel record. A changed registration drops
  that checkout's snapshot. Check the caller's workspace again before delivering a refresh,
  including when a registration changes during a batch. No former Map store is read.

## Corrections

Map configuration lives in `map.corrected@1` facts. Add an edge with a reason alone, reject a found
edge, pin one across loss of evidence, or restore the analysis. Rejection leaves a still-evidenced edge
visible as suppressed and excludes it from affected repositories. A pin retains the pinned rung even
when the evidence disappears. Each fact records the stamped author and the reason. The last correction
controls the edge. Rebuilding a snapshot leaves the history intact.

## Queries and the tool

The [typed tool](../../src/Daoris.Map/Doors.json) `read_dependencies` returns both directions, rungs, evidence,
unmatched and ambiguous consumes, coverage and corrections. Supply a brief to select affected repositories
and surfaces by key. Work, the tool and [MapRows](../../src/Daoris.Views/Dependencies.cs) use the same
[fold](../../src/Daoris.Map/RepositoryMap.cs) and [matcher](../../src/Daoris.Map/Matcher.cs).

Start with `page` and `locationPage` at zero. A report gives up to 20 entries per list
for uses, users, unresolved consumes, surfaces, file issues and notes. Increment `page` while
it is below `pages - 1`. For each edge, `locationPage` selects up to 20 locations per side.
The edge returns that index and `locationPages`. Requests past the end return the last
page. Brief selection, corrections and freshness use the whole fold.

## Dependencies in the window

On Home, expand a repository under *Dependencies*. *Uses* and *Used by* name the other
repository, the surface kind and key, the rung and freshness. Unmatched and ambiguous consumes have their own rows.
An ambiguous row names the candidate providers. Coverage gives the commit, when it was read, the readers and their
counts, skipped and unread files, and the reason for a failed read. A repository that has yet to be analysed says so.

Page through a repository's lists with *Previous* and *Next*. An edge opens in place on both halves
and its correction history, with independent paging for its locations. Each half names its repository, relative file path,
line, commit, source and freshness. *Add a dependency* takes another registered repository, a workspace kind, a key
and a reason. Open an edge to pin, reject or restore it where the overlay allows the act. Each correction requires
a reason and answers with what it did. A suppressed edge that analysis still finds remains visible, labelled
*Suppressed, still found*. *Refresh* reads the repository again and reports the outcome.
The window presses as root. The kernel judges each session's read, refresh or correction under its own role.

Views projects the reports onto Home. The [Page component](../../src/Daoris.Page/src/organisms/dependencies.tsx)
draws the sections, disclosures and fields. Map decides which corrections are available and checks them again
on the bus. The English and Chinese catalogues word the chrome.

## Later slices

The list is the first repository map surface. Graph drawing comes later, along with cross-repository ordering (slice 2),
file-grain import reads and the context pack (3), impact at review (4), command probes and observed edges.
