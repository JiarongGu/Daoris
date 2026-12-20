# Daoris (道衍) — roadmap

What Daoris is for, and the eleven goals every step serves, are [the purpose](docs/purpose.md) (D38). A goal named
here by its number is that file's.

This file gives the one order of the work: steps by goal, each proved by a run. What the layers built, who acts through
them and how the rebuild began are [note 54](docs/rebuild/54-layers.md). [TASKS.md](TASKS.md) holds open work and
dependencies; [the archive](docs/task-archive.md) holds completion receipts. A design states a contract, not a promise
that every step is built. [The document router](docs/README.md) names the contracts and their later amendments.

## Where it stands (2026-12-20)

- Layers 0 to 5 are built, and layer 6 through its ninth slice ([note 54](docs/rebuild/54-layers.md)). The
  desktop is built from main, and its console seat runs the same home headless. The window passed
  [first use](docs/rebuild/48-first-use.md) with a signed-in Codex account. On 2026-12-19 two changes went from a request
  in plain words to a landing with a passing review, run by Daoris through the console on Claude alone; the second
  needed six step-ins: the account, the check, the roles, the open, the claim and the quit
  ([note 52](docs/rebuild/52-real-run.md)). Both reviews were by the builder's own maker, which the record did not then
  mark. A reader of another maker passed headless, in M1.5 on a scratch copy, and on 2026-12-20 through the console, in
  the landing of `84443e6` (note 55); none has yet passed through the window.
- On 2026-12-19, S3's first piece of this repository's own work passed both same-maker readings through the console but
  did not land, and a reading by another maker failed it ([note 55](docs/rebuild/55-own-work.md)). That evening, on a
  build whose `land` press lands, the piece reached ready to land twice, and another maker's reading failed it both
  times. The steward's rule stopped the run after one fix round, with no press. On 2026-12-20 a third round landed it:
  after one fix round sent by a redirect, Delivery landed the piece on the stand-in's press and pushed main. Its
  readings were both on the builder's maker. The same day the product gained a reading that avoids the author's maker
  first (`1426b48`), proved in tests with two makers in the stub, and in S4's third run, with a Codex account signed
  in, through the console, in the landing of `84443e6`.
- The purpose was confirmed on 2026-12-19 (D38). Against it, what is built is the base the goals stand on: the record,
  the gate, admission, copies, proof and landing, the map, plug-ins and the window as a view. The purpose's own loop is
  the half that is missing: a wish that agents take and break down, a question to the person other than a permission
  card, an answer that is kept, a note when work is done, and a way to see and correct what shapes an agent.

