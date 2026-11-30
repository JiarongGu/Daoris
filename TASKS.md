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
| 10 | Doctrine CLI and devkit | 2 | Not started (mostly a test prune) | |
| 4 | Delivery | 3 | Not started; its design is the four-step pass of 2026-11-30 | |
| 5 | Lines | 3 | Not started | |
| 6 | Work and authority | 3 | Not started | |
| 8 | Shell and install | 4 | Not started | |
| 7 | Knowledge | 5 | Not started | |

## Open beside the units

- **KITCENSUS1** (tools): the census walks the filesystem, so a checkout's untracked files count; it counts tracked files
  only (`git ls-files`), which also makes it fast in a cold worktree.
