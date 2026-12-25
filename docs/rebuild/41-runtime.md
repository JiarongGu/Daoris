# 41: the agent runtime and the driver interface (D27)

Layer 3 is Daoris's one model of how an agent runs, the same for every provider. It plays the part an operating
system's process manager plays. It was designed in design 62 from a purpose brief by two designers of different
families. Fable's design was taken. The stronger designer was asked once more with the evidence it lacked, the bus
and configuration as built, and it agreed with all four departures (below, "Settled with evidence").

## In a few sentences
A **session** is one agent on one piece of work. The runtime folds the record to recover it.
A driver opens a **run** from the **context** assembled out of the session's **entries**.
Those entries survive a crash, restart or stop. The provider's copy is a cache. Each **turn**
can propose **acts**, recorded as intents and settled by outcomes or cut-offs.

## Its parts
A session can span many attempts. Each attempt has one consumer and one set of givens from
configuration or its parent. A run lasts for one provider conversation in memory. It can take several turns,
each starting from one input. Within a turn the agent can propose acts.

| Part | Job | Follows |
|---|---|---|
| Sessions | Keep the table, decide transitions, admit runs and recover | Process tables, Erlang supervisors and event sourcing |
| Context | Keep entries, assemble the window for a run and measure its fill | A write-ahead log with a materialised view |
| Acts | Record intent, decision, outcome and cut-off | Durable execution and Temporal activities |
| Driver interface | Translate the provider's protocol and declare its capabilities | Device drivers and language-server capability declarations |
| Waits | Park a session and wake it through kernel requests and timers | Unix `wait` |

## Following one session

Start in [Machine.cs](../../src/Daoris.Runtime/Machine.cs). `On` routes group proof to
[settlement](../../src/Daoris.Runtime/Settlement.cs) and holds replacement and session end until that proof.
`Plan` handles offers, wakes and withdrawals before `Decide` dispatches the remaining inputs.
`Then` projects a fact on the fold to decide what follows.
`Between` chooses the next turn, a fresh opening, compaction or a wait. The result is a `Step`
of ordered facts and actions. `Vocabulary.cs` defines `Verb`, `Input` and `Do`.

