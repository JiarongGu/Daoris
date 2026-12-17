# Daoris (道衍) — roadmap

Daoris runs a development company whose staff are agents (D1): the person owns it and gives it work, Ask Daoris is
its front desk, each repository is a department that owns its work, sessions are its staff, the fabric is how each
department works, message levels keep its rhythm, the CLI and the connector are its network, knowledge is its growing
know-how, and machines are its offices. The concept (written before the rebuild, in the reference area) maps each part to the
mechanism that serves it. The desktop is where the owner sees and steers it.

This file gives the forward sequence: the one order of the work. [TASKS.md](TASKS.md) holds open work and dependencies;
[the archive](docs/task-archive.md) holds completion receipts. A design states a contract, not a
promise that every step is built. [The document router](docs/README.md) names the contracts and
their later amendments.

## Where it stands (2026-12-17)

- On 2026-11-30 the product was about 1.64 million lines, and the size was the defect. It was rebuilt from each unit's
  purpose (D4): the whole old product left the repository for a reference area outside it (`local/reference/`,
  indexed, never built or checked), and the history was truncated on 2026-12-01 (the commits before the root are kept in
  an archive bundle outside the repository; a commit named in an older record, such as `f9ceb68f54`, is read from it).
- M1 (2026-12-01, headless): an ask became a quest, a stub agent built, the checks and a reader of another family passed,
  the run landed and survived a crash. M1.5 (the same day): a real ask on this repository, built by Claude, read by
  Codex, landed through the product in under six minutes.
