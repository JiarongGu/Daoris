# Daoris (道衍) — roadmap

Daoris runs a development company whose staff are agents (D193): the person owns it and gives it work, Ask Daoris is
its front desk, each repository is a department that owns its work, sessions are its staff, the fabric is how each
department works, message levels keep its rhythm, the CLI and the connector are its network, knowledge is its growing
know-how, and machines are its offices. [The concept](docs/archive/2026-10-21-company-concept.md) maps each part to the
mechanism that serves it. The desktop is where the owner sees and steers it (D45).

This file gives the forward sequence. [TASKS.md](TASKS.md) holds open work and dependencies;
[the archive](docs/task-archive.md) holds completion receipts. A design states a contract, not a
promise that every step is built. [The document router](docs/README.md) names the contracts and
their later amendments.

## Where it stands (2026-12-01)

- The product is about 1.64 million lines: 789 thousand production, 848 thousand tests. The size is the defect. Old design
  stands beside new; about 380 production files say they copy a rule kept elsewhere, held equal by parity tests; the
  driver's landing and the merge tool write every landing job twice (LANDONE1); tests pin all of it. Retiring the old
  design in waves inside the running product removed about three thousand lines in a day while twenty runs waited on
  checks the size itself makes slow.
- The product is rebuilt unit by unit from each unit's purpose, the window with it, and each cut-over deletes the old
  modules and every test of them (D379). The rebuild does not run through the product's own delivery: the steward builds
  with subagents in worktrees and lands through a small land tool.
- The install is frozen at 0.0.53 (724cf62) and keeps serving the other workspaces; a break there is mended
  on a side branch from its tag that never merges back. It is replaced once, when the new shell and window run.

## The units

Ceilings are production / test lines, enforced by a census; the pilot recalibrates them. They come from four cuts: comments
to the reasons code cannot say, no twin of a rule, no compatibility or stored status, one mechanism per job. A fresh
account design does in about 1,400 lines what 21,000 do today.

| # | Unit | Purpose and contract | Replaces | Today | Ceiling |
|---|---|---|---|---|---|
| 1 | Kernel | The store (atomic files, record locks), the append-only fact log and its folds, held processes, the machine queue (leases), the local pipe, the clock. No domain words. | Driver Store, Bus, Events, Platform, Instance; Modules Platform; Contracts, Ports, Adapters; Driver.Host | ~61k | 8k / 6k |
| 2 | Agents | Run another maker's agent as a process under one of the owner's accounts and say which tier ran: `Start(request)`, a run's facts (said, used, limited, ended). | Driver Agents; the account parts of Settings | ~50k | 7k / 5k |
| 3 | Copies | Bounded working copies under one keeper and every git act: `Take`, `Return`, `IsOn(candidate, line)`; the only caller of git. | Driver Workplace (less landing); GitDoor | ~80k | 9k / 7k |
| 4 | Delivery | One piece of work from taken to on the line: Build, Prove, Land, Return; a fact log per run, one pure judge, requirement rows, checks, the second reading, the one landing engine. | Driver Workflows, Review, Departments; Workplace's landing; the merge tool | ~108k | 12k / 9k |
| 5 | Lines | A line of work across parts: start, go on, move, hand over, what a new part is told; the one look and the course. | Driver Loop, Course, Participants, Context | ~64k | 10k / 8k |
| 6 | Work and authority | Asks, quests, channels, helpers and opinions as one ask with five outcomes; roles and the risk policy; the shared host that exchanges permitted records. | Driver WorkOrders, Roles, Service; Service.Core and Http | ~87k | 12k / 9k |
| 7 | Knowledge | What a repository knows about itself, searchable, proposed by agents, appearing when work lands; the long memory groups are Lyntai's. | Driver Knowledge, Help; Service's knowledge and help; Service.Mcp; Assistant | ~38k | 7k / 5k |
| 8 | Shell and install | The process, windows, the browser, home, publish and swap, one settings store, the plugin manifest and one door. | Desktop.App, Launcher, the small exes; Modules Browser, Update, Windows; Driver Install, Setup, Settings, Plugins | ~54k | 8k / 5k |
| 9 | Window | A views service serving judged rows, and the page that draws them. | Daoris.Web; Modules Bridge and Loop | ~182k | 36k / 12k |
| 10 | Doctrine CLI and devkit | Canon, sync, lock, check, the offline commands; mostly a test prune. | Daoris.Cli, Daoris.Devkit | ~13k | 8k / 8k |
| 11 | Tools | Worktree set-up, land, the check runner, the censuses, publish, the window driver; no product rule. | tools, less the merge tool | ~47k | 4k / 2k |