`Life.cs` gives each session one inbox across attempts. It orders admissions, calls, driver reports,
timers and callers' verbs. One list holds deferred inputs in arrival order.
The life takes the oldest eligible item. A verb in hand holds later verbs, a close
holds replacement and a pending exit notice holds proof. Messages and outcomes
can still reach the fold during cleanup.
The runtime reads each driver's card at registration. The inbox starts run calls in order and
arms the interrupt deadline before calling the driver. It waits for each call to return a task,
so the synchronous part must never block. The installed drivers complete these calls synchronously.
They encode and enqueue any lines for a separate writer to write and flush. If a driver returns
an unfinished task, the inbox can take another input. A fault comes back as an input for that run.
[Note 43](43-once.md) (D29) gives the commit boundaries in `Commit.cs`. `Facts.cs` names the facts.
`SessionTable.Fold` applies each fact to the same immutable table in live work and replay.
It records [reset probes and their answers](44-limits.md#hold-and-wake-once) by provider
and account, and applies a helper's start to its parent too. On commit the fold identifies
the waiters to wake. The runtime posts those decisions to their inboxes. `Session.Fold` in
`Session.cs` builds each session.
Only `session.state` changes its state. `Resident` separately says whether it holds a run.

1. **Request.** `session.start@1` takes the brief as its body and the role, logical place
   and chosen `folder` as attributes, optionally a whole cast and `onLimit`. The folder must
   parse as [Hal's `FilePath`](37-platform.md). The start request's sequence is the session id. The starter
   can later read the result by that id. The wiring supplies Hal's path parser and folder comparer at open.
   `session.requested` records Hal's resolved folder when available, otherwise the trimmed folder in Hal's printed form, separately
   from the place that selects configuration. Keep the directory identity when Hal supplies it,
   and Work's task id beside a copy lease. Every run opens in that recorded
   folder, including after replay. `SessionTable` folds one writer per folder using the
   same platform comparison on replay and live requests. A start or resume reserves it before committing, then the facts hold it
   through queueing, parking, moves and closing. A refused attempt releases its reservation.
   Helpers share the root's folder reservation. Stop or session end releases it once the last descendant
   settles. `Machine.Refusal` names the root in a competing writer's refusal (`holder`).
   A stopped root trying to resume while its own helpers settle gets `settling` with its own id.
   Every root start under the home's `copies` directory requires [Work](49-layer-5.md#work)
   as sender and the checkout's occupant id as `lease`. Check both the requested paths and
   the folders Hal resolves for the start and the managed tree, using the writer reservation's
   platform comparison. This covers junctions, setup, gaps between writers and cleanup.
   Stop ends the session's access, so Resume is refused. A new kernel refuses stale leased
   starts, and Work sends its start again. A task keeps its copy, so its writer keeps its place there and
   [goes on after a restart](204-the-same-writer-after-a-restart.md) like any other conversation. A leased
   session that only reads fails at restart, since an interrupted reading proves nothing.
2. **Prepare.** `Preparation.cs` records the start and obtains the first attempt's consumer and givens from
   [configuration](39-configuration.md) or a parent. `Configured` sends the live session counts
   by provider and account on prepare and explain. [Account choice](44-limits.md#which-account-runs)
   serializes starts, resumes and moves through selection. The table reserves a destination
   until the opening or move commits, so the next choice can proceed during attachment.
   A stopped session reopened only to settle a door has no live assignment.
   `session.opened` identifies the attempt,
   role, place, consumer, requested and resolved casts and whether it serves queues.
   When configuration prepared the attempt, the opening includes its revision and
   effective profile and given hashes. `Re` links to its prepare request. A helper opened directly by
   its parent has no such request. A helper move takes the new cast, pin and environment
   from the reply. Its opening records the effective profile and given hashes after the
   runtime combines these with the helper's retained settings. Only the first successful
   `Prepared` writes the pins. Entry 1 holds the role's instructions followed by the
   [lessons](61-learning.md) selected for this start, or an empty string if neither
   was supplied. Work selects them for its own starts. For a conversation opened directly the runtime does, from the same
   fold (`Guidance` in `Lesson.cs`), which it keeps on its standing watch `runtime.guidance`. The request records each lesson's version, source and text. Entry 2 holds
   the task brief. Earlier inputs start at 3.
   The fold puts both pins ahead of them and queues the brief first. If preparation
   fails, early messages keep their numbers even though entries 1 and 2 are absent.
   `EntryAt` looks up sparse entries by number. A helper takes
   its instructions from the parent's entry 1 at its own first preparation. Resume,
   replay and moves keep the recorded text even if settings changed. The opening's given hash
   covers that effective text. Run and turn numbers continue across openings.
3. **Admit.** [Measured admission](50-admission.md) gives the life a ticket for the
   session. A queued life keeps handling verbs. A grant reaches only the attempt and
   ticket that asked. Stop withdraws a wait. A resident run holds its grant through
   group settlement and gives it up on parking, retry or end. A cancelled
   grant fails the waiting attempt. In-place recovery inherits the ticket. A move keeps the place while
   the next cast is prepared, and that cast's ticket [takes it over](176-sharing-a-machine.md#what-holds-in-every-host).
   If its account has to wait out a limit first, the place is free.
4. **Open.** `RunPlan.cs` selects the driver, plans the launch and assembles the window for the selected driver. The life holds the
   [logical run](47-run-settlement.md#2-one-owner-and-one-way-to-start) (D33) before calling the driver.
   Each launch commits `run.opening` with the run number, attempt and Hal group name before dispatch.
   `RunOpening.cs` buffers reports while the life can still take a stop. `Ready` makes the run
   resident and records its cast, seed, mark and any Hal tree. Reports made inside the opening
   arrive in order, even before an error. A cancelled opening disposes any run returned late.
5. **Work.** The first turn takes the brief. Each later work turn takes the oldest eligible input.
   A working session becomes acting while an act awaits settlement or a helper id. Completed text
   replaces live fragments. A cut, interruption, limit, overflow or provider failure saves unfinished
   work as one `partial` before the turn ends and before any cut-off notes.
   `turn.ended` gives the reason and best evidence of what ran. A yield, overflow, interruption or
   provider failure can leave the run ready for more input.
6. **Finish or wait.** `hand_back` takes the `result` and, optionally, the `files` that are part of it, which are
   [kept before it is answered](101-results-kept.md#files). Normally it requests close at turn end, or
   immediately if the turn has already ended. A session with [more input to take](230-when-a-session-can-finish.md)
   keeps the reply and goes on. In a conversation that owes nobody a result it
   [answers the question in hand](180-files-between-colleagues.md#what-comes-back) and ends nothing. For a read-only proof the runtime ends
   the turn with the final hand-back, preserving any interrupt in progress.
   The owner's settlement writes `run.closed`
   before `session.closed`. A pending hand-back holds delivery and compaction until settlement. Hand-back and stop precede a [limit decision](44-limits.md) (D30). Otherwise
   the session can work again or enter `WaitingOnPerson`. A parked session keeps that state.

## Inputs between turns

`Session.NextInput` reads the waiting entry numbers. An input joins the window on delivery.
A summary takes its own prompt and leaves this queue alone.

| Input | How it arrives | When it runs |
|---|---|---|
| Brief | Pinned with instructions at the first successful preparation | First work turn, ahead of any early messages |
| Message | [Send](#the-persons-verbs) records the words and sender and answers the caller | Next eligible turn if no offer was made. For an offered message, follow the [mid-turn rules](#mid-turn-offers) |
| Changed guidance | In a conversation opened directly, a message of the person's carries the lessons now in force once they differ from those last told. They stand on the entry (`lessons`) and follow the words in what the agent reads. The words on record stay the person's | With that message |
| Question | `Work.cs` accepts a role or direct request, keeping its sequence and group | A parked reader needs a place now for role work. Direct work can queue for admission |
| Answer | `session.answered` carries `Answer to <id>`, [whom to ask for more](168-asking-on.md) and the reply, refusal, timeout or interruption | Between turns, waking an idle reader |
| Helper result | `Completion.cs` pairs the child's close with the parent's act and queues `Helper <id>` with the result or failure | Like an answer, including after a stopped parent resumes |
| Continuation | Recovery, a retry or an immediate move supplies `continue` | Ahead of new messages |
| Reset | A due `work.reset` or a probe yielding on the waiting provider and account supplies `continue` | On becoming idle a waiter checks for a [committed answer](44-limits.md#hold-and-wake-once) or an overdue wake |

`Question.cs` accepts `ask` with `text`, an absolute `deadline` with offset and exactly one
`role` or `session`. The door returns its request sequence as the question id. For a role,
explain at the asker's place selects a unique concrete queue kind, falling back to
`work.ask.<role>@1`. A direct `work.ask@1` addresses the target's current consumer.
The gate judges both the door and the work request. [Note 43](43-once.md#when-work-starts)
covers the deadline, receipt, reply and withdrawal.

Once its opening commits, an idle consumer keeps one read across its queues and direct work. `work.ready` puts a local
wake on that read. A racing offer goes back if another input is ready or the run is closing.
For role work a parked reader tries once without queuing. Without a place it returns
the work and pauses its own read for `Policy.Backoff`
or until notified. A stop settles the read before detaching. With no eligible input, pending
offer or unsettled act other than a started helper, an idle run can park. After `Policy.Park`
(positive, five minutes by default), only the same idle run and turn accept `runtime.park`.
Closing frees the place. The attempt can keep listening and seek admission again on a wake.

### The person's verbs

Send a broadcast request with the session as subject so replay can see it. The runtime answers
`session.queued@1` for Send, `runtime.done@1` for the other verbs, or `runtime.refused@1` with a reason. For a known session, `Machine.Refusal`
gives the state reason or null. Both `Asked` and the [session row](46-thin-window.md#presses)
use that guard. The runtime checks again when it takes the verb. Unknown, done and failed
sessions refuse verbs. A stopping session can offer only Resume. A stopped one also takes
a cast [the person names](194-directed-move.md).

- **Interrupt** requires a running turn. A timely end can leave the work run warm. On expiry
  the runtime records the interruption and closes the run before answering the person.
- **Stop** interrupts a running turn and closes the run. [Note 47](47-run-settlement.md#4-answer-the-stop)
  defines when Stop answers and how a repeated request gets that answer.
  The turn, close and queue read can each take `Policy.Ending` before forced cleanup. Group proof
  can take longer. An open hand-back bars Stop and Interrupt. Say queues for a later turn while the
  agent returns a result, its files are copied or a steer awaits its receipt. After success, Stop can
  still pause a session with messages waiting before the next turn starts. Once the
  run is closing it takes neither Stop nor Say. A session close clears its undelivered inputs.
- **Resume** can queue behind Stop. A stop that already records a failure bars it.
  A root stopped automatically at a limit still offers Resume while a helper settles.
  Until the helper returns or the last descendant releases the folder, whichever comes
  later, the reply says the root is still settling. Otherwise an open door bars Resume.
  The life holds a queued Resume through settlement and checks again before preparing the next
  attempt from `Stopped`. It answers at opening. A preparation refusal leaves the session
  stopped. Resume adds no input. It continues a cut turn only where
  [nothing here could run the cast](#failures).
- **Send** uses `Verb.Say` (`session.say@1`). The runtime stamps `from` on the verb and
  entry from the [kernel read](36-microkernel.md#the-kernel). The window charter member
  gives `person`, other members `service:<name>` and a session or helper `session:<id>`.
  A consumer with a missing or empty session id gets `consumer:<id>`.
  Both the verb and the message entry require the stamp.
  Replay refuses a message without it. The request supplies only the words. Keep them
  verbatim and label other senders for the agent on turns, offers and plain seeds.
  The context reports the stamp as `author`, and a root say's [seat](53-press-seat.md) as `seat`. The entry keeps the request key as
  `operationId` so the [page](46-thin-window.md#presses) can confirm recording from the
  transcript. During a limit wait the message itself wakes the session and supplies the
  next input. Only the runtime supplies a reset or continuation.
- **Change limit policy** (`Verb.ChangeLimit`, `session.limit@1`) replaces
  [the order of steps](44-limits.md#what-to-do-at-a-limit).
- **Go on with another model** (`Verb.Move`, `session.move@1`, [note 173](173-another-model.md)) gives a waiting conversation to another cast.
  With an empty body that is the next one the role's `next` allows. With a provider and an optional model it is [that one](194-directed-move.md), whatever the role
  names, and a stopped session or an outage pause takes it too. Another effort alone is asked of the open run first,
  and one that takes it goes on ([note 199](199-effort-in-place.md)). The runtime reports why a move cannot proceed. The current agent keeps
  the work in that case. The header keeps the action after parking. An idle conversation
  with no live consumer after restart looks up the role again before choosing.
  [Note 59](59-handover.md) also covers the agent's own initiative.
- **Compact** (`Verb.Compact`, `session.compact@1`) makes room in the context now ([note 127](127-compacting-by-hand.md)).
  The ask is recorded and stands until its end is, also over a restart. A turn at work ends first, and a wait at a limit too.
  A resting session with nothing to shorten refuses it.

### Acts and children

`Acts.cs` identifies an act by run, turn and provider id. For a decided own act, permission to
publish `act.own.<class>` allows execution. A refusal goes to the driver with its reason.
Reporting completion after refusal breaks the card. A seen act can finish even while a stop
awaits interruption. New decided acts then get cut off. Turn end cuts off unsettled own acts
in intent order. Each cut-off warns that the effect is unknown and needs checking before repetition,
unless the act was never let begin, which it then says. [Note 104](104-recovery.md) tells what each
ending of an act proves and how the next writer hears of it.

The [session terminal](51-surface.md#commands-machine-and-usage-slice-8) publishes the same
Run act from the session's consumer. The approval shows the working folder followed by
the command written so that reading it again gives the same arguments, empty ones included. The
session inbox checks the operation key and the current command before resolving a parked
attempt. Input, end of input and Stop address an existing command directly. Only a new
Run can need preparation. A refused preparation leaves the session parked and its key
available for retry. The inbox orders the launch against Stop. The command
belongs to the session across turns. Drain it before committing a stop or terminal transition
that can release the copy to Work. No provider turn is required.

Only the originating running turn receives a door result. A door can outlive the run and hold
its consumer until settlement. `Results.cs` keeps results longer than `Policy.Whole` (16,384
characters) through Hal at `results/<session>/<intent-seq>.txt`. The entry retains a head with
the path and the ID of those exact UTF-8 bytes, or the reason writing failed. [`GitBlob`](../../src/Packages/Daoris.Passages/GitBlob.cs)
works the ID out in place, so a result waits neither for a checkout being
prepared nor for a Git that may not be installed. [Opening it later](49-layer-5.md#copies) waits for neither.
An agent given only the head [reads the lines it needs](177-going-back-to-the-original.md) with `read_source`.
Live door calls receive the whole result.

A request whose body cannot be read is refused with the reason, whoever sent it. An extension's service
may send some of these kinds, and a badly written one ends neither a session nor the service.

`Helper.cs` accepts `helper.start` with a brief and optional cast. The caller gets the child id. The receipt explains how to yield until a result or failure starts another turn.
For every start, including a helper's, `WriteAsync` reserves the inbox before publishing
`session.requested`. A press can queue there as soon as the request appears. The life begins
with preparation after commit. A failed write releases the inbox and answers pending callers.
The parent opens the child under its own consumer, so the gate sees the entire chain. The child
inherits place, folder, harness and doors, serves no role queues and can take direct work. Its
own `session.requested` keeps the inherited folder across moves and restarts. It starts
with a separate pin for the same role instructions and a brief of its own.
[Note 44](44-limits.md#which-account-runs) covers its account.

`HandOffs.cs` serves `hand_over`, the agent's own hand-over of unfinished work. A role offers it
only by declaring the door (`act.hand_over@1`, a tool); its one argument `text` says what the
agent did and what is left, and must not be blank. A run is offered the door only while one of
the role's `cast.next` casts has not worked on the session: a cast counts as its provider and
resolved model, any account, and every work run of the session counts, plus the cast about to
run. So the receiver can finish but never hand back (no A→B→A), across new runs and resumes.
`DoorAsync` answers a call while such a cast is left, telling the agent to end its turn, and
refuses it once otherwise, telling the agent to finish the work itself. When the calling turn
ends normally, `LimitPolicy` chooses with the person's hand-over plan (`HandOverAsync`: the
role's `next` in order, account checks, maker avoidance), restricted to the casts left; the
machine then takes the same `Move` as a limit or the person, recorded as `session.moved` with
`byAgent`. The receiver opens cold on the same entries, so it sees the person's words and the
tool outputs; its next input is `continue` with the hand-over text, which carries even where a
provider cannot replay another's tool calls. After any change of model, whoever made it, the first
input also says [what is still out and who waits](171-taking-over.md) (`Relay.cs`, kept in
`turn.started`). A question the sender had in hand stays with the session until the work is done,
also where nobody can take over. An interrupted, limited or stopped turn makes no
hand-over. A cast that cannot be prepared returns the work, once, to the cast it left.
If no cast can take it at turn end, the sender gets the reason and continues on its own.
The choice tests the conversation and actual next input including the full handover note
against each candidate's window, and again once [its account](192-model-window.md) is known. An accepted handover precedes a helper's implicit return
of its last line. A cast whose handover was accepted cannot offer it again in this session, even if the move
fell through. The accepted call and the run it came from supply this evidence on replay.

`Completion.cs` lets a helper yield its last completed text when no work, offer, question,
door or child remains. A person's stop or interrupt during a turn holds that return until a
person's message arrives or a queued message from the person starts a turn. Other unsuccessful ends can fail the
helper. Stopping the child leaves it resumable. A parent's stop, completion or failure ends
unfinished descendants. If a helper is already stopping, settlement also records the
parent's failure reason and returns the close so both stops can answer. A recorded
child close suffices to supply a missing return on replay.

## Failures

[Run settlement](47-run-settlement.md#3-one-settlement-input) governs cleanup, the exit
wait and when a run can be replaced or the session ended.

- **Step or call failure.** The life feeds `Input.Failed` to the machine. [A conversation with work behind it](210-a-moment-of-trouble.md)
  can stop with the reason and resume in place. A first opening, a helper, a leased session or a permission violation can still end in failure.
  If even the failure cannot be written, the runtime recovers the session in place.
  Recovery also handles a [failed child return](47-run-settlement.md#4-answer-the-stop).
- **A cast nothing here can run.** Its driver is gone, or cannot keep to the settings as they are now. A conversation
  that has done work stops, whether or not its provider has accounts. Its cut turn and queued messages wait for Resume.
  One that has done nothing, a helper and a session under a folder lease fail. `Became.Unfit` holds the cast and the
  obstacle beside the sentence in `Why`. The fold and the window go by the obstacle and never read the sentence. A
  person's stop has neither.
- **Provider death.** Unexpected death at first launch or between turns fails the session.
  During work it cuts the turn and records the exit and last lines where known. A person's
  interrupt or withdrawal that ends the run spends no retry. A death during a question
  interrupts the request and arms backoff once. The next run skips the ended question.
  A retry frees the place, keeps the attempt and seeks admission after back-off. A continuation
  that dies opening can spend another retry. `Policy` allows two retries by default with two seconds' back-off.
  The timer names the attempt and run. A stop drops an undelivered continuation.
- **A turn the provider did not serve.** Four endings look alike from outside and need different answers, so the driver
  says which one it was from typed evidence, never from the words of an error. With no such evidence the turn ends as a
  plain `providerFailed` and nothing below applies.

  | What happened | The driver reports | What the runtime does |
  |---|---|---|
  | The context is too long | `overflow` | [Shortens it](#compaction) and goes on with the same cast. The account is untouched |
  | The account's allowance is spent | `LimitHit`, then `limited` | The [limit policy](44-limits.md) |
  | The service or the account cannot serve | `providerFailed` with `outage` | `lasting` where time alone changes nothing, such as a refused sign-in or a model the account lacks. `passing` for overload, a lost connection or a server error. Both go to another cast at once where the role allows one |
  | A person stopped or interrupted it | `interrupted`, or whatever the turn ended with | None of these. The person's own action counts first |

  With no other cast, the run sits a passing outage out where it is, provided the role's `onLimit` waits. The pauses are
  one, two, four and eight minutes (`Policy.Outage`, `Policy.Outages`), since a provider's program has already made its own quick tries.
  A turn that ends any other way starts the count again. A message from the person ends the pause at once, the cut turn still first. A stop
  cancels it. After the last pause, on a lasting outage or where the role does not wait, the session waits for the person.
  Its standing (`Standing.cs`) meanwhile is a wait for a resource, `outage`, and it owes no sign of life.
  A reading ends with the reason at once, because an interrupted one proves nothing and its caller would wait until the deadline.
- **Passing work on.** A cast that dies past its retries, cannot be prepared or run, cannot serve a turn or cannot hold the
  conversation leaves the work to the next one its role and pins allow, in the order of a [limit](44-limits.md), without
  waiting for a reset. `session.moved` keeps why in `failed`. A cast that never opens gives the work back to the one it
  left, once, with the reason in `back`. Every cast that failed this work stays passed over until a turn ends well, so failing casts cannot
  hand it round. With nobody left the session ends as it would have without the move.
  Only a move the person asked for differs: until its cast has ended a turn well, the work goes back to the one before it, once.
- **Shutdown and loss of a life.** The runtime leaves its group and returns racing requests.
  Cancelling a pending read stops fresh takes while its consumer can still renew started work.
  A detached caller can rejoin a keyed door for a later answer. [Note 47](47-run-settlement.md#5-shutdown-and-restart-checks)
  defines which holds survive, how a replacement inherits its inbox and when loss requires a host restart.
- **Restart.** `RuntimeService.ClaimAsync` declares and joins the group and resumes its held
  requests in one kernel unit. If a refused resume's old lease had already lapsed when
  the kernel judged that unit, retry the whole unit without the holds expired at that time.
  A refusal on a live hold or on the group itself still fails startup. The kernel
  sets their leases and the runtime renews at half of the same declared lease,
  even when it changed across restart. The claim owns those timers through service startup and
  replay. Failed startup, expiry and quit cancel the renewals. `Replay.cs` folds the session facts
  through the watch's starting position. [Group proof](47-run-settlement.md#2-one-owner-and-one-way-to-start)
  covers every unmatched launch. `Recovery.cs` closes a lost run once, including one that never
  reached `Ready`, cuts running
  turns and honours recorded hand-backs. A lost turn can need a continuation without spending a retry. Stopped,
  done and failed sessions stay so. An interrupted work session normally needs one continuation.
  A queued session keeps its input. A lost summary adds none. [Note 43](43-once.md) covers
  recovering keys and receipts, including unstarted role work and a committed move.

Replay visits parents first to end orphaned children, then supplies missing outcomes from
descendants up, in close order among siblings. Active sessions ask for admission before queued
sessions, which ask again in recorded queue order. The service orders grants by holdings
and age. Recovery precedes new verbs in each inbox.
A listener serving queues, awaiting answers, holding children, waiting for a reset or holding
[direct takes without entries](47-run-settlement.md#5-shutdown-and-restart-checks) prepares a
consumer without a run. Other idle sessions prepare on a message
or direct question.

## Mid-turn offers

Each offer keeps its turn's input and a single outcome. Confirmation inserts the message after that
input and before the turn's output, in offer order even when replies cross turns. The
offer records acceptance immediately. The message joins the covered prefix only when
the provider holds every entry ahead of it. A trim updates the input reference along with
the window. If the input disappeared, append the confirmed message.
Only an explicit miss on an open offer queues the message, even if the turn just ended.
A later queued message waits for that decision. A proof reader takes additions on a separate turn.
A receipt without an offer breaks the card.

At the `Policy.Ending` deadline, record `context.unconfirmed` and release the wait for
hand-back. Drain replies ahead of exit proof. Folding a cut, `run.closed` or
`session.closed` makes every open offer unconfirmed. Only a late acceptance can change
that outcome. Ignore all other repeat receipts. Only the person can resend an unconfirmed
message, since automatic redelivery could repeat a message the provider took. A task's writer that goes on
after a restart is [told such words with that doubt](204-the-same-writer-after-a-restart.md#words-nobody-can-account-for), since nobody may be there to resend them.
Stop keeps queued messages for Resume. Final session close marks those still queued as
undelivered. The window shows a [receipt for each entry](46-thin-window.md#delivery-receipts).

## Context

[Daoris.Runtime.Context](163-context-package.md) owns the rules of this section and the next. It assembles the
entries in delivery order, keeps what the makers measured and plans what gives way.

**Context** (`session.context@1`) reads the window even for an ended session.
`SessionContext.cs` returns `session.window@1` showing the entries, waiting inputs, the
`exitWait` flag for a slow close, estimated fill, the maker's count, each opening's cast and
sent ranges, and compactions. `window` is the whole model window, `limit` is the window without
the reserve, and `compactAt` is where compaction starts while a life holds the session. `windowSource`
says who told the size, and `ran` which model and effort really worked. All of it is
of the agent in `cast`: the one that comes from the moment a move is written, else the one held,
else the last that worked. The count stays after its program has ended, until another agent opens.

`RunPlan.cs` selects the named model or the first on the card. A driver can accept an
explicit name for the provider to check at launch. An empty catalogue supplies no default.
Keep the last measured window for each provider, account and work model with the account's fingerprint, even when `Fill` precedes `Ran`.
The work opening supplies the provider and the account. `turn.started` and the turn's end tell which count is
still fresh, because the driver's routing number stays off the wire. The observed model selects the capacity measured on that account, including on reopening the same cast.
Until measured, use the window its maker [listed for the account](192-model-window.md), then the one on the card. After a reroute to a model
that none of them knows, Daoris makes no admission or compaction judgment
by guess. Until the first fill, the provider's own overflow or compaction is the
truth for that turn. A summary has no part in the work measurements.
Both pressure and the hard limit use capacity less
`Policy.Reserve` (4,096 tokens). Native entries use reported counts where available and
otherwise round each piece up at one token per four UTF-8 bytes. Plain seeds count the whole
rendering including labels and separators. Calls stay paired with their result or cut-off.
For a warm or cold opening with a known limit, the entire window must fit beside the next input.

A cold open sends the whole window. `Ready.Seeded` confirms it. At work turn end `Ran` can
extend coverage through the entries the run received. Coverage stops at a gap such as a late
door result or a cut-off. A cut cannot confirm delivery of its door results. A warm open
requires mark support, the same provider, account, model and effort, and an exact covered
prefix. An effort the person [names later](199-effort-in-place.md) goes along with the mark. It sends the suffix. A driver may have to launch to discover a refused mark.
When it throws `MarkRefusedException`, it has reported nothing. The life settles the warm
launch before opening cold once with a fresh machine and group under the same run number.
Rewriting the window or provider compaction retires the mark.

### Compaction

The runtime checks at work turn end, wake and admission, and again if launch changed
the inputs. For both pressure and the hard limit, add the next input to the larger of
assembled fill and any live count for the logical run and resolved cast being planned.
Settlement finishes compaction for the run it closes. A fresh admission uses assembled
fill alone, even on a warm resume. Above the threshold, trim in order and measure
again after each step. Configuration can override
`threshold`, `retain` and `cast` separately in the role or defaults.

| Policy | Setting | Default and reason |
|---|---|---|
| `Threshold` | `threshold` | 80 percent of the model window left after `Reserve`. The remaining fifth allows for tool output and errors in the estimate before the next boundary. |
| `Retain` | `retain` | Two completed work turns. This keeps a request and its follow-up together even when the first produced a long result. |
| `CompactionCast` | `cast` | Unset means the session's resolved cast, including a start override. It already has a driver and a suitable window. A deployment can choose a cheaper cast by giving a provider and optionally a model and effort. |

When the person asks, no threshold decides. The retained turns stay whole while the part before them is the larger one. The
agent's last words stay as well, and a window of unknown size is measured against what it holds.
`context.compact.ended` records what came of it.

Consider only delivered entries before the first retained turn input or the first entry
outside the covered prefix, whichever comes first. Skip pins, open acts and questions,
the question in hand and cut-off warnings. Waiting inputs and unconfirmed offers are
outside the assembled window.

Lines [taken along from another session](92-branches.md) are all behind the new one before its own first run. None of those turns
is retained there, and nothing has to be confirmed first. The agent's last words stay as for a person who asks. What had been trimmed by the line it
goes on from [is trimmed there too](172-going-on-from-a-long-exchange.md), so only what came since can call for another summary.

A program that has to read everything from the start is given [older files by their beginnings](175-files-already-read.md) even below the threshold, where its role
lets it read files. A run that goes on from its mark is left as it is.

1. Shorten old results and long calls to heads (`Policy.Head` defaults to 256 characters) where this saves
   tokens. Each says which file in the session's folder has the whole of it, or why it could not be kept.
2. Drop eligible thoughts from the delivered spans.
3. From the oldest eligible stretch containing more than past summaries, take the longest
   prefix of whole entries fitting beside the summary prompt. Close the work run and keep
   the place. Open cold with no Daoris doors. Use the first [summary cast](44-limits.md#which-account-runs)
   resolved for the attempt. `Policy.SummaryTimeout` allows five minutes for launch and one turn.

A provider's refusal of the context counts as pressure whatever the card and the estimate say. The window then holds no more
than the estimate of what was refused, and a summary reads at most half of that. The recent turns, which `retain` otherwise keeps whole, give way
where the older ones free too little or the provider refused again. The same cast then continues the turn. After three
refusals in a row without any work between them, or with nothing left to shorten, only a cast with a larger window takes the
work. Without one a conversation waits for the person and a helper fails.

Only a shorter, nonempty final text from a confirmed yield replaces the stretch.
A summary keeps unfinished fragments as a partial even on yield. A summary ending in
`Stopping` discards those fragments, including on interruption or recovery. Summary partials
stay out of the seed.
`context.trimmed` records the cause, dropped spans and replacements, or a failure with no drops.
The record retains every entry. After a summary try work once with the resulting window,
including any earlier trims. This pending opening survives restart. Only exceeding the hard
limit fails the session for size.

## The driver interface

`Driver.cs` defines `IDriver`, `IRun`, the optional [`IEffortRun`](199-effort-in-place.md) and `IRunSink`. The wiring indexes drivers by
`Describe().Provider`. The card gives model windows, seeding, marks, mid-turn messages,
restriction, delivery of refusal reasons to the agent and coverage of each act class.
A decided class waits for permission or a door
result. A seen class reports without waiting unless a particular call asks for a decision
([Grok](74-grok.md)). That call follows the same permission path as a decided class. Unnamed classes are unseen. Doors are always
decided. Restricted runs require a driver able to disable provider tools. Ordinary full
runs leave them on. The driver suppresses automatic compaction where possible. When the provider compacts,
the driver reports `ProviderCompacted` and the runtime retires the mark. The runtime owns retries and restarts.

[Role readings](49-layer-5.md#role-requirements-slice-9-built) require a leased,
read-only Work start. Resolve the role's cast and next choices through configuration,
excluding unavailable accounts and drivers that cannot run read-only or restricted.
The start's `avoid` names the authors' sessions. [Every maker each ran](209-answers-and-later-words.md)
counts, including one it left partway through. Prefer a ready reader outside those families. If no such reader is
available or an author's maker is unknown, record the fallback and show it with the verdict.
Each attempt checks this against its prepared cast. A move at
a limit preserves read-only capability and avoids introducing a family the reader should avoid.
Retry a proof vacancy under Work's deadline. A reader
needs `hand_back`. Work can also offer [project history](49-layer-5.md#reading-the-record)
when the role has `record`. A [retrospective](49-layer-5.md#running-a-retrospective)
requires both `record` and `status` in addition. Work lists its required and optional
tools on the leased read-only start. A missing required tool or unavailable cast
fails that attempt.
Only a successful hand-back for the reader's current run and turn marks the act outcome.
Work stops enforcing its deadline on that mark.
The session close carries the reader's completion evidence from the same fold that
ends the turn and settles the run. A retry cannot erase an interruption or unclean exit.
A clean exit is the runtime's own close of the resident run with a known exit code: zero, or
any code once the reader has handed back, because the runtime then stops the provider mid-turn
and the exit only answers that stop (Claude Code reports the aborted hand-back call and exits 1).
A terminal protocol failure invalidates the reading even if the driver exits
with zero during a runtime close. Derive family from the model that ran, using what the card says of names that begin
that way, then the driver's family for a single-family card, and the model name when none declares one.

`Open` receives `RunStart` with cast, harness, read-only flag, folder, environment, [setup](117-your-own-setup.md), seed, mark
and offered doors. `Ready` says what became of the setup, and the run's record keeps it. [RunDoor](../../src/Daoris.Runtime/RunDoor.cs) supplies the declaration's description
and argument schema, with a default description when omitted. The installed drivers supply
`{}` for omitted arguments and preserve an explicit `null`. `ReadInput` checks every
door through [configuration's schema subset](39-configuration.md#the-settings).
Validation decodes strings even without length bounds or a field schema. Invalid Unicode
raises the same `JsonException` as other argument errors before the driver reads the body.
The runtime also checks that a question has one target and an absolute deadline
and that a helper's model, effort or account comes with a provider.
For a typed door the raw JSON object becomes the act body.
A driver answers a mismatch with the reason before any proposal, so no intent or
service request is recorded for that call.
Without a declared schema a text door takes just the string field `input`. Hand-back takes `result`.
Questions and helpers take their checked objects. The driver's only route to Hal is the machine
the life supplies for this opening. `RunMachine.cs` settles launches through Hal, opens each registered group and starts
in it through the consumer. Closing bars more starts. The runtime can end the group
through its own handle even when the consumer is gone. Program streams stay off the
record. `proc.ended@1` routes by starter and tree.

`Turn`, `Say` and `Interrupt` name the turn. `Decide` and `Result` name the act. The driver
uses an act id once per turn. `Policy.Ending` bounds each interruption, change of effort and close and must
exceed the slowest configured close (more than 12 seconds for [Claude](42-claude-driver.md), D28). `RunReports.cs`
translates reports in order. Ready comes first unless opening fails. One `RunEnded` ends the
run. Undecodable bytes become `Malformed`.

Before making facts, `RunReports` drops evidence, text, usage, fill and ends outside the
running turn. A [context breakdown](131-context-details.md) can still refine a live reading
for the turn just ended, while its run and model remain the same. Acts must name the
reporting run. A proposal from an ended turn of that run
still records intent and an immediate cut-off, even during the next turn. An `ActDone` without
an open own act matching the full id fails the session. Message receipts follow their offered entries across turns.
Quota, limits, provider compaction and diagnostics belong to the run.

  | Report or runtime deadline | Where it goes |
  |---|---|
  | `Ready(mark, tree?, seeded)` | The opening with its driver-owned mark, launched tree and seed confirmation |
  | `Ran(turn, provider, account, model, effort)` | `turn.ran` records the model and effort together as reported. An omitted account keeps the previous account for the turn. A reported model outside summarisation selects the work model. [80](80-effective.md) distinguishes the request, the applied setting and the tier that ran. |
  | `Partial(turn, part)`, `Text(turn, said, tokens?)`, `Thought(turn, content, tokens?)` | Live text to the stream, completed texts and thoughts to entries by the agent |
  | `Progress(turn, steps?, patch?)` | `turn.reported` replaces the reported plan or that turn's patch. An omitted field leaves the previous value alone. |
  | `SayTaken(entry)` | `context.taken` |
  | `SayNotTaken(entry)` | `context.deferred` for an open offer |
  | [Open offer deadline](#mid-turn-offers) | `context.unconfirmed` |
  | `ActProposed`, `ActDone` | The intent with any reported paths and lines, and the provider's own outcome |
  | `Usage(turn, input?, output?)` with optional `Cost` | `turn.usage` with reported token totals so far, excluding cache tokens, and any provider amount in its original currency |
  | `Quota(status, resets?, overage?, utilization?, window?, blocks)` | `account.usage` with the run's account, reading and driver's verdict on whether the window blocks use |
  | `Fill(turn, tokens, window, model)` | `context.fill` with the measured model, live count, capacity and any categories the program reported. Only the selected work model's count applies to its run and cast. Opening another cast, compaction or a turn ending without a fresh fill for that model retires the live count and keeps the capacity. After a close the count is still told, and no longer used to plan a fresh run. |
  | `ProviderCompacted` | `context.compacted` records where the provider compacted |
  | `LimitHit(account?, resets?)` | `account.limited` with the reported or cast account and any known reset |
  | `Malformed(raw)` | `run.malformed` keeps the line whole |
  | `TurnEnded(turn, reason, detail?)` with optional `Outage` | The end of this turn alone, including a [provider failure](#failures) and whether time can mend it |
  | `RunEnded(reason, exit?, last lines)` | The owner keeps the evidence until settlement writes `run.closed`. Only a death spends a retry |

A driver's `Accounts` can be absent. Such a driver requires no sign-in. A driver offering
account discovery can do so without a home variable ([note 73](73-ports.md)).

The runtime resolves tool file names through the [system's paths](73-ports.md) when recording
an action. The activity row and output index use that fact directly.
[SessionOutputs](../../src/Daoris.Runtime/SessionOutputs.cs) folds the session record for
inspection. It keeps the last reported plan and each turn's latest patch alongside completed
action results, their file locations and hand-backs. Each carries its source sequence and
time. The model window can drop an entry while its recorded evidence remains readable.
Index by turn and sequence as each fact arrives. Look up a result by sequence and a file
observation by path and optional sequence. Replacing or retracting a patch removes its
old result and advances the artifact revision.

## On the bus

The runtime joins the start-at-commit group `runtime` before replay. It accepts concurrent
requests so a held verb cannot block a hand-back. Facts name the session as subject. Kinds
use `@1`. The planned `runtime.drain` currently receives a refusal.

| Kinds | Made by | Read by |
|---|---|---|
| `session.start`, `resume`, `stop`, `interrupt`, `limit`, `move`, `compact`, `context` | the window or sessions through doors | the runtime takes |
| `session.say` | the window or a permitted bus caller. No agent door | the runtime takes |
| `runtime.drain` | the updater | the runtime takes |
| `session.requested`, `opened`, `state`, `closed`, `stream`, `asked`, `answered`, `run.opening`, `opened`, `waiting`, `closed`, `malformed`, `turn.started`, `reported`, `ran`, `usage`, `ended` | the runtime | the window watches and the runtime folds |
| `context.taken`, `context.deferred`, `context.unconfirmed` | the runtime settles [mid-turn offers](#mid-turn-offers) | the window watches and the runtime folds |
| `context.entry`, `fill`, `compacted`, `trimmed`, `compact.asked`, `compact.ended`, `act.intent`, `outcome`, `cutoff`, `account.limited`, `account.usage` | the runtime | the same |
| `act.<door>` (a request), `act.own.<class>` | the session's consumer | the service takes door requests and the window watches both kinds |
| The role's queue kind or `work.ask.<role>`, `work.ask` (requests) | the asker's consumer | a role's queue, or one session by consumer id |
| `work.answer`, `work.interrupted` | the taker | the request's maker |
| `session.waiting`, `session.limit.changed`, `session.moved` | the runtime | the window watches and the runtime folds |
| `work.ready`, `runtime.park`, `work.reset` | the runtime | the session's consumer |

## Settled with evidence (asked of Fable once)

- **E1. Receipts last at most one kernel run (D26).** Session and question ids outlive
  receipts. See [the key of a request](43-once.md#one-key-for-the-life-of-a-request).
- **E2. Consumers last at most one kernel run.** Recovery prepares a new attempt as needed.
- **E3. Replay starts at the beginning.** `DeclareAndJoinAsync` gives the last read position.
  `ReadThroughAsync` folds `runtime.facts` through it and the runtime leaves the watch.
  This avoids a marker or a second table beside the record. A snapshot can wait for measured need.
- **E4. The wiring supplies `Policy` and `TakeLeases`** in `RuntimeService.cs`. The reset
  margin and probe delays live in [`Limit`](44-limits.md#hold-and-wake-once).
