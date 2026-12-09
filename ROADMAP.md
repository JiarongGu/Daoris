# Daoris (道衍) — roadmap

Daoris runs a development company whose staff are agents (D193): the person owns it and gives it work, Ask Daoris is
its front desk, each repository is a department that owns its work, sessions are its staff, the fabric is how each
department works, message levels keep its rhythm, the CLI and the connector are its network, knowledge is its growing
know-how, and machines are its offices. The concept (written before the rebuild, in the reference area) maps each part to the
mechanism that serves it. The desktop is where the owner sees and steers it (D45).

This file gives the forward sequence. [TASKS.md](TASKS.md) holds open work and dependencies;
[the archive](docs/task-archive.md) holds completion receipts. A design states a contract, not a
promise that every step is built. [The document router](docs/README.md) names the contracts and
their later amendments.

## Where it stands (2026-12-01)

- On 2026-11-30 the product was about 1.64 million lines (789 thousand production, 848 thousand tests), and the size was
  the defect: old design beside new, about 380 production files copying a rule kept elsewhere, two landing engines, and
  tests pinning all of it. It is rebuilt unit by unit from each unit's purpose, the window with it (D379), outside the
  product's own delivery: the steward builds with subagents in worktrees and lands through a small land tool.
- The pilot (Drivers) is cut over at about one new line for thirty old. The whole old product then left the repository for
  a reference area outside it; the repository holds about 31 thousand lines (`node tools/size-census.ts`).
- The history was truncated on 2026-12-01: the root is the first tree that holds no old code, and the 21,000-odd commits,
  branches and tags before it are kept in an archive bundle outside the repository. A commit named in a record from before
  the root (such as `f9ceb68f54`) is read from that bundle.
- The old install (0.0.53, 724cf62) is closed and serves no workspace. The new one starts clean at M2: a fresh home,
  workspaces set up again, accounts signed in again, no old record carried over.
- M1 was reached on 2026-12-01, headless: an ask became a quest, a stub agent built, a gate and a reader of another family
  passed in a clean copy, the run landed proved by content, the copies returned and the quest closed Done; a run crashed in
  the middle of Prove landed once. Six units hold about 6,800 production lines; the repository about 22 thousand. Not yet
  proved: a real agent building, a process that hosts the units, the risk judge on a builder's acts, a runner for role
  holders, any door for the owner. The whole-product pass at M1 replanned what follows (below).
- M1.5 was reached on 2026-12-01, headless and real: an ask typed at the Host's seat on a clone of this repository was built
  by Claude through ACP (`claude-opus-5-5`, the machine's own sign-in), proved in a clean copy by the declared checks and read
  by Codex (`gpt-6.2-sol`), and landed in 5 minutes 37 seconds. The reader's first answer was a real red (a commit message
  without its scope), which the builder fixed in 10 seconds; its second gave no verdict word and its retry passed. The first
  attempt found two defects, both fixed before the second: a proving copy lacked the untracked private-name list the checks
  need (`copies.carry`), and the declaration listed landing as a gate. The commit it landed is on main.

## The units

Ceilings are production / test lines, enforced by a census; the pilot recalibrates them. They come from four cuts: comments
to the reasons code cannot say, no twin of a rule, no compatibility or stored status, one mechanism per job. A fresh
account design does in about 1,400 lines what 21,000 do today.