The total ceiling is about 125 thousand production and 75 thousand test lines.

## Order

| Wave | Units | Ends when |
|---|---|---|
| 0. Loop kit and fence | 11's first slice (worktree set-up, land, the check runner, the size census); this repository's own brief rewritten for the rebuild loop; Daoris's in-flight work wound down | The steward lands through `tools/land.ts`; the merge tool and the old gates are deleted |
| 1. Pilot | 2, with 1's first slice (store, held processes); the window's row contract fixed | A stub and one real provider start, answer and end under the new account record |
| 2. Ground | 3, the rest of 1 (fact log, queue); 10 beside them | A copy is taken, changed, proved on a line and returned |
| 3. Spine | 4, then 5; 6 beside 4 | M1: headless, one ask becomes a quest, a stub agent builds, checks and a reader pass, it lands, the copy returns, the run survives a restart |
| 4. Face | 8; 9's shell, Home, session panel and decision card | M2: the installed app is the new one |
| 5. Rest | 7; 9's remaining places; 11 finished; the history is truncated at the first commit whose tree holds no old code (`git replace --graft`, made permanent by `git filter-repo`), the 21,000-odd commits before it kept as an archive bundle outside the repository (a rewrite of the published history, the owner's yes at the time) | Every unit is cut over and main has one root |

The pilot is Agents: a clear boundary (a start request in, a run of facts out), the account design already drawn, a stub
provider that keeps its tests cheap, every later unit needs it, and it tests the worst case honestly, since provider words
and process quirks are hard-won facts a rebuild can lose. At most three units are open at once, never two sharing a
contract still being drawn. At the pilot's cut-over the whole old product left the repository for a reference area
outside it (`local/reference/`, indexed, never built or checked; D379): new code grows in a new solution, and each unit's
harvest sheet cites the reference.

## The window

The window shows, translates and sends presses; it judges nothing. Its places: Home (waiting on you, moving now, finished
since you left), Asks, Sessions, Company (accounts, roles, a repository's delivery rows, connectors, the install),
Knowledge, Settings. Notifications, the map, quests, overview and projects stop being places, and the ten-node drawing
becomes four steps.

A views service folds the units' facts into rows; each carries its id, kind and version, its words as catalogue keys
with arguments (authored text as written), its judged state with what it waits on, since when and its deadline, the acts
it offers, its evidence (how it is known, as of when, the tier that ran) and its children in served order. One stream
sends a snapshot and then changed rows; a press is a row, a verb and a payload, answered by a new row or a refusal with
its words. The page's types are generated from the .NET records, so no parity test exists, and a census holds that no
page file names a rule. The row contract is fixed in wave 1; each backend unit ships its rows at its cut-over; the page
is built once, in wave 4, against real rows, and `Daoris.Web` is deleted whole in that change.

## The loop during the rebuild

- **A design note per unit** (Opus, at most 400 lines): purpose, the contract's types, the behaviours to prove, the
  ceiling, and a harvest sheet of at most 100 lines of facts read out of the old code, tests and the fix log.
- **Builders** (Sonnet, at most three) work in worktrees on `rw/<unit>-<slice>`, in disjoint folders, from the note.
- **Checks per landing, under five minutes:** the new solution builds; the unit's tests; the size census (a unit over its
  ceiling fails, and the repository total only falls); the private-name scan; catalogue keys in English and Chinese;
  project references as the only layering rule.
