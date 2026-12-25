# 56. Sustained use: the board goes on by itself (S4)

The [earlier S4 plan](../../ROADMAP.md#s4-sustained-use) treated ten pieces as separate root tasks at the console.
That order ended on 2026-12-21. The numbers below identify the original proposals and the evidence for them.
Unfinished proposals are inputs to the [redesign](57-renewal.md). The [run record](55-own-work.md) identifies
what was actually tried. Each decision below carries its reason and the alternative it rejected, except that
[D39](../decisions/D39.md) already holds decision G's rule that what is ready-made is role templates.

S4 addressed goals 1, 2, 6 and 8 of [the purpose](../purpose.md). It drew on [note 55's build list](55-own-work.md#the-build-list-placed)
to consider how the board could keep going without a person claiming each task.

## A. What S4 holds

S4 holds these items of note 55's build list: 1, 4, 5, 7, 15, 18 and 22. Item 8 is held through decision C: a task
at the review limit is blocked, never abandoned. The cheap goal check, which note 55 does not list, is S4's too (piece
8).

- **One maker.** S4's pieces were built on one maker inside Daoris until S4's third run, when a Codex account was
  written into the machine settings beside the Claude account and read inside Daoris (note 55's item 16). With one
  maker's accounts the readings are marked fall-back (item 11), and this note and `ROADMAP.md` say so. ROADMAP's proof
  clause "two accounts of one maker signed in" says it: the accounts are one maker's. Another maker's reading is the
  dated list's, not S4's.
- **An unknown tool.** A tool the table does not know is classed "other". Under a role with an "ask" cell it still
  skips the gate: only a door is always decided, and any other class takes the card's catch, unseen by default
  ([`Driver.cs`](../../src/Daoris.Runtime.Protocol/Driver.cs):76). S4 does not close this. S10 does, when it compiles the
  person's rules into each maker's own permissions.
- **The rule for fixes.** `ROADMAP.md`'s rule for fixes (what binds every step) is the steward's rule. It is marked so.

Why this scope: items 1, 4, 5, 8 and 22 are places where a run in notes 52 and 55 waited for a person, and the
board did not always say why (for item 1 the console refused with `repositoryFolder is read only in Settings`, which
named the refusal but gave no way on). Item 7 refused a pause twice in the first run. Item 18 stopped nothing
(Delivery ran each broken launch again). Item 15 stopped nothing in the earlier runs (copies were removed by hand
after a quit), but in S4's first run unreturned copies filled the disk budget and every new copy was refused; its fix
is in Copies. Their rates are what sustained use
measures, so S4 watches them. The items left out have these homes: 2, 10, 12 and 17 are done, 19 is done in this
repository's role text and S10's for the rest, 11 is done and proved (S4's second run) and 21 is done and proved by the first run of S4's build that shows it, 16 is done in code and proved in S4's third run (the dated list's other half, the window, is still to come), 3 is S5's, 6
is S6's or S7's, 9 is S5's or S6's, 13 is S9's or S10's, 14 is S11b's, and 20 is S8's.

## B. The pieces, in order

The earlier plan made each piece a root task, opened at the console as a test of Daoris itself.
It expected piece 3 to remove the manual claim and piece 7 to automate landing a child on its parent's
branch. The numbering preserves links to the original evidence. The current order is in
[the roadmap](../../ROADMAP.md#the-order-by-goal).

1. This note.
2. The bound and the reasons (decision C).
3. Work staffs what becomes ready (D).
4. A repository registered from Settings or the console (F).
5. Starter roles (G).
6. A quiet writer (H).
7. A child lands on its parent's line, and the holder steers what it split (I).
8. The goal check (J).
9. Unknown lines and tools in the Claude and Codex drivers (K).
10. The count of step-ins as a reading in Records (L).

Why this order: the bound comes before staffing by itself, since a board that staffs what is ready without a bound
retries a failing set-up without end (note 55, third round, about 90 set-ups in 30 seconds). Staffing comes before
the rest, since each later piece is then claimed by the board, not by a press. Registration and starter roles let a
fresh home take a first task with nothing typed but the request. The quiet writer, the landing of children and
the goal check follow, each on a board that already goes on. The codec's unknown lines and the count come last: they
change no run's course.

Three items are watched in the runs, not built as pieces, and each piece's run counts them:

- **Item 7, one version for a steer.** The row's version differed from the task's revision, and two pauses were refused
  in the first run. In the third round a first pause was refused because set-up retries moved the revision, which is
  related, not the same; the bound (C) lessens it. It is fixed if it recurs in S4's runs.
- **Item 15, copies left at quit.** Fourteen and ten copies were left in the finish and third round, and removed by
  hand. It recurred in S4's first run, and the Copies fix is its fix (note 55, item 15): a consumer's copy is returned
  whole, and a task's copy no longer holds back what Copies brought. A run that quits the host mid-build still has to
  show it.
- **Item 18, broken reader launches.** Each one's last lines and its exit code are recorded. The cause was looked into
  in S4's second run (host 1's record; the first run's record was not kept, so its broken launches were not counted
  from the record): a read-only reader began a tool outside its reads, which is the
  launch policy of K. Of reader launches, four of ten broke in the finish and one of five in the third round. Of runs
  of all kinds in the second run, five of 45 on host 1 and ten of 89 on host 2 closed as broken launches, every one a
  reader session (note 55 gives the counts).

## C. The bound (piece 2)

Reference: Orca's `dispatch-completion.ts` (:151-152 and :190-191) counts three confirmed failures per task across
retries. An unobserved start does not count (`coordinator-task-dispatch.ts`, :159-166).

**One count per task.** Three confirmed failures and the task is stuck. A confirmed failure is:

- a set-up refused,
- a start refused or expired,
- a writer that closes without an accepted submission.

Progress resets the count: an accepted submission, a split, a resolved wait, a redirect.

Not counted: Daoris's own uncertain failures (a lost answer, a timeout), and a close caused by a restart (E; the
close carries that cause on `session.closed`). An uncertain failure says nothing of the task.

*Why one count, not two.* Orca counts one. A failing set-up and a failing agent both mean the task gets nowhere.
Rejected: a count of sessions without a new commit, as ROADMAP's S4 said ("stops after two failed sessions without a
new commit"), since it counts no set-up at all, and note 55's third round retried one about 90 times.

*Why "accepted submission", not "new commit".* Note 52's step-in 21 was a writer that made a new commit, got nowhere
and waited with no hand-back. "Without a new commit" would never call it failed. Only an accepted submission is
progress, and it is the fact the board already holds.

**The gap between tries grows.** Built differently from the count above, which did not stay. Work leaves a call that keeps
failing for an eighth of the time it has been failing, a refused copy at least as long as its doubling pause, and never
longer than half a lease (`NextTry` in [`WorkService.cs`](../../src/Daoris.Work.Service/WorkService.cs)). Whether a
refused start is tried again at all depends on the kind of refusal (`RetryAsync` in
[`Calls.cs`](../../src/Daoris.Work.Service/Calls.cs)). The moment is recorded on `task.retrying@1` as `next`. The timer is
set from it. Each outstanding call keeps its reason and scheduled time (`BoardBlocker.Next`) until its own answer.
A reply from a helper leaves the writer's retry alone. The list and the open decision show the earliest recorded time
even when the list carries no task details. They label it as scheduled because the attempt may already be under way.
The standing an agent asks for gives `until` only for a future retry that has yet to go out.
A restart does not wait for it. Kernel timers end there and recovery sends every owed call at once
([`Recovery.cs`](../../src/Daoris.Work.Service/Recovery.cs)). Delivery's own retries (`delivery.retrying@1`)
come within a minute and record a reason without a time.

**A failed set-up says why** (item 5). It keeps the last 40 lines of both output streams, its step and its command,
and names any copy or branch left behind. When this was written
Copies threw with standard error only, and note 55's first run
lost `dotnet restore`'s error that way.

**A stuck task has one reason and keeps its copy** (item 22). A stop released the task to ready, and it offered
`claim` again with nothing to say why. A stuck task is not ready, and the board shows its reason in one line. "Used" means
a copy a previous writer worked in, as `Staffing.cs` means it: it holds that writer's commits and files as it left
them. It is kept because that work is in it, and the exits in decision I (a redirect, or a claim by the person) go on
from it, not from a new copy. This is item 22's case too: a task stuck by failed set-ups has no used copy: Copies
returns the copy that failed before it was held whole, the set-up's output included, and records its removal as
`copies.removed`; the refusal is the failure's own text, and piece 2 builds the naming of any copy or branch left
behind (item 5, see above). Rejected: removing the copy when the task is stuck, which
loses the work the person is to judge.

**At the review limit Delivery answers blocked, not abandoned.** Today it answers abandoned
([`Requirements.cs`](../../src/Daoris.Delivery/Requirements.cs):113-114). The task is stuck (item 8). Abandoning is
someone's choice: in note 55's first run three tries abandoned a task, the work stayed on a branch, and going on
needed a new task. Rejected: abandoning at the limit, since it makes that choice for the person.

## D. Work staffs what becomes ready (piece 3)

Work staffs what becomes ready in the same commit as the change that made it due, inside Effects, as resume,
redirect and the retrospective already do
([`WorkService.cs`](../../src/Daoris.Work.Service/WorkService.cs):289,
[`Dependencies.cs`](../../src/Daoris.Work/Dependencies.cs):101-103,
[`Retrospective.cs`](../../src/Daoris.Work/Retrospective.cs):43-45).

*Rejected:* a separate eligibility pass, called after facts and at start-up. It is a second place that decides
staffing, and the two can disagree for as long as a fact lies between them. One place, in the commit, cannot.

`claim` answers at the staffing commit, as `open` and `redirect` do (item 4). Today it answers only at Started
([`Staffing.cs`](../../src/Daoris.Work.Service/Staffing.cs):63-66), so a slow set-up gave `pressTimeout` (note 55, first and
third rounds).

Four sentences become false when piece 3 lands, and piece 3 rewrites them: note 49's "Idle tasks and unfinished waits
still need a claim when ready" ([49](49-layer-5.md):185-187), its `act.split@1` row's "Claim each separately."
([49](49-layer-5.md):49), `Doors.json`'s "Claim children separately"
([`Doors.json`](../../src/Daoris.Work/Doors.json):77), and the redirect paragraph's sentence that a task "whose
helpers still settle ... needs a claim after the last helper closes, since a helper's close starts nothing"
([49](49-layer-5.md):194-196): [`Board.cs`](../../src/Packages/Daoris.Work.Facts/Board.cs):84-88 clears `Settling` when the last helper
closes, which makes the task claimable, so the staffing rule would staff it. They stay as they are until then, since
they are true now.

## E. A restart

The S4 design ended every leased session at restart. See [note 68](68-unfinished.md)
for the later change for writers waiting for the person. An interrupted writer's close carries
the restart as its cause, and the cause does not count (C). Piece 3 staffs a new writer in the kept copy, given the
task's notes.

The same conversation is not continued in S4. Orca resumes it, but that would change the frozen run's life (the
freeze, `ROADMAP.md`). ROADMAP's earlier "a restart lets Work's sessions go on from their entries" is rewritten to say
this. The task finishes untouched, as the proof asks, by a new writer in the same copy. Since
[note 204](204-the-same-writer-after-a-restart.md) the same writer finishes it.