| # | Unit | Purpose and contract | Replaces | Today | Ceiling |
|---|---|---|---|---|---|
| 1 | Kernel | The microkernel (D414, `docs/rebuild/36-microkernel.md`): principals, messages, addresses, the gate, requests and timers, delivery, an act's start and interruption, the record on SQLite. Mechanism only; the units still to move onto it are outside the solution's build. | Driver Store, Bus, Events, Platform, Instance; Modules Platform; Contracts, Ports, Adapters; Driver.Host | ~61k | 8k / 6k |
| 2 | Drivers | Run another maker's agent as a process under one of the owner's accounts and say which tier ran: `Start(request)`, a run's facts (said, used, limited, ended). | Driver Agents; the account parts of Settings | ~50k | 7k / 5k |
| 3 | Copies | Bounded working copies under one keeper and every git act: `Take`, `Return`, `IsOn(candidate, line)`; the only caller of git. | Driver Workplace (less landing); GitDoor | ~80k | 9k / 7k |
| 4 | Delivery | One piece of work from taken to on the line: Build, Prove, Land, Return; a fact log per run, one pure judge, requirement rows, checks, the second reading, the one landing engine. | Driver Workflows, Review, Departments; Workplace's landing; the merge tool | ~108k | 12k / 9k |
| 5 | Sessions | A session of work across parts: start, go on, move, hand over, what a new part is told; the one look and the course. | Driver Loop, Course, Participants, Context | ~64k | 10k / 8k |
| 6 | Work and authority | Asks, quests, channels, helpers and opinions as one ask with five outcomes; roles and the risk policy; the shared host that exchanges permitted records. | Driver WorkOrders, Roles, Service; Service.Core and Http | ~87k | 12k / 9k |
| 7 | Knowledge | No code of its own (D385): the repository's documents in git, found by the agents' own search through the brief and area documents, kept true by the same-commit rule and the review; `daoris check` and the decisions index hold the mechanical part. | Driver Knowledge, Help; Service's knowledge and help; Service.Mcp; Assistant | ~38k | 0 |
| 8 | Shell and install | The process, windows, the browser, home, publish and swap, one settings store, the plugin manifest and one door. | Desktop.App, Launcher, the small exes; Modules Browser, Update, Windows; Driver Install, Setup, Settings, Plugins | ~54k | 8k / 5k |
| 9 | Window | A views service serving judged rows, and the page that draws them. | Daoris.Web; Modules Bridge and Loop | ~182k | 36k / 12k |
| 10 | Doctrine | The canon (rules and entries), `daoris apply` and `daoris check` in C# (D381). | Daoris.Cli, Daoris.Devkit | ~13k | 1.5k / 0.8k |
| 11 | Tools | Worktree set-up, land, the check runner, the censuses, publish, the window driver; no product rule. | tools, less the merge tool | ~47k | 4k / 2k |
| 12 | Access | The one policy (D394): rules of a role, an act, a place, paths and an effect (allow, ask a resolver, deny; D396); one strictest-wins evaluation; root's direct writes; `policy.json` and its ledger. The decision point the other units ask; it knows no question, row or words. | Work's risk record and ask rules | 298 | 298 / 252 |
| 13 | Map (D407) | Repository dependencies from the main line's manifests, declarations, projects, compose files and API specs. The Map matches surfaces, tracks evidence and coverage, and records the corrections of whoever holds `configure`, each with its actor. Its queries serve the repository page and `read_dependencies` (design 40, `docs/rebuild/33-map.md`). | none (new) | slice 1b | `tools/units.json` |
| 14 | Hal (D413) | The system layer: processes and their job objects, program resolution, the machine's reading (then the files of the record, the pipe and DPAPI). Only the Host references it (`docs/rebuild/35-core-and-hal.md`). | the kernel's platform code | slice 1a | `tools/units.json` |

