# 54. The layers, inside out (D21)

The record of what the rebuild built, layer by layer, moved here from `ROADMAP.md` on 2026-12-19 so that the roadmap
holds the order and this note the record. The order of the work is [ROADMAP's](../../ROADMAP.md#the-order-by-goal).

## Before the layers

- On 2026-11-30 the product was about 1.64 million lines, and the size was the defect. It was rebuilt from each unit's
  purpose (D4): the whole old product left the repository for a reference area outside it (indexed,
  never built or checked), and the history was truncated on 2026-12-01 (the commits before the root are kept in an
  archive bundle outside the repository; a commit named in an older record, such as `f9ceb68f54`, is read from it).
- M1 (2026-12-01, headless): an ask became a quest, a stub agent built, the checks and a reader of another family passed,
  the run landed and survived a crash. M1.5 (the same day): a real ask on this repository, built by Claude, read by
  Codex, landed through the product in under six minutes.

## What is built

The layers were built from the inside out, one at a time (D21), with a thin surface on layers 0-4 after the Codex driver
and before layer 5 (D32). What each layer does is in [note 36](36-microkernel.md#the-layers-and-what-each-does). A layer references only the
layers inside it, and that rule stands. As an order the layers are spent: the platform they waited on is built, and the
work goes by [ROADMAP's order by goal](../../ROADMAP.md#the-order-by-goal). The [driver harvest](02-agents-harvest.md#remaining-evidence-from-the-last-version)
records the remaining evidence for S6, S8 and S11. The last unbuilt unit has left the tree.

| Layer | Took in from the tree | State |
|---|---|---|
| 0. The kernel | Kernel | Landed 2026-12-09 (D20). Its bus was rebuilt as consumers and groups on 2026-12-12 (design 61, D26, `docs/rebuild/40-bus.md`) and handles each message once per group from 2026-12-15 (design 64, D29, `docs/rebuild/43-once.md`). Untouched since 2026-12-17, and frozen |
| 1. The platform (Hal): an abstraction and one implementation per system | Hal; the platform code and case-insensitive path comparison the old kernel held (reference area) | Built, its layer's end done 2026-12-11 (D22, D23, `docs/rebuild/37-platform.md`): files, folders, starting, stopping and ending a program (executables and batch files), groups, load, caps and watching. Frozen |
| 2. System services: the Hal service, configuration, outside rules, record readers, admission | Work's roles and casting; Access's policy, before Access was removed on 2026-12-15; search and path globs (reference area). The command grammar (D11) still waits in the reference area for S10 | The Hal service holds the platform (D24, `docs/rebuild/38-hal-service.md`, built 2026-12-11 to 2026-12-12), and is frozen. Configuration supplies identities and settings by scope (D25, `docs/rebuild/39-configuration.md`, built 2026-12-12 to 2026-12-13). Admission measures room for sessions and programs (D16, D36, `docs/rebuild/50-admission.md`). Layer 5 slice 11 brought the first [record reader](49-layer-5.md#reading-the-record) for task history. Layer 5 slice 12 brought scoped [outside rules](49-layer-5.md#plugins-and-map) for plug-ins (D27). |
| 3. The agent runtime and the driver interface | Sessions; Work's sessions | Built 2026-12-13 to 2026-12-15 (D27, `docs/rebuild/41-runtime.md`). Slice 10 added account usage and the choice to move, wait or stop at provider limits (design 65, D30, `docs/rebuild/44-limits.md`). Reviewers from two model families found that shared account updates could be applied out of order, helpers could recover on the wrong account and shutdown could abandon pending requests (`f8a3fc0`). The fixes and cleanup landed, and every suite passed with `--all`. At close on 2026-12-15 the line ceilings were set at the measured counts (production / tests) of 3,479 / 4,986 for the runtime (ratio ceiling 1.44) and 1,110 / 1,349 for the Claude driver (ratio ceiling 1.22). Removing Sessions (3,244 / 3,430) and Access (511 / 984) took out 8,169 lines. A run's life and settlement are frozen |
| 4. Drivers, one per provider | Each adapter was written anew. The previous code is archived at `2d6452c` | Begun 2026-12-14 in layer 3's slice 6. Claude Code slices 6a–6d and 6f have landed (D28, `docs/rebuild/42-claude-driver.md`). Slices 6e and 6g and a person's desktop check await an account with quota. Codex passes the shared contract and resumes through Hal in memory. A session moves from Claude to Codex and back across a restart at a limit. The thin window passed [first use](48-first-use.md) through the scripted host and the signed-in desktop with Codex CLI 0.177.4 (D32). Codex's mid-turn steering and its capture landed 2026-12-16: a person-started recording with CLI 0.177.4 is replayed through the driver in the capture tests. It proved resume, replay, turn order, steering and the patch holds. A command allowed through an escalation and the Windows sandbox stay unproven, so Codex writes stay seen and Codex runs full harnesses only (D31, `docs/rebuild/45-codex-driver.md`). Claude Code carried both real changes of [note 52](52-real-run.md) |
| 5. Programs, plugins and the work flow | Copies, Delivery, Map, Plugins, Work's flow | Built 2026-12-17 through all 13 [slices](49-layer-5.md) (D34, D35). The service charter, typed doors, attributed instructions, account selection and measured admission support one writer per checkout. Copies provides task and proof worktrees, saves on return, a disk budget, merge rules and content proof. Work staffs tasks and read-only reviews, splits tasks, wakes waiters and steers subtrees. Delivery proves requirements, returns findings for a fix and runs an enabled landing command exclusively per destination. Automatic landing stays off here. A retrospective proposes a documents change through the same flow. Plugins serves typed tools through the gate with program admission and scoped outside rules. Map reads committed dependency evidence and selects affected repositories for Work and Delivery. Home shows the board, history, proofs, tool permissions and the [dependency list](33-map.md#dependencies-in-the-window) with coverage and corrections. |
| 6. The surface: the host, the window, the console | [Driver wiring](72-drivers.md), Host, Views, Page, Desktop | [Ten slices](51-surface.md#5-slices) complete the thin window (D32, D37). Slices 1 through 9 built. [Operate headlessly with commands or JSON lines](51-surface.md#3-console). [Run commands and inspect load, programs, copy storage, costs and limits](51-surface.md#commands-machine-and-usage-slice-8). [Inspect files, changes, plans, artifacts and previews](51-surface.md#session-inspection-slice-7). [Inspect checks, fixes, landing proof and retrospectives](51-surface.md#delivery-evidence-slice-6). [Open and staff tasks, split work, follow waits and steer a subtree](51-surface.md#task-controls-slice-5). [Edit permissions, explain a request and trace an approval through revocation](51-surface.md#permissions-and-history-slice-4). [Sign in to either provider and cast roles](51-surface.md#accounts-and-roles-slice-3). Navigate, group, pin and find sessions, restore the last place on restart and [read and edit scoped settings](51-surface.md#scoped-settings-slice-2). Settings' Repositories and Plugins pages are not built. Slice 10, the real run, is S1: two changes ran through the console on Claude alone, and the run at the window with another maker's reader is on the dated list. The window's controls and the console are frozen. |

An actor is whoever acts through Daoris. The window or the [explicit console](../decisions/D8.md)
judges each press once at entry as root, with every act. Each press is recorded with the seat it came through, set
by the channel and claimable by no command ([D40](../decisions/D40.md)). An agent acts through its driver as a consumer
configuration opens (layer 2), with attributes, and may do what the rules compiled from the settings allow
(`docs/rebuild/39-configuration.md`). An agent a person lets operate the machine itself holds what root gave it: root
granting another root. The kernel and Hal have no actors: a consumer there is an id and its attributes.

The doctrine command (`daoris`, D6) and the tools sit beside the layers. Repository knowledge lives in its reviewed
documents (D9). How new code is tested is in [the loop kit's note](00-loop-kit.md#tests-for-new-code); what
the window is and what it shows is in [note 51](51-surface.md#6-what-the-window-is).
