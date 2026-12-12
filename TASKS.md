# Daoris (道衍) — open work

The product is being rebuilt layer by layer from the microkernel out (D4, D20, D21). `ROADMAP.md` gives the one order
of the work and how a layer is built; `docs/rebuild/` holds one design note per slice. This board holds each unit's state;
a slice that lands closes with a line in `docs/task-archive.md`.

The 318 rows open before the rebuild, and the rows parked in `docs/backlog-parked.md`, were retired together at
`f9ceb68f54:TASKS.md` (in the pre-rebuild archive bundle; the history now starts after it): each repaired a module a unit replaces. A fact one of them still holds goes into that unit's harvest
sheet, never back here as a row.

## The units, by the layer they go into

Every unit but the kernel and the doctrine left the solution's build at D20; its state below is where it stood then, and
it is rewritten into its layer when that layer is built (`ROADMAP.md`).

| Layer | Unit | State | Note |
|---|---|---|---|
| 0 | Kernel | The microkernel landed (D20) | `36-microkernel.md` |
| 1 | Hal | Built (D22): the contract `Daoris.Hal` and its Windows implementation are in the solution with files, folders, and starting, stopping and ending a program (executables, batch files through `cmd.exe`) alone or in groups, the load of the machine, a volume, a tree and a group, a group's caps (a memory notice that tells, a processor share, a process cap; none ends anything), and a folder watched, its changes told as the system tells them (D23); the stand-ins, the contract checks and the behaviour stub in `Daoris.Testing`; Windows' tests apart and on change. Its layer's end done 2026-12-11 (every suite, two whole reviews, their fixes) | `37-platform.md` |
| 2 | The Hal service | Built 2026-12-11 to 2026-12-12 (D24): one consumer, the Hal service, holds the platform and every layer above asks it; nine slices, the kernel's two mechanisms first and its call fourth. Slice 1 built: a taken request that ends without its answer is told to its taker, the consumer whose id the request records. Slice 2 built: a message's attachment, a live object kept in memory only and handed to its reader alone. Slice 3 built: the Hal service and its protocol (`Daoris.Hal.Service`, `Daoris.Hal.Protocol`): a stat, a whole write, a folder, a move, a delete, faults, busy sent again as a timer. Slice 4 built: the kernel's call (`Handle.CallAsync`), a request's answer or the kernel's word matched in the kernel's loop, so a caller needs no loop, and a take (`Handle.Take`, since D26 a read: `Handle.ReadAsync`) handing its reader the request's cancel and its attachment. Slice 5 built: the platform's delete takes a cancel token, read between a tree's entries, and the tree delete goes through the service, which carries out as many acts at once as its opener gives, in order per path. Slice 6 built: groups and programs through the service: a group opened, capped, asked to stop, killed and ended, a program started with its environment in the act and its streams beside the reply, asked to stop and killed; a program's end and a cap reached told as Hal's events; a consumer's end, a start's request ended before hand-over and Daoris's stop each reaching the programs. A program is given as the platform takes it, a bare name found on PATH or a path. Slice 7 removed 2026-12-12 with what the system layers held beyond permissions (D24's note). Slice 8 built: a service's own leases and the watch, each its own act judged and recorded at its open, what it opens handed beside the reply and held in the service's one table under its opener; a lease's uses (read, stat, list, and under `write` a whole write and a folder) and a watch's changes are never rows; its end (let go, its holder ended, the platform's) told as Hal's event once its open's answer was accepted, and none when Daoris stops. Slice 9 built: each open writes the kernel's broadcast `kernel.opened`, so the record says where a run began; a restart checked at the service (a taken act told interrupted, one not yet taken ended with its maker and never run since every consumer lives one run (D26), the service's table gone); after a batch the record refuses, the kernel's own tick waits the retry span its opener gives; the rows measured (an act answered is 6 rows in 3 commits, its caller reading the answer in memory since D26, a row about 107 bytes, a busy agent-hour 120,240 rows, about 13 MB). Next: the rest of layer 2, in `ROADMAP.md`'s order | `38-hal-service.md` |
| 2 | Configuration | Designed 2026-12-12 in design 60 (D25): who each consumer is and what a session is given, from the settings by scope (machine, workspace, repository or room); nine slices. Slice 1: nothing in the kernel (a maker's seat was built and removed; the wiring attaches a session's consumer by its id). Slice 2 built: the settings read in their shape and merged by scope and role into a profile, each key's origin kept, with two hashes (`SettingsFile.Read`, `Profile.Resolve` in `Daoris.Configuration`). Slice 3 built: the fixed charter (`Services.Charter`: the Hal service and configuration, each by its attribute `service`, whose messages pass) and configuration's start on the bus (`ConfigurationService`): its group `config.asks` on the kernel's one ask, its write lease on its folder through the Hal service, which a first run makes, every settings file read as UTF-8 (a BOM dropped) and told `config.loaded@1` by its hash with the revision over them, a file that does not parse told `config.rejected@1` with its sentence, and every ask answered no until asks to root come (slice 7). Next: slice 4, prepare and release | `39-configuration.md` |
| 2 | Access | Its gate became the kernel's (D20); its policy goes to configuration and outside rules | |
| 3 | Sessions (was Lines) | M1 landed 2026-12-01: start, submit, reds, words with two receipts, limits and moves, hand-over, crash recovery, the weighted brief, parking an idle line (1,228 / 916). Open: carrying a conversation file across accounts | `05-lines.md` |
| 3, 5 | Work and authority | M1 landed 2026-12-01: asks, quests, the risk judge that never loosens, questions with five outcomes, casting, vacancy, the final exit, answers bound to who may give them, and (in the Host) a runner that starts a role's holder (877 / 632). Open: the shared host (Exchange, later) | `06-work.md` |
| 4 | Drivers (was Agents) | Cut over 2026-12-01: contract, tables, accounts, the ACP door, the stub, runs, usage, resume and the account rows landed (1,550 production / 1,618 test lines against 7,000 / 5,000); the old Agents tree and its tests are deleted | `02-agents.md` |
| 5 | Copies | Cut over 2026-12-01: local git in-process (LibGit2Sharp), the git program for the network, the proof of landing, slots with save, restore, link-safe removal, one keeper per repository, the copy rows (1,140 / 521) | `03-copies.md` |
| 5 | Delivery | M1 landed 2026-12-01: Build, Prove (gates and a reader of another family, in Prove's own clean copy, five outcomes), Land (one at a time per line, proved by content, pushed after the proof), Return; the run rows (1,029 / 718). Open: a release route, a hosted pull request route | `04-delivery.md` |
| 5 | Map, Plugins | In the tree | `33-map.md` |
| 6 | Host | M1.5 reached 2026-12-01: one process over a home (looks, recovery, a lock), the owner's seat and an anonymous pipe, actors minted by the core (D5), the agents' toolchain verbs, machine accounts; a real ask on this repository landed through it | `08-host.md`, `11-actors.md`, `10-real.md` |
| 6 | Window | Slice 1 landed 2026-12-01 on Shenora (D7, D8): the desktop app runs the Host's units in process, Views is its IPC module and the owner's seat, Home draws the waiting, moving and finished rows with the decision card in React atomic layers; a real press in the window answered a question as the owner. Slice 2 landed the same day: Sessions (a line's panel with its run, the checks and the reader), Asks (the composer) and the Studio (accounts with the machine's sign-in, repositories by the folder dialog) | `13-window.md` |
| 6 | Shell and install | Not started | |
| beside | Doctrine | Rebuilt 2026-12-01 in C# (D6): `daoris apply` and `daoris check`, a canon of ten rules and eight entries, one declaration `daoris.json` (501 / 281, from 5,930 / 2,889); the TypeScript CLI, the devkit, the packs and every copied entry left for the reference area | `12-doctrine.md` |
| beside | Tools | The kit landed (land, the check set, the census); the old tools, gates and CI are deleted | `00-loop-kit.md` |
| — | Knowledge | Decided 2026-12-01 to need no code (D9): documents in git, the agents' own search, checks already in `daoris check` | |

## Open beside the units

- **HOSTROWSFLAKE1** (host, tests): `A_host_killed_in_the_middle_of_a_run...` once timed out on `daoris-host rows did not end` (60 s)
  under the whole solution's load (2026-12-01) and passed alone in 4 s. Find what the rows client waits on there before calling it load.
- **SHENORAORIGIN1** (Shenora): its WebView2 bridge takes a web message from any document in the view; the desktop pins
  navigation itself (`MainForm.Pin`), and Shenora gets a navigation policy and a source check in its own repository.
- **RUNJOIN1** (views, lines): a line's panel finds its delivery run by the run's title being the line's quest; the line row names
  its run instead, so the join is a link and not a convention.
- **TASKGROUP1** (kernel): no background task is started and forgotten (`_ = Task.Run`, in the ACP transport, the Host's pipes, the
  holder runner, a session's pump): a kernel task group gives each one an owner, a cancel, a deadline and a logged fault, and a
  census of the forgotten ones only falls. In passing, where a slice touches that code.
- **TOOLSCS1** (tools): the land tool, the check runner and the censuses move to C#, so TypeScript only draws the window and
  runs Daoris's own plugins. In passing, after the window's first slice.
- **STOPTITLE1** (work, lines): a quest whose line the owner stopped stays `Off` and its title still blocks a new ask with the
  same words ("one title is one quest" holds for open quests only); stopping a line closes its quest with the stop's reason.
  Found at M1.5.
- **READERWORDS1** (delivery): the reader is not told which checks already passed, so a reader that cannot run them in its
  read-only copy answers with no verdict word (Broken, asked again after a minute). Its prompt names the checks and their
  outcomes and says not to run them. Found at M1.5.
- **CHECKSREWRITE1** (doctrine, delivery): `Declaration.Rewritten` in Doctrine and `Setup.Renamed` in Delivery rewrite the old `gates` and
  `delivery.readers` once. Delete both with the old form's last repository (slice 11).
