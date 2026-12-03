# Daoris (道衍) — open work

The product is being rebuilt unit by unit (D379). `ROADMAP.md` gives the units, their ceilings, the order and the stop
rules; `docs/rebuild/` holds one design note per slice. This board holds each unit's state; a slice that lands closes with a
line in `docs/task-archive.md`.

The 318 rows open before the rebuild, and the rows parked in `docs/backlog-parked.md`, were retired together at
`f9ceb68f54:TASKS.md` (in the pre-rebuild archive bundle; the history now starts after it): each repaired a module a unit replaces. A fact one of them still holds goes into that unit's harvest
sheet, never back here as a row.

## The units

| # | Unit | Wave | State | Note |
|---|---|---|---|---|
| 11 | Tools | 0 | The kit landed (land, the check set, the census); the old tools, gates and CI are deleted | `00-loop-kit.md` |
| 2 | Agents | 1, the pilot | Cut over 2026-12-01: contract, tables, accounts, the ACP door, the stub, runs, usage, resume and the account rows landed (1,550 production / 1,618 test lines against 7,000 / 5,000); the old Agents tree and its tests are deleted | `02-agents.md` |
| 1 | Kernel | 1 and 2 | Store, held processes, clock, the row types, the fact log and the lease queue landed (742 / 517); what is left comes as units need it | `02-agents.md`, `09-rows.md`, `03-copies.md` |
| 9 | Window | 4b | Slice 1 landed 2026-12-01 on Shenora (D383, D384): the desktop app runs the Host's units in process, Views is its IPC module and the owner's seat, Home draws the waiting, moving and finished rows with the decision card in React atomic layers; a real press in the window answered a question as the owner. Slice 2 landed the same day: Sessions (a line's panel with its run, the checks and the reader), Asks (the composer) and the Studio (accounts with the machine's sign-in, repositories by the folder dialog). Next: Settings, the narrow layout, then M2 with the owner | `13-window.md` |
| 3 | Copies | 2 | Cut over 2026-12-01: local git in-process (LibGit2Sharp), the git program for the network, the proof of landing, slots with save, restore, link-safe removal, one keeper per repository, the copy rows (1,140 / 521); Delivery's land acts come in wave 3 | `03-copies.md` |
| 10 | Doctrine | 2, rebuilt in 4b | Rebuilt 2026-12-01 in C# (D381): `daoris apply` and `daoris check`, a canon of ten rules and eight entries, one declaration `daoris.json` (501 / 281, from 5,930 / 2,889); the TypeScript CLI, the devkit, the packs and every copied entry left for the reference area | `12-doctrine.md` |
| 4 | Delivery | 3 | M1 landed 2026-12-01: Build, Prove (gates and a reader of another family, in Prove's own clean copy, five outcomes), Land (one at a time per line, proved by content, pushed after the proof), Return; the run rows (1,029 / 718). Open: a release route, a hosted pull request route | `04-delivery.md` |
| 5 | Lines | 3 | M1 landed 2026-12-01: start, submit, reds, words with two receipts, limits and moves, hand-over, crash recovery, the weighted brief (1,228 / 916). Open: carrying a conversation file across accounts, parking an idle line | `05-lines.md` |
| 6 | Work and authority | 3 | M1 landed 2026-12-01: asks, quests, the risk judge that never loosens, questions with five outcomes, casting, vacancy, the final exit, answers bound to who may give them (877 / 632). Open: a runner that starts a role's holder; the shared host (wave 5) | `06-work.md` |
| 8a | Host | 4a | M1.5 reached 2026-12-01: one process over a home (looks, recovery, a lock), the owner's seat and an anonymous pipe, actors minted by the core (D380), the agents' toolchain verbs, machine accounts; a real ask on this repository landed through it | `08-host.md`, `11-actors.md`, `10-real.md` |
| 8 | Shell and install | 4 | Not started | |
| 7 | Knowledge | — | Decided 2026-12-01 to need no code (D385): documents in git, the agents' own search, checks already in `daoris check` | |

## Open beside the units

- **HOSTROWSFLAKE1** (host, tests): `A_host_killed_in_the_middle_of_a_run...` once timed out on `daoris-host rows did not end` (60 s)
  under the whole solution's load (2026-12-01) and passed alone in 4 s. Find what the rows client waits on there before calling it load.
- **SHENORAORIGIN1** (Shenora): its WebView2 bridge takes a web message from any document in the view; the desktop pins
  navigation itself (`MainForm.Pin`), and Shenora gets a navigation policy and a source check in its own repository.
- **RUNJOIN1** (views, lines): a line's panel finds its delivery run by the run's title being the line's quest; the line row names
  its run instead, so the join is a link and not a convention.
- **TASKGROUP1** (kernel): no background task is started and forgotten (`_ = Task.Run`, in the ACP door, the Host's pipes, the
  holder runner, a line's pump): a kernel task group gives each one an owner, a cancel, a deadline and a logged fault, and a
  census of the forgotten ones only falls. In passing, where a slice touches that code.
- **JOBOBJECT1** (kernel): the agents' processes sit in a job object of the Host, so a Host that dies takes their trees
  with it instead of leaving them running on an account. In passing.
- **TOOLSCS1** (tools): the land tool, the check runner and the censuses move to C#, so TypeScript only draws the window and
  runs Daoris's own plugins (D388). In passing, after the window's first slice.
- **STOPTITLE1** (work, lines): a quest whose line the owner stopped stays `Off` and its title still blocks a new ask with the
  same words ("one title is one quest" holds for open quests only); stopping a line closes its quest with the stop's reason.
  Found at M1.5.
- **READERWORDS1** (delivery): the reader is not told which gates already passed, so a reader that cannot run them in its
  read-only copy answers with no verdict word (Broken, asked again after a minute). Its prompt names the gates and their
  outcomes and says not to run them. Found at M1.5.
- **CHECKSBUS1** (delivery, work, kernel): the second half of D398 is not built. A check is not yet one bus request of kind `check` bound
  to its tree or change, and Delivery keeps its `Asked`, `Answered`, `Response` and receipts (`answers`, `taken`, `TakeOwedAsync`), the hop
  to the role's holder, and `IAnswerers.AnsweredAsync`/`TakeAsync`. To do per `docs/rebuild/26-checks.md`: `Requested`, the fold over the
  bus's `Request` lookup, the withdrawal of a superseded candidate's open requests, the restart rule, separation where Delivery ends a
  check request (the makers hook moves to `DeliveryOptions`), `IReviews` in place of `IAnswerers`, and Work ending and withdrawing the
  request of a question it asked. Found at the checks slice.
- **CHECKSLINES1** (lines, work): Lines, the panel and intake hear a question by `IWork.AnsweredAsync` and `TakeAnswerAsync` while Delivery
  will hear one by its request: two ways for one job until Lines moves onto the request. The next slice on the asking paths.
- **CHECKSREWRITE1** (doctrine, delivery): `Declaration.Rewritten` in Doctrine and `Setup.Renamed` in Delivery rewrite the old `gates` and
  `delivery.readers` once. Delete both with the old form's last repository (slice 11).