**Recomputed at M1.** The first ceilings were drawn from old sizes at about one line for seven; the units came out at one
for thirty to one for a hundred, so a ceiling eight times the measure could never trip the stop rule. A finished unit now
gets about twice its measure; a unit with open slices its measure plus those slices at the observed rate (300 to 600
production lines a slice), times one and a half; test ceilings sit at 0.7 of production (Drivers 0.8, since the stub counts
there). The ratio is a signal, not a cut: a unit past it gets its tests read for any that repeat a table's row, test wording
or a private member, and keeps every test that holds a distinct behaviour.
Three units split: the headless **Host** (composition, the bus, the pipe, the owner's commands) comes out of Shell and
comes first; **Views** (.NET) and **Page** (TypeScript) are counted apart; the shared host leaves Work as **Exchange**, a
network process with its own trust rule.

| Unit | At M1 | Ceiling |
|---|---|---|
| Kernel | 751 | 2,123 / 1,400 (the one row feed, `09-rows.md`; the one bounded process run, `05-lines.md`; the builder role's one name and its modes, `06-work.md`) |
| Drivers | 1,640 | 3,500 / 2,810 (a served tool's typed fields, `02-agents.md`) |
| Copies | 1,241 | 2,500 / 1,750 |
| Delivery | 1,029 | 3,000 / 2,100 |
| Sessions | 1,228 | 3,000 / 2,319 (Daoris's own tools; the second M2 run's flow, `05-lines.md`) |
| Work | 877 | 2,387 / 1,768 (the policy leaves for Access, D394; the second M2 run's flow, `06-work.md`) |
| Access (D394, D396) | 326 | 326 / 351 |
| Plugins (D387) | 0 | 1,200 / 850 |
| Exchange | 0 | 2,500 / 1,750 |
| Knowledge | 0 | none (D385) |
| Host | 0 | 1,500 / 1,000 |
| Desktop (a Shenora app) | 85 | 1,500 / 1,000 (D383) |
| Views | 0 | 2,000 / 1,400 |
| Page | 0 | 8,000 / 3,000 (D382) |
| Doctrine (rebuilt in C#, D381) | 5,945 | 1,500 / 800 |
| Tools | 221 | 1,500 / 809 (the one-feed rule's test, `07-boundaries.md`) |

The total ceiling is about 36,500 production and 23,800 test lines since D381 and D382 cut the doctrine, the window and the page;
Desktop and Page are recomputed after their first slice. The order of what is left follows the old sizes: the window (about
182,000 lines before) and the doctrine first, then Shell and Exchange; Knowledge needs no code (D385); the bus, plugins and agents' talk follow D387 (`docs/rebuild/15-bus.md`). C# drives; TypeScript draws the window and writes Daoris's own plugins, each a process beside the Host (D388).
Two boundaries are corrected before the next slices build on them: Work stands on the kernel alone (the ports it
implements move into the kernel, as `Outcome` did), and asking an agent a question is one mechanism (a read-mode run with
a deadline and a verdict from its last message) that Delivery's reader and the role-holder runner both call.

## Order

| Wave | Units | Ends when |
|---|---|---|
| 0. Loop kit and fence | 11's first slice (worktree set-up, land, the check runner, the size census); this repository's own brief rewritten for the rebuild loop; Daoris's in-flight work wound down | The steward lands through `tools/land.ts`; the merge tool and the old gates are deleted |
| 1. Pilot | 2, with 1's first slice (store, held processes); the window's row contract fixed | A stub and one real provider start, answer and end under the new account record |
| 2. Ground | 3, the rest of 1 (fact log, queue); 10 beside them | A copy is taken, changed, proved on a line and returned |
| 3. Spine | 4, then 5; 6 beside 4 | M1: headless, one ask becomes a quest, a stub agent builds, checks and a reader pass, it lands, the copy returns, the run survives a restart |
| 4a. Real, headless | Host slice 1 (one process composing the units, the look timer, recovery at start, a store lock); the owner's commands on the CLI door as presses over the pipe (set up a repository, add and sign in an account, ask, answer, list rows); Drivers: a real build on a scratch repository and the recorded shapes, model and effort from casting; Sessions: a builder's permission asks through Work's judge, a connector so a builder can ask; Work: the role-holder runner over the one read-run mechanism; then a hardening slice sized by what the first real runs break | M1.5: a real ask on this repository lands through the product, headless; the owner sees it run before any page is drawn |
| 4b. Face | Views; Desktop slice 1 (the Shenora app, home, publish and swap); the page: Home with the decision card, the session panel, Company's accounts with sign-in, the ask composer for one repository; setting a repository up; the brief and area documents rewritten for the new tree | M2: on a real repository the owner signs an account in, asks in their own words, a real agent builds, the reader's seat reads, the checks run, it lands, and the owner saw and answered everything through the window |
| 5. Rest | Knowledge; the remaining places; Delivery's pull request and release routes; Sessions' conversation carry (a session's parking is built, the kernel route's slice 9, D404); Exchange; CANONPRUNE1; tools finished | Every unit is cut over |

### Later: Daoris as the container (the owner, 2026-12-02)

Daoris is a container layer around the agents, loose or tight by the owner's configuration, never stricter by default
than an agent's own harness. Its pieces, after the waves above, in this order:

- **One ruler for commands** (D391, built): an agent's permission ask is lowered to argv and answered by rules the
  owner's answers grow (allow, or a role reviews it), the strictest part deciding, anything not understood going to the
  owner.
- **Daoris's own tools**: the windows a role gets when it is limited to what Daoris provides (its served tools, plugins'
  tools); what is missing is added as a plugin. A secret or a host lives behind a plugin's wall and is never handed to
  an agent.
- **The assistant**: an owner-like actor with its own permissions, configured by the owner; among its jobs, tidying the
  rules the answers grow.
- **Tight mode, opt-in per role**: the agent runs in a container (Docker): a small image holding only the agent; the
  session's copy (a Copies slot) and Linux toolchain and cache volumes mounted; Daoris's windows reached over one socket;
  no network unless the owner opens it; a launch that cannot start its container is refused, never run loose. The ruler
  still holds inside it: neither layer excuses the other.

The pilot is Drivers (first built as Agents): a clear boundary (a start request in, a run of facts out), the account design already drawn, a stub
provider that keeps its tests cheap, every later unit needs it, and it tests the worst case honestly, since provider words
and process quirks are hard-won facts a rebuild can lose. At most three units are open at once, never two sharing a
contract still being drawn. At the pilot's cut-over the whole old product left the repository for a reference area
outside it (`local/reference/`, indexed, never built or checked; D379): new code grows in a new solution, and each unit's
harvest sheet cites the reference.

## The window

The window shows, translates and sends presses; it judges nothing. Its places: Home (what waits on you, the machine and the composer)
and Settings (General, Accounts, Roles, Permissions with its History, Repositories, Plugins); the sessions stand in the
side list and each opens its own page. Notifications, the map, quests, overview and projects stop being places, and the ten-node drawing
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
- **Builders** (Sonnet, at most three, one a unit) work in worktrees on `rw/<unit>-<slice>`, in disjoint folders, from
  the note. Tests come first by shape: a slice's first commit holds its tests alone, the hand-back quotes their failing
  run, and the land tool refuses a slice whose first commit touches production.
- **Checks per landing, under five minutes:** the new solution builds; every unit's tests but those of the units
  `tools/units.json` lists under `onChange` (the frozen programs and the whole-stack suites), which run when the branch
  changes the unit, and all of them with `--all` at the route's phase ends; the size census (a unit over its
  ceiling fails, and the repository total only falls); the private-name scan; catalogue keys in English and Chinese;
  project references as the only layering rule.
- **Review:** two reviews on every slice, each found blockers through M1: the steward's close reading, and a second
  reader by lens (what loosens, what lands unproved, what a crash leaves; and the tests against the note's behaviours);
  a reader of another family at each cut-over.
- **Flakes:** a test that fails once and passes on a rerun is quarantined that day with a row of its own; a census counts
  sleeps and real timers in tests and only falls; tests that start processes run one at a time.
- **Cost:** each slice records its builder, fix and review tokens by model beside its line counts.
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
| Weeks with no working product | The spine first, a headless M1 before any page; nothing depends on the old install, which is closed |
| The second system grows back | Ceilings enforced by the census; a note that cannot fit is redrawn, not granted more |
| Hard-won facts lost (provider words, Windows process and git quirks) | The harvest sheet and the fix log read per unit; the pilot chosen to test exactly this |
| Contracts churn between units | Contract types written by Opus in the kernel's contract project; at most three units open |
| The page drifts back to judging | Generated types, the no-rule census, rows tested on the .NET side |
| Token burn | Sonnet builds from short notes; Opus reads diffs, not trees; whole-product passes only at the pilot, M1, M2 and the end |
| Sign-ins and records vanish at M2 | Said to the owner beforehand; signing in again is theirs |
| Siblings move meanwhile (the window kit, the memory service) | Pinned versions through the rebuild; requests to their owners, never edits |
| The first real runs break what the stub hides (permission storms, long turns, a limit mid-turn, an agent that commits nothing) | A hardening slice after M1.5, sized by what it finds |
| Setting a repository up (its declaration, gates, casting, risk record) has no design yet, and is the owner's first act at M2 | Designed in wave 4b, before the page that does it |
| After M2 the home's shape is a contract the "no compatibility" rule (D323) meets | The steward proposes when D323 ends, before M2 |
| A running host updated with a line in the middle of a turn | Restart recovery is proved for a crash; a swap gets its own test at Shell's first slice |
| What proves a press is the owner's | No actor acts as another (D380): every actor (the owner, an agent's session, the product's own job) is minted by the core and known by the channel the core opened to it, and no press, tool call, argument or word selects who acted. The owner sits at one seat, the console that runs the Host (the window at M2); any other caller of the command line is anonymous and reads rows. Nothing rests on the operating system's accounts or settings, no key, signature or per-user pipe limit: an agent runs under the owner's own account and would pass any of them, and another account on the same machine is accepted as unlikely (the owner, 2026-12-01) |
| Heavy runs bounded by a fixed lease count again | Admitted from the machine's measured headroom by the scheduler (D403) |
| Design moves fast with one steward, unseen by the owner | The owner sees M1.5 run before the page is built |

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

The longer horizon was weighed before the rebuild in the future-directions review (reference area, `docs/archive/`).
Its proposals require their own decisions before becoming work. Earlier milestones and the former
roadmap are retained in the historical roadmap (reference area, `docs/archive/2026-10-10-roadmap.md`).