## F. A repository registered (piece 4, done)

A repository is registered from Settings or the console (item 1). Settings used to refuse `repositoryFolder`, and
note 55 wrote the file by hand in all three S3 runs; now Settings writes it and puts it in force
([`SettingsEditor.cs`](../../src/Daoris.Configuration/SettingsEditor.cs) leaves `outsideRules` on disk).
`open` takes the folder and branch from the registration. The map already has
`Registration(name)` ([`RepositoryMap.cs`](../../src/Packages/Daoris.Map.Facts/RepositoryMap.cs):56), and the record holds the name,
folder and line ([`Repository.cs`](../../src/Packages/Daoris.Configuration.Protocol/Repository.cs):10; the settings key `mainLine` is
parsed at :73).

Why: the first thing a fresh home needs is a registered repository, and S4's proof types nothing but the request.
Piece 4 left `AGENTS.md`'s landing line unchanged ([note 55](55-own-work.md#three-branches)); the current rule is
`AGENTS.md`:86.

## G. Starter roles (piece 5)

Starter roles ship as templates. The original lead, builder and reviewer are joined by the writer and
reader for [ordinary work](57-renewal.md). Each has its own instructions, doors and a description its colleagues read.
The first time a task needs a role and no settings at any scope declare one,
Daoris copies the templates into the person's machine settings (`settings/machine.json`, under `roles`), writing
each copy's cast from the signed-in accounts at that moment, and the record says so: `config.changed@1` carries the
cause `starter`, naming the templates copied, the file and the session that needed the role. The task that session
works shows the names in a note from `service:work`. Work finds the task by the folder the session
started in. A session that works no task on the board leaves no note. Settings shows the same
information until the next copy or refusal replaces it. From then on
the roles are the person's, so a new build changes none and a later build's templates are never copied over them. The
copy is taken where no role is declared, even for a person whose `defaults.cast` already served an undeclared role: the
copied roles then carry their own casts, and the person's file is theirs to edit. Once copied, a role still not
declared is refused as before, while any role is declared. Nothing records that the templates were taken: a prepare that
finds no role declared at any scope copies them, so a person who deletes every role (or writes `"roles": {}`) gets the
templates again, and once any role is declared none is copied. A repository, workspace or room that declares its own roles takes no copy, and neither does a
machine file that already declares roles on disk, whether or not they are in force yet.

