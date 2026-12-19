# Daoris (道衍) — roadmap

What Daoris is for, and the eleven goals every step serves, are [the purpose](docs/purpose.md) (D38). A goal named
here by its number is that file's.

This file gives the one order of the work: steps by goal, each proved by a run, above the record of what the layers
built. [TASKS.md](TASKS.md) holds open work and dependencies; [the archive](docs/task-archive.md) holds completion
receipts. A design states a contract, not a promise that every step is built. [The document router](docs/README.md)
names the contracts and their later amendments.

## Where it stands (2026-12-19)

- On 2026-11-30 the product was about 1.64 million lines, and the size was the defect. It was rebuilt from each unit's
  purpose (D4): the whole old product left the repository for a reference area outside it (indexed,
  never built or checked), and the history was truncated on 2026-12-01 (the commits before the root are kept in an
  archive bundle outside the repository; a commit named in an older record, such as `f9ceb68f54`, is read from it).
- M1 (2026-12-01, headless): an ask became a quest, a stub agent built, the checks and a reader of another family passed,
  the run landed and survived a crash. M1.5 (the same day): a real ask on this repository, built by Claude, read by
  Codex, landed through the product in under six minutes.
- Layers 0 to 5 are built, and layer 6 through its ninth slice ([below](#what-is-built-the-layers-inside-out-d21)). The
  desktop is built from main, and its console seat runs the same home headless. The window passed
  [first use](docs/rebuild/48-first-use.md) with a signed-in Codex account. On 2026-12-19 two changes went from a request
  in plain words to a landing with a passing review, run by Daoris through the console on Claude alone; the second
  needed six step-ins: the account, the check, the roles, the open, the claim and the quit
  ([note 52](docs/rebuild/52-real-run.md)). Both reviews were by the builder's own maker, which the record does not
  mark. A reader of another maker passed only headless, in M1.5 on a scratch copy; none has yet passed through the
  console or the window.
- The purpose was confirmed on 2026-12-19 (D38). Against it, what is built is the base the goals stand on: the record,
  the gate, admission, copies, proof and landing, the map, plug-ins and the window as a view. The purpose's own loop is
  the half that is missing: a wish that agents take and break down, a question to the person other than a permission
  card, an answer that is kept, a note when work is done, and a way to see and correct what shapes an agent.

| Goal | Where it stands | Its next step |
|---|---|---|
| 1. A team | Work shares tasks out, staffs read-only reviews, splits tasks, wakes waiters and steers subtrees. Nothing staffs work by itself, and a split child lands on its parent's branch, which this repository's land tool refuses, so no split has finished here | [S4](#s4-sustained-use) |
| 2. Agents start the work | Only the person opens and staffs work. The assistant that once took the person's words stays in the tree outside the solution | S4's board, then [S6](#s6-the-door-for-a-wish) |
| 3. Agents assure the quality | Delivery proves each requirement, returns findings for a fix and lands by content proof. A reading avoids the earlier reader's maker, never the author's, and records no fall-back when it shares the author's | [S3](#s3-daoris-carries-one-piece-of-its-own-work), then [S5](#s5-what-a-role-starts-from-and-the-reviewers-ground) |
| 4. Makers complement | Two drivers pass one contract. A session moves between them at a limit, so far against scripted makers only | S1's other-maker half ([dated](#the-dated-list)), S5 |
| 5. Agents are raised | Nothing is kept for an agent beyond the record and the documents. The retrospective exists and has not run on real work | S5's sources, then [S9](#s9-books-and-pulling-an-agent-back) |
| 6. The least input | The only question to the person is a permission card, and its "always" is the only answer kept. Step-ins are counted by hand | [S3](#s3-daoris-carries-one-piece-of-its-own-work), then [S7](#s7-the-persons-side) |
| 7. Safety, and the rest | The gate judges every act by the person's cells and keeps its history. Each maker is launched held tighter than direct use: Claude Code without the person's setting sources, Codex refused when the person's home holds an allow rule | S5, then [S10](#s10-the-drivers-second-pass) |
| 8. Steady for a long time | Admission by measured load, recovery from the record, a move at a provider's limit. A restart fails the leased sessions, which are the ones Work starts | S4, S7, [S8](#s8-the-watch) |
| 9. Pulled back | A session can be stopped and redirected. Nothing shows what shaped an agent or lets a line of it be struck | [S2](#s2-the-documents-tell-the-truth)'s marks of whose each line is, then S9 |
| 10. Any project | A declaration per repository, plug-ins, and the map across repositories. A repository is registered by a settings file written by hand | S6, [S11](#s11-as-real-use-asks)d |
| 11. Holds together over months | Decisions, their index and the record. A build that changes the record's shape starts it fresh (D2) | S2, S3, S11g |

## The order by goal

The steps go in this order. Each names the goals it serves and the run that proves it; a step is done when that run
has passed, and from S3 each step's own work goes through Daoris. S2 runs beside S1 and changes no code.

### What binds every step

- **The freeze.** The kernel, the platform and the Hal service; a run's life and settlement in the runtime; the
  window's controls and the console. They change only for a failure met in real use or for a change this order names,
  and no review round is asked to find interleavings in them. This replaces the stop rule (redraw a layer's note when
  its contract changes a third time after a layer outside was built on it), which never fired while the kernel took
  181 commits from 2026-12-11 to 2026-12-17 as each outer layer reached back into it. The stop rule's other trigger
  stays: when main stays red four hours, work stops until it is green.
- **The rule for fixes.** Before real use a finding is fixed only if it can lose work, run two agents in one place, or
  break a limit the person set. A round of fixes is capped before it starts; one that will not converge becomes one
  small design.
- **"Until it runs end to end" has an end.** It ends when the sentence that ends the surface layer (layer 6) is met in
  full: on a real repository, a person at the window signs an account in, asks in their own words, a real agent builds, the checks and
  a reader of another maker pass, it lands, and that person saw and answered everything through the window. The new
  install then starts clean: a fresh home, workspaces set up again, accounts signed in again (D4). S1, with both its open
  parts done, is that run. Nothing in S2 to S4 waits for it.
- **A view asked for as someone's own** (a design, a review, a judgement) starts from a purpose-only brief in a room of
  its own and opens with who made it and what it was given. Two designs are laid side by side by a third agent, not by
  the agent that briefed them. Evidence against a designer's choice goes to a fresh room, not back to the same
  session. A view from the author's own maker says so; until the product marks a same-maker reading (S3), the work
  marks it by hand.

### S1. The loop passes once for real

One change goes from words to a landing with a passing review, run by Daoris, and the run is recorded. Its first half
ran on Claude alone on 2026-12-19, through the console with a stand-in for the person
([note 52](docs/rebuild/52-real-run.md)): the builder submitted from its brief's own start text, with no word from the
stand-in on how; no row read "Unreadable provider response"; and the second run landed with six step-ins. Two parts
are open: the reading by another maker, on the [dated list](#the-dated-list), and the run at the window by the person,
which the sentence that ends the surface layer asks for.

- Goals: 3, 4, 6.
- Proved by: that sentence met in full: one change from the person's words at the window to a landing with a passing
  review by another maker's reader, the person seeing and answering everything there, recorded as a tracked note
  beside notes 48 and 52.

### S2. The documents tell the truth

The standing text agents load is brought up to date and says whose each line is: the person's with its date, or an
agent's with its reason. This roadmap orders by goal. The decisions index counts a citation only from a current note
and gains a state for a decision whose unit is not rebuilt. The router lists every current contract and marks the rest
as history; an old note that describes code no longer in the solution is marked history at once and moves to the
reference area when the step that needs its content has taken it.

- Goals: 11, 9.
- Proved by: a reading, in which a second agent reads the result against the list of lines to change and finds none
  standing; the index
  calls no decision live on the strength of a note for a deleted unit; an agent that follows the router to the kernel
  reaches note 36; this roadmap names a next step for goals 1, 2, 5, 6 and 9.

### S3. Daoris carries one piece of its own work

First, five small things. Each press records the seat it came through (the desktop or the console), set by the
channel and claimable by no command; the count cannot be mended backwards, so this comes first. The console's limits
are written beside D8 and note 51: it is root, it takes turns with the window, and a change of seat stops all work. D2
gets its boundary: it covers the record of runs, nothing the person said or an answer taught, and before a build that
changes the record's shape the count and the board are written out as text. A reading avoids the author's maker first, then the earlier reader's, and records a fall-back when no other maker
has room. A builder and a reader are written as roles in this repository's settings. Then one small real piece (every later session on a task is given the task's notes) is
started at the console and built, checked, read and landed through Work and Delivery under this repository's own
declaration; with automatic landing off here, the press that lands it is counted with its cause. From that day this
repository's work goes through the product (D4).

- Goals: 6, 3, 4, 11.
- Proved by: the piece is on main, landed by Delivery, with both readings on record, each read first by another maker
  when one has room and marked as a fall-back when none has; a list of every step the product could not do, which is
  the next build list; the count of step-ins for the piece, by seat and by cause.

### S4. Sustained use

What is not recognised is seen, never broken: a line the codec does not know is recorded and changes nothing in the
turn, and a tool the table does not know is classed "other". The board goes on by itself: Work staffs what becomes
ready and stops after two failed sessions without a new commit, a restart lets Work's sessions go on from their
entries, whoever holds a task may pause, stop and redirect what it split, and `open` takes a repository, a brief and
a role. A split comes back to its parent and lands here. Starter roles ship (a lead, a builder, a reviewer, each with
instructions and a cast from the signed-in accounts; the person's own settings win). The cheap part of the watch comes
here, because this is where work first runs with nobody watching: a session that ended its turn owing a hand-back gets
one word, then its holder is asked; a task waiting on nothing shows as stuck with its reason. The count of step-ins
becomes a reading in Records.

- Goals: 1, 2, 6, 8.
- Proved by: a lead splits a task, Work staffs the children with nobody claiming, both land on the parent and the
  parent lands; the host is ended in the middle of a build and the task finishes untouched; a replay of the recorded
  lines plus one made-up message kind breaks no turn; a builder ended in mid-turn with nothing handed back is nudged,
  then handed up, with nobody watching; a task waiting on nothing shows as stuck with its reason in one line; a fresh
  home with two accounts signed in runs a first task with nothing typed but the request.

### S5. What a role starts from, and the reviewer's ground

What a role starts from is a list in its settings, each source kept with its origin and hash: the role's own text, the
project's instruction file, the person's environment (the host's own plus and minus names, with the record keeping the
names and never the values), the person's tool servers, the maker's own settings and hooks, and later the books. A
builder defaults to what direct use would load; a reviewer and a second designer default to the project's ground and
not the author's path; every review and design is headed with its list. On Codex a free role runs in the person's own
mode, rules and sandbox. The reviewer's brief opens with the declaration's paths and the request as the builder last had
it.

- Goals: 4, 7, 3, 5.
- Proved by: a capture in a dedicated home shows what each maker's program loaded under each setting; one review
  prints its header; a builder runs one task with and without the project's instructions and the difference is read.

### S6. The door for a wish

A standing role at the door takes the person's words, finds or registers the repository, opens and staffs the work and
is woken when it settles; a lead per project briefs, splits, directs and puts the parts together. Each is a consumer
of its own with what the person's settings give it, never a second root. The wish is a root on the board, kept in the
person's words and carried to every piece. Agents set a project up as a plan shown whole, applied in one move and read
by another maker. A question to a role starts a session of it when none listens. After three failed tries a senior
agent looks before anything is abandoned. A delivery note is written when a task settles: the words, what was done,
how it was verified and by which makers, what was decided for the person, and what it cost. It is built on the doors
that exist and on the assistant left outside the solution, whose parts are read out before it leaves.

- Goals: 2, 1, 3, 6, 10.
- Proved by: a small wish goes from words to a verified result with at most one question, on a repository the front
  desk has never seen, and the person receives a note, not a branch. The one question, if any, reaches the person as
  the permission ask that exists; S7 builds the door for every other question.

### S7. The person's side

An ask waits for whoever may answer it, with no deadline of its own: the act stays held and the piece parks on it,
and a cell may name a role that answers in the person's place, recorded with its author. A wait names a task, the
person's answer, a time or an account's reset. A door to the person sits beside the permission ask, with both makers'
own question tools routed into it. Before a question reaches the person another agent decides what is cheap to undo
and lists it, and shapes the rest so one move answers it; an answer is kept and offered as a rule the second time.
Presets set the dial in one choice. Home shows questions, finished work and alarms first; word reaches the person
outside the window; one press stops everything; closing the window stops no work.

- Goals: 6, 7, 8.
- Proved by: an ask raised with the window closed is still waiting the next day and has reached the person outside
  the window; one move answers it; the same question a second time is answered from the kept answer and shown under
  "decided for you"; closing the window stops nothing; one press stops everything.

### S8. The watch

Plain rules on a timer, in one place, grown from S4's two: every unfinished task is held or waits on a named thing
with a time; every running session shows signs of life; a hand-back still owed after its holder was asked reaches the
person; a review past its deadline is seen. Each adapter is tried with a small real task
when Daoris starts and whenever a maker's program changes version.

- Goals: 8, 6.
- Proved by: a session silent past its time is seen with nobody watching; a review past its deadline is seen; a new
  release of a maker's program is met by the adapter's check before a builder meets it.

### S9. Books, and pulling an agent back

What an agent's kept memory holds moves where it belongs: project facts into the repository's reviewed documents, what
each maker suits into maker notes, the person's rules and answers into the person's book (private, outside every
repository), methods into the canon. The retrospective runs three times by hand on settled tasks before a repository
declares when one starts. Every standing text has a name and can be traced to the sessions that loaded it; a struck or
changed source reaches a live session at its next attempt; a rule that restricts carries its reason, its scope and
whose it is, and can be disputed; a rule an agent set itself lapses unless it has mattered again. Another maker audits
the kept rules for any wider than the person's words.

- Goals: 5, 9, 4, 11.
- Proved by: one line of a role's text is struck and every session that ran under it is listed; an agent's own memory
  holds how it works with the person and nothing a builder needed; step-ins per wish are compared with and without the
  seat's book.

### S10. The drivers' second pass

One design pass from a purpose brief in a room of its own, proved by real runs, not patches. The turn: one that the
maker's program starts is recorded with its origin, not forbidden, and the abilities removed for that reason come back
(background commands, helpers, schedules, wake-ups); Daoris's own compaction is decided by one long real task each way.
The dial: the person's one list of rules (D11's ruler, changed) is compiled into each maker's own permission format at
launch, and what a maker passes up comes back to Daoris as an ask.

- Goals: 7, 4, 8.
- Proved by: a builder keeps a server running in the background across turns; "ask before running a command", set in
  a maker's own permission system, comes back to Daoris as an ask on each maker; five of the person's real rules mean
  the same after a move from one maker to the other.

### S11. As real use asks

Each part starts at its trigger, and the use that triggered it is the run that proves it.

| Part | What | Goals | Its trigger |
|---|---|---|---|
| 11a | Accounts as one design: spend first what expires first, hold room on a second maker for the reviews of work in flight, never start on an account already read as limited, count cache tokens | 8, 4 | A week's record of allowance left unused at each reset, and the person's word on how accounts are spent |
| 11b | A trial in the gate, and depth by risk: a reader may run the result in a copy that is thrown away; a label chooses among declared requirements; severities and a third agent's ruling | 3 | A fault found after landing that running the result would have shown; the first project whose work is not code |
| 11c | The track record, a fold of what Delivery records; later the default cast reads it | 4 | Enough landed work for three readings per number |
| 11d | Carrying between projects: a door that opens a linked task on another repository's board, under that project's own gate | 1, 10 | One real change that needs two of the person's repositories |
| 11e | Shared servers and containers, held for a purpose with an owner and an end; Hal's unused caps get a caller or are cut | 8 | The first project whose checks need a running server |
| 11f | A third maker joins through the door it documents itself, meeting the required part of the driver contract | 4 | A maker ready for a week of light pieces |
| 11g | The record over months: a consistent copy first, then closed work retired by age; a step that carries the last shape forward if purges prove costly | 11, 8 | The count of purges, and what each cost, in the first weeks of S3 |
| 11h | One short area document per built unit, written when the unit is next opened | 11 | The next change to each unit |

### The dated list

On or after 2026-12-24, when a second maker has room:

1. S1's other-maker half: the loop with a reader from another maker. None has yet passed through the console or the
   window, so expect one more fault of the kind the first runs fixed.
2. One real half-done task moved from one maker to the other and finished there, each way. The move has only run
   against scripted makers.
3. Another maker audits the agents' kept rules and memory, as they stand on that day, for any rule wider than the
   person's words. S9's books come later and are audited again then.
4. The same reader rereads the choices behind this order that were settled by judgement, with no code or run to
   settle them.

## Measures

- **Step-ins per wish**, the purpose's own measure (goal 6): every time the person, or a stand-in for them, had to act,
  by seat and by cause. From S3 the seat is recorded on each press and the cause is kept by hand; from S4 both are a
  reading in Records.
- **For each step, the run that proved it**, recorded as a tracked note.
- **Commits to the frozen parts**, each with the failure met in real use that caused it.
- **Lines and findings:** production and test lines against the ceilings, the old lines deleted, review findings and
  defects found later. The ceilings and the test ratio stop nothing: every three landed slices and at a step's end, a
  look-back reads what passed them and whether the note still holds. A red main comes first, and four hours of it
  stop the work (the freeze).

## How a piece is built

- **The purpose brief:** [the purpose](docs/purpose.md) and the goals this step serves, as the person confirmed them;
  no code, no old mechanism and no constraint in it. What a person must be able to do or see bounds a design and is
  never its purpose; constraints come in at the comparison (the `fresh-design-pass` entry).
- **Two designs** from the brief alone, by makers of different families, each in a room of its own that holds the brief
  and nothing of the briefer's memory, each opening with who made it and what it was given.
- **The comparison,** by a third agent: the designs beside the code they would change, the prior art (Orca's code
  first, the operating systems, the platform's own libraries) and the decisions; what is kept, changed and deleted,
  and the questions only the person can answer, answered before code.
- **The rewrite in place,** one project at a time, tests first ([how](docs/rebuild/00-loop-kit.md#tests-for-new-code));
  the old code it replaces leaves in the same change.
- **Each slice:** `node tools/rebuild-checks.ts`, two reviews (close, and wide from another maker; a review from the
  author's own maker says so, by hand until the product marks it in S3), then `tools/land.ts`.
- **A step's end:** its proving run, `node tools/rebuild-checks.ts --all`, and a whole review of what the step changed.

Each unit's production and test ceilings and its test ratio are in `tools/units.json`; `AGENTS.md` says how they move.

## Risks

| Risk | Held by |
|---|---|
| New designs bend to old mechanisms | Designs from a purpose brief alone, in rooms of their own; the old code comes in at the comparison only |
| Mechanism is polished before anything runs | The freeze; each step proved by a real run; the rule for fixes |
| One maker's view is counted as two | A view opens with who made it and what it was given; designs compared by a third agent |
| Agents held tighter than direct use | S5 and S10; another maker reads the launch code for anything held tighter than the person's words |
| The frame is restated and the restatement drifts | The purpose kept word for word in one file (D38); this order cites its goals by number |
| Hard-won facts lost (provider words, Windows process and git quirks) | The comparison reads the old code, its tests and the fix log; the reference area; an old unit leaves only after its parts are read out |
| The second system grows back | Ceilings and the test ratio as signals, read by the look-back; what grew without a job is cut, or its note redrawn |
| A sibling moves meanwhile (the window kit) | Fixed in its own repository by its own rules; a pinned version here |
| Heavy runs bounded by a fixed count again | Admission from the machine's measured load (layer 2) |

## Later: Daoris as the container

Daoris is a container layer around the agents, loose or tight by configuration. Of what was filed here as later, one
rule binds now, three pieces come first, and three are truly later.

**Binds now.** Never stricter by default than an agent's own harness (goal 7). Today's launches break it (goal 7's row
above); S5 and S10 mend it.

**Comes first.**

- **The assistant** is the door for a wish: the front desk and the lead as seats (S6), among whose jobs is tidying the
  rules the answers grow.
- **A role that reviews an ask** is the agent that answers in the person's place (S7).
- **One ruler for commands** (D11): an agent's permission ask is lowered to argv and answered by rules the answers
  grow, the strictest part deciding, anything not understood asked. It changes into the person's one list compiled
  into each maker's own format (S10). Its grammar waits in the reference area.

**Truly later.**

- **Tight mode, opt-in per role:** the agent runs in a container (Docker): a small image holding only the agent; the
  session's working copy and Linux toolchain and cache volumes mounted; Daoris's windows reached over one socket; no
  network unless the settings open it; a launch that cannot start its container is refused, never run loose. The ruler
  still holds inside it: neither layer excuses the other. It is the wall outside the agent, recorded here so that
  nobody seeks it by removing abilities at launch.
- **Daoris's own tools:** the windows a role gets when it is limited to what Daoris provides (its served tools,
  plug-ins' tools); what is missing is added as a plug-in.
- **The shared host** (Exchange): a network process with its own trust rule that exchanges permitted records. No goal
  names it.

## What is built: the layers, inside out (D21)

The layers were built from the inside out, one at a time (D21), with a thin surface on layers 0-4 after the Codex driver
and before layer 5 (D32). What each layer does is in `docs/rebuild/36-microkernel.md`. A layer references only the
layers inside it, and that rule stands. As an order the layers are spent: the platform they waited on is built, and the
work goes by [the order above](#the-order-by-goal). One unit stays in the tree outside the solution, the old Drivers;
the steps that need its parts read them out before it leaves (S6, S8, S11).

| Layer | Took in from the tree | State |
|---|---|---|
| 0. The kernel | Kernel | Landed 2026-12-09 (D20). Its bus was rebuilt as consumers and groups on 2026-12-12 (design 61, D26, `docs/rebuild/40-bus.md`) and handles each message once per group from 2026-12-15 (design 64, D29, `docs/rebuild/43-once.md`). Untouched since 2026-12-17, and frozen |
| 1. The platform (Hal): an abstraction and one implementation per system | Hal; the platform code and case-insensitive path comparison the old kernel held (reference area) | Built, its layer's end done 2026-12-11 (D22, D23, `docs/rebuild/37-platform.md`): files, folders, starting, stopping and ending a program (executables and batch files), groups, load, caps and watching. Frozen |
| 2. System services: the Hal service, configuration, outside rules, record readers, admission | Work's roles and casting; Access's policy, before Access was removed on 2026-12-15; search and path globs (reference area). The command grammar (D11) still waits in the reference area for S10 | The Hal service holds the platform (D24, `docs/rebuild/38-hal-service.md`, built 2026-12-11 to 2026-12-12), and is frozen. Configuration supplies identities and settings by scope (D25, `docs/rebuild/39-configuration.md`, built 2026-12-12 to 2026-12-13). Admission measures room for sessions and programs (D16, D36, `docs/rebuild/50-admission.md`). Layer 5 slice 11 brought the first [record reader](docs/rebuild/49-layer-5.md#reading-the-record) for task history. Layer 5 slice 12 brought scoped [outside rules](docs/rebuild/49-layer-5.md#plugins-and-map) for plug-ins (D27). |
| 3. The agent runtime and the driver interface | Sessions; Work's sessions | Built 2026-12-13 to 2026-12-15 (D27, `docs/rebuild/41-runtime.md`). Slice 10 added account usage and the choice to move, wait or stop at provider limits (design 65, D30, `docs/rebuild/44-limits.md`). Reviewers from two model families found that shared account updates could be applied out of order, helpers could recover on the wrong account and shutdown could abandon pending requests (`f8a3fc0`). The fixes and cleanup landed, and every suite passed with `--all`. At close on 2026-12-15 the line ceilings were set at the measured counts (production / tests) of 3,479 / 4,986 for the runtime (ratio ceiling 1.44) and 1,110 / 1,349 for the Claude driver (ratio ceiling 1.22). Removing Sessions (3,244 / 3,430) and Access (511 / 984) took out 8,169 lines. A run's life and settlement are frozen |
| 4. Drivers, one per provider | Nothing whole: each adapter was written new, and the old Drivers stays outside the solution until its parts are read out | Begun 2026-12-14 in layer 3's slice 6. Claude Code slices 6a–6d and 6f have landed (D28, `docs/rebuild/42-claude-driver.md`). Slices 6e and 6g and a person's desktop check await an account with quota. Codex passes the shared contract and resumes through Hal in memory. A session moves from Claude to Codex and back across a restart at a limit. The thin window passed [first use](docs/rebuild/48-first-use.md) through the scripted host and the signed-in desktop with Codex CLI 0.177.4 (D32). Codex's mid-turn steering and its capture landed 2026-12-16: a person-started recording with CLI 0.177.4 is replayed through the driver in the capture tests. It proved resume, replay, turn order, steering and the patch holds. A command allowed through an escalation and the Windows sandbox stay unproven, so Codex writes stay seen and Codex runs full harnesses only (D31, `docs/rebuild/45-codex-driver.md`). Claude Code carried both real changes of [note 52](docs/rebuild/52-real-run.md) |
| 5. Programs, plugins and the work flow | Copies, Delivery, Map, Plugins, Work's flow | Built 2026-12-17 through all 13 [slices](docs/rebuild/49-layer-5.md) (D34, D35). The service charter, typed doors, attributed instructions, account selection and measured admission support one writer per checkout. Copies provides task and proof worktrees, saves on return, a disk budget, merge rules and content proof. Work staffs tasks and read-only reviews, splits tasks, wakes waiters and steers subtrees. Delivery proves requirements, returns findings for a fix and runs an enabled landing command exclusively per destination. Automatic landing stays off here. A retrospective proposes a documents change through the same flow. Plugins serves typed tools through the gate with program admission and scoped outside rules. Map reads committed dependency evidence and selects affected repositories for Work and Delivery. Home shows the board, history, proofs, tool permissions and the [dependency list](docs/rebuild/33-map.md#dependencies-in-the-window) with coverage and corrections. |
| 6. The surface: the host, the window, the console | Host, Views, Page, Desktop | [Ten slices](docs/rebuild/51-surface.md#5-slices) complete the thin window (D32, D37). Slices 1 through 9 built. [Operate headlessly with commands or JSON lines](docs/rebuild/51-surface.md#3-console). [Run commands and inspect load, programs, copy storage, costs and limits](docs/rebuild/51-surface.md#commands-machine-and-usage-slice-8). [Inspect files, changes, plans, artifacts and previews](docs/rebuild/51-surface.md#session-inspection-slice-7). [Inspect checks, fixes, landing proof and retrospectives](docs/rebuild/51-surface.md#delivery-evidence-slice-6). [Open and staff tasks, split work, follow waits and steer a subtree](docs/rebuild/51-surface.md#task-controls-slice-5). [Edit permissions, explain a request and trace an approval through revocation](docs/rebuild/51-surface.md#permissions-and-history-slice-4). [Sign in to either provider and cast roles](docs/rebuild/51-surface.md#accounts-and-roles-slice-3). Navigate, group, pin and find sessions, restore the last place on restart and [read and edit scoped settings](docs/rebuild/51-surface.md#scoped-settings-slice-2). Settings' Repositories and Plugins pages are not built. Slice 10, the real run, is S1: two changes ran through the console on Claude alone, and the run at the window with another maker's reader is on the dated list. The window's controls and the console are frozen. |

An actor is whoever acts through Daoris. The window or the [explicit console](docs/decisions/D8.md)
judges each press once at entry as root, with every act. An agent acts through its driver as a consumer
configuration opens (layer 2), with attributes, and may do what the rules compiled from the settings allow
(`docs/rebuild/39-configuration.md`). An agent a person lets operate the machine itself holds what root gave it: root
granting another root. The kernel and Hal have no actors: a consumer there is an id and its attributes.

The doctrine command (`daoris`, D6) and the tools sit beside the layers. Repository knowledge lives in its reviewed
documents (D9). How new code is tested is in [the loop kit's note](docs/rebuild/00-loop-kit.md#tests-for-new-code); what
the window is and what it shows is in [note 51](docs/rebuild/51-surface.md#6-what-the-window-is).

## Replanning

The order is redrawn at each step's end, when a proving run shows a step in the wrong place, and when the freeze is
broken for a reason no step names. A model with no stake in the current order drafts it from
[the product's purpose](docs/purpose.md), the measured numbers and the records of the runs; its room is recorded, and
the draft opens with who made it and what it was given. A draft order is read by another maker before it lands. This
one was drafted from two makers' orders; on 2026-12-19 a Claude reader and a DeepSeek reader read it, and the order
changed for what they found: the cheap part of the watch moved into S4, the same-maker mark into S3, and S6's one
question goes through the permission ask. The steward adopts what holds, and the person sees the result. The former phases, the retirement waves of 2026-11-30, the unit waves of D4 and the layer order of D21
are in git.

## Growth criteria

A pack needs a repository ready to adopt it. A new maker joins through the door it documents itself, meeting the
required part of the driver contract; what more it offers is declared and measured (S11f). Account policy and session
limits need usage evidence. A release needs the declared gates and rehearsals; adoption and publication remain the
person's call. Development is currently unpublished `0.0.x`; the release workflow (rebuilt with the CI) owns version
stamping.

The longer horizon was weighed before the rebuild in the future-directions review (reference area, `docs/archive/`).
Its proposals require their own decisions before becoming work. Earlier milestones and the former
roadmap are retained in the historical roadmap (reference area, `docs/archive/2026-10-10-roadmap.md`).
