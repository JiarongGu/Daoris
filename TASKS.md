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
| 9 | Window | contract in 1, built in 4 | The row contract is fixed and in the kernel; the account rows are its first source | `09-rows.md` |
| 3 | Copies | 2 | Cut over 2026-12-01: local git in-process (LibGit2Sharp), the git program for the network, the proof of landing, slots with save, restore, link-safe removal, one keeper per repository, the copy rows (1,140 / 521); Delivery's land acts come in wave 3 | `03-copies.md` |
| 10 | Doctrine CLI and devkit | 2 | Cut over 2026-12-01: eight commands (analyze, init, sync, check, upstream, status, reconcile, doctor), the old product's commands, keys and layouts deleted (5,945 / 2,889, from 15,980 / 9,300); D117's agents layout and D364's family commands retired with them | |
| 4 | Delivery | 3 | M1 landed 2026-12-01: Build, Prove (gates and a reader of another family, in Prove's own clean copy, five outcomes), Land (one at a time per line, proved by content, pushed after the proof), Return; the run rows (1,029 / 718). Open: a release route, a hosted pull request route | `04-delivery.md` |
| 5 | Lines | 3 | M1 landed 2026-12-01: start, submit, reds, words with two receipts, limits and moves, hand-over, crash recovery, the weighted brief (1,228 / 916). Open: carrying a conversation file across accounts, parking an idle line | `05-lines.md` |
| 6 | Work and authority | 3 | M1 landed 2026-12-01: asks, quests, the risk judge that never loosens, questions with five outcomes, casting, vacancy, the final exit, answers bound to who may give them (877 / 632). Open: a runner that starts a role's holder; the shared host (wave 5) | `06-work.md` |
| 8a | Host | 4a | M1.5 reached 2026-12-01: one process over a home (looks, recovery, a lock), the owner's seat and an anonymous pipe, actors minted by the core (D380), the agents' toolchain verbs, machine accounts; a real ask on this repository landed through it | `08-host.md`, `11-actors.md`, `10-real.md` |
| 8 | Shell and install | 4 | Not started | |
| 7 | Knowledge | 5 | Not started | |

## Open beside the units

- **STOPTITLE1** (work, lines): a quest whose line the owner stopped stays `Off` and its title still blocks a new ask with the
  same words ("one title is one quest" holds for open quests only); stopping a line closes its quest with the stop's reason.
  Found at M1.5.
- **PLACEFLAKE1** (lines, tests): `MovesTests.A_part_that_cannot_be_opened_...` timed out once in a landing run (2026-12-01, 40 s): after the
  reopen the facts stopped at `PartEnded(Lost), Waits(place)` with no `MoveFailed`, so the start after the restart was never
  tried (or never returned). Find what the recovered line waits on there before calling it load.
- **READERWORDS1** (delivery): the reader is not told which gates already passed, so a reader that cannot run them in its
  read-only copy answers with no verdict word (Broken, asked again after a minute). Its prompt names the gates and their
  outcomes and says not to run them. Found at M1.5.
- **CANONPRUNE1** (canon): the doctrine's packs and knowledge still carry the old product's content (desktop-app,
  durable-jobs, family pins now a convention nothing checks, rooms read by a program that is gone); each pack and entry is
  kept only if a served repository uses it, and what stays is reworded to the rebuilt product.
