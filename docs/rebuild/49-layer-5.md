# 49: programs, plugins and the work flow (D34, D35)

[Named text](66-materials.md) can accompany the brief at opening and the words on a redirect.
Work keeps each source under its name and replaces just the entries supplied with a change.
A writer joining later and the independent reader receive the current versions alongside
the request. The person can see the name, version and text in the task.
Layer 5 takes the person's words to a change proved on the repository's line. Each service is a
[charter member](39-configuration.md#rules-and-the-charter) with its own
[taking group](40-bus.md#consumers-and-groups). It folds its facts, asks the others on the
[bus](36-microkernel.md) and never reads their state. A restart recovers work by its
[request key and committed facts](43-once.md).

Give each new service a `Service` declaration in its module. Include it once in
[Wiring.Compose](../../src/Daoris.Host/Wiring.cs). The host gives the charter to the kernel
and the same composition to configuration. It attaches every member on open. Start the
service with the handle under its declared name. Its publications and direct notices belong to it
alone. Its requests stay callable under the caller's permissions.

## Work

[Work](../../src/Daoris.Work/WorkService.cs) owns each repository's tasks and starts their
[sessions](41-runtime.md). Home can start a session directly outside the home's managed
`copies` tree. Work, Records and [Home](46-thin-window.md#one-stream-of-rows) fold
the same public [task transitions](../../src/Daoris.Work/Board.cs). A transition anywhere in
a tree brings its root to the front, in bus order even at one clock reading. Each parent
precedes its children, which stay in split order. Expand a task for its brief, candidate,
requirements and recent attributed notes. Page through [history](#reading-the-record) in
admission order. Expand a check for its output or a
reading for its verdict, findings, reader session and model.

### Plain work

The person's words and materials are enough. `open` with only a `brief` (from the window's task form with every other
field empty, or from an agent) is plain work: no repository, registration, branch, commit or checks. A title left out is
the brief's first line; a role left out is `writer`. Opening it is the request, so it staffs at once: Copies gives it a
room (above), and the writer starts there with the brief as given and the person's redirections in order, told to hand
back the result itself. Its `hand_back` text is the draft (`result` on the task's row). A writer can use
`status` on the work it holds. A session cannot use another task's identity to report on that work.
The person can read a task's history from the window or console. With the
[`record` tool](#reading-the-record) a writer or reader can look up
[earlier work in the project](67-recall.md) without a repository.

Work then seats one reader in a room of its own (never the writer's, whose notes and earlier drafts stay there), read-only,
under the role `reader`, avoiding the writer's session: Runtime
takes the role's casts in order and picks the first of another maker, else discloses a fall-back. The reader is given
the request, the changes in effect, the draft and any shared [project guidance](61-learning.md).
For a claim about recording notes, Work confirms the
current writer's actual note entries whose entire text already appears in the original request or the draft,
in the order recorded. The writer's role instructions, other notes and process stay in its room. The reader
hands back `{"verdict": "pass"|"fix", "findings"}`. `writer` and `reader` are ordinary roles in the person's settings (a
first-use home gets them as starters, the reader preferring a different provider from the writer, beside the project starters);
a repository's roles (this one's `builder` and `reader`) apply only to work in that repository. A pass sets the outcome
`done`, gives the room back and shows the text, its writer, the reader's session, maker, model and effort, and how many
of the person's changes were in effect when it was written. The pass needs the evidence a project's reading needs, judged by
Delivery's one `Judge`: the run that handed back exited cleanly and uninterrupted and names its model and family, so a pass
from an unclean, interrupted or incomplete run waits on the person with its reason. A `fix` with the same whole evidence
goes back to the writer's role once when the session that wrote the draft was opened with its role's `reviseOnce`
([note 39](39-configuration.md)) and the task is not paused: a new writer of that role starts in the same room with the
request, the changes, every part's reply, the findings and the whole draft it is correcting, and a new reader reads the
corrected result against the request alone, never the earlier draft or findings. Work tells the reviser what the next
reader will see. The review history stays in the record unless the person asks for it. That is one revision for each set of the
person's changes in effect: another attempt, a restart, another writer or another delegation does not renew it, and only
the person's next change does. Anything else, including a second `fix`, a role without the setting and a reading that
failed, waits on the person with the findings, which the next writer's start carries, or the reason it was not read. A done task still takes a redirect: it is
the same request, written and read again in a new room, and its history keeps each draft handed back and the verdict on it.

A redirect during a reading stops that reader and restarts the writer with the change. Only the verdict on the
current claim counts. Stopping during writing, reading or the start of a replacement writer sets
`stopped` and gives the room back. A later claim takes a new room.
When the host restarts, a writer who has finished a turn and is simply waiting
for the person can [stay with the task](68-unfinished.md). The task keeps its
room and its writer. Sending a reply there continues the conversation and adds
the person's words to the brief the independent reader will receive.

For an interrupted session whose lease ends, Work waits for the writer
and its helpers to finish. It can then replace a lost writer in the same room or checkout,
keeping the request, notes and any commits. The new submission still goes through the project's
checks. A lost reader of plain work gets another reading. Each replacement is automatic at most
twice. A stop or pause still holds and a failure recorded before the interruption stays a failure.

For a replacement, Work gives Runtime the previous writer's session number. [Runtime](41-runtime.md)
knows whether an agent handed this work on and which model took it up. The note stays with the
writers. A second restart can follow the same transfer. The person's request, answers and the
independent reader's brief remain separate from that note.

The task shows the replacement or the reason work could not continue. This includes another
lost writer after the bound, two identical refusals of an automatic start and a refused reader
or room. Two identical start refusals also answer a manual claim. A failed send or a lapse
of the service deadline can still retry while the claim lasts. The draft remains available.
A change while paused waits for a resume, including while the old reader is stopping.
After approval, both the new writer and the reader get the
previously approved text for reference. The writer's private notes stay in its room.
If three attempts to return a reader's room go unconfirmed, the task cannot count as done
and its findings identify the room.

A redirect while Delivery checks a project's submission cancels that job by the stop's path: its late conclusion is folded as
`redirected` and the writer starts again in the same checkout with the change. A landing that already happened stands, with
a note that the change was not applied.

Every role is given `status` and `hand_back` before any settings file, as Configuration's
[built-in doors](../../src/Daoris.Configuration/BuiltIn.json), so a writer can submit on a fresh
home. A setting can refuse either (`"status": false`) or redeclare it
([note 39](39-configuration.md#the-settings)). Use the other declarations in
[Doors.json](../../src/Daoris.Work/Doors.json) in the settings of a role that should see them.
Choose the doors and permission cells there. Each description and input schema goes to
the agent. Work checks the same schema on the bus. Broadcast the request with a deadline,
a fresh key per operation and the JSON object as the body. Retry with the same key.
`act.done@1` carries the resulting task or list as JSON in the reply text.
`runtime.refused@1` gives the reason. Work checks the repository named by the request
or the task against the session's stamped `place`. A session can act on its own ordinary task.
A lead with a steering tool can direct work it assigned across projects. The window can reach every board.

| Door | Arguments | Result |
|---|---|---|
| `act.requirements@1` | `repository`, `folder`, `branch` | Preview the committed destination head and Delivery's checks at that head for the person. |
| `act.open@1` | A `brief` with optional `title`, `role`, `workspace` and registered `repository`. A supplied folder or branch must match the registration. | The opening sequence identifies the task. Equal titles are independent. The first line supplies a missing title. Plain work starts immediately with `writer` by default. A repository supplies the folder, source branch and default workspace. Its default role is `builder`. It opens ready unless the person's [Start work](64-initiative.md) press includes the start. The agent door has no start argument. |
| `act.retrospective@1` | `repository`, `title`, `role` and either a settled `task` or an interval and checkout [as below](#running-a-retrospective) | A read-only task already in `staffing`. Its `retrospective` field is the source query. |
| `act.board@1` | `repository` | The lines working in that repository, including assignments received from elsewhere. Each task gives its `parent`, `part`, `children`, predecessor `after`, outstanding `waitingFor`, status, holder, notes, candidate `commit`, `requirements`, `landings` and `delivery` outcome. |
| `act.claim@1` | `task` id | Starts the task's role in its copy. The new session holds the task. Claim a task in `readyToLand` or `person` again to revise or resubmit it. |
| `act.land@1` | `task` id | A person may resubmit the checked tip of a held `readyToLand` copy to Delivery, which lands it once ready even with `autoLand` false. Work checks the revision displayed by the window and starts a fresh claim. |
| `act.status@1` | `task` and optional `status` | Read the task, or report `working` or `abandoned`. Sessions report on their own live claim. Abandonment is final for the holder. The person can also abandon a ready or waiting task without a holder. |
| `act.note@1` | `task` and `text` | Append the words verbatim. Configuration's [service identities](../../src/Daoris.Configuration/Services.cs) identify the author from the kernel's sender stamp. |
| `act.split@1` | `task`, nonempty `children` with `title`, `brief`, `role` and optional `workspace`, `repository` and `create`. On the same line, optional `tasks` and `ordered` | Open children together in input order. Start delegated colleagues automatically. Claim same-line branches separately. |
| `act.wait@1` | `task` and optional nonempty array `tasks` of ids | Wait for the named tasks on the same board or, by default, direct children on this line. Return the task immediately. Plain work cannot wait. |
| `act.pause@1` | `task` and optional `subtree` boolean | Stop the work and hold it against new claims and edits. |
| `act.resume@1` | `task` and optional `subtree` boolean | Lift the pause and start fresh sessions for interrupted writers whose tasks are ready. |
| `act.stop@1` | `task` and optional `subtree` boolean | Request a stop for each selected writer and cancel pending starts, checks and landings. Release any pause. Return the affected tasks. |
| `act.redirect@1` | `task`, `text` and optional `subtree` boolean | Offer the caller's words to the selected sessions and keep them whole for later starts, which also carry the task's other notes within a bound. Start a writer again for each selected task its last writer left ready, ready to land or with the person, unless paused or settling. Return the affected tasks. |

On `status`, `note`, `split` and `wait`, writers and helpers can omit `task` for their own claim.
`status({})` therefore finds the task even when another one has the same brief.
The kernel stamps the sender. A note admitted during the claim keeps that association
even if Work replays the writer's end before taking the note.

- **Copy per task.** First staffing takes a checkout. Later sessions, including fixes,
  reuse it across stops, failures and restarts. Cancelling the first claim before a start succeeds returns its unused copy.
- **Claim per session.** An accepted start holds the task until that session closes or
  stops. Helpers can delay the next writer or the return, never the release of the claim.
- **Return per task.** Writers commit on the task branch, then call `hand_back`. A root writer
  closes successfully only by calling `hand_back`, and that close is its submission: it leaves the
  task `checking` without a holder. Its start text ends with that instruction and the `status`
  door's description says it too. A `hand_back` before every child settles or while the task
  waits submits nothing and releases the task with a `service:work` note saying why. A writer
  whose session ends any other way, unless the person stopped the task or a restart
  [took it](#plain-work) within the bound, releases it with a note
  saying nothing was submitted and any commits stay in the checkout. The note's action `ready`
  keeps it on the board and out of the brief that splits and dependency analysis read. The next
  holder's start carries it like any other note with words, within the bound: if the newer notes
  leave no room for it whole, it is left out and counted. It is a short fixed text, so it is never
  the note that is cut. It is not always carried, as a redirection is, because a reason that
  old is history, not a direction. Wait for the last helper before
  submitting the branch. Keep the copy through fixes. Only a proven landing or abandonment
  makes a used writer copy `returning`. A retrospective returns its detached copy on handoff
  or abandonment. Copies' first acceptance suffices even with cleanup pending.

One reader orders staffing against other edits. A `staffing` task excludes a second
claim while other tasks can proceed. Name the checkout by task id and claim request
sequence. A new checkout needs that distinct branch name because Copies
retains branches without a landing proof. Record the copy before starting with its path and occupant id
as folder and lease. Only Work can start a root there. Failure, Stop or a close without
a finish releases the claim. The task stays waiting if dependencies remain and otherwise
becomes ready. Cancelling a later claim keeps the existing copy.

Work's reader never awaits another service. Only Work [tracks](../../src/Daoris.Work/Dispatch.cs)
copy leases and the [calls](../../src/Daoris.Work/Calls.cs) it owes to Copies, Runtime or
Delivery. A copy, offer, clearance or retry leaves the board order and history unchanged
unless Work adds a note. A new staffing failure reason gets a note alongside the retry.
After a commit, Work reads its watch through the last change before serving another call.
Delivery can record a check between a request and Work's commit. Folding both on the watch
keeps the check, steering notes and subtree revisions in the same order as Home and replay.
Calls, settlements and dispatches encountered along the way keep their inbox order, so a
queued stop still runs before the dispatch it cancels.
Only a call the watch already deferred for helpers goes out on the last helper's close. The
reader takes answers and kernel notices in bus order while the claim renews beside it.
A refusal, timeout, unread request or failed send leaves the call owed. Work records
the retry with a timer, then sends with a fresh deadline and key. The first failed
offer to a session adds a note naming the session and reason.

Commit a change with its answer. Replay rejoins an outstanding call by its recorded
key so an accepted request keeps its answer. An interrupted caller's claim can recover a take
or start already sent. It cannot initiate a new one. A committed start owns the task
even if the caller withdrew. An unused copy's return leaves the task ready. A new
kernel refuses stale starts. [Runtime](41-runtime.md) decides which sessions can keep waiting.

Put standing repository and role instructions in the [settings block](39-configuration.md#the-settings).
The separate [learn tool](61-learning.md) carries experience across assignments. A task note stays
on its own task. Work selects current lessons for the project and the writing role at start.
Readers receive only the project guidance. Runtime pins those versions outside the brief.
At start Work sends the task's brief followed by later directions in the order received, with what the person said to
the task's writer in its own session as an ordinary message. Work and the window fold such a message (`context.entry@1`
of kind `message` from the person to the session that holds the task) onto that task as the person's note naming the
session, and its history records it, so whoever writes or reads the request next has it and the person is not asked
again. It is not a change of the request: parts out are not made stale by it. Work's own words to a session (a
redirection among them) are already on the task and are not folded again, and what the person tells a part in the
part's session, or a reader, stays with that part or reading. A message sent before the claim is on record, or to a
session no task holds, stays in that session alone.
In a fix it also sends the notes, including Delivery's findings. That is the start brief; splits and
dependency analysis, at every start and at submission, read it alone, from the task as the board holds it
when they run, so a retried start includes directions that arrived since the call was recorded (a retried
`delivery.prove` resends what was recorded at checking). A redirection, and in a fix a
note or a finding, that names a mapped surface therefore widens the affected repositories; the notes
a later start adds beyond the start brief never do. The first start sends the start brief alone. Every start after it, once a session has held the task, sends the start
brief whole, so no redirection is dropped or cut, and no fix finding while the task's delivery state is
`fix`. Delivery's findings outside a fix (a `blocked` or `stale` note) are not in the next start brief,
since the next staffing resets the task's delivery state; a fix finding followed by one of them loses
the state the same way. Such notes are carried like any other note, within the bound, and can be left
out and counted or cut. Once a later submission returns `fix`, the start brief carries every note
without an action whole, the old `blocked` or `stale` one included. They are not always carried
because a finding of an earlier check is history once a later one has run. After the start brief come the task's other notes
that have words (not redirections, not those the start brief carries, not Work's own staffing and
retry notes), each with its author, oldest first, the newest kept within 8000 characters. One line
says how many older notes were left out. Only the newest note, when it alone is over the bound, is
cut with a mark; an older over-long note behind a kept newer one is left out and counted.
Each start appends dependency coverage and affected repositories selected for that brief.
The first successful preparation pins the instructions and brief separately, ahead of
any early messages. Moves and resumes
keep the recorded instructions, and helpers inherit them with a brief of their own.

From the frozen Work ledger keep the separate title and verbatim brief so a label never
changes the agent's input. Keep folding ordered facts so replay and live views agree.
The bus supplies the record, order, sender and request keys. Its taking group replaces
the file lock. Configuration and the runtime already own permission questions, casting
and session life. Views and Page own the rows and catalogues. The old file logs, ports,
holder runner, panel and review policy have no remaining job here.

### Splits, waits and steering

Split or wait on an unpaused ready or working task that is not being stopped. Sessions can do so only on their own claim.
On a repository task, children without an explicit workspace or repository share the same line.
Other assignments go to a colleague as described below.
Each child gets the parent's repository, workspace and main checkout. Its source line
is the parent's copy branch at split time, or the parent's source branch if it has no
copy yet. Copies resolves that branch at first staffing. Commit work the child needs
before its claim. The child's id joins the split request sequence and one-based position
with a dot. Its brief keeps the parent's brief and directions verbatim before the child's
own words. Each child gets its own copy, claim and return.

By default siblings are independent. With `ordered: true`, each child after the first
waits for the previous sibling in that split. Abandoning a blocked sibling leaves the
next one waiting on the earlier unfinished work. Both kinds of wait use the
[same dependencies](../../src/Daoris.Work/Dependencies.cs), so a named wait that
would close a cycle through an ordered sibling is refused. A child can also name existing
tasks on the board when splitting. Include the parent's obligation to finish its children
in the cycle check. Refuse the entire split if any proposed dependency leads back to the parent.

A [delegation](63-across.md) sends a colleague a brief under the receiving project's settings.
A lead may name specific materials from its task in that assignment. Work takes them as
they stand at the handoff. Each later direction carries its own versions, including
when several arrive before the colleague starts. A reply names the versions used
in the returned draft, even if another change came while that draft was landing.
Within a shared line, children inherit the originals unless the lead selects a subset
or supplies an empty list. A change to the lead still follows the usual redirection rules.
The target combines role, workspace and optional repository as described in [configuration](39-configuration.md).
Under [D50](../decisions/D50.md), a part can request `create: true` for a missing repository
in an authorised workspace. [The first issue](65-origin.md) follows that assignment through setup and delivery.
It starts automatically. The lead waits for its assignments and can yield the seat while they run.
An ordinary reply goes back to the lead and is checked with the whole result. For a plain request the
independent reader can also see the [answers behind that reply](71-relay.md). Follow only completed
delegations that still answer their immediate lead's input, excluding late landings. Keep the link to
the assignment each answered. Private working notes stay with their author. A repository assignment keeps
its own copy, checks and landing requirements. Its outcome goes back to the same lead. A failure or stop
also has to release the wait. The last return lets the lead continue with the evidence from each colleague.
Work sends a live holder the replies to its assignments with `delivery=next`. A direct change
can also reach a running turn. Work matches the message to its offer by operation key, then
the driver's receipt or the next turn's input by entry number. A close before delivery yields
the seat. This applies to a repository assignment too. The next start gets the replies and
changes once the previous writer's helpers have left the room or checkout.
A part's reply identifies its latest direction and carries the number of
changes the lead's request had when the part answered. One answered under fewer changes than the lead
now has is marked as given before the latest change, whenever its room came back. Changing, stopping or abandoning the request
stops the parts still out, those that yielded with parts of their own included. Pausing a part keeps its room if it
has one. Its lead still waits for its answer. Resume starts the part again. Stopping a part on its own wakes its lead
when all replies are in. The person or an authorised lead can change one outstanding part directly.
Changing the lead's request instead affects every part. A stop of a lead that
yielded, still waiting or woken while paused, ends it at once and gives its room back.

A hand-off moves the work on, or the split is refused (`unmoved`), opening nothing, and the refusal says what to do
instead. A request has words and named files for a role in a workspace and optional repository.
After a redirect the latest direction supplies the words. Work compares the words, file names
and file contents exactly, regardless of file order. Different material can change the answer
even if the question stays the same. Repeating a request within a list refuses the whole list.
A part cannot repeat an assignment already on its chain. The question, files, role and place must
all match one assignment. The same desk may have another job on the chain and still take this question.
A paused part still owns its request. A lead cannot hand out the same request while it
is out. Once answered, it can go out again if the person speaks on the task or someone redirects it.
An assignment that landed without its latest direction still owes that change. The lead can send it again.

A task settles when it is unheld and finally `done` or `abandoned`. A report, a
failed attempt or a copy still returning cannot wake its dependents. A wait on
already settled work returns immediately. A partial wait names only unfinished tasks.
Yield whenever the reply says `waiting`.
The task cannot be claimed while waiting, and a `hand_back` then submits nothing. Each settlement removes
its id from outstanding waits. The last one commits `task.woken@1` with the settlement
and records an offer for a live holder unless that holder is stopping. An unheld
waiter becomes ready, a held one returns to working. Retrying the offer or replaying
the board cannot create another wake. A later wait for an ordinary task names the task that
settled, even when the same writer previously waited for delegated replies.

The person can pause, resume, stop or redirect. The [holder of an ancestor](62-correction.md)
can use whichever of these tools its role permits. Each selects one task unless `subtree: true`
includes its current descendants on the same line. A lead can steer a delegated part directly.
Skip tasks already settled or returning. The window sends the
previewed task's latest subtree sequence as the `tree` attribute. Check it on Work's single reader
before committing the batch. A competing steer based on the same picture gets a refusal. Home
credits the caller on the steering notes. Work sends [`session.stop@1`](41-runtime.md#the-persons-verbs)
to each selected root session, whose runtime ends the helpers. Stopping preserves
the task, its dependencies and any used copy. The stop withdraws outstanding offers,
takes and starts in the same commit. If the checkout already arrived, return it unused.
If the start already succeeded, send the stop to its new holder.

Pause uses the same stop and records a hold that survives replay. Keep the underlying status,
dependencies and directions. Allow notes and new directions during the hold. Resume can lift a
hold after the writer, its helpers and any cancellation have settled. While helpers still use
the checkout, omit that task from Resume and withhold Claim. Other eligible tasks in the
subtree can resume. The last helper's close updates the affected subtree revisions.
A stopped session has lost its lease,
so a ready task that had a writer or pending claim gets a fresh automatic start. Each staffing
fact supplies a separate claim number even within one subtree. Idle tasks and unfinished waits
still need a claim when ready. Stop releases the hold without restarting.

For a redirect, Work sends the exact text to the holder and each live helper through
`session.say@1`. The runtime credits `service:work` in the transcript and to the agent.
A task with no holder whose last writer left it `ready` (released or stopped), `readyToLand`
or `person`, and that is neither paused nor settling, gets a fresh automatic start as Resume gives one,
in the same commit as the note, with its own claim number. Its start brief carries the redirection,
and `land` is not offered while it works. Every other task keeps the words for its next start: one in
checks, waiting or paused, one no writer has held, and one whose helpers still settle, which needs a
claim after the last helper closes, since a helper's close starts nothing. The Work reply confirms the request. The runtime owns the [offer and queue](41-runtime.md#mid-turn-offers)
and the driver owns [live steering](45-codex-driver.md#steering). Keep
[`ask` and `hand_back`](41-runtime.md#inputs-between-turns) unchanged. Agents
have no `say` door. A stop during checks withdraws the submission and publishes
`task.cancelled@1` for that claim in one commit. If acceptance raced withdrawal, Work
collects the recorded answer. Once accepted, the task stays in `checking` until Delivery
records `delivery.finished@1`, including across restart. No new writer or abandonment
can take the copy meanwhile. A proven landing returns it. Otherwise a stop leaves it
ready for another claim without starting a fix.

### Admission and accounts

Moved (2026-12-19): which session or program runs on the measured machine is [note 50](50-admission.md), which
account a session takes is [note 44](44-limits.md#which-account-runs), and how sessions at a limit share one probe is
[its hold and wake](44-limits.md#hold-and-wake-once).

## Copies

[Copies](../../src/Daoris.Copies/CopiesService.cs) manages local repository creation,
worktrees, saves and the disk budget for temporary copies. Use
[CopyClient](../../src/Daoris.Copies/CopyClient.cs) on the caller's handle.
Requests answer `copies.done@1` with the result or `copies.refused@1` with the reason.
A creation key identifies one checkout attempt across restarts.

| Request | Input | Result |
|---|---|---|
| `copies.init@1` | Local repository name as subject and the initial `daoris.json` as body | Folder of the [new repository](65-origin.md) with its first commit on `main`. A retry with the same name and original declaration finds it again. The repository stays under `projects/` after the worktree returns. |
| `copies.take@1` from Work with an empty repository and branch | Task id | A [room](#plain-work): a folder of its own under `copies/`, its identity recorded, no Git. Returning it deletes that folder, bound to the identity |
| `copies.take@1` | Main checkout in Hal's path form, task id, local source branch and optional `detached` | A locked worktree at the resolved tip, detached for reading or on a new `daoris/<task id>` branch for writing, or `daoris/<task id>.<n>` with the least free n from 2 when a branch holds that name or one under it |
| `copies.candidate@1` | Main checkout, task id, task `branch` and destination `line` | Candidate commit and tree, destination head and the declaration read at that exact head, null when absent |
| `copies.proof@1` | Same fields plus the full commit id on the named branch | A separate locked worktree detached at that commit. Returning it leaves the source branch alone |
| `copies.inspect@1` | Held proof id as subject and destination `head` in the body | Cleanliness, patch from the merge base and stable patch id, or the reason the proof could not be verified. Only the holder can inspect it. |
| `copies.browse@1` | Folder and identity, optional copy id, destination and expected blob ID, relative path, mode and page | A live folder, file, preview, changed paths or patch page with its version, or an explanation |
| `copies.blob@1` | Folder as subject and the result bytes as a live attachment | Git blob ID of those bytes |
| `copies.prepare@1` | Delivery names Work's held copy as subject and supplies `commit`, `head` and merge `rules` | Prepared commit and tree, a moved line, a referral to the person or the result of comparing the change |
| `copies.landed@1` | Delivery names the same copy, prepared `commit` and original destination `head` | Ancestry or content proof against the current line with its head, diagnostic and conflict paths |
| `copies.settled@1` | Delivery names a copy after withdrawing preparation | The single Copies reader has finished the preceding work, including Git shutdown |
| `copies.return@1` | Occupant id from either lease | Release with cleanup pending. A repeated return reports the last save ref, ignored paths at risk and any pending reason, and retries unfinished cleanup |
| `copies.usage@1` | `{}` | Bytes held, budget in bytes and returns with a save or pending cleanup, including paths at risk |

[Browsing](../../src/Daoris.Copies/Browse.cs) shares the reader with returns. A copy id
must still be held. Check directory identity, branch and tip around the read. Compare a
writer with its reserved commit and a detached proof with the merge base of its candidate
and destination. A direct folder has only working changes against HEAD. Use Git through Hal
for committed or combined changes, including untracked files in the combined view.
Git's `--relative` confines tracked changes to the session folder and gives them the
same paths as untracked files. This read cannot certify a proof or change the holder.

Pass pages as [live attachments](38-hal-service.md#2-attachments). The recorded answer
names the version, revisions or issue. Use the same Hal Git runner for `hash-object`
on a path with `--no-filters` and on retained bytes with `--stdin`. Check the blob ID
around each file read. Cache the whole file's NUL and UTF-8 classification by blob ID.
Length, modification time and a matching prefix cannot identify a version.

Return up to 100 paths or 64 KiB of UTF-8 at a time, with at most 400 selectable diff
lines. Split patches only between lines and report an overlong line as too large.
Bind continuation to the directory listing, file blob and checkout, or digest of the patch.
Limit directories to 32,768 entries, line searches to 16 MiB and each Git listing or patch
to 32 MiB. Report an exceeded limit instead of presenting partial evidence as complete.

One taking group serializes changes to the budget. Measure file lengths under the home's
`copies` directory, including ignored output and trash, skipping links. The repository owns
its object database. The host supplies the budget (10 GiB by default). Measure before creation
and again after setup. Over budget, report both numbers and release any new worktree.
A failed request leaves the queue. The held fact records creation time for the later decision
on a preparation pool (D34).

Name a writer's branch so it meets no branch already in the repository, neither that name nor one
under it: a fresh home restarts the record's numbers, so task ids alone can repeat an earlier home's
names. Git creates it only where none exists, so an existing branch is never moved; a branch made
between the check and the creation refuses that take, and the next take passes it.
Record the reservation, source commit, branch and unique path before creation. Mark a new
branch's reflog and the worktree lock with the occupant id. Record the directory identity
before setup. Only a failed take can undo its own unused branch at the original tip.
Read `copies.carry` from the main
checkout's committed `daoris.json`. Copy only relative files through no link on either side
that Git ignores and leaves untracked in the new checkout. Run optional `copies.setup`
(an array of program name and arguments) there through [Hal](38-hal-service.md). Verify
branch and commit again. A proof must still be detached with both index and tracked
files matching the candidate. Commit the held fact and the answer together. A successful
handoff takes precedence over late cancellation. Work's task checkouts survive a kernel
restart until Work returns them. Other leases record their caller's consumer id and
return when that consumer ends, including at kernel restart. Reopening Copies alone
preserves live leases.

Accept every return. Record and answer the release immediately. **Delete only what a
verified save covers**, except three: the ignored files of a consumer's copy, which no one
owns, the ignored files Copies brought into a task's copy (what it carried in and
what the declared set-up made), and the ignored files of a copy that fails before it is held
(below), which are deleted without a save. Pending means Work and Delivery can release
their claims and continue. Copies keeps the remaining files against its budget, records the reason and
retries on another return or restart. Cleanup has its own deadline, including after a
cancelled take. After a [proven landing](#land-after-all-pass), keep the proven tip in the occupant's
record across restart. Remove the named branch after unregistering the worktree, only if no other
worktree holds it and Git can still delete that exact tip. A moved branch survives.

Give each save of changes, deletions and untracked files a fresh private index. Remove it
after the attempt and clear abandoned private indexes and their locks in that worktree's
registration at the next save. Create each
`refs/daoris/saves/<id>/<save>` only if absent and verify its commit. The first parent
keeps the tip and a second keeps a distinct staged tree. Pin a moved clean tip directly.
Even a clean status needs a check for nested repositories and submodules (a consumer's
copy skips the scan for repositories anywhere in its checkout; its submodules still
count). An incomplete scan, unresolved conflict or uncertain identity leaves the copy pending. Keep cleanup
pending if the registration contains a `modules` directory. It can hold commits outside
the save even after the submodule is deinitialized.

Follow [Orca](../entries/orca-index.md) on ignored files, identity and removal. Expand
ignored directories apart from regenerable output. Skip links and byte-identical files
in the main checkout. Keep a task-owned copy pending for ignored files at risk,
including uncertain comparisons, except the files Copies carried in and the ignored files
the declared set-up left. Record them by exact path as the copy's `Brought` when it is
handed out, so a writer's file beside one in an ignored folder still counts; a folder past
`Brought`'s own listing limit of 5000 files stays one entry, so a writer's later file there
is not counted; the limit is each folder's own, never shared among them or with single files. A copy that
fails before it is held is returned whole like a consumer's, because it is cleaned before
it is marked task-owned and no writer has had it. A consumer's copy (a check,
a reading, a proof) is returned whole with its ignored files, even a repository inside its
ignored output (a populated submodule, found at its tracked path in the index, or a
`modules` folder in the copy's registration still keeps it pending): nothing in it is anyone's work.
Record the report and save before moving the checkout aside. Recheck directory
identity, registration in both directions and the lock reason. After the move, including
any Windows hold, scan again and save any change. Verify the checkout and record
`copies.deleting@1` with the save and directory identity before the first deletion pass.
Reopen resumes unfinished returns and abandoned reservations from Copies' facts. Until
deletion starts, retry the scan even in trash. Once it starts, Hal checks the recorded
directory identity on each pass. Cleanup can finish even if a previous pass removed `.git`.

- An ignored file added with `git add -N -f` escapes the scans.
- A returned copy has no session. The save does not cover files written after return begins.

Git runs through Hal's process door. Keep the long-path option, clean environment and
concurrent pipe reads from the old runner to handle Windows paths, prevent inherited
`GIT_*` settings from redirecting work and avoid a blocked pipe. Set `GIT_OPTIONAL_LOCKS=0`
on reads. Leave line endings to the repository. Report `index.lock` by path and leave it
in place. The old keeper's intent and completion records now use the bus so a crash leaves
one history. Its reusable slots, local Git library, network operations, builder tools,
snapshot readers and window rows have no job in this slice.

## Delivery

[Delivery](../../src/Daoris.Delivery/DeliveryService.cs) carries one candidate through the requirements in the committed `daoris.json` read
at the head of the destination line. The candidate identifies the change independently of
that head. All requirements are owed. Independent checks can run together. Programs and
readers each get a separate proof copy at the candidate. A reader has read-only access.

| Requirement | What satisfies it |
|---|---|
| `run` | The declared program passes on the candidate tree. Record the requirement, tree id and result together. |
| `role` | Work starts a separate session of the supervising role for each requested reading. Every reading must pass. |

### Program requirements (slice 8, built)

Ready to land means every declared program and reading passed and Delivery reread the
task tip and destination after checks. A moved tip retires the pin and its passes as stale.
Refusing a resubmission before pinning records no tree for the untested tip. Only the
[landing worker](#land-after-all-pass) may take that result to the destination.

Work sends a keyed `delivery.prove@1` request with the task id as subject and the claim
sequence as `re`. The body gives logical `repository`, main checkout `folder`, task copy
`branch` and `lease`, source branch as destination `line`, builder `session`, task `brief`,
dependency `coverage` and `affected` repositories. A landing request also carries the
`expected` commit. Delivery refuses to proceed on a different tip. Delivery accepts only
Work. It commits `delivery.opened@1` with `delivery.accepted@1`, or answers
`delivery.refused@1`. A second claim on that task waits for the previous submission
to finish cleanup. Other tasks can proceed. Acceptance transfers the obligation. Work and Home follow the
subsequent facts on the same task and claim.

1. Ask Copies for the [candidate](#copies). Read the line by branch even if the main
   checkout has another branch checked out. Only the committed declaration there can
   select requirements. A missing file declares no checks. Require distinct nonblank names
   and one of `run` and `role`. A malformed declaration blocks delivery with a diagnostic.
   For example, `{"checks":[{"name":"unit","run":"dotnet test","minutes":5}],"delivery":{"tries":2}}`
   gives the builder two attempts including the original. The defaults are 15 minutes
   per program or reading and three builder attempts. Give a positive whole number of minutes up to
   23,860 so even the longest squeezed grant fits the timer.
2. Commit `delivery.candidate@1` with both commits, the tree and all requirements.
   Start independent proofs together. Reuse completed program passes and failures within a
   task for the same commit, tree, name, command and minutes. A reused program check needs no
   copy or admission request. A moved destination head alone leaves the evidence valid.
   A fresh submission always reads the destination again. Each reuse writes a separate
   check fact with the original evidence and a `carriedTo` target and reason. It never
   supplies new evidence for that target in the reuse index.
3. Take a separate detached proof for each missing program check. Ask
   [admission](50-admission.md) as a program under the requirement name, repository and
   builder session. Start the grant's bound at admission. Open and track one Hal group.
   Commit the running fact before the single launch so even an immediate exit follows
   that write. Preserve quoted arguments without invoking a shell. Close stdin and drain
   both output pipes concurrently. Only a run observed through the matching normal exit
   with code zero, both pipes drained and the grant still live can pass. Commit the
   result before cleanup and end the group on every path. Only a successful run with
   a complete final reading and positive elapsed time teaches admission.
4. `delivery.check@1` gives the commit, tree, requirement and state together. Home shows
   pending, running, passed, failed or not run with the reason. Both successful and
   failed runs retain the lines of both pipes in observed order. A timeout kills the group and records the interrupted
   failure with its partial output. An unavailable executable
   blocks delivery. Wait for every check and proof return before `delivery.finished@1`.
   A failure sends Work findings from all unsuccessful checks, including log tails.
   Delivery names those checks in the `checks` attribute. Work links them to the rejected
   candidate, the fixing session and the first candidate that session submits.
   Work starts a fresh session of the same role in the existing checkout. The verdict
   authorizes the start across restart. Call `hand_back` again to submit the fix.
   At the attempt limit Work abandons the task with the findings from each attempt in its
   notes. On success enter Land if a person pressed `land` or `autoLand` allows it. Otherwise the unheld task stays
   `readyToLand` with its checkout and branch.

Delivery and Plugins share [Admission's program runner](../../src/Daoris.Admission/ProgramRunner.cs) with Runtime
to supervise workers, handle Hal exits and drain workers at shutdown. For Delivery the runner
acknowledges the exit before waking the writer so a rolled-back proof cannot delay a Stop.
The taking group never waits on another service. The [worker](../../src/Daoris.Delivery/Requirements.cs)
retries unpaid calls with fresh deadlines after a recorded failure and backoff. A launch
can already have changed the proof when its answer goes missing. Treat that loss, a
running fact without an outcome on replay, an incomplete observation, a write that
exhausts its lease or an expired grant as an interruption. End the group and return
the copy. For a live submission record the check as pending again. Use that fact's
sequence for the new proof and return keys. Never reuse interrupted evidence.
A new kernel sweeps consumer leases,
so get a fresh copy even for a check that was still waiting to launch.

Stop withdraws pending work and admission tickets, even before acceptance. A reattached
reader rejoins recorded candidate and proof calls to withdraw them and returns a proof
if the handoff won. Mark outstanding checks as interrupted and not run. Leave them
for a fresh proof on the next submission, even with unchanged inputs.

From frozen Delivery keep the declaration checks to reject ambiguous policy, the
double-quote splitter to preserve argv, the 15-minute default to bound an unbudgeted
program, and the final 40 lines for a usable fix brief. Keep the full program output in
the bus record. This follows [Orca's log tail and bounded process tree](../entries/orca-index.md)
without importing its pull request flow or fixed slots. Copies already owns Git. Hal,
admission and Work own processes, capacity and sessions. The old Git library, setup
editor, scheduler, step judge, file logs, builder check tool, reader, routes, landing
loop, rows and catalogue leave with that program. Views and Page render the board.
Record version 18 introduced the admitted revision on open requests, the plugin declarations in a
session's given, repository registrations, Map facts, coverage and affected repositories at submission.
Purge an incompatible store. Opening a purged home with an older build is unsupported.

### Role requirements (slice 9, built)

This repository requires two readings (D35). Its `role` requirement asks for both in
one entry of `checks` in `daoris.json`. Omit `readings` for one scope named after the check.
An explicit list belongs only on a role and must contain distinct nonblank scopes.

```json
{ "name": "reader", "role": "reader", "readings": ["wide", "close"] }
```

[Delivery](../../src/Daoris.Delivery/Readings.cs) takes a detached proof per reading.
Copies verifies the directory identity, lock, detached commit, index and working tree,
including untracked files. Send the patch, task, commits, role, scope, available program
outcomes and verdict format. Each program updates the job's outcomes when its write
succeeds. A reader need not wait for a subscription to catch up or for other checks
to finish. A proof reader can use `hand_back` and, where its role permits it, `record`.
The `result` of `hand_back` is JSON
text such as `{"verdict":"fix","findings":"The retry drops the claim."}`. Require
`pass` or `fix` and a findings string, nonblank for a fix. Unreadable JSON or invalid
Unicode in either string makes the reading invalid.

The running check and `delivery.reading@1` on the task and claim authorize
[Work](../../src/Daoris.Work/Readings.cs) to start the role with the proof lease.
The making session can never supply the verdict (D12). Staff sibling scopes in order.
Ask [Runtime](41-runtime.md#the-driver-interface) to avoid, in order, the makers of the
author's session and of the previous reader's: the family of the model each last ran
(D35). The request names the sessions in `avoid`, since only Runtime knows a model's
family. When no ready cast avoids both, Runtime takes one that avoids the author's maker
before one on it, in another session, and the reading records a fall-back. A reading on
the previous reader's maker is a fall-back too: the close reading asked for a maker that
read neither the change nor the wide reading, and two readings by one maker are less
than that, so the record says so while the reading still counts. With one maker every
reading is a fall-back. A session whose maker Runtime cannot name (it never ran a model,
or its driver is gone) cannot be shown avoided, so a reading beside it is a fall-back
too, whatever maker it lands on: an unmarked reading on the author's maker is the one
outcome the mark exists to prevent.
Work's watch matches the start to the proof lease even when the session closes before
the start reply. A worker retries calls using the attempt recorded in `task.readRetry@1`.
Until hand-back, Stop withdraws the start or stops the reader. A successful hand-back
ends the reading. Runtime ends the turn itself. Work owes no further Stop and waits
for exit proof even if the reading deadline passes during cleanup. Runtime includes
the turn, hand-back, observed tier, family choice, preparation revision and exit in
`session.closed`. Work forwards that evidence on `task.read@1` keyed by the proof id.
A replacement reads the same close by replay. Delivery judges the evidence.

Require an uninterrupted turn with a completed hand-back, its actual model, a clean
runtime exit ([note 41](41-runtime.md#the-driver-interface): after the hand-back any known exit
code) and session close. An interrupt disqualifies even a yield. Inspect the
proof again and require the same patch on a clean copy. Record the verdict, findings,
session, provider, model, effort, family, fallback, preparation revision and SHA-256
of the patch on `delivery.check@1`. Before reuse inspect a clean proof and match its
patch digest and the configuration revision now in force against the reading. Require
the same task, commit, tree, role, scope, bound, brief, declaration of checks and family
constraint. The constraint is the `avoid` list, author first, inside the input hash, so a
reading taken for one author never carries to another's submission after a fix; a
replay stays inside one submission, so its author is the same, and its carried reading
must still be off the previous reader's maker or marked a fall-back. The brief includes the destination head and the check
outcomes available at dispatch. A wide verdict satisfies only the wide reading.

Ask again on a fresh proof up to three times for an incomplete or invalid verdict.
Exhaustion blocks delivery with the reason. A vacancy ends at the reading deadline
with one final notice. A fix verdict returns attributed findings to Work through the
same attempt and checkout rules as a failed program.

### Land after all pass

The committed `delivery` section of the destination's `daoris.json` selects the command
and the two [merge rules](../../src/Daoris.Copies/Land/Rules.cs). `autoLand` means only
"land without a press": set it to false and a submission stops at ready with the hold
`disabled`. A person's `land` press from either seat lands that candidate. Work resubmits
it with the `expected` commit, which only a press carries, and Delivery takes that as the
person's decision: the pressed pin is not disabled and names no hold. Delivery reads the
current declaration and checks the candidate again under the same reuse rules. The press
"lands the candidate once it is ready" (the steward's words): once every requirement
passes on the tree about to land, after merged checks if the line moved, it goes on to
land as below with no second press. Returning to ready instead would answer the press and
do nothing. Work offers `land` only on a ready task, so no press arrives while checks run.
A failed check goes to a fix as without a press, and the fix's own submission carries no
`expected` commit, so it stops at ready for a new press. A tip other than the one the
person saw is refused. Omit `land` and even a press revalidates before returning to ready
with the hold `missing`. Both seats show the hold on a ready task. Retain a disabled
command on the pin for inspection. Returning the
checkout ends readiness.

```json
{
  "delivery": {
    "land": "node tools/land.ts --push",
    "autoLand": false,
    "generated": ["src/Daoris.Page/src/gen/**", ".claude/skills/**", "docs/decisions/README.md"],
    "records": { "TASKS.md": "Unit" }
  }
}
```

- A generated path takes the line's exact entry, including absence, when the line
  changed it since the merge base, even when the task did too: generated text is never
  merged line by line, and Git may carry a task edit across a rename the line made. A
  path only the task changed or added keeps the task's entry, even where Git reports a
  conflict on it (a rename on the task's side, an add the line has no entry for). When both changed it, the checks
  on the prepared tree say whether the line's entry is stale; a red check goes back to
  the builder, whose rebase regenerates it. Match a basename
  at any depth or a slash-separated path from the root. A final slash names a folder.
  Use `*` and `?` within a segment and `**` across segments.
- A record file names the id column of one Markdown pipe table. Here multiple units
  share a layer so use the unit name. Compare each row against the common ancestor.
  Preserve line order, append new ids and honor deletions. Count empty cells and respect
  escaped pipes. Require the separator and every row to have the header's width in all
  three inputs. Incompatible edits to the same id, missing or duplicate ids, ambiguous
  rows or conflicting surrounding prose leave the file unresolved.
- Other paths use Git's three-way merge. Any remaining conflict goes back to the builder
  with its path. Neither rule runs on checkout or return.

One [Delivery worker](../../src/Daoris.Delivery/Land.cs) holds the destination from
preparation through the committed outcome. As in Orca's instance locks, all writers
contend on one file. Here the destination owns it, since different homes can use the
same repository. Main uses `.git/daoris-checks/land.lock`. Other lines use a hash of the
line name in that directory and can proceed independently. Hal creates the file
exclusively and removes it when the hold closes. Only the admitted command receives
`DAORIS_LAND_LOCK` to match its branch and token to that live hold.

Compare Git's merged tree with the destination, listing both sides of renames. Include
conflict paths. Any change to `daoris.json` or `daoris.lock` goes to the person before
applying generated or record overrides, even if the line alone renamed the file.
Home shows `person` with the paths. The checkout stays held and no command runs.
Apply the overrides to the resulting paths and compare the final tree again.
If it equals the line there is nothing to land. Keep the copy and branch.
If the line moves after checks, read the requirements at its new head. Prepare a merge
only if the new head still names a land command and either `autoLand` or a press allows it. Delivery marks the pin merged when preparation created
a new commit. Run every `run` requirement again on the resulting tree. A reading carries
over a clean replay when its patch id, requirement and reader revision match and its
session and family still qualify. Preserve the original commit, tree, input hash and
patch digest. A changed patch id or conflict resolution needs fresh readings.

Land only when every required reading has passed and every `run` has passed on the exact
tree about to land. The destination selects a command, including any arguments such as
`node tools/land.ts --push` in this repository, or the local operation below. Check the
candidate, tree and destination head at launch and prove the result before trying again.
This repository's `checks` program is `node tools/rebuild-checks.ts --recheck`. The tool keeps one green receipt per tree in
the shared `.git`, reused only for the same tree, merge base and checks version (the tools and carried files;
[note 00](00-loop-kit.md#toolsrebuild-checksts)). Without the flag the proof reused the builder's own run of the same tree.
With it the proof runs the checks in its copy, and its green run replaces that receipt, so the land command's fast-forward
reuses the proof's run. The land runs the checks itself when neither receipt matches, as when the branch changes a tool
(not its tests) or the carried file, since the land takes the version from the main checkout. The builder's receipt
stays for the land to reuse when the proof writes none because its copy was dirty at the start or the end, or its tree
changed during the run. An empty diff cannot certify a selection. A full run covers the selection for its merge
base, including a fast-forward land. Without a merge base there is no receipt.
If `--push` fails after main moved, the tool exits nonzero with "landed locally, push failed"; Delivery then asks Copies whether main holds the
candidate, finds it does, and records the landing as `landed` with that diagnostic. It does not retry the push, so a person pushes by hand.

Copies prepares a merge with a private index for overrides. Where needed one
`git update-ref --stdin` transaction verifies the destination and advances the clean
task branch from its expected tip to a commit with both parents. Delivery pins the result and checks
it in detached copies. Admit the command as a program with a 30 minute span and recheck
both tips and the tree at launch. Run the declared argv in the main checkout and append
`<branch> --expected-candidate <commit> --expected-tree <tree> --expected-head <head> --line <line>`.
The declared command must move the named line with
`git update-ref refs/heads/<line> <commit> <head>` or an explicit push lease for that
head. The [repository tool](00-loop-kit.md#toolslandts-branch) uses the local operation.

A project can declare `"land": "git:local"` to advance a local line. Delivery supplies the
Git arguments. It pushes the checked commit to the named line in `.` with an explicit lease
on the expected head. It sets `receive.denyCurrentBranch=updateInstead` on the receiving
Git process for this command only. A clean checked-out line follows the new commit.
If the receiver declines and proof finds the change still absent at the same head,
Delivery keeps the candidate ready for a land press with the diagnostic. There is no
draft correction to send back to the writer. A stop, a moved line and an uncertain
result keep their usual handling.

`delivery.landing@1` records each attempt on its task and claim. Distinguish waiting for the
destination lock, merged checks and admission to run the landing command. Show its progress,
destination, checked tree and proof in Home. Copies reports whether ancestry or equivalent
content proved a landing. Commit the running fact before launch.
Stop cancels queued work, admission, preparation and the command. Wait for the command
group to end and any withdrawn preparation to settle. Once the command could have run,
even after a stop or restart, hold the destination through proof and recording. Never
launch again on replay. A proven landing stands. Otherwise a stopped job retains its
copy and the proof says whether the change is absent or the result is unknown.

After the declared command runs, even on a nonzero exit, [Copies](../../src/Daoris.Copies/Land/Land.cs) proves the result
by ancestry first. For a squash or replay it uses the content comparison from Orca's
`localBranchHasNoUnmergedChanges` in `local-branch-merge-proof.ts`.

| Evidence | Result |
|---|---|
| The candidate is empty or preparation produces the line's tree without a reachable task commit | Nothing to land |
| The nonempty candidate is reachable from the line, including after a later revert | Landed |
| After launch the prepared change adds nothing to the line, including after squash or replay | Landed |
| The change would still add content | Not landed |
| The comparison cannot decide | Unknown. Return a failure with the conflict paths. |

Use the original destination as the comparison base. Compare the tree Git would produce
by merging the checked commit into the current destination with the current destination
tree. On resubmission a reachable task tip still counts if the stop lost the witness.
Distinguish it from an untouched checkout using the prepared head or the original checkout commit. Only
`landed` lets Work return the copy and settle as done. Except for a local receiver's
refusal at the same head described above, a failed landing starts a fix in the same
checkout, or stays blocked there at the attempt limit. These guarantees cover landings
Daoris manages. An agent in a full harness can run git itself.

## Reading the record

Give a role the `record` declaration from [Records' doors](../../src/Daoris.Records/Doors.json)
and select its permission cell in settings. The starter writer and reader have it.
A session, including a helper, reads its own project according to the place stamped
at launch. A role can consult the record without a repository. The window can
select a project or read all ordinary tasks. The kernel judges the caller. The
service validates the same schema offered to the agent.

| Field | Selection |
|---|---|
| `repository`, `workspace` | Optional project selection. Without a selection a session reads its own project. A window request without a repository reads ordinary tasks, optionally in one workspace. |
| `task` | Optional exact task id. Omit for the whole selection. |
| `about` | Match all the given words in an entry's title, request, note, files, draft or findings, ignoring case. Use the task id to read the surrounding events. |
| `limit` | Optional page size from 1 through 64 entries. Defaults to 64. |
| `cursor` | Omit initially. For each subsequent request, repeat the selection with the previous reply's cursor and a fresh request key. |
| `from`, `until` | Optional ISO 8601 instants with an offset. Include `from` and exclude `until`. If both are present, the end must be later. |
| `kind` | Omit for the whole history. `notes` includes steering and Delivery notes. `findings` includes review findings, failed or unrun checks and Delivery's reports. `requirements` selects the declared checks and their updates, `verdicts` the checks with a review, `landings` the landing attempts and proofs. `drafts` gives the successive hand-backs and readings. Check the subsequent changes before relying on an earlier pass. |

The reply text is a JSON object. Its `entries` array follows admission order through the
position before the **first** request. Each page gives a `start` cursor to read that page
again at the same boundary, including the first. Continue while the reply includes `cursor`, even
after an empty page. Each page advances over at most 2,048 new admission positions.
Every request checks the caller's place. A [resend](40-bus.md#requests-answers-and-notices)
outside the original place cannot join a pending call or retrieve its answer.
For example, `{"repository":"garden","task":"17","kind":"verdicts"}` gives the reader,
actual provider, model, effort, family, verdict and findings under `checks[].review`.
Each entry gives its `seq`, `at`, task id, title, fact kind and resulting state. Follow the claim,
session and candidate across attempts. Notes keep their authors and exact text.

The [layer 2 reader](../../src/Daoris.Records/RecordService.cs) selects admitted broadcasts
from the kernel record in windows of at most 128 positions per lock. It folds and serializes
outside the lock. A cursor keeps the last position and the original upper bound. The reader
keeps one fold for continuation and can replay the prefix after an intervening query or
restart, renewing the take as needed. Withdrawal releases the take without a reply.
[Work](../../src/Daoris.Work/TaskHistory.cs) supplies the public
changes from the same board fold Home uses. Fold openings and claims before filtering by
time so an interval can begin in the middle of a check. Ignore stale results. A current
board alone loses earlier checks on the next candidate. Home reads those changes in
*Task history* in admission order and continues from the reader's cursor.

## Running a retrospective

Give the caller Work's `retrospective` door. Choose a role with `record`, `status` and
`hand_back` that can commit a documents change when staffed as a writer. For example,
`{"repository":"garden","task":"17","role":"editor","title":"Document the calendar fix"}`
uses the main checkout, workspace and source branch of the head of that line. The named task must be
settled, including the return of any copy. A child may have started from a branch that has
since been retired. For a period, replace `task` with both `from` and `until`, the main
`folder` and source `branch`, and optionally `workspace`. A session must use a destination
already present on a root task in that repository. The window may supply a new destination.

[Work](../../src/Daoris.Work/Retrospective.cs) commits the new task, the obligation to staff it
and the answer together. Retrying the request key gives the same task. Stop and recovery
follow the usual staffing rules. Copies detaches the checkout at the branch tip. Following
[Orca's read-only allow-list](../entries/orca-index.md#permissions-asks-and-approvals),
Work starts the driver read-only. Only the role's `record`, `status` and `hand_back` doors
are offered. The session and its helpers can use Work only to report on their own task.
The brief carries the exact query. Work follows the holder's successful `record` acts
through the final page before its hand-back counts, including on replay. A new holder reads again.

Report `abandoned` if there is no change. Otherwise hand back the proposal as text. A hand-back
before the final page or without a proposal hands nothing off and releases the task with a note
saying why. On a successful close with a nonblank proposal after the reading, Work commits the reader's return
and opens and staffs a separate writer task together. That task uses the same role in a
fresh session and checkout. Its brief names the retrospective and asks the writer to implement
the proposal in documents, rules or the backlog. Only the writer submits a commit to
Delivery for the destination's checks, role readings and Land. The repository's checks
and reviewers judge the patch. Notes and findings stay facts in the record.
[Lessons](61-learning.md) use the same work record. Repository facts remain in reviewed documents.
Daoris and the memory product never call each other
([D9](../decisions/D9.md)).

## Plugins and Map

### Install a plugin (slice 12, built)

To bind the repository named `garden` to a checkout, put the following in
`settings/repositories/garden.json` under the desktop home. Replace `/work` with the checkout's
absolute path using forward slashes. A task copy keeps the repository's identity and rules.

```json
{
  "version": 1,
  "repositoryFolder": "/work",
  "roles": {
    "reader": { "doors": { "plugin.orchard.pick": false } },
    "guest": { "doors": { "plugin.orchard.pick": "ask" } }
  }
}
```

Add these keys to the checkout's `daoris.json`. Configuration reads only its extension keys.

```json
{
  "plugins": {
    "orchard": {
      "command": ["node", "picker.mjs"],
      "tools": {
        "pick": {
          "description": "Pick a fruit by name.",
          "input": { "properties": { "fruit": { "type": "string" } }, "required": ["fruit"] }
        }
      },
      "rules": { "act.own.write@1": false }
    }
  },
  "outsideRules": ["garden.rules.json"]
}
```

Put `{"rules":{"act.publish@1":"ask"}}` in `garden.rules.json`. To try the tool, save
the following as `picker.mjs` beside it with Node available on the desktop's PATH.

```js
import { json } from "node:stream/consumers"
const call = await json(process.stdin)
console.log(JSON.stringify({ request: call.request, result: "Picked " + call.arguments.fruit }))
```

Alternatively put `plugins` and `outsideRules` in the person's [scope file](39-configuration.md#the-settings).
Give a plugin an absolute `folder` if there is no `repositoryFolder` to default to. Outside file names
are absolute or relative to that repository folder. Configuration reads them through Hal at start
and on every settings reload. After changing only an outside file or `daoris.json`, save the scope
file again or reopen Daoris. Preview the role and repository on Home to see the installations,
tools, argument schemas, effective permissions and rules with their sources. In
[Settings → Permissions](51-surface.md#permissions-and-history-slice-4), explain a request kind
to see the deciding rules. Outside constraints stay read only there.

### What can change

Plugin and tool names use ASCII letters, digits, hyphens and underscores. Each tool needs a
description and an object argument schema under `input`. Its door is `plugin.<id>.<tool>`.
The runtime offers it through the driver's existing tool list, including the normal name mapping
for Claude's MCP server and Codex's dynamic tools. A role's `false` withholds it.

The repository, a plugin or an outside file can supply `doors` and `rules`. A new tool or MCP
door uses the [typed declaration](39-configuration.md#the-settings) with the exact kind
`act.<name>@1` and needs a service for that action. Only `plugins` binds a program.
Names of existing doors and runtime actions are reserved. An outside file takes only those
two maps. Its scope is the file that included it. A rule maps a bus kind or glob to `false`
or `"ask"`. The reader refuses an allow, a replacement or an ask overlapping an existing
refusal and names the conflict. Each constraint remains a separate gate rule after personal
settings and grants. An outside ask therefore offers no permanent approval.

### One call

The driver sends the tool through the runtime as a keyed `act.plugin.<id>.<tool>@1` request
from the session consumer, with the session as subject and the argument object as body.
The gate judges that concrete kind and stamps the request with the session's configuration
revision. The `plugins` group serves `act.plugin.*@1`. It uses the stamped role and place with
`config.explain@1` and requires the admitted revision before resolving the command, checking
the installation and validating arguments. Admission and Hal start both require the original
open receipt and revision. A reload that replaces the revision before launch gives
`runtime.refused@1` with the reason. A new call with a new key goes through the gate again.

The reader keeps taking requests and Hal exit notices while a worker renews the receipt, waits
for program admission and runs one process in a tracked Hal group. The runner signals the exit
before acknowledging it so a retry cannot use up the tool's grant. The requested span is five
minutes. Entering `Stopping` withdraws the request, cancelling waits and ending the group.
The withdrawn act ends `cancelled` even while the driver is closing. Retry owed work
before launch and the reply commit. An uncertain start or interrupted take cannot safely launch
the tool again. Cleanup retries stop at grant expiry and the worker sends the completed reply.
Only a successful run with a final group reading teaches admission.

The process gets one UTF-8 JSON line on standard input, followed by EOF. It contains `request`
(the sequence as text), `key` (the request key), `tool` (the local tool name) and `arguments`.
Write one JSON object to standard output echoing `request` with a text `result` or `error`.
Plugins drains both streams. A matching result and a successful exit give `act.done@1` with the
result as text. An error, bad reply, oversized output or unsuccessful exit gives `runtime.refused@1`.

The frozen program's useful conventions survive here. Named tools give stable doors, an argument
vector preserves spaces, and reading declarations before launch lets the gate decide first.
Correlated UTF-8 JSON detects a wrong answer and the 1 MiB output limit bounds retention.
Hal supplies the clean launch environment, and the host adds its own PATH for finding programs and
its profile and program folders (note 46, D41). These
conventions fit the existing doors, process streams and record. The old actor and permits,
manifest approvals and versions, installation copies, persistent peer, routes, events, CLI,
tokens, private logs, rows and catalogue leave with their tests. None supplies a second
permission check, process manager or window surface.

### Map

[Map](33-map.md) completes layer 5. Register each main checkout as in [Plugins](#install-a-plugin-slice-12-built).
For example, `settings/repositories/garden.json` can contain
`{"version":1,"repositoryFolder":"/work/garden","workspace":"orchard","mainLine":"release"}`.
The default line is `main`. A repository without a workspace joins the unnamed workspace.
Use its committed `daoris.json` to [declare extra surfaces and exclusions](33-map.md#where-halves-come-from).

Give roles the [typed doors](../../src/Daoris.Map/Doors.json) and choose each permission in settings.
Use the same keyed requests, deadlines and replies as Work. The gate judges each concrete kind.
A session names its stamped repository and must match its current workspace, including the unnamed
workspace. Check again when delivering a refresh after a registration change.

| Door | Arguments | Result |
|---|---|---|
| `act.read_dependencies@1` | `repository`, optional `brief`, `page` and `locationPage` | [Paged](33-map.md#queries-and-the-tool) uses, users, evidence, rungs, history, unresolved consumes and coverage. `affected` covers the whole selection for a brief. `surfaces` gives the current page of selected keys. |
| `act.refresh_dependencies@1` | `repository` | Read the configured line. Return coverage or refuse with the reason recorded on failure. |
| `act.correct_dependency@1` | Consumer `repository`, `provider`, surface `kind` and `key`, `action` and nonblank `reason` | Configure an edge with `add`, `pin`, `reject` or `restore`. Commit the attributed correction and its answer together. |

For example, `{"repository":"garden","brief":"Update npm/seed-kit."}` selects the matching
surface on either side of garden. Match complete keys ignoring case. Omit the brief to include
all its surfaces. The affected list starts with the repository, followed by distinct direct
neighbours through the selected, unsuppressed edges. Ambiguous consumes supply candidates only.
The full report stays available beside the selection. Check coverage before drawing conclusions.

Work follows the same registrations, snapshot batches and correction facts as Map and Views.
At task opening, staffing and submission it selects from the brief, including directions, within
the task's workspace. A missing or out-of-workspace registration gives only the task repository
and unknown coverage. The board and keyed submission keep the affected names and a `coverage`
object. Its `analysed` flag says whether a scan completed. Its `failure` keeps the latest refresh
diagnostic even if no scan has succeeded. Delivery formats both builder and reader briefs,
distinguishing “not analysed” from “analysed, none found” and identifying stale evidence. Delivery includes that context in the reuse comparison. The task still runs
and lands in one repository.

The [reader](../../src/Daoris.Map/MapService.cs) serves the last complete fold while a worker
reads commits. It renews requests, coalesces refreshes and cancels work on shutdown, replacement
of registrations or withdrawal of the last caller for a requested batch. Retry unavailable
Hal calls and busy reads under the lease. A lost watch reopens with a fresh read. See
[freshness and coverage](33-map.md#freshness). Home shows [dependencies](33-map.md#dependencies-in-the-window)
and sends corrections and refreshes through the same doors.

Keep the frozen surface and evidence model to preserve exact case-insensitive joins and locations.
Keep its single matcher so no reader can choose a provider by name similarity. The in-house
JSON, XML and small YAML readers need no installation or execution. JSON token positions distinguish
escaped keys and repeated values. Unsupported YAML and variable images cannot create a partial match.
Keep blob reuse to avoid rereading unchanged inputs and the last correction per edge so refreshing
cannot undo a decision. Copies' [commit reader](../../src/Daoris.Copies/GitReader.cs) runs Git through
Hal with bounded output. Git handles packs and deltas. No repository code runs during analysis.
The kernel record replaces private snapshots and logs. The gate and runtime supply permissions
and attribution. The old feed, actor ports, English report and separate catalogue leave with those
stores. Views, generated types and Page supply one window path. Ordering work across
repositories remains later; a drawn graph is dropped ([note 33](33-map.md#later-slices), 2026-12-19).

## Slices in order

1. This note, one writer per checkout and attributed input in layer 3.
2. Typed doors and instructions.
3. The charter from the wiring and the spread across accounts.
4. Measured admission.
5. Copies (built). Task and proof worktrees, return with saves and an at-risk report, measured disk budget.
6. Work's board (built). Repository tasks, session claims, status, attributed notes, copy return and the Home board.
7. Split and wait with steering (built). Ordered or independent children, event-driven wakes, task and subtree controls on the bus, and the tree on Home.
8. Delivery's `run` requirements (built). Admitted programs in proof copies, evidence on the board and fixes in the task copy.
9. Role requirements (built). Work staffs read-only proof sessions. Home shows attributed verdicts and findings.
10. Land (built). Exclusive landings, generated globs, records by row id and proof by content.
11. The record reader and the retrospective (built). Filtered task history, a role's documents proposal through Delivery and history on Home.
12. Plugins with outside rules (built). Scoped declarations, gated program calls and role preview on Home.
13. Map (built). Committed dependency evidence, coverage, corrections, affected repositories in briefs and the list on Home.