[Starters](72-drivers.md) try the person's default cast and alternatives, including drivers that need no account,
then the other ready makers. A role takes the first whose driver can carry it under the rules in force. The reviewer
prefers a different provider from the builder and the reader a different provider from the writer, among those that can
read without writing. With one provider both roles can use it if it can read. A template that no ready driver can
carry stays in the record's `unfilled` list. Other roles are still copied and can hand work only to colleagues
actually present. If an alternative wins, copy its model and
effort even for a second account on the same provider. Clear either field that is absent.
Clear both for another provider with no matching alternative.

The copy keeps to the accounts the person gave:

- A cast names an account only where the person's own cast does. Otherwise `account` is `false`, so work spreads over
  the maker's enabled accounts and moves between them at a limit.
- `cast.next` is the person's own list where they gave one, an empty one included. Without one it holds each other ready
  maker, and a checking role has the maker it checks last.
- A default cast fixed on an account with no `next` stands alone. No other account casts a role or takes over, and a
  fixed account that is not ready leaves the templates unfilled. Where a workspace, repository or room fixes one, the
  templates add no `next`, since the machine's list would apply there too.
- With one maker there is no `next`. A maker signed in after the copy joins a role when the person adds it as a fallback.

The team hands work on through the existing `split`. The lead names the other four roles, the builder itself and the
reviewer, and the writer itself and the reader. These contacts reach the sender's own place.
Each of the three also names the writer and builder [in any project](134-projects-at-the-left.md).
Those three also hold `hand_over`, which is offered only while a `next` cast is left, and `learn`. For the
parts handed out they have `redirect` and `stop` as they have `split` ([224](224-handing-work-on-from-settings.md#changing-and-stopping-what-was-given-out)).

With no ready choice or no machine file yet, nothing is copied, no cast
is made up, and the record says so once each time the service starts (what it has told is not kept, so a restart says it
again): the same fact names the templates left `unfilled` and gives one reason: no ready account is signed in, or those that
are ready cannot take a role as the settings stand. The task's note says so, and the settings row shows it. A copy that fails before its write (reading the machine file) is not said, and the next prepare takes it
again. A copy written but not yet read back leaves its roles on disk, so the next prepare takes none again, and the next
successful reload tells the kept `starter` cause. If an earlier write's
cause is still held for want of a read, the copy is told by its own record beside it. The
copy says which doors each role has and leaves what a door is to whoever serves it, so a later build's description
reaches a role copied before. The same doors can be given to a role the person made, and are refused to it until then
([224](224-handing-work-on-from-settings.md)). Only the lead may `wait`. The reviewer holds only the two every role holds by build (`hand_back` and `status`, which are the OS's own calls, not a
template: [`BuiltIn.json`](../../src/Daoris.Configuration/BuiltIn.json):3-15). No door holds the reviewer from committing:
that is its instructions alone. The code is
[`Starters.cs`](../../src/Daoris.Configuration/Starters.cs), taken in
[`ConfigurationService.cs`](../../src/Daoris.Configuration/ConfigurationService.cs)'s prepare through the settings
writer a write uses, and the preview shows the copied values with the machine file as their origin.
The [starter writer and reader](67-recall.md) also receive the record tool for consulting earlier work.

Why templates, not built-ins: a built-in is one fixed way for every repository, and a template is a start the person
changes. Why taken by itself, not by a press: a fresh home takes a first task with nothing typed but the request (F).
With one maker's accounts the cast is of that maker, and the readings are fall-back (A).
The contacts copied to an existing home remain the person's to change in Settings.

## H. A quiet writer (piece 6)

A writer, of a root task or of a split child, whose turn ends while its task is working, with no wait, no hand-back
and no outstanding ask, gets one word. If its turn ends so again, its holder is asked: the parent task's holder for a
split child, or the person for a root. It is not stopped.

Reference: Orca's `worker-turn-stop-wording.ts` (:11-13, :40-43, :193-196) continues once, then escalates, and leaves
an agent idle on purpose alone.

*Rejected:* stopping the session after the second end, since a stop loses a turn that may be merely slow to speak; and
a 30-minute silence bound now. No run has met a hung turn, and that bound is S8's.

## I. A child lands, and the holder steers (piece 7)

**A child lands on its parent's line by Daoris's own hand.** A child's branch is the parent's copy branch
([`Dependencies.cs`](../../src/Daoris.Work/Dependencies.cs):13 and :20-21). Today Delivery holds it for a press, and
this repository's land tool refuses any line but main ([`land.ts`](../../tools/land.ts):53), so no split has finished
here. Why Daoris's own hand: a person's press for every child is the step-in S4 removes (goal 6).

The piece starts with a short design pass on how Git behaves when a line checked out in the parent's locked copy is
moved. The result is recorded in this note before code.

**The holder of a task steers what it split.** [Note 62](62-correction.md) gives the holder
the use of pause, resume, stop and redirect on descendants through its role's tools. The note
names the session as author. A lead needs to be able to direct what it handed out (goal 1).

**A stuck task's exits.** The person and an authorised ancestor's holder may redirect, pause or stop it.
The person may also claim or abandon it. The built-in status tool confers no power to abandon a different task.

## J. The goal check (piece 8)

When a root task settles, the retrospective path
([`Retrospective.cs`](../../src/Daoris.Work/Retrospective.cs):11-46, which already opens and staffs a read-only reader
in one commit) opens a read-only reader, on another maker where one has room. The reader reads the root's brief
against the results, and writes any drift into the task's notes and the person's list. It holds no landing.

*Rejected:* a declared reading before landing. It could hold a landing, but it reads a child's brief, not the wish, and
a child can meet its brief while the wish goes unmet.

## K. Unknown lines and tools (piece 9)

A line the codec does not know is recorded and changes nothing. A tool the table does not know is classed "other", in
the Claude and Codex drivers, except in a read-only launch, where the launch policy decides first. Claude classes an unknown tool so
([`Tools.cs`](../../src/Daoris.Driver.Claude/Tools.cs):69), and a Codex item of an unknown kind is classed so too
([`Acts.cs`](../../src/Daoris.Driver.Codex/Acts.cs):116). Each codec checks the kind of a line or notification
before any session, thread or turn check, so one it does not know is `Malformed` and changes no state; a Codex server
request of one is also answered once with an error, its id reserved like any other's. Why: a
provider's new message kind must never break a turn (the proof replays the recorded lines plus one made-up kind: for
Claude in the driver's run tests, for Codex in the capture replay of `Daoris.Capture.Tests`). The gate gap for
"other" is A's, and S10's. In a read-only Claude launch a tool outside its reads and
the offered doors ends the launch, and in a read-only Codex launch a request the schema names as an approval does: that
is the launch policy, not an unknown kind.

## L. The count as a reading (piece 10)

The count of step-ins is a reading in Records: the kind `stepIns` of the record door, beside notes, findings and the
rest. Each note carries its seat ([`Board.cs`](../../src/Packages/Daoris.Work.Facts/Board.cs):13), and Records already folds a Board
for task history ([`TaskHistory.cs`](../../src/Daoris.Work/TaskHistory.cs)). Why there: the count was kept by hand in
notes 52 and 55, and the measure (goal 6) asks for it by seat and by cause.

**A new kind of the same door, not a second reader.** The fold that gives a task's history already holds the board as it
stood before each fact, which is what a cause is read from. A second reader would fold the same facts again and could
disagree with the first. The kind takes the door's repository, task and interval as notes does; each entry is the
history entry of the change, with its seat, and carries `stepIn` (its verb, its cause and a text); the page carries
`counts` (`total`, `seats`, `causes`) of its own entries, so a total over several pages is the sum of the pages'.
The console and the window read it through the `record` press (on a task's row, or on `home` for the whole repository),
and a run's press count is the console's reading, not a list kept by hand.

**A step-in is a change to a task that carries a seat.** Only a root window-service request names a seat
([`Services.Seat`](../../src/Daoris.Configuration/Services.cs)), so a session's or a service's change never carries one.
The facts that are a person's press, by the verb they read as: open, retrospective (an open whose source is a settled
task; its cause is the request too), split (a child the person opened), claim (the staffing fact), note, pause, resume,
stop, redirect, land (the checking fact), abandon, wait. A claim's staffing fact now carries the seat as the others do
(that is record version 33, and the record is version 34 now; a home from an earlier build is purged, D2). The started fact that answers a claim carries it
too and is not counted: it is the same press. A retrospective's own staffing fact carries the seat and a text, and is
not a claim: only a staffing fact with no text is. A press that changes nothing leaves no fact and no entry. The unit
is a change to a task, not a press: a split of n children is n entries, and a pause, stop, resume or redirect of a
subtree is one per task it changed. A person's `status` press other than abandon names no verb and is not counted.

**The cause is read from the board as it stood before the fact**, never typed. In this order, the first that holds:

| Cause | Read from | Why |
|---|---|---|
| `request` | an open (or a retrospective) | the request itself is why the task exists |
| `direction` | a redirect; its text is the entry's text | the person's own direction needs no other cause |
| `person` | the task's status was `person`; the text is Delivery's note on why | the board showed it waiting on the person's decision, so any press at it answers that |
| `unstaffed` | a claim while the status was `ready` | a ready task no one staffed |
| `readyToLand` | a claim or a land while the status was `readyToLand`; the text is the pin's hold (`disabled` for autoLand off, `missing` for no land command) when it has one | the task waited to land and the person did, or sent a writer back |
| `paused` | a resume | the task was paused |
| `words` | a note; the text is the note | the person's own words, with nothing the board showed |
| `none` | the rest | the record holds no cause |

A task stuck by the bound (piece 2) will have a status of its own and its one-line reason; its cause is that status and
the text is that reason, added to the table where the status is.

**Presses with no cause the record can name:** pause, stop, abandon, wait and a split opened by the person, unless the
task was waiting on the person. Why they are `none` and not guessed: the board shows what a task waited on, not why
the person stopped or divided it, and a reason read from anything but the record would be typed in disguise. A
cause the board does not hold (a session's failure the person read in its transcript) is `none`, and the count shows
how many presses that is.

## The proof

The earlier plan proposed one run with nobody claiming and the readings marked as A describes.
These are the cases that run was meant to exercise.

- a lead splits a task, Work staffs the children, both land on the parent and the parent lands;
- the host is ended in the middle of a build and the task finishes untouched, by a new writer in the kept copy (E);
- a replay of the recorded lines plus one made-up message kind breaks no turn;
- a builder whose turn ended with nothing handed back gets one word, then its holder is asked, with nobody watching;
- a task waiting on nothing shows as stuck with its reason in one line;
- a fresh home with two accounts of one maker signed in runs a first task with nothing typed but the request.

Item 11 was proved in real use in S4's second run, and item 21 is proved by whichever run of S4's build first shows it (each piece is its own root task
and its own run; this proving run comes after all ten), as note 55's Left to run says. The first run made the branch `daoris/304-307` at main before its first open, but its first copy was `daoris/309-321` (a copy's name is the open's and the claim's record sequences, unknown before the presses), so item 21 is not proved yet.