| Goal | Where it stands | Its next step |
|---|---|---|
| 1. A team | Work shares tasks out, staffs read-only reviews, splits tasks, wakes waiters and steers subtrees. Nothing staffs work by itself, and a split child lands on its parent's branch, which this repository's land tool refuses, so no split has finished here | [S4](#s4-sustained-use) |
| 2. Agents start the work | Only the person opens and staffs work. The assistant that once took the person's words stays in the tree outside the solution | S4's board, then [S6](#s6-the-door-for-a-wish) |
| 3. Agents assure the quality | Delivery proves each requirement, returns findings for a fix and lands by content proof. A reading avoids the author's maker first, then the earlier reader's, and records a fall-back when it shares either or an avoided maker cannot be named; a Codex account read every task of S4's third run inside Daoris, and `84443e6` was the first landing with Codex readings through the console | [S3](#s3-daoris-carries-one-piece-of-its-own-work), then [S5](#s5-what-a-role-starts-from-and-the-reviewers-ground) |
| 4. Makers complement | Two drivers pass one contract. A session moves between them at a limit, so far against scripted makers only | S1's other-maker half ([dated](#the-dated-list)), S5 |
| 5. Agents are raised | Nothing is kept for an agent beyond the record and the documents. The retrospective exists and has not run on real work | S5's sources, then [S9](#s9-books-and-pulling-an-agent-back) |
| 6. The least input | The only question to the person is a permission card, and its "always" is the only answer kept. Step-ins are counted by hand until S4's piece 10, then read from Records | [S3](#s3-daoris-carries-one-piece-of-its-own-work), then [S7](#s7-the-persons-side) |
| 7. Safety, and the rest | The gate judges every act by the person's cells and keeps its history. Each maker is launched held tighter than direct use: Claude Code without the person's setting sources, Codex refused when the person's home holds an allow rule | S5, then [S10](#s10-the-drivers-second-pass) |
| 8. Steady for a long time | Admission by measured load, recovery from the record, a move at a provider's limit. A restart fails the leased sessions, which are the ones Work starts | S4, S7, [S8](#s8-the-watch) |
| 9. Pulled back | A session can be stopped and redirected. Nothing shows what shaped an agent or lets a line of it be struck | [S2](#s2-the-documents-tell-the-truth)'s marks of whose each line is, then S9 |
| 10. Any project | A declaration per repository, plug-ins, and the map across repositories. A repository is registered from Settings or the console's settings press | S6, [S11](#s11-as-real-use-asks)d |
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
- **The rule for fixes** (the steward's rule). Before real use a finding is fixed only if it can lose work, run two
  agents in one place, or break a limit the person set. A round of fixes is capped before it starts; one that will not
  converge becomes one small design. A sentence confirmed false, or a fault met in real use, is fixed all the same: the
  rule stops speculative rounds, not corrections.
- **"Until it runs end to end" has an end.** It ends when the sentence that ends the surface layer (layer 6) is met in
  full: on a real repository, a person at the window signs an account in, asks in their own words, a real agent builds, the checks and
  a reader of another maker pass, it lands, and that person saw and answered everything through the window. The new
  install then starts clean: a fresh home, workspaces set up again, accounts signed in again (D4). S1, with both its open
  parts done, is that run. Nothing in S2 to S4 waits for it.
- **A view asked for as someone's own** (a design, a review, a judgement) starts from none of its author's instructions and memory (goal 4): a design or a judgement from a purpose-only brief, a review from the purpose and the project's ground (goal 3, S5); each in a room of
  its own and opens with who made it and what it was given. Two designs are laid side by side by a third agent, not by
  the agent that briefed them. Evidence against a designer's choice goes to a fresh room, not back to the same
  session. A view from the author's own maker says so; the product marks its own readings on that maker as
  fall-backs, and a view taken outside the product is marked by hand.

### S1. The loop passes once for real

One change goes from words to a landing with a passing review, run by Daoris, and the run is recorded. Its first half
ran on Claude alone on 2026-12-19, through the console with a stand-in for the person
([note 52](docs/rebuild/52-real-run.md)): the builder submitted from its brief's own start text, with no word from the
stand-in on how; no row read "Unreadable provider response"; and the second run landed with six step-ins. Two parts
are open: the reading by another maker, on the [dated list](#the-dated-list), which passed through the console on
2026-12-20 and is still to come at the window, and the run at the window by the person, which the sentence that ends the
surface layer asks for.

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
changes the record's shape the count and the board are written out as text. A reading avoids the author's maker first, then the earlier reader's, and records a fall-back whenever it
runs on a maker it would avoid, a close reading on the wide reader's maker included. A builder and a reader are written as roles in this repository's settings. Then one small real piece (every later session on a task is given the task's notes) is
started at the console and built, checked, read and landed through Work and Delivery under this repository's own
declaration. With automatic landing off, a person's `land` press on a ready task lands it
([note 49](docs/rebuild/49-layer-5.md#land-after-all-pass)), so a press at either seat lands the piece once it is ready;
[note 55](docs/rebuild/55-own-work.md) records the first run, whose press returned the task to ready before that. From that day this repository's work goes
through the product (D4). The piece is on main through the product: in note 55's third round Delivery landed it on a
person's press and pushed main, after another maker's reading, taken outside the product, failed its first candidate
and a redirect sent one fix round. The proof of the reading that avoids the author's maker first
(note 55's build list, item 16) was built and proved in tests with two makers in the stub, and then met in S4's third
run: Delivery landed `84443e6` with both readings meeting the clause below, read first by a Codex account inside Daoris
([the dated list](#the-dated-list), item 1).

- Goals: 6, 3, 4, 11.
- Proved by: the piece is on main, landed by Delivery, with both readings on record, each read first by another maker
  when one has room and marked as a fall-back whenever it runs on a maker it would avoid; a list of every step the product could not do, which is
  the next build list; the count of step-ins for the piece, by seat and by cause (a terminal command's own act names no
  seat; the answer to its card does, [note 53](docs/rebuild/53-press-seat.md)).

### S4. Sustained use

The board goes on by itself. [Note 56](docs/rebuild/56-sustained-use.md) is the contract, built in ten pieces in this
order: the note; the bound and the reasons; Work staffs what becomes ready; a repository registered from Settings or the
console; starter roles; a quiet writer; a child landing on its parent's line, with the holder steering what it split;
the goal check; unknown lines and tools; the count of step-ins as a reading in Records. Each piece is a root task opened
at the console, and claimed by hand until piece 3 lands; a split child's landing is a press until piece 7 lands. One count bounds a task: three confirmed failures (a set-up
refused, a start refused or expired, a writer that closes without an accepted submission) and it is stuck, with its
reason in one line and the next try's due time on the board; an accepted submission, a split, a resolved wait or a
redirect resets the count; Daoris's own uncertain failure and a close caused by a restart do not count. A failed
set-up says why, and at the review limit Delivery blocks and never abandons. Work staffs what becomes ready in the same
commit as the change that made it due, and `claim` answers there. A restart fails a leased session, and Work staffs a
new writer in the kept copy, given the task's notes; the conversation is not continued. A repository is registered from
Settings or the console, and `open` takes its folder and branch from the registration. Starter roles ship as templates
(a lead, a builder, a reviewer, each with instructions and the doors it needs; the lead may split and wait). A starter
role is taken automatically: the first time a task needs a role and no settings at any scope declare one, the templates
are copied into the person's machine settings with a cast from the signed-in accounts, and the record says so, in the
notes of the task that needed the role and on the settings row; from then on they are the person's, so a new build
changes none.
A quiet writer, one whose turn ends while its task is working with nothing owed, gets
one word, then its holder is asked, and is never stopped. A child lands on its parent's line by Daoris's own hand, and
the holder of a task may pause, stop, redirect and abandon what it split. When a root task settles, a read-only reader
on another maker where one has room reads the wish against the results, with no hold on any landing. What is not
recognised is seen, never broken: a line the codec does not know is recorded and changes nothing in the turn, and a
tool the table does not know is classed "other", in both drivers. A second maker's account has been inside Daoris since S4's third run, so a reading is marked
fall-back when it runs on a maker it would avoid or when an avoided session's maker is unknown; an unknown tool classed "other" still skips the gate
under a role with an "ask" cell until S10 compiles the person's rules into each maker's permissions.

- Goals: 1, 2, 6, 8.
- Proved by: one real run with nobody claiming, after the ten pieces: a lead splits a task, Work staffs the children,
  both land on the parent and the parent lands; the host is ended in the middle of a build and the task finishes
  untouched, by a new writer in the kept copy; a replay of the recorded lines plus one made-up message kind breaks no
  turn; a builder whose turn ended with nothing handed back gets one word, then its holder is asked, with nobody
  watching; a task waiting on nothing shows as stuck with its reason in one line; a fresh home with two accounts of one
  maker signed in runs a first task with nothing typed but the request. Note 55's item 11 is proved in real use (S4's
  second run); its item 21 is proved by whichever later run first shows it, as note 55 says; this proving run comes
  after the ten pieces.

### S5. What a role starts from, and the reviewer's ground

What a role starts from is a list in its settings, each source kept with its origin and hash: the role's own text, the
project's instruction file, the person's environment (the host's own plus and minus names, with the record keeping the
names and never the values), the person's tool servers, the maker's own settings and hooks, and later the books. A
builder defaults to what direct use would load; a reviewer defaults to the project's ground and a second designer
to the purpose alone (its brief), neither to the author's path; every review and design is headed with its list. On Codex a free role runs in the person's own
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

When a second maker has room (Codex has had room since 2026-12-20):

1. S1's other-maker half: the loop with a reader from another maker, which also proves S3's reading that avoids the
   author's maker first (note 55's build list, item 16). One passed through the console on 2026-12-20, in the landing
   of `84443e6`, and met a fault on the way (note 55, item 31); the run at the window by the person is still to come,
   so expect one more fault of the kind the first runs fixed.
2. One real half-done task moved from one maker to the other and finished there, each way. The move has only run
   against scripted makers.
3. Another maker audits the agents' kept rules and memory, as they stand on that day, for any rule wider than the
   person's words. S9's books come later and are audited again then.
4. The same reader rereads the choices behind this order that were settled by judgement, with no code or run to
   settle them.

## Measures

- **Step-ins per wish**, the purpose's own measure (goal 6): every time the person, or a stand-in for them, had to act,
  by seat and by cause. From S3 the seat is recorded on each press; from S4's piece 10 both the seat and the cause are
  a reading in Records (the record door's kind `stepIns`, [note 56](docs/rebuild/56-sustained-use.md#l-the-count-as-a-reading-piece-10)).
  The cause is what the board showed the task waiting on; a press the record can name no cause for reads `none`, and
  the count of those is part of the measure.
- **For each step, the run that proved it**, recorded as a tracked note.
- **Commits to the frozen parts**, each with the failure met in real use that caused it.
- **Lines and findings:** production and test lines against the ceilings, the old lines deleted, review findings and
  defects found later. The ceilings and the test ratio stop nothing: after a while and at a step's end, a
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
- **The rewrite in place,** building and testing the projects a change touches, tests first ([how](docs/rebuild/00-loop-kit.md#tests-for-new-code));
  the old code it replaces leaves in the same change.
- **Each slice:** `node tools/rebuild-checks.ts`, two reviews (close, and wide from another maker; a review from the
  author's own maker says so: the product's readings mark it as a fall-back, a review outside it by hand), then Delivery lands it on a press (`tools/land.ts` where the product cannot yet, recorded as a step-in).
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
