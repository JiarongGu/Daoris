Read at c02c183.

# Scheduler: what may run now (kernel route, slice 8)

Nothing built or run when this was written. Purpose: one place decides whether a piece of Daoris's work starts now or waits,
from what the machine reads now and what that work took the last time it ran. Today three fixed numbers and four file
queues decide it, an agent session is never asked about at all, and nothing reads the machine.

## Where the brief and the comparison are wrong against the code

- **The 300 s bound is not the product's.** It is this repository's landing tool (`tools/rebuild-checks.ts:40`), its
  clock starts when the step is spawned (`tools/timed.mjs:18`), and the tool has no queue. The product's bound is a
  check's declared `minutes`, fifteen where none (`DeliveryProve.cs:11`), and it already starts at the grant for a
  landing's checks (`DeliveryProve.cs:123-124`, `DeliveryLand.cs:204-206`). Only `run_check` counts the wait
  (`DeliveryChecks.cs:23-28`). So "from admission" is one site; the trouble in follow-up 34 is the squeeze after the start.
- **`Leases` is two things.** A capacity queue (`heavy`, and `git` at four places, `GitRunner.cs:13-14`, a third fixed
  number the comparison missed) and an exclusion with an ordered queue: one writer per repository (`GitRunner.cs:40`)
  and one landing per line, whose place the window shows (`DeliveryLand.cs:49-50`, `Delivery.cs:360`). The exclusion stays.
- **Its files guard nothing.** One host holds a home (`Home.cs:40-49`), and Copies and Delivery each make their own
  `Leases` in their own folder (`Copies.cs:25`, `Units.cs:70`). No second process shares a queue.
- **Two more fixed things.** `Keeper.Recheck`, a 30 s re-look (`Keeper.cs:18`, `:121`), and `DiskFloor`
  (`Contracts.cs:12-13`), which the host never sets (`Units.cs:58`): in production the disk is not measured.
- **`heavy` admits only what its author marked.** This repository's own check is not marked (`daoris.json:22-23`).
- **A session does start into a known limit**: the door throws (`AgentFleet.cs:63-64`) and the line learns it as a
  transient end. `ROADMAP.md:210` promises "measured from the machine at Host slice 1"; this slice is that, and rewrites the row.

## 1. What is admitted

| Kind | Asked at | Judged on | Held until |
|---|---|---|---|
| `session` | the one door every agent process starts through (`AgentFleet.StartAsync`): a builder's part, a reader, a holder | memory, processors, its maker | the process ends (a hand-over, and slice 9's parking, give it back) |
| `check` | the three sites that take a heavy place today, every command check, marked or not | memory, processors | the process ends |
| `copy` | Copies, only when a new slot must be made | disk | the slot is made |
| a key (`land/<repo>/<line>`, `git/<folder>`) | where the lease is taken today | nothing measured; one holder at a time, first asked first served | released |

Always run, never asked: the assistant's turn (the owner's own words never queue), taking a free slot, git read
in-process, the merge and the tidy, a builder's script (bounded already), network git beyond its writer key. A landing
is not a kind: its merge is in-process under the line's key, and its checks are `check` asks.

## 2. The measure

**The port** (`Kernel`): `IMachine.Read()` gives `Reading(MemoryFree, ProcessorsIdle, Processors)` and
`DiskFree(path)`; a dimension that cannot be read is null and is not judged. Makers are a second port, wired by the host
from `Accounts` (Kernel cannot see Agents): `LimitedUntil(agent)`, null while an account of that agent is open
(`AccountJudge.Choose`, `LimitedUntil`, both there already).