- **Review:** one close review (Opus) per slice; one wide review from another family at each cut-over.
- **Land:** `tools/land.ts` rebases, runs the checks and fast-forwards main. A red main stops every builder.
- **Cut-over:** the full set from clean, the deleting change, then the numbers recorded.

The per-file size and time ratchets, test maps and reach, pass replay and the ledger, heavy-run admission, document
budgets, the layers census, structure fixtures, the comment gate and the story suite are dropped: most guarded the old
size.

## Tests for new code

One behaviour test per contract verb and outcome, written first, through the contract only; pure judges are tested by
tables. A test of a private member, of a duration or of a second copy is not written. A unit that owns a process keeps
one smoke test against a stub or a scratch repository, run at its cut-over (at most six); one rehearsal runs the spine
with a stub agent in under two minutes on every landing after M1. Stories become one gallery page of the closed component
set, for the eye. Four censuses remain: lines per unit against its ceiling, twins at zero, outside packages, and the page
naming no rule. Parity, twin and conformance tests go, since one engine and generated types leave nothing to hold equal.

## Measures and stop rules

Each unit records at its cut-over: new production and test lines against its ceiling, old lines deleted, tokens by model,
wall hours, builders, review findings, and defects found after it. The repository total is measured weekly and only
falls. The first estimate, replaced by the pilot's numbers: two to four days a unit, about six weeks to M2, eight to the
end.

Stop and re-plan when a unit passes one and a half times its ceiling or twice its estimated hours or tokens (the boundary
is wrong, and its note is redrawn before more is built); when the pilot lands worse than one new line for four old
(every ceiling is recomputed before wave 2); when a contract changes a third time after a neighbour was built on it (it
is frozen, and a whole-product pass follows); when main stays red four hours; and when M1 is not reached two weeks after
wave 3 opens.

## Risks

| Risk | Held by |
|---|---|
| Weeks with no working product | The spine first, a headless M1 before any page, the frozen install serving meanwhile |
| The second system grows back | Ceilings enforced by the census; a note that cannot fit is redrawn, not granted more |
| Hard-won facts lost (provider words, Windows process and git quirks) | The harvest sheet and the fix log read per unit; the pilot chosen to test exactly this |
| Contracts churn between units | Contract types written by Opus in the kernel's contract project; at most three units open |
| The page drifts back to judging | Generated types, the no-rule census, rows tested on the .NET side |
| Token burn | Sonnet builds from short notes; Opus reads diffs, not trees; whole-product passes only at the pilot, M1, M2 and the end |
| Sign-ins and records vanish at M2 | Said to the owner beforehand; signing in again is theirs |
| Siblings move meanwhile (the window kit, the memory service) | Pinned versions through the rebuild; requests to their owners, never edits |

## Replanning

The plan is redrawn when a stop rule fires and at each whole-product pass (after the pilot, at M1, at M2, at the end): a
model with no stake in the current order drafts it from the product's purpose and the units' measured numbers, the
steward adopts what holds, and the owner sees the result. The former phases and the retirement waves of 2026-11-30 are in
git.

## Growth criteria

A pack needs a repository ready to adopt it. A new adapter needs measurements of its actual door.
Account policy and session limits need usage evidence. A release needs the declared gates and
rehearsals; adoption and publication remain the owner's call. Development is currently unpublished
`0.0.x` (D105); the release workflow (rebuilt with the CI) owns version stamping.

The longer horizon is weighed in [the future-directions review](docs/archive/2026-10-03-future-directions-review.md).
Its proposals require their own decisions before becoming work. Earlier milestones and the former
roadmap are retained in [the historical roadmap](docs/archive/2026-10-10-roadmap.md).