- The microkernel (layer 0, D20, `docs/rebuild/36-microkernel.md`) and the platform (layer 1) are built.
  Layer 2 has the Hal service, configuration, [admission](docs/rebuild/50-admission.md) and the
  [record reader](docs/rebuild/49-layer-5.md#reading-the-record). Configuration reads
  [outside rules](docs/rebuild/49-layer-5.md#plugins-and-map) for plugins (D27).
  The agent runtime and driver interface (layer 3) are built, and layer 4
  has begun with Claude Code and Codex. Layer 5 is built through [Map](docs/rebuild/49-layer-5.md#map).
  Until the surface layer is built, the desktop is not built from main and the
  owner runs the last old build.

## The layers, inside out (D21)

The work goes layer by layer, from the inside out, one layer at a time, with one exception: a thin surface on layers 0-4
comes after the Codex driver and before layer 5 (D32). What each layer does is in
`docs/rebuild/36-microkernel.md`. A layer is built only on the layers inside it; the units still in the tree are
rewritten into the layer they belong to when that layer is built, and a unit that spans two layers is split by them.

| Layer | Takes in from the tree | State |
|---|---|---|
| 0. The kernel | Kernel | Landed 2026-12-09 (D20). Its bus was rebuilt as consumers and groups on 2026-12-12 (design 61, D26, `docs/rebuild/40-bus.md`). Work to make the bus handle each message once per group began 2026-12-15 (design 64, D29, `docs/rebuild/43-once.md`) |
| 1. The platform (Hal): an abstraction and one implementation per system | Hal; the platform code and case-insensitive path comparison the old kernel held (reference area) | Built, its layer's end done 2026-12-11 (D22, D23, `docs/rebuild/37-platform.md`): files, folders, starting, stopping and ending a program (executables and batch files), groups, load, caps and watching |
| 2. System services: the Hal service, configuration, outside rules, record readers, admission | Access's policy; Work's roles and casting; search, command patterns and path globs (reference area) | The Hal service holds the platform (D24, `docs/rebuild/38-hal-service.md`, built 2026-12-11 to 2026-12-12). Configuration supplies identities and settings by scope (D25, `docs/rebuild/39-configuration.md`, built 2026-12-12 to 2026-12-13). Admission measures room for sessions and programs (D16, D36, `docs/rebuild/50-admission.md`). Layer 5 slice 11 brought the first [record reader](docs/rebuild/49-layer-5.md#reading-the-record) for task history. Layer 5 slice 12 brought scoped outside rules (D27). |
| 3. The agent runtime and the driver interface | Sessions; Work's sessions | Built 2026-12-13 to 2026-12-15 (D27, `docs/rebuild/41-runtime.md`). Slice 10 added account usage and the choice to move, wait or stop at provider limits (design 65, D30, `docs/rebuild/44-limits.md`). Reviewers from two model families found that shared account updates could be applied out of order, helpers could recover on the wrong account and shutdown could abandon pending requests (`f8a3fc0`). The fixes and cleanup landed, and every suite passed with `--all`. At close on 2026-12-15 the line ceilings were set at the measured counts (production / tests) of 3,479 / 4,986 for the runtime (ratio ceiling 1.44) and 1,110 / 1,349 for the Claude driver (ratio ceiling 1.22). Removing Sessions (3,244 / 3,430) and Access (511 / 984) took out 8,169 lines |
| 4. Drivers, one per provider | Drivers | Begun 2026-12-14 in layer 3's slice 6. Claude Code slices 6a–6d and 6f have landed (D28, `docs/rebuild/42-claude-driver.md`). Slices 6e and 6g and a person's desktop check await an account with quota. Codex passes the shared contract and resumes through Hal in memory. A session moves from Claude to Codex and back across a restart at a limit. The thin window passed [first use](docs/rebuild/48-first-use.md) through the scripted host and the signed-in desktop with Codex CLI 0.177.4 (D32). Codex's mid-turn steering and its capture landed 2026-12-16: a person-started recording with CLI 0.177.4 is replayed through the driver in the capture tests. It proved resume, replay, turn order, steering and the patch holds. A command allowed through an escalation and the Windows sandbox stay unproven, so Codex writes stay seen and Codex runs full harnesses only (D31, `docs/rebuild/45-codex-driver.md`) |
| 5. Programs, plugins and the work flow | Copies, Delivery, Map, Plugins, Work's flow | Built 2026-12-17 through all 13 [slices](docs/rebuild/49-layer-5.md) (D34, D35). The service charter, typed doors, attributed instructions, account selection and measured admission support one writer per checkout. Copies provides task and proof worktrees, saves on return, a disk budget, merge rules and content proof. Work staffs tasks and read-only reviews, splits tasks, wakes waiters and steers subtrees. Delivery proves requirements, returns findings for a fix and runs an enabled landing command exclusively per destination. Automatic landing stays off here. A retrospective proposes a documents change through the same flow. Plugins serves typed tools through the gate with program admission and scoped outside rules. Map reads committed dependency evidence and selects affected repositories for Work and Delivery. Home shows the board, history, proofs, tool permissions and the [dependency list](docs/rebuild/33-map.md#dependencies-in-the-window) with coverage and corrections. |
| 6. The surface: the host, the window, the console | Host, Views, Page, Desktop | [Ten slices](docs/rebuild/51-surface.md#5-slices) complete the thin window (D32, D37). Slices 1 through 9 built. [Operate headlessly with commands or JSON lines](docs/rebuild/51-surface.md#3-console). [Run commands and inspect load, programs, copy storage, costs and limits](docs/rebuild/51-surface.md#commands-machine-and-usage-slice-8). [Inspect files, changes, plans, artifacts and previews](docs/rebuild/51-surface.md#session-inspection-slice-7). [Inspect checks, fixes, landing proof and retrospectives](docs/rebuild/51-surface.md#delivery-evidence-slice-6). [Open and staff tasks, split work, follow waits and steer a subtree](docs/rebuild/51-surface.md#task-controls-slice-5). [Edit permissions, explain a request and trace an approval through revocation](docs/rebuild/51-surface.md#permissions-and-history-slice-4). [Sign in to either provider and cast roles](docs/rebuild/51-surface.md#accounts-and-roles-slice-3). Navigate, group, pin and find sessions, restore the last place on restart and [read and edit scoped settings](docs/rebuild/51-surface.md#scoped-settings-slice-2). A person starts the real repository run at the layer's end. |

An actor is whoever acts through Daoris. The window or the [explicit console](docs/decisions/D8.md)
judges each press once at entry as root, with every act. An agent acts through its driver as a consumer
configuration opens (layer 2), with attributes, and may do what the rules compiled from the settings allow
(`docs/rebuild/39-configuration.md`). An agent a person lets operate the machine itself holds what root gave it: root
granting another root. The kernel and Hal have no actors: a consumer there is an id and its attributes.

The doctrine command (`daoris`, D6) and the tools sit beside the layers. Repository knowledge lives in its reviewed documents (D9).

The surface layer ends when, on a real repository, a person at the window signs an account in, asks in their own words,
a real agent builds, the checks and a reader of another family pass, it lands, and that person saw and answered
everything through the window. The new install then starts clean: a fresh home, workspaces set up again, accounts
signed in again (D4).

## How a layer is built

- **The purpose brief:** what a person using Daoris must be able to do and see at this layer, and its constraints; no
  code and no old mechanism in it (the `fresh-design-pass` entry).
- **Two designs** from the brief alone, by makers of different families.
- **The comparison:** the designs beside the code of the units the layer takes in, the prior art (Orca's code first,
  the operating systems, the platform's own libraries) and the decisions; what is kept, changed and deleted, and the
  questions only the owner can answer, answered before code.
- **The rewrite in place,** one project at a time, tests first; a project joins `Daoris.Rebuild.slnx` once it stands on
  the layers inside it, and the old code it replaces leaves in the same change.
- **Each slice:** `node tools/rebuild-checks.ts`, two reviews (close, and wide from another family), then
  `tools/land.ts`. A red main line comes first.
- **The layer's end:** `node tools/rebuild-checks.ts --all` (every suite, the slow ones too) and a whole review of the
  layer (its folders, logic, tests, and that it references nothing outward) before the next layer starts.

Each unit's production and test ceilings and its test ratio are in `tools/units.json`; `AGENTS.md` says how they move.

## Tests for new code

Write tests first. Cover each verb and outcome through its contract and use tables for pure judges. Avoid testing
private members, durations or a second copy of the same behaviour.

**Unit tests** form the bulk of each suite and use stand-ins for programs, files, browsers and clocks.
**Integration tests** cover real dependencies such as Windows, Git, .NET or a headless browser, and the
[checks](docs/rebuild/00-loop-kit.md#toolsrebuild-checksts) select both tiers by changed inputs and dependencies.
The Windows job test verifies the CPU caps Daoris sets. The operating system enforces them under load.
**End-to-end tests** start the desktop and exercise its main window in `.E2E.Tests` projects, only with `--e2e`
or with `--all` at a layer's end.

## Measures and stop rules

Each layer records at its end its production and test lines against its ceilings, the old lines deleted, review
findings, and defects found after it. The ceilings and the test ratio stop nothing: every three landed slices and at a
layer's end, a look-back reads what passed them and whether the note still holds. Stop and redraw a layer's note when a
contract changes a third time after a layer outside was built on it, or when main stays red four hours.

## Risks

| Risk | Held by |
|---|---|
| New designs bend to old mechanisms | Designs from a purpose brief alone; the old code comes in at the comparison only |
| Hard-won facts lost (provider words, Windows process and git quirks) | The comparison reads the old code, its tests and the fix log for each layer; the reference area |
| The second system grows back | Ceilings and the test ratio as signals, read by the look-back every three slices and at each layer's end; what grew without a job is cut, or its note redrawn |
| No product the owner can run while the layers are rebuilt | The owner keeps the last old build. Each layer has tests that run without a desktop window. |
| Siblings move meanwhile (the window kit, the memory service) | Fixed in their own repositories by their own rules; pinned versions here |
| Heavy runs bounded by a fixed count again | Admission from the machine's measured load (layer 2) |

## Later: Daoris as the container (the owner, 2026-12-02)

Daoris is a container layer around the agents, loose or tight by configuration, never stricter by default
than an agent's own harness. Its pieces, on the layers above:

- **One ruler for commands** (D11): an agent's permission ask is lowered to argv and answered by rules the
  answers grow (allow, or a role reviews it), the strictest part deciding, anything not understood asked.
  Its grammar left the kernel and waits in the reference area for layer 2.
- **Daoris's own tools**: the windows a role gets when it is limited to what Daoris provides (its served tools, plugins'
  tools); what is missing is added as a plugin.
- **The assistant**: a role with its own settings; among its jobs, tidying the
  rules the answers grow.
- **Tight mode, opt-in per role**: the agent runs in a container (Docker): a small image holding only the agent; the
  session's working copy and Linux toolchain and cache volumes mounted; Daoris's windows reached over one socket; no
  network unless the settings open it; a launch that cannot start its container is refused, never run loose. The ruler
  still holds inside it: neither layer excuses the other.
- **The shared host** (Exchange): a network process with its own trust rule that exchanges permitted records.

## The window

The window shows, translates and sends presses; it judges nothing. Its places: Home (what waits on you, the machine and the composer)
and Settings (General, Accounts, Roles, Permissions with its History, Repositories, Plugins); the sessions stand in the
side list and each opens its own page.

A views service folds the layers' facts into rows; each carries its id, kind and version, its words as catalogue keys
with arguments (authored text as written), its judged state with what it waits on, since when and its deadline, the acts
it offers, its evidence (how it is known, as of when, the tier that ran) and its children in served order. One stream
sends a snapshot and then changed rows; a press is a row, a verb and a payload, answered by a new row or a refusal with
its words. The page's types are generated from the .NET records, so no parity test exists, and a census holds that no
page file names a rule. The [thin window](docs/rebuild/46-thin-window.md) runs on layers 0-4 before layer 5
(D32). [Layer 6](docs/rebuild/51-surface.md) completes the surface and shares the window's presses with the console.

## Replanning

The plan is redrawn when a stop rule fires and at each layer's end: a model with no stake in the current order drafts it
from the product's purpose and the measured numbers, the steward adopts what holds, and the owner sees the result. The
former phases, the retirement waves of 2026-11-30 and the unit waves of D4 are in git.

## Growth criteria

A pack needs a repository ready to adopt it. A new adapter needs measurements of its actual door.
Account policy and session limits need usage evidence. A release needs the declared gates and
rehearsals; adoption and publication remain the owner's call. Development is currently unpublished
`0.0.x`; the release workflow (rebuilt with the CI) owns version stamping.

The longer horizon was weighed before the rebuild in the future-directions review (reference area, `docs/archive/`).
Its proposals require their own decisions before becoming work. Earlier milestones and the former
roadmap are retained in the historical roadmap (reference area, `docs/archive/2026-10-10-roadmap.md`).