**On Windows, three calls and no dependency**, by P/Invoke as `JobObject.cs` does: `GlobalMemoryStatusEx` (the lower of
free physical memory and free commit: the old `MachineMemory`'s rule, reference `Review/Heavy/MachineMemory.cs`),
`GetSystemTimes` (idle share between two readings, times the processor count), `DriveInfo.AvailableFreeSpace`
(`Keeper.cs:242` today). No performance counter, no WMI. Elsewhere nothing is read and everything is admitted.

**How often.** At each ask and each release. While something waits on the measure, and only then, one in-memory timer
re-reads every few seconds: load outside Daoris changes with no event, so this one re-read cannot be avoided. With
nothing waiting there is no timer. An ask that finds the processor reading older than one beat waits for the next,
unless nothing is held.

**A work's cost** is `Cost(Memory, Processors)` under the key `repository|kind|name` (a check's name, a session's
role), kept in one small file in the home. Learned at each end from the job object the process already runs in
(`HeldProcesses.cs:74`): its peak memory, and its processor seconds over its wall seconds. The cost is the largest of
the last three, a tenth over (the old rule, reference `Review/Heavy/CheckAdmission.cs`, which needed two runs; one is
enough here). Never run: the largest learned of its kind in the home; none: two priors in code, one session and one
check, which the builder measures on this repository and which are read only until a key has run once. A copy's cost is
the disk the last slot of its repository took.

**The rule** is one pure function, `Judge(reading, held, ask) → why it waits, or null`, in this order:

1. its key is held: wait in place;
2. its maker is limited: wait until the time read;
3. nothing measured is held by Daoris: admit, whatever the reading;
4. free memory, less what held work has still to climb, is under its cost: wait;
5. idle processors, less the cost of what was admitted since the last reading, are under its cost: wait;
6. (a copy) free disk is under its cost: wait;
7. past its bound (section 4): admit over 4 and 5, never over 1, 2 or 6.

"Still to climb" is `max(0, cost − peak so far)` for each held item, read from its job at the look. It is the old
design's best idea (two runs never climb to their peaks on one reading) without its guess of when a run has "started".

**"Daoris first, everyone squeezes"** is three lines of that rule. No reserve is kept for anything outside Daoris: all
that reads free is Daoris's to use. Rule 3: Daoris's first piece of work runs whatever else loads the machine. Rule 7:
Daoris's own work is squeezed in rather than starved. Other homes and other programs are simply load the reading shows.

## 3. The queue

One `Scheduler` in Kernel, in memory, made once by the host and handed to Copies, Delivery and Agents:
`TakeAsync(Ask(Kind, Holder, Repo, Name, Patience, Key?, Since?), ct)` returns a `Place` that is disposed. Nothing is
stored but the costs: a host that ends takes its processes with it (`JobObject.cs:8`), and each owner asks again at its
restart, passing the `Since` it recorded so a landing keeps its place.

- **Fairness.** A look walks the waiting asks in this order and admits each that fits: the repository holding the
  least first, then the session holding the least, then the oldest. A small ask may pass a large one; rule 7 is what
  keeps the large one from starving. A key's queue is strictly first asked.
- **Waking.** A look runs at a release, at an ask, when an account changes (`Accounts.Changed`, `Units.cs:67`), at a
  wait's bound or a maker's reset (one timer to the earliest), and at the beat of section 2. No loop per waiter, no file.
- **The window.** The scheduler has no rows of its own (D403 as built: nothing draws them). The reason shows where the wait already shows, in the figures
  the judge used (free less what is to climb, idle less what is coming): a check not yet started says it on its requirement row, with the bound it may wait until,
  a copy on its copy row with its deadline, a landing on its card (`delivery.waits.lease` stays). Until slice 11 draws a Machine place, no row says what the machine
  holds. New words, `Kernel/Words.json`:

| Key | English | Chinese |
|---|---|---|
| `machine.waits.memory` | Waiting for memory: {free} GB free, this needs about {need} GB | 等待内存：空闲 {free} GB，这项约需 {need} GB |
| `machine.waits.processor` | Waiting for the processors: {idle} of {all} idle, this needs about {need} | 等待处理器：{all} 个中空闲 {idle} 个，这项约需 {need} 个 |
| `machine.waits.disk` | Waiting for disk space: {free} GB free, a copy of this repository takes about {need} GB | 等待磁盘空间：剩余 {free} GB，该仓库的一个副本约占 {need} GB |
| `machine.waits.maker` | Every {agent} account is at its limit until {until} | {agent} 的账号都已到用量上限，{until} 恢复 |

  Gone: `copies.waits.max`, `copies.waits.disk`. The naming table's Queued is "waiting for the machine".

## 4. Bounds

- **No wait is forever.** An ask's `Patience` is its own span: a check's declared minutes, a session's turn minutes
  from the seat table (`Ports.cs:26-28`). At the bound a memory or processor wait is admitted squeezed (its place says so; `run_check`'s answer says so too). A maker wait ends at the reset it read; where no reset is known it is admitted at the bound, and
  the start fails into the line's transient path as today (`Line.cs:556-604`), which asks root. A disk wait is refused at
  the bound with the disk words, and the session's start retries then gives up as today (`Lines.cs:129-160`). A key has
  no bound of its own: its holder's steps each have one.
- **A starving check** is admitted by rule 3 when Daoris is idle, by the fair order when it is not, and by rule 7 at
  its minutes: from ask to end it takes at most its wait (its minutes) plus its run (its minutes, stretched at most three times where it was granted short).
- **From admission.** The place is taken before the check's request is opened, as today, and now for every command
  check. `run_check`'s `timeout` covers the run alone; its wait has the check's own bound and its answer says how long
  it waited. The "no heavy place came free" answer goes (`DeliveryChecks.cs:23-28`).
- **Squeezed, the span stretches.** Admitting under load would only turn waits into timeouts (what happened before the
  old reserve: three checks beside other work timed out). So a check granted with fewer idle processors than its cost
  runs under `minutes × cost / idle`, at most three times its minutes; the request's deadline is opened with that span.
- **Follow-up 34 as written is the tool's**, and Tools is at its ceiling (1079/1079): a tools change, not this slice.
  Its smallest form is the same stretch, from `os.cpus()` read at the step's start. **35:** the tree kill is
  `taskkill /T` (`tools/timed.mjs:5-8`), which follows living parents only, so a grandchild whose parent ended first is
  still left; and nothing ends what a green suite leaves (**41**, a test's own clean-up). Neither is the product's: its
  processes sit in a job that closes with the host. **39, 40:** the landing path stops waiting on four file queues
  polled under a 30 s file lock (`Leases.cs:13-14`, `:41`); capture the failing wait under load before and after (a).

## 5. The deletes, and the size

| Unit | Goes (file:line) | Comes | Net production |
|---|---|---|---|
| Kernel | `Leases.cs` whole (120): `Leases`, `Lease`, `LeaseView`, `Poll` (`:13`, `:65`), `Grace`, the files | `Scheduler` with its judge, costs and rows (about 170), `IMachine` and the Windows reading (about 50), the job's peak and processor seconds (about 15) | +115 |
| Copies | `Max` (`Contracts.cs:10-11`), `DiskFloor` (`:12-13`), `Keeper.Block` (`Keeper.cs:237-245`), `Recheck` (`:18`, `:121`), the waiter queue down to one signal (`:89-130`), git's four places (`GitRunner.cs:13-14`, `:41`), its own `Leases` (`Copies.cs:25`), two words | the disk ask around `Make` | −20 |
| Delivery | `HeavyPlaces` (`Delivery.cs:28-29`), `DeliveryOptions.Leases` (`:10`), `HeavyPlaceAsync` (`DeliveryChecks.cs:37-39`), the wait-timeout answer (`:23-28`), `Check.Heavy` (`Declaration.cs:9`) | the stretch | −5 |
| Agents | nothing | `StartRequest.For` (session and repository; null for the assistant), the take and the release at the door | +20 |
| Host | two `Leases` (`Units.cs:70`, and Copies') | one scheduler, the maker port | +10 |
| Lines | nothing | the session row's wait | +8 |

About +130 production in all, +115 of it Kernel (2093/2093 today; every unit named sits at its ceiling). The slice
grows the product: it reads a machine nothing read. Each ceiling is set to the measure at its landing. Tests: the lease
tests go (`FactLogAndLeasesTests.cs:24-113`, about 85) for scheduler tests of about 140; the rigs lose `max` and `heavy`
(`Delivery.Tests/Support.cs:142-194`, `Lines.Tests/Support.cs:221`); the sleeps census falls by four (14 to 10: the lease tests' and `ProveTests`' waits), since a test calls `Look()` on a test reading and never waits on the beat.
No store is converted: the lease files are left for the developer to delete, and `heavy` in a declaration is no longer read.

## 6. The landings

Two. Every test hands the scheduler a test `IMachine` and a `FakeClock` and calls `Look()`.

**(a) The scheduler replaces the leases** (Kernel, Copies, Delivery, Host). All of section 5 but Agents and Lines. One test each:
- with nothing held an ask is admitted whatever the reading; with something held it waits on short memory, its row
  saying free and need, and is admitted when the reading rises;
- two asks on one reading are not both admitted where the first has still to climb;
- a run's peak is the next ask's cost, a tenth over; a key never run takes its kind's, then the prior;
- a wait past its patience is admitted and says so; a disk wait is refused instead;
- of two repositories waiting the one holding less goes first, then the session holding less;
- a key has one holder, is served in the order asked (a `Since` keeps a place across a restart), and a cancelled wait leaves the queue;
- Copies: a fourth slot is made; a free slot is taken whatever the disk reads; a new one waits on a short disk;
- Delivery: a check that waited still has its whole minutes, `run_check` too; one granted squeezed has the stretched span.

**(b) Sessions and makers** (Agents, Lines, Host). One test each:
- a start waits while every account of its agent is limited, its row naming the time, and goes when one opens;
- the assistant's start never waits;
- a place comes back when the process ends, and the next waiting start is admitted.

(b) retires alone: sessions start whenever asked, as today. (a) retires by a revert; nothing it stores is read by the old code.

## 7. Decided here, with why

- **In memory, in Kernel.** One host per home; what the files protected does not happen.
- **Measured, with a learned cost and no reserve.** The old reserve of a third of memory starved every check for hours.
- **Every command check asks; `heavy` goes.** A cheap check learns a small cost and is admitted at once.
- **The door admits sessions**, not each caller: one site, and the assistant is exempt by passing nothing.
- **Fairness is an order, not a share.** The old judge kept shares per project and agent inside a two-minute window;
  with no fixed number of places there is no share to divide, only who goes next.
- **Admission is not permission.** The gate is asked first, by its own callers; the scheduler never refuses an act,
  reads no rule and writes no decision. Its one refusal is a disk that stayed short.
- **Room left, nothing built:** `Kind` and `Cost` are open (a `gpu` amount, an `environment` kind), and a key already
  gives "one user of this instance at a time": where SHAREDENV1 will hook in.

## 8. Rejected

- **A number the owner sets** (the old `checks` pin and `reserve` setting): a stopgap that became the defect.
- **The old room whole** (ledger, person's measured headroom, backed-off limit, lock file, per-kind bounds in the
  declaration; about ten files): it defended machine-wide state shared by several processes, which is gone.
- **Admission facts on the bus, or a stored queue.** Nothing reads them after a restart; every owner asks again.
- **A bus timer per wait.** Bus timers are stored facts (`Due.cs:84`); a wait that dies with the host needs none.
- **Reading by performance counters, WMI or a library.** Three system calls answer it.
- **Waiting for outside load to pass.** That is the reserve again, by another name; rule 3 and the stretch replace it.
- **A check's bound in processor seconds.** A hung check uses none and would never end. Kept as the next step if a
  check admitted alone still times out under outside load.
- **Killing or pausing running work under pressure.** Nothing shows it is needed; a look admits no more, and that is all.
- **A scheduler for the landing tool.** Two mechanisms, one in TypeScript; the tool gets the stretch alone.

## 9. Questions for the owner

None. "Daoris first", no fixed numbers and no reserve are already answered; dropping `heavy` changes no repository's file.

## As built (a)

Landing (a) is built as section 6 says; where it departs, after the wide review, and what it leaves for (b):

- **A cost belongs to its key.** A key's own history (the largest of its last three peaks, a tenth over), else what the ask itself estimates (a copy: the size of the
  repository's working tree, measured once by its keeper, `.git` and links left out), else the prior: never another key's cost, so a small repository's copy is not judged at a
  large one's 40 GB. A check's prior is 2 GB and 2 processors (set from a run of this repository's own check, not yet measured by the product); the session prior and the
  makers' port came with (b), `Ask.Kind` and the judge's order being the seam.
- **Learning is taught.** What a run took is learned only where its caller says it ended on its own and well (`Place.Teach`, after a pass); a stop, a kill or an early red
  teaches nothing. The learning is computed under the lock and written after it; a failed write is dropped, and a release always looks again.
- **Patience counts from the take's own ask** (`Ask.Since`): a copy take that waited behind others has no more patience than they had, and the copy row shows its deadline.
- **The stretch is the judge's own shortfall** (memory and processors, need over room, at most three), not the raw reading. The processor reading carries the time it
  was sampled (`Reading.At`): what was admitted after it counts against the idle processors. The Windows sampling is at most every half second, the first reading has no
  processors yet (not judged), and `WindowsMachine` takes its system times from a seam a test sets.
- **A check takes its copy first, then its place**, so waiting for a copy holds no place of the machine.
- **No row source.** The scheduler is not an `IRowSource`; the reason is drawn where the window already looks (section 3). Nothing of `Place` is a row.
- **The beat** is decided under the lock and started outside it; it never dies (a failed loop clears itself and the next look starts it again).
- **A key is `Ask.Key(key, holder)`**, named by its key; `Since` is the time a landing's lease block began where its log has one, else the time it asked. The git
  writer is the key `git/<hash of the folder>`; `GitRunner.RunAsync` lost its `reason`.
- **A copy** is judged on disk alone and has no processor or memory rule; `CopiesOptions.Scheduler` is required, and `CopiesOptions.Patience` is 15 minutes, the note naming none.
- **`run_check`** answers `[waited N seconds for the machine]` when it waited a second or more; its timeout, stretched where the machine was busy, covers the run alone.
- **Two things left as they are, said:** a check whose processor figure is at or above the core count runs alone or squeezed (right for a whole-machine job); and the idle
  average after a long idle period is stale for the first look, which "nothing held admits" covers for the first ask.
- **The declaration migrations** (`daoris apply` and the set-up) no longer copy `heavy`; a declaration that keeps it is read and ignored.
- **Size:** Kernel grew by about 390 lines, not 115: the note counted the judge, the costs and the machine, not the exclusion queue's order, the job's two queries, the
  reading's sampling or the comments the repository keeps. Every ceiling is set to the measure.
- **Not built:** the 300 s bound of `tools/rebuild-checks.ts`, and follow-ups 35 and 41, which are the tool's.

## As built (b)

Landing (b) is built as section 6 says; where it departs:

- **The door.** `AgentFleet.StartAsync` asks with `StartRequest.For` (`Seating`: session, repository, role, patience; null for the assistant, which is never asked). A builder's part asks as
  `session` of its repository with the turn minutes as its patience (`Line.OpenPartAsync`); readers and holders ask through `InquiryAsk` (`Session`, `Repo`, `Role`), their deadline their patience, so a
  wait past it is the inquiry's own "did not start in time". `AgentFleetOptions.Scheduler` is null in a fleet nobody gave one (a test's), and then every start is at once.
- **The place is held until the run ends** (`RunCore.End`: a cancel, a finish or a failure, a `finally` of each), and given back where the open fails. A session teaches its memory at a cancel or a finish
  (its normal end is a cancel), never at a failure; its processors stay at the prior, a life's CPU saying nothing of a busy turn. An agent that exits between turns ends its run when the door sees the exit (`AcpDoor`), so its place goes back then, not at the next say or cancel.
  Rule 3 and fairness are judged per family: a session against the sessions held, a check or copy against the checks held, so a builder held for its line's life neither disables rule 3 for a landing's check nor
  puts a repository's idle builders ahead of its checks. A cost key names the role and the agent (`repo|session|role/agent`).
- **Admission waits outside the line's gate.** `IAgents.AdmitAsync` gives the place before the start (`StartRequest.Admitted`); the line releases its gate for the wait and takes it back, and a stop, a hand-over
  or a finish cancels the wait. A start is refused for what it will be refused for (an unknown agent, a model, a resume under another account, an account off) before it waits. Looks of one line coalesce
  (one runs, one more is asked for); that is not covered by a test: holding one look open needs a gate inside its first, synchronous read, and the line's own wakes would race the count.
- **Readers and holders:** their patience is their own span (past it, admitted squeezed), their run's deadline starts at the grant, and where none of their agent's accounts is open they are refused at once.
  A holder asks under its question's id (its repository the one its place names), a reader under `landing:role`, and each wait is drawn on its own row from `Scheduler.Wait` under that key, with its
  deadline: a reader's on its requirement row (Delivery), a holder's on its question row (Work, `WorkOptions.Scheduler`).
- **The maker rule applies to a pick and to no pin of Lines' own:** a resume goes on in its conversation's account and never waits for a maker. A transient, reopened or retried briefed part (one briefed again after a refused resume) pins
  only the owner's pick: a fresh conversation needs no particular account, so it starts on a ready account of its agent, waiting for the first to open.
- **The makers' port reads a snapshot** (`MakerLimits`, taken again at each change of an account, `Moved` raised only where a limit state moved); a failed read says no limit is known.
- **The session prior is an estimate, not a measure: 1 GB and 1 processor.** A real agent's weight needs a signed-in account and spends the owner's model usage, which a worktree has not and a test
  must not; the stub agent is not an agent's weight. The key learns its own memory at its first run that ends by a cancel or a finish (its processors stay at the prior), and the prior is read until then.
- **The makers' port is `IMakers.LimitedUntil(maker, account)`**, `MakerLimits` over `Accounts.Of` in Agents, wired by the host, and the host looks again at each `Accounts.Changed`. It says
  when the first account that could run the work is believed open, null while one is Ready or NearLimit or where no limit is known (the start then fails as it does today). Where the work is
  pinned to an account (a resume's, a cast's) that account alone is judged: before, a pinned limited account was started into its limit. A maker wait is never squeezed: its bound is the reset, and
  the beat and the reset's own time wake it. The words are `machine.waits.maker` (agent, local time of the reset), in both catalogues.
- **The row is the line's row.** `Scheduler.Wait(kind, holder)` gives the words and the time the wait may last (the reset, else the ask's bound); `LineRows.Describe` draws it Waiting with that deadline
  ahead of the line's own waits (`LinesOptions.Scheduler`), and the rows are built again when the scheduler looks. A session squeezed past its span says so in the host's log only; no row keeps it
  once it has started.
- **A test race made plain.** The host's ask test read the line's part before the session's open had finished and was kept honest by the order rows happened to publish; it now waits for the part.
- **Size:** see the census at the landing; the note's +20 Agents, +8 Lines and +10 Host were counted without the readers and holders' fields, the pinned-account rule and the Lines options. Kernel +29 is the port,
  the prior, `Wait` and the maker's rule in the judge.
