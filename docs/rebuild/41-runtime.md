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

`Machine.On` is the pure state machine. Given the folded session, its window budget, the verb in hand and one input,
it returns ordered facts and actions. The runtime commits the facts, receipts, replies, wakes and
keyed calls together across the runtime and session handles ([note 43](43-once.md), D29). The machine
can project the step on an immutable session. Only a successful commit updates the live table, through
`Session.Fold` with each fact's returned sequence. Driver calls follow that commit. A step with
nothing to write carries out its actions directly. Only `session.state` changes
the folded state. A session can be queued, starting, working, acting, waiting on the person, stopped,
done or failed. `Resident` records separately whether it holds a run. A parked session stays
`WaitingOnPerson` with `Resident` false. Its attempt can still read work.

`Life` owns one inbox per session across stops and resumes. It processes verbs, admissions, timers,
driver reports and call failures in order. The session takes a verb into hand before acting on it
and queues other verbs behind it. Calls made on the life can block it until they return a task.
An asynchronous stall after that leaves the life free to read reports and verbs. A thrown or faulted
call reaches the inbox as a failure of that run. Once detached, a run cannot send reports into its
replacement.

On shutdown the runtime leaves its request group and gives back any request taken as it left.
These requests, including starts, wait for the next runtime while their makers and deadlines
allow. The reader keeps routing Hal exits while the lives stop. Each life closes its run.
It leaves consumers with outstanding calls, helpers or held work attached until the kernel stops
so recovery can resume them, and releases the other attempts. It refuses any verb still in hand,
including a stop, and those waiting behind it because the runtime is stopping. The runtime
releases its lease and handle after the lives stop.

### Policy
The wiring supplies one `Policy` at open. It sets resident capacity, the interrupt and close bound,
the result size, retry allowance and back-off, the token reserve, compaction and the park time.
`Policy.Park` is positive and defaults to five minutes to keep the run warm across short pauses.
`Policy.Ending` must be
positive and exceed the longest close of any configured driver. Claude can spend six two-second
waits finishing stdin, requesting stop, waiting for exit, requesting a kill, waiting again and
draining output. Allow more than 12 seconds. A shorter bound can turn an orderly stop of a stubborn
tree into `CloseFailed`.

The attempt takes these defaults unless its settings say otherwise. A `compaction` block in
`defaults` or a role (note 39) can override each of the three keys separately.

| Policy | Setting | Default and reason |
|---|---|---|
| `Threshold` | `threshold` | 80 percent of the model window left after `Reserve`. The remaining fifth allows for tool output and errors in the estimate before the next boundary. |
| `Retain` | `retain` | Two completed work turns. This keeps a request and its follow-up together even when the first produced a long result. |
| `CompactionCast` | `cast` | Unset means the session's resolved cast, including a start override. It already has a driver and a suitable window. A deployment can choose a cheaper cast by giving a provider and optionally a model and effort. |

`Policy.Head` keeps 256 characters, enough for a few lines of a diagnostic at about 64 tokens.
`Policy.SummaryTimeout` allows five minutes for launch and the single turn together, leaving
time for a long seed after a minute of handshake without holding a place indefinitely.

## The life of a session
- **Start.** `session.start@1` takes the role and place as configuration names them, an optional
  cast (`provider`, `model`, `effort`, `account`), an optional `onLimit` list and the brief as its body. The runtime writes
  `session.requested` and answers `session.started@1` in one unit. Its `session` is the start request's
  sequence number. A denied fact refuses the start. A lapsed take or withdrawn request leaves
  no session to prepare.
- **Prepare.** For a session without a parent the runtime asks configuration for the next attempt,
  beginning at 1, with its role, place, requested cast and any exclusions recorded by a [move](44-limits.md#moving-and-measuring-10c).
  It reads the reply with `Given.FromBody`. A helper opens
  under its parent's current attempt as described below. The kinds and givens still live in
  configuration pending the protocol split in note 39. `session.opened` records the attempt,
  consumer, role, place, requested cast and whether the attempt serves queues. The first opening adds pinned instructions (empty
  until supplied) and the brief. Further openings keep all entries, runs and turn numbers.
- **Admission.** At most `Policy.Resident` runs can hold places. A prepared session needing a run
  starts or queues in arrival order. A stale admission cannot start a stopped session or another attempt.
  A queued session that stops gives up its place, even if just admitted. Resume queues afresh.
  A parked reader can reserve a place for role work only if one is immediately free.
- **A run opens.** The wiring passes the drivers to `RuntimeService.OpenAsync`. The runtime indexes them by
  `Describe().Provider`. Configuration takes the start's whole cast if supplied, otherwise the role's,
  then selects the account. The consumer and the run take their provider and account from that choice.
  Context assembles the window against the selected driver's card.
  When the driver launches a program, the session's consumer asks Hal so the gate judges the start like
  any other act. At Ready the runtime writes `run.opened` with the run's number, cast, window, how it opened,
  the new mark and Hal's tree name where there is one.
- **A turn.** The first run opens with the instructions and takes the brief as input. Thereafter
  the oldest eligible input goes to the next work turn. Recovery puts `continue` first.
  A [limit wait](44-limits.md) admits only a person's message or its own reset.
  A summary run takes its own prompt and leaves that queue alone. The runtime writes
  `turn.started` with the input entry number before calling `Turn`. It keeps streamed fragments
  until completed text or turn end. Before a cut or forced interruption it writes unfinished text
  as one `partial` entry alongside `turn.ended`, clearing the fragments.
  Each `turn.ran` refines what provider output establishes about the actual provider, account,
  model and effort. `turn.ended` keeps the best evidence and the reason. Yield, interruption,
  overflow or `providerFailed` with detail can leave the run ready for further input.
  A limited turn applies the session's override or the attempt's `onLimit` after
  hand-back and stop. A policy stop schedules no wake. It leaves a top-level session resumable
  and returns a helper's failure to its parent.
- **Hand-back.** The runtime serves `hand_back(result)` for consumers it holds. The originating
  turn receives the door result. When that turn ends the runtime writes `session.closed` with the
  handed-back input, closes the run and releases the attempt. Success after the turn ends closes
  the session immediately, even during retry back-off. A pending result never crosses attempts.
  The starter reads the result by session id. A helper's result goes to its parent as input.
  An idle session can wait for the person, a question, an answer, a helper or a timer.

### The person's verbs
Each verb is a broadcast request naming the session as subject. The runtime refuses a verb addressed
directly to its consumer before acting because replay cannot see it. When the answer must wait for a later step, the first
step commits `Start` for the receipt before acting on the verb. The runtime answers `runtime.done@1` when carried out,
or `runtime.refused@1` with the reason. It refuses all verbs for unknown, done or failed sessions.
Only a stopped session accepts resume, and that is the only verb it accepts.

- **Say.** The message body becomes one entry. Writing it answers the request. A mid-turn offer
  names its work turn. During a summary the message waits for work. A driver that misses
  an offer returns the entry to the queue. A message reaching a
  session waiting on the person starts a turn, preparing an attempt first if necessary.
- **Limit.** While waiting at a limit, `session.limit` replaces the session's `onLimit`
  attribute. If a newly allowed destination resets sooner, the change [advances the wake](44-limits.md#what-to-do-at-a-limit).
- **Interrupt.** Requires a running turn. The deadline names the run and turn. A timely end
  lets a work run stay open. A summary run ends with its single turn.
  At `Policy.Ending` the runtime ends the turn `interrupted` and closes the run
  because the provider could still be working. It answers with the turn end and any
  successful hand-back, before waiting for close. A session serving a queue or with questions or helpers
  outstanding keeps its consumer. A waiting or new input can open another run.
- **Stop.** The life records the stop as it reads it. It interrupts a running turn and closes the run.
  The answer commits with the last required facts. The life then gives up its place and releases the
  attempt before processing the next verb. Without a resident run it releases even a place
  reserved during recovery, without waiting for a run report. The turn, close and outstanding queue read can
  each cost one `Policy.Ending`. The answer also waits for the recorded outcomes of its
  started helpers. Their cleanup can still be in progress.
  If the summary deadline expires while a stop awaits interruption, the runtime ends that
  turn as `interrupted` and answers the stop after the run closes. The session stays resumable.
  If the provider exits first the turn ends `cut` and the session stays stopped.
- **Resume.** Prepare attempt n+1 from the fold. Answer at `session.opened`. A refused prepare
  leaves the session stopped with the reason in the reply. The oldest pending entry supplies
  the next work input. With none the work run opens and waits. Resume never adds `continue`.
- **Hand-back takes precedence.** While the door is open, stop and interrupt are refused. After
  success, a stop is refused even if already waiting for the turn to end. A hand-back still
  open between turns holds queued and new input and postpones all compaction. A refusal
  frees the oldest eligible input.

### Acts
The run, turn and provider's id form one `ActId` shared by proposals, decisions, results and
facts. Each `act.intent` names the class, door where applicable, input and how the act was caught.
A working session with an open act is acting until the last one settles or returns a helper id.
The fold keeps each intent with its sequence number until outcome or cut-off.

- **Decided.** Only a running turn proposes a new act. The consumer's call commits with the intent,
  with `re` naming the intent and a key made from the session and `ActId`.
  A door's service takes `act.<door>@1`. The provider's own `act.own.<class>@1` has no taker.
  Permission to publish it lets the driver proceed. Configuration can hold a class through
  an `"is": "own"` declaration on its kind and a door cell (note 39). Explain shows the cell.
  These declarations stay out of the offered tools. Other classes retain full mode's allow.
  Configuration reads `gate.ask` and puts a full session's `config.ask@1` to the window. Waiting
  for the answer leaves the life free to take verbs.
- **Decision.** Admission or release of an own act sends `Decide(act, true)`. A refusal writes
  the outcome first, referring to the publish and giving the kernel's reason or the person's
  sentence. Then `Decide(act, false, reason)` tells the agent. A later `ActDone` for that act
  breaks the card and fails the session. The refusal stays its only outcome.
- **Seen.** For a reported class the card does not decide, the runtime records the intent
  as seen and the result at `ActDone`. There is no publish or wait for permission.
- **Outcome.** An own act's completion or a door answer produces `act.outcome`, except that
  a started helper supplies its outcome at close. The fold pairs the immediate result with
  the call. Only the originating running turn receives a door result. A stopped session
  keeps late input for resume and sends nothing to a driver.
- **Large results.** `Policy.Whole` defaults to 16,384 characters, roughly 4,000 tokens or
  a fiftieth of a 200,000-token window. Every watcher and replay pays for each entry. The runtime
  keeps a longer result under its own Hal write lease at `results/<session>/<intent-seq>.txt`
  in Daoris's home, even for restricted sessions. The entry holds its head and either the path
  in `kept` or the write failure in `notKept`. A live door call still receives the whole result.
  If the gate denied the publish in the intent's unit, the refusal uses the denied message's
  sequence for the file. A shortened helper answer includes the same `[kept]` path or `[not kept]` reason in the
  parent's turn text as in a plain seed. The estimate includes that line. If the unit is
  refused, the runtime asks Hal to delete the file it staged. It handles the original
  refusal even if Hal cannot delete the file.
- **Cut-off.** At turn end the runtime settles outstanding own acts in intent order before the
  next turn. Each `act.cutoff` adds `Machine.CutOffNote`, warning that the effect is unknown
  and must be checked before repeating it. Late answers do nothing. The runtime records and
  immediately cuts off any intent outside a turn. While a stop awaits interruption, it cuts off
  new decided acts and door calls. A seen act can still report `ActDone` until the turn ends.
  Closing a run withdraws any pending own permission with the run's token.
  A withdrawn call returns `kernel.ended` and leaves the act for cut-off.
- **Doors outlive runs.** A door call survives runtime shutdown. Even on stop or failure its
  consumer remains until the last answer, while the run's place goes at once. A replacement
  can use that consumer. Resume is refused while any doors remain.

### Questions, queues, parking and wakes (slice 7)
- **Asking.** Offer `ask` as a tool on `act.ask@1`. Its arguments are `text`, an absolute
  `deadline` (ISO 8601 with offset) and exactly one string target, `role` or `session`.
  The door refuses malformed arguments before acknowledging success. On success it returns
  its request's sequence number as text. The successful `act.outcome`
  records that question id before the driver receives it. The fold keeps the id with the
  question from the intent. Routing runs outside the life's loop so it can still read verbs
  and supply its consumer to helpers. If the session has stopped when the route returns
  to the inbox, the question waits for resume. For an active session the step commits
  `session.asked` and the work call together, with the question text as body, the target as
  subject and the id as `re`. The fact keeps the question id and its key, `question/<id>`.
  The id already names one sequence across the record.
- **A role.** The runtime asks `config.explain` for the target role at the asker's place.
  When its queues name one distinct concrete kind, the runtime broadcasts that kind.
  With no unique kind or a glob, the settings leave the choice open and the runtime
  uses `work.ask.<role>@1`. For example, declare
  `"queues": {"reviews": "work.ask.reviewer@1"}` and set `"queues": {"reviews": true}`
  on the role that serves it. Configuration declares `queue/reviews` before any session
  serves it. Idle members compete for its work. A single broadcast kind with the role in
  the subject would put the request in every subscribing group, since groups match kinds.
- **One session.** A `work.ask@1` request is about the named session's current consumer.
  Only that consumer can take it. Its life supplies the id, preparing a listening attempt
  if the session has none after restart. A missing or ended session interrupts the question.
  An open ends an untaken direct request with its reader. Once taken, the session can resume it.
- **Permission.** The gate judges both the door and the work request on the asker's
  consumer. Configuration compiles the rules (note 39). For example, a cell on
  `work.ask.reviewer@1` can refuse that publish even where the `ask` tool is allowed.
  The runtime has no separate list of who can ask whom.
- **Completion.** `session.answered` names the asker as subject, the durable question id
  as `re` and `question`, and carries the end and an `answer` entry. This single fact removes
  the open question and queues the entry as turn input, even when a turn is still running.
  The driver's entry starts with `Answer to <id>` on its own line, followed by the answer
  text, `kernel.timed_out`, `kernel.interrupted` or a refusal with its
  reason. Only an open question accepts a reply. A deadline is a take-by time.
  Once taken, the lease governs the work (D26).
- **One read between turns.** An idle session with a consumer and no pending message offer
  or act other than a started helper keeps one `ReadAsync` outstanding except during the pause
  after returning work. It covers both the role's taking groups (note 39) and messages about that
  consumer (D26). When a person's message, an answer or a helper's outcome is eligible, the runtime sends
  `work.ready` to the idle consumer. This puts the wake on the same read as incoming work.
  Without a consumer, a message first starts preparation. A request racing an already
  waiting input goes back immediately. No read remains to take another question during the turn.
- **A take.** The machine decides whether to reserve a place, take the work, reply or give it back.
  The life carries out those actions. Without a place a parked reader gives a role request back
  before recording input. Another idle reader can take it immediately. Only the returning reader pauses its next
  read for `Policy.Backoff` or until notified of input, so it cannot keep taking the same
  request in a busy loop. The take-by deadline applies again. Stopping
  or closing the session during opening also returns unstarted role work. Before detaching a stopped queue
  member the runtime wakes and settles any outstanding read so a racing take goes back too.
  A direct question can wait for admission because only its target can answer. A stop or
  session close before the work turn answers it with `work.interrupted` even while children close.
  A withdrawal cannot reopen a stopped or ended session.
  The life starts renewing the receipt as it takes the request. An accepted request becomes
  a `question` entry. Its `context.entry` keeps the work request's sequence and the taking
  group (null for direct work). Renewal continues through admission, any summary and the work turn.
  The wiring supplies `TakeLeases` at open.
  Each renewal runs at half the lease of its take, configuration's queue lease for a role,
  the kernel's direct lease for a session and the runtime group's lease for verbs.
  A role queue starts work at commit. The unit with `turn.started` for the question starts the
  receipt before dispatch. A summary leaves it unstarted. After start the role worker must
  answer, even on a stop. Direct work starts at take. A yielding work turn answers in the turn-end unit with `work.answer`
  carrying the last completed text, empty if it wrote none.
  A limit wait or move keeps renewing the same receipt through parking, preparation and the next work turn.
  Other ends while the take still holds answer `work.interrupted`.
  The life watches the receipt's end
  through admission, opening and the turn. Losing it drops only that question's queued
  input and releases its place, or interrupts the running turn with the usual bound.
  A withdrawal during a summary closes it and leaves other inputs waiting. A late notification
  cannot interrupt a later take.
- **Parking.** Whenever a resident run becomes idle with no eligible input waiting, the runtime
  schedules `runtime.park` about the consumer, including during a limit wait and after overflow,
  provider failure or interruption. The timer fires after `Policy.Park`.
  Only the same idle run and turn can act on it. A run stops being idle as soon as
  close begins, even while its final report waits in the inbox. The runtime closes the run with the
  stop bound, records its end as `run.closed` with reason `parked` and gives up the place. The consumer
  stays with the attempt. Its asynchronous read needs no process or thread.
- **Waking.** Normally a message, a taken question, a question's completion or a helper's outcome
  starts a turn. During a limit wait, answers and helper outcomes queue. The reader returns
  offers without replacing a held question and pauses until a message or the next timer.
  An older offer in front of a due timer goes back with a short delay to let that timer through.
  A matching `work.reset` takes only the `text` of `{ run, turn, text }` as input.
  A parked session seeks admission again and opens from its entries and mark.

### Helpers (slice 8)
- **Start.** Offer `helper.start` as a tool on `act.helper.start@1`. It takes a string `brief`.
  Omit the cast to use the parent's, or give `provider` with optional `model`, `effort` and `account`.
  On the parent's provider the helper starts on the parent's account. On another provider it can
  pin an account. For example, `{"brief":"Review the change","provider":"second","account":"night"}`
  selects `night` and uses the provider's default model. The caller cannot set the role, place,
  harness, environment, queues or doors. A malformed request or a refusal at the door settles the
  act immediately without starting a session.
- **What the turn gets.** As with `ask`, the door answers with its request sequence as text.
  This is the child's session id. Before giving it to the driver the parent's life writes the
  child's `session.requested` with the parent's session id and full `ActId` in `parent`.
  The same fact starts the child's fold and pairs the call with its immediate answer in the
  parent's window. The act stays open. The turn can continue, yield or park while the child runs.
  If permission came after a forced interruption, the start also seeks admission for any
  input that arrived while the parent was waiting.
- **Prepare.** Configuration's prepare opens a consumer under configuration (note 39).
  Preparing the child there independently would make it a sibling and bypass its parent's
  level at the gate. Instead the child asks the parent's life for its current attempt.
  On recovery that parent can itself be waiting for permission to open. At each runtime
  lease the child waits again on the same lookup until it completes or a stop cancels it.
  A missing parent consumer fails preparation with a reason.
  Configuration resolves the helper's [cast and environment](44-limits.md#which-account-runs)
  before the open. The parent's handle calls `kernel.consumer.open` with `kind=helper`, the child's
  `session` id, the resolved `provider` and, when selected, its `account`.
  The call returns the consumer id even when a person first has to allow it. The runtime
  attaches that consumer and uses the parent's harness and doors with no queues.
  A helper has its own brief and may use a cast the role never declared. It can answer a
  direct question, but only the role's configured members take its work. The runtime ends
  the helper's consumer on release with configuration's end operation. It accepts an
  already ended consumer and reports any other refusal.
  Configuration's standing allow passes each helper level. The gate judges every publish
  through the chain, including the door and the open itself. A restricted parent needs both
  allowed. No profile is copied onto the child. A change to the parent's rules reaches the
  whole tree. The existing bus and configuration supply everything needed.
- **Run.** The child starts with its own instructions and brief alone. It uses ordinary session
  admission, runs, questions, parking and verbs. A stop addressed to the child leaves it
  resumable under the same parent, even if the stop withdrew a pending consumer open.
  During preparation its life reads the same inbox for a stop or the end of its parent.
  Either cancels the open. Items read during the wait keep their order.
- **Settlement.** Without an explicit `hand_back`, a helper waits for open questions,
  helpers, doors, message offers and queued input. It checks again when a door settles,
  even on a late refusal, and at the end of a summary before reopening work.
  When a person interrupts or stops a running turn, `turn.ended` records who interrupted it
  and holds the helper. The hold clears when a person's message enters the session or starts
  a turn, even if queued before the interruption. The hold survives resume, direct work,
  settlement and recovery. Cutting a withdrawn question returns the helper to its prior wait.
  With nothing pending and no hold, a yield hands back the same text as a question would.
  A limit follows the same policy as for a parent. Overflow, provider failure or other
  interruption fails the helper with the turn's reason.
- **Return.** The child's `session.closed` supplies the outcome. Its parent's life writes one
  `act.outcome` for the matching open act, with `re` pointing to that close. It settles the act
  and queues one `answer` entry together. The entry begins with `Helper <id>` on its own line,
  followed by the hand-back on success or the reason on failure, including a failed prepare.
  It follows the same input path as a question's answer. A busy parent takes it between turns.
  A parked parent outside a limit wait wakes through `work.ready` and competes for a place again.
- **Tree.** A parent's stop, hand-back or failure ends its unfinished children, each closing
  its own children in turn. A child closed this way records a failure with the parent id.
  The runtime sends the outcome to the parent as soon as it records the close, even if
  a door still holds the child's consumer. Each driver close has its own `Policy.Ending` bound.
  Only a failure the child could not record needs a return at exit, without a close sequence,
  while the parent act is open. Replay supplies any recorded close the parent missed.
  A stopped parent keeps the outcome until resume. A done or failed parent never runs again.
  When the runtime stops, its lives read nothing further and leave the tree for recovery.
  A consumer that opens as the runtime stops is ended even if its attempt never reached `session.opened`.

### Moves at a limit
The first step that can act decides ([note 44](44-limits.md), D30). The runtime checks the
current provider's other accounts and the role's listed casts in policy order through explain.
A move commits `session.moved` and one continuation, closes the run and prepares attempt n+1.
Configuration reuses the live consumer, so calls, helpers and the held question stay with the
session. Its new run opens cold from the entries. A restart before that opening follows the
recorded destination with a new consumer. A person's `session.move` verb remains planned.

### Failures
- **A step fails.** The refusing member's index identifies the action. A failed or denied fact
  leaves the fold at the last committed step. The life feeds a step exception back as
  `Input.Failed` so the machine records the failure and releases the attempt. If that write
  also fails, the life still closes the run and attempts release. On a refused receipt the
  life lets go of what that member held. The machine retries the input except for a notice,
  an offer or a verb, including its prepare result. If a work reply loses to withdrawal,
  the life drops that take and retries a stop still in hand, including a policy change
  that stops the session. It releases an unused reservation or
  prepared attempt. A denied call leaves the kernel's
  decision. The machine records the refusal and its facts together before telling the driver.
- **The session fails.** For work, a missing provider or driver, a refused initial prepare, an invalid first
  report or a failed call closes the session with `failed` and the reason. A refused prepare leaves
  nothing to release. Reports and call failures belong to their run until `run.closed`. A settled
  run drops later reports. A close failure detaches the run. When its end was still expected, this
  fails a stop or park, or finishes closing the run of a completed session. The place is then released.
- **The provider exits.** An exit immediately after a limit closes the run and frees its place,
  keeping the wait without spending a retry. A message returned on that close wakes the
  session. Death during the first work launch or unexpectedly between work turns fails the session.
  Mid-turn death normally ends the turn `cut` with what ran. The runtime records the run's reason,
  exit and last lines when available, settles its own acts and leaves doors running. Hand-back and
  stop take precedence. With a person's interrupt in hand the turn ends `interrupted` and the session
  can take waiting or new input. It adds no retry or `continue`. A cut question turn interrupts
  the request and likewise receives no retry. Its `turn.ended` marks `questionEnded` so
  the fold clears the take and the next waiting input can run even after a restart.
- **Retry.** An unrequested death during work frees the place and keeps the attempt.
  A summary has one turn and no retry. Its failure follows the rules under Context.
  `Policy.Retries` defaults to two, allowing a transient failure and a repeat. Each
  `Policy.Backoff` defaults to two seconds. The life still takes verbs. A retry timer names
  its attempt and run, so a stale timer cannot reopen a stopped or resumed session.
  The runtime queues `continue` ahead of new messages and seeks admission again. Death during
  a retry launch consumes a retry and records the numbered run's close without starting a turn.
  The same input stays pending. Exhaustion fails the session with the last reason. An ordinary
  turn end or a new attempt resets the count. A stop drops an undelivered `continue`.
- **Daoris restarts mid-act.** The runtime folds its kinds from the record's start through the position at open (E3).
  - The [bus](40-bus.md#requests-answers-and-notices) keeps admitted keyed requests across
    replacement of their makers (D26).
  - Replay also sees open keyed stops, limit changes, interrupts and resumes. After recovering the sessions
    and their helper outcomes, the runtime claims its own held takes on those verbs. It answers
    a recorded stop as done, including a stop from a limit change. An interrupt or resume without a committed outcome is refused
    because its run or preparation was lost. Unstarted verbs stay in the ordinary queue.
  - The runtime writes `run.closed` with reason `lost` for each resident session without calling Hal.
    Any running turn first gets the same partial entry and `turn.ended` cut as on a provider death, even during a stop.
    A tree named in `run.opened` cannot outlive the Hal that started it. On stop the service
    [drains its table](38-hal-service.md#6-groups-and-programs) and disposes every tree. On a crash
    Windows closes the last handle on the [kill-on-close job](../../src/Daoris.Hal.Windows/SystemProcesses.cs#L172).
    The new Hal starts with an empty table.
  - Recovery starts from the committed session. Opening and initial entries, a turn end and
    its state change, and failure and close each commit together. There is no per-fact write,
    partial failure to finish or unanswered start to close. Only the current record shape is read (D2).
  - Recovery cuts off unsettled provider acts. At prepare the new consumer publishes each
    open door without a child by its original key, even for a stopped or ended session.
    A door request waiting for its first handling still names the old consumer. The runtime
    matches its subject, intent sequence, key, door and input to the session's open act.
    A recorded reply goes through ordinary settlement before admission. A call that ends
    without a reply leaves a cut-off. Cancelling recovery leaves the act open for restart.
    The last settlement can close a helper or release the consumer without opening a run.
    A recorded start with no opening or close prepares attempt 1.
    Working and acting sessions normally prepare attempt n+1 with `continue`. A second crash before
    `turn.started` leaves that input waiting once. Starting and queued sessions keep their input.
    A lost summary leaves the work queue intact and adds no `continue`. The next admission
    checks the window again. Once a summary's `context.trimmed` commits, even on failure,
    the next admission goes straight to the pending work opening, after any limit wait.
    That opening still checks the
    hard limit. Opening the run or abandoning that start clears the pending opening.
    Unstarted role work returns to the group and its old reader drops the queued question.
    Stopping before admission also drops that input.
    Stopped, done and failed sessions stay so. The fold recovers every opening and the last mark's coverage.
  - **Helpers survive by parent and act.** Replay folds each child request into both sessions.
    A parent with an open helper keeps a consumer even when idle. Each child needing an attempt
    opens under its parent's new consumer. Recovery visits sessions in first request sequence
    so a stopped or ended parent closes its descendants before any runs are admitted.
    The fold keeps each close and its sequence. Replay supplies missing outcomes to still-open
    acts from descendants up to parents, in close order among siblings. Once the outcome is on
    record, only the queued input remains to deliver. If the parent act already ended,
    recovery closes any child left without a recorded close.
  - **Questions survive by id.** A waiting session that served queues, has open questions or helpers or awaits a limit reset
    prepares a new consumer without reserving a place or launching a driver. Other idle
    sessions prepare on the next message or direct question. The new consumer resends each
    `session.asked` key in the opening unit. The gate judges the recorded request and who
    may take it over (note 39). On joining, the new consumer becomes the maker and waits.
    A reply committed on either side of the open, a refusal or an interruption supplies
    `session.answered` through the inbox once. Only questions without a committed
    `session.asked` still need a route. A unit recording `stopped` or `session.closed`
    attempts to withdraw the session's outstanding keys, including keys refused on resend and
    questions left under a previous maker. This includes closing helpers during recovery.
    If a withdrawal is refused, the runtime retries the terminal facts and receipts once
    without withdrawals. A denied fact still follows the step failure rule.
    A prior ending stands. Resume observes the recorded ending.
  - **The answerer resumes a take.** During the [hold at open](36-microkernel.md#the-kernel),
    the new consumer calls `kernel.take.resume` while preparing, with the
    group and sequence from the question entry. Success supplies the receipt to renew and
    the token to watch. A queued direct input stays queued. A cut work turn continues
    from its recorded entries with `continue` and answers the original request in its
    turn-end unit. The two sessions can rejoin in either order. If the take is gone or
    the gate refuses resume, the answerer drops that input or continuation. A hold left
    unclaimed interrupts the request at expiry. While resume waits for approval the life
    still reads a stop, which cancels the call and frees the reserved place.
  - The runtime reserves places for active sessions first, then for queued sessions in order of
    their original `session.state` sequence. Another opening or a crash during preparation keeps
    that position. Recovery actions precede verbs in each life's inbox. The request loop can
    serve other sessions during launch. An early place waits for prepare. Refusal hands it on.
    Withdrawal during shutdown leaves the session for replay.
- **Limits and malformed input.** A `LimitHit` records `account.limited`. A `limited`
  turn end commits [a move, a wait and one reset, or a stop](44-limits.md) in the same unit (D30).
  After restart the new consumer's opening re-arms an outstanding reset at its recorded time.
  `run.malformed` retains the raw line on `Malformed`. Neither report alone ends a turn
  or triggers a retry. Only a driver can decode an act.


## Context
- **Stable prefix.** Instructions and brief are pinned ahead of the conversation, in that order.
  Doors travel beside the context. Future services can offer a door and a line in assembly.
- **Assembly.** The pure function `Window.Assemble` takes the entries, their numbers in delivery order and the seed format.
  `RunPlan.Decide` takes the folded session, card, givens, reserve, working folder and any summary request. It returns the window, opening fact
  and driver input, or the reason opening failed. The limit is the model's window on the card less
  `Policy.Reserve`. The reserve defaults to 4,096 tokens, room for a reply
  about the size of one whole result and the provider's framing. The first model on the card is the
  default for a cast without a model. The same model sets the limit and appears in `RunStart`,
  `run.opened` and the cast compared for resume. A cast with no matching window fails before the driver opens.
  - For native entries, `Text`, `Thought` and `ActDone` can report the token count of their text. Otherwise count one token per four UTF-8
    bytes, rounding each piece up. This approximates English and gives more weight to
    multibyte text without needing a provider's tokenizer. A shortened result counts its head,
    entry reference and any path or write error afresh. The call input counts beside its result or cut-off.
  - For plain seeds, count the entire rendering at one token per four UTF-8 bytes rounded up, including
    labels, act ids, door names and separators. Each block contributes the increase in that total.
    The driver takes the next input separately through `Turn`, so that input counts as a native entry.
  - A waiting input joins the window at its work `turn.started`, after any reports that arrived while it waited.
    A mid-turn message joins only at `context.taken`. A confirmation after turn end can extend
    the covered prefix if no uncovered entry intervened. A miss puts the original entry back in the queue
    and starts its turn if the session was waiting on the person. Either report without an outstanding
    offer breaks the card and fails the session.
    A cut or run close returns every outstanding offer in message order. Each span groups consecutive
    numbers in delivery order.
    The entire resulting window must fit beside the next input, including on a warm open.
- **Trimming and compaction (slice 9).** Check at the end of a work turn, on wake and at admission.
  A ready run whose delivered entries or next input changed during launch gets another check.
  For both the threshold and the hard limit, add the next input to the larger of the assembled
  fill and the resident provider's live count. A fresh run has only the assembled estimate.
  Measure the input actually waiting first. Above the threshold, take the steps below in order.
  After each trim, count the new window with the oldest input that will wait once close returns
  outstanding offers. Only the actual close changes the queue. Stop at or below the threshold.
  - The fold keeps the input numbers that began work turns. Protect everything from the first
    retained input onward in delivery order, including messages confirmed mid-turn. All three
    steps also stop before the first entry outside the work run's confirmed prefix at the
    start of planning. This keeps a late door result whole until a run confirms its seed.
    A summary never ages a work turn. Protect pins, open acts (including the immediate id of a running helper),
    open questions by id, the question in hand and every cut-off note. Waiting inputs stay queued.
  - **Heads.** Replace an eligible result by a new numbered head only when that saves tokens.
    Count the native entry or the entire plain rendering, including earlier replacements.
    Keep the call and act id, the original entry number in `reference` and any `kept` or
    `notKept`. The plain rendering adds `[entry] <number>`. The original result keeps its number.
  - **Thoughts.** Remove the old thoughts from the delivered spans.
  - **Summary.** Protected entries separate the eligible stretches. Skip stretches containing
    only earlier summaries. From the oldest remaining stretch take the longest prefix of whole
    entries that fits on the summary cast beside its prompt and reserve. The same assembly
    counts and renders either seed format. This keeps
    the first request and latest exchanges as in [Orca's handoff](../entries/orca-index.md).
    Daoris uses the card's token window in place of separate character budgets for prose and tools.
  - **One turn of its own.** Record the resident run's close before changing its window. Keep the place,
    attempt, consumer, harness and folder. Reuse the first [summary cast and
    environment](44-limits.md#which-account-runs) that configuration resolves for the attempt.
    After a refusal, ask again when the next summary is needed. A stop withdraws a pending
    explain and leaves the input for resume. Open cold with
    the selected entries and no Daoris doors. A provider's own acts take the usual intent,
    permission and outcome paths. The run has its own number and `run.opened.summary` gives
    the pressure that caused it. A recorded `summarise` prompt starts one numbered turn.
    The opening names the resolved cast. The usual `turn.ran` and `turn.ended` give the actual
    provider, account, model and effort as reported. The last completed `summary` text of a
    confirmed yield can replace the stretch. The prompt, drafts, thoughts and act results
    stay on the record outside the work window. A cut-off still leaves its warning.
  - **Failure.** A missing cast or driver, a seed that cannot fit even one entry, launch or turn
    failure, a timeout, an interruption, missing evidence, empty text or a summary that saves
    nothing leaves that stretch intact. Keep any earlier cheap trims. Close the summary run
    and try work once with the resulting window unless the helper can now hand back or
    the summary ended limited. At a limit close the summary in the same unit as the
    limit decision. The next reset or message goes straight to work, still subject to
    the hard limit. Any queued question keeps its receipt until its own work turn.
    The threshold is a trigger. Only exceeding
    the hard limit with the next input fails the session for size, with the limit in the reason.
    A stop or shutdown still closes the run and leaves the session for resume or recovery.
  - **Record.** Each `context.trimmed` gives the step, turn, run where applicable and `why`
    (fill, next input size, threshold in tokens and any live count). Each `dropped` span names
    its `replacement` entry where there is one. Several number ranges can name one summary.
    The fold applies each change in delivery order, inserting that summary once. It rebuilds
    heads from the recorded length and source. A failed summary gives `failed` with no drops.
    Summary attempts give the cast and any actual `ran` evidence. No fact or entry is deleted.
- **Passing to a provider.** `RunStart.Doors` carries the offered doors beside either seed.
  A native driver translates `RunStart.Window` to the provider's own turns. A result or cut-off
  names its `ActId`. The fold joins the intent's class, door and input to either entry.
  For a helper the call stays paired with its immediate id and the late answer is a separate input.
  A plain driver gets only the runtime's rendering in `RunStart.Plain`. Each block starts with the entry
  kind in brackets and a newline, with a blank line between blocks. A call and its result or cut-off share one block,
  labelled with run, turn and id so a reused id stays unambiguous. The labels leave authored text intact.
  - A cold open sends the whole window. Only `Ready` with `Seeded` confirms that whole window at open.
    Until then a warm mark keeps its previous prefix and a cold or refused opening covers nothing.
    At a work `turn.ended` the fold advances coverage through delivered entries only if `Ran` confirmed the
    input and any deferred seed. A cut before that evidence leaves the previous prefix in force.
    Coverage stops at the first entry the run never received. A cut-off or a door result that missed
    its originating turn stays in the next seed with everything after it, even when another turn ran.
    This includes outcomes arriving between assembly and Ready. A driver waits for a door result,
    but a cut turn has no receipt for it. Even with `Ran`, coverage then stops before the turn's
    first door outcome. The next seed can repeat a result without repeating its act.
    A rewrite retires the old mark, even if an early prefix still matches. The provider cannot
    remove or replace entries from a suffix alone. The fold applies the same rewrite to the
    confirmed prefix to preserve gaps in coverage. A provider
    compaction report also retires the mark. A summary run keeps the work prefix for planning
    and supplies no new work coverage or work mark.
    The first work run after a rewrite opens cold with the complete compacted window. Its own
    confirmed prefix can then resume warm, including after replay.
    `RunPlan.Decide` chooses warm only if the card takes marks, the last eligible opening has one for the same
    provider, account, model and effort, and the covered entries form an exact prefix in delivery order.
    The driver receives that mark and the remaining suffix. A driver unable to restore that window refuses the mark
    with `MarkRefusedException` before reporting anything. The life opens cold once with the same run number.
    Other failures take the usual failure path.
- **What the person sees.** `session.context@1` names the session as its subject. The runtime answers
  `session.window@1` from the fold even after the session ends, or refuses an unknown id.
  - `entries` gives each number, author, size, source kind, how the size was counted, pin, text and act
    details where present. `fill` is their sum. The latest work opening supplies the `limit` in tokens
    once a work run has opened. Its provider's `live` count and window stand beside that estimate while known.
    `waiting` lists the inputs still to go to a turn.
  - `runs` gives each opening's cast, fill, limit, full `window` and the ranges actually `sent`, with
    `seeding` (native or plain) and `how` (cold, warm or refused). `compactions` gives the
    `context.trimmed` facts in order, including failed attempts.

## The driver interface
A driver translates and decides nothing. It holds no session state. There is one per provider (layer 4).
`IDriver.Describe` gives its card. `Open(start, sink, machine, ct)` gives one `IRun`, disposed to close it.

- **The start.** The wiring resolves the place's folder. The attempt supplies `Given.Env` and its offered
  doors. The driver calls `RunDoor.ReadInput` on the provider's argument object once. The string
  in `result` for `hand_back`, the whole argument object as JSON for `ask` or `helper.start`, or the string
  in `input` for other text doors becomes `ActProposed.Input`. It passes unchanged to the
  request body and, for a successful hand-back, the session result.
  Beside the session and run numbers, cast, harness, seed and mark, `RunStart` gives that folder,
  environment and each door by name, with its kind, description and input schema. A refused door is left
  out. `RunMachine` implements `IMachine` with a Hal client on the session's consumer. Hal replies to
  `proc.start@1` with `ProgramStarted` carrying the tree name and pid. The `ProgramStreams` attachment lets the
  driver write stdin and read stdout and stderr directly, keeping the bytes off the bus record.
  The start asks Hal to tell the runtime about exits. Its request loop routes `proc.ended@1` by starter
  and tree, including during shutdown. `EndedAsync` waits for that code without taking anything from
  the session's queues. `RunEnded` carries the code and last lines into `run.closed`.
- **The opening.** The life reads its inbox while the opening is under way. A stop cancels it and gives up
  its place even if no Ready came. Reports made inside `Open` are delivered in order when it returns
  or ahead of its error. Only that opening can use them, since a cancelled opening leaves its number free.
  Close waits at most `Policy.Ending`, including at shutdown. The close task owns disposal even if
  the cancelled driver returns a run after that deadline.
- **The calls.** `Turn(number, input)`, `Say(number, message)` and `Interrupt(number)` name the turn.
  `Decide(act, allow, reason)` and `Result(act, end, text)` name the act. Each takes the run's token.
  A driver that honours an interrupt reports the turn's end and keeps the run ready for another turn.
  The runtime bounds every interrupt by `Policy.Ending`. A late interrupt or decision does nothing.
- **Reports** arrive in order through `IRunSink`.

  | Report | Where it goes |
  |---|---|
  | `Ready(mark, tree?, seeded)` | The opening with its mark, the launched tree and whether the provider confirmed the seed |
  | `Ran(provider, account, model, effort)` | Each observation in `turn.ran`, the latest known fields together at turn end |
  | `Partial`, `Text`, `Thought` | Live text to the stream, completed texts and thoughts to entries by the agent |
  | `SayTaken(entry)` | `context.taken` records the provider's confirmation of this offer |
  | `SayNotTaken(entry)` | `context.deferred` puts that entry back among waiting inputs even if the turn has just ended |
  | `ActProposed`, `ActDone` | The intent and the provider's own outcome |
  | `Usage(input, output)` | `turn.usage` with the turn's totals so far, excluding cache tokens |
  | `Quota(status, resets?, overage?, utilization?, window?)` | `account.usage` with the run's account and the reading |
  | `Fill(tokens, window)` | `context.fill` with the live count and capacity. Only work counts towards session fill, cleared on compaction or close |
  | `ProviderCompacted` | `context.compacted` records where the provider compacted |
  | `LimitHit(account?, resets?, family?)` | `account.limited` with the reported or cast account, reset and model family where known |
  | `Malformed(raw)` | `run.malformed` keeps the line whole |
  | `TurnEnded(reason, detail?)` | The end of this turn alone, including a provider failure |
  | `RunEnded(reason, exit?, last lines)` | `run.closed` keeps the evidence even on the last retry |

**Its rules.**
- Ready comes first unless the run dies opening. `Ran` comes from the first evidence in the provider's
  output and can be refined. A turn cut before that evidence has no `Ran`.
  There is one `RunEnded` per run. The runtime records one end per turn, supplying a missing
  end as described under failures and interrupts. Between turns it ignores a late `TurnEnded`
  and still reads `RunEnded`.
- A decided act waits for its decision or its result. A seen act never waits.
- A refused mark starts no run.
- It shows the provider the given doors and nothing else of Daoris.
- Bytes it cannot decode become `Malformed`, never a guessed event.
- It never retries, waits out a limit or restarts by itself.
- It turns off the provider's automatic compaction at launch, including on resume.
- Inside, it is a pure codec plus a launch description, so recorded provider output tests it without a process.

**The card.** It holds the provider, its models with their windows in tokens, how to seed a run, whether it
takes a resume mark, whether a message can be taken mid-turn and whether the provider is restrictable.
The contract checks the refusal reason sent to the provider for every decided class.
If a driver cannot disable automatic compaction, add the information the runtime needs
to handle that provider when the driver arrives. Efforts are planned. For each act class
(`read`, `write`, `run`, `fetch`, `door`, `helper`, `other`), the card says how far it is caught.
- `Decided` waits for Daoris to decide.
- `Seen` is reported and cannot be held.
- `Unseen` is the default for an unnamed class.

`door` is always decided. The driver promises to use each act id only once within a turn and to perform an act of
its own in a decided class only after `Decide` allows it. The runtime trusts both promises.
In restricted mode the driver switches the provider's own tools off. A provider that cannot
is not restrictable, and a restricted session on it fails at its start, never running looser. In full mode the
provider's tools stay as they are, and tighter settings apply where the card says decided. The planned
window will show the card and mark each act in the feed as decided or seen.

## On the bus
The runtime is a charter member like Hal and configuration. It joins the start-at-commit group `runtime`
before replay so requests can wait. A group's kinds are fixed. It declares the exact request
kinds below, including the planned ones. A wildcard would take its own facts. The group accepts
concurrent requests so a held verb cannot block a hand-back. From receipt to reply the runtime
renews each verb every half lease on the kernel clock, including time behind another verb.
The subject of a fact is its session id and the body holds the fact. All listed kinds use
version `@1`. The runtime currently refuses `session.move` and `runtime.drain` with `runtime.refused@1`.

| Kinds | Made by | Read by |
|---|---|---|
| `session.start`, `resume`, `stop`, `interrupt`, `say`, `limit`, `move`, `context` | the window or sessions through doors | the runtime takes |
| `runtime.drain` | the updater | the runtime takes |
| `session.requested`, `opened`, `state`, `closed`, `stream`, `asked`, `answered`, `run.opened`, `closed`, `malformed`, `turn.started`, `ran`, `usage`, `ended` | the runtime | the window watches and the runtime folds |
| `context.entry`, `taken`, `deferred`, `fill`, `compacted`, `trimmed`, `act.intent`, `outcome`, `cutoff`, `account.limited`, `account.usage` | the runtime | the same |
| `act.<door>` (a request), `act.own.<class>` | the session's consumer | the service takes door requests and the window watches both kinds |
| The role's queue kind or `work.ask.<role>`, `work.ask` (requests) | the asker's consumer | a role's queue, or one session by consumer id |
| `work.answer`, `work.interrupted` | the taker | the request's maker |
| `session.waiting`, `session.limit.changed`, `session.moved` | the runtime | the window watches and the runtime folds |
| `work.ready`, `runtime.park`, `work.reset` | the runtime | the session's consumer |

The runtime asks configuration to prepare and release sessions without parents, explain role queues
and resolve casts for helpers and summaries.
It takes the results lease at open. Configuration or the parent opens the consumer. A move reuses it.
The driver and agent use it for acts and Hal calls.
The kernel gate alone judges publication. The updater is a future caller.

## Settled with evidence (asked of Fable once)
- **E1. A receipt lasts at most one kernel run (D26).** A start request can finish once
  the start is on record because the hand-back can be read by session id. A helper's id
  links its durable start and close. A question can span runs on one keyed request, with
  a fresh receipt on resume (D29).
- **E2. Consumers last at most one kernel run.** After a restart a session prepares a new
  attempt when it needs to run, listen to a queue, publish work or hold a helper.
- **E3. The fold needs the record from its start.** The watching group starts at the first read position, as with
  Kafka's `earliest`. Each declaration resets the cursor (note 40) because the fold is lost whenever the runtime
  stops. The watch replays only broadcasts. It cannot see work replies addressed to the old consumer.
  `DeclareAndJoinAsync` returns the record's last read position at the reset. The runtime folds
  `ReadThroughAsync("runtime.facts", end)` through that position until it returns null, then
  leaves the watch. It folds new facts at commit and serves requests with `ReadAsync`.
  A marker fact would duplicate the position the kernel already knows.
  A table kept beside the record was rejected, since it would be a second truth. A snapshot that bounds the
  replay comes when replay time is measured as a problem.
- **E4. The runtime's numbers** come from `Policy` and the three bus leases in `TakeLeases`
  at open. Configuration supplies the attempt's optional compaction overrides per role.

## Tests
The tests run the real kernel on an in-memory record, a fake clock, the Hal service over the platform's
stand-ins and configuration over in-memory settings. The **scripted driver** can die, stall, hit a limit
or speak out of form. The same rig runs the [Claude Code driver](42-claude-driver.md) over stream-json in `FakeProcesses` (D28).
- **Tables** cover the pure state machine, assembly and opening without the bus. They exercise
  replies, helper outcomes and parent exits, work takes and withdrawals, parking, stale timers,
  wakes and failed summary openings. Compaction rows cover pressure, eligibility, summary
  confirmation and savings, interruption and withdrawal.
- **Bus tests** cover permissions, outcomes and recovery. They distinguish an act cut off on restart
  from an open helper and restart on either side of the child's close. They also exercise nested
  closure, a held consumer open, direct work for a helper alongside role work, both question routes with different leases,
  withdrawal in the admission queue and during work, a role request racing a parked reader's stop,
  stale starts, a denied fact, a cut at turn start, redelivery to a fresh reader, recovery
  of a committed answer, resumption of unfinished work, expiry of a refused hold, parking and failed parking closes.
  Compaction runs cover both seed formats, a smaller cast, the original and replacement
  marks, lost and stalled summaries, stop, interruption and expiry during the summary
  turn, and the failure still visible in context after a failed summary leaves work over the limit.
- **One contract suite** that every driver passes, first the scripted one, then each real codec on recorded output.
  Each decided class of the provider's own exercises both decisions. A refused act stays undone and
  an allowed one happens once. A completion must follow its proposal. Cancellation during launch
  returns promptly with no run, reports or program left behind.

## Planned policy and work
- Revisit how the record represents late results. A question writes `session.answered`.
  A helper writes `act.outcome` with an `answer` entry. Other doors add their result to
  the delivered entries. A refused `hand_back` wakes any input waiting behind it.
- A future `runtime.drain` will park sessions at turn boundaries before an update.
- Other drivers, starting with Codex over app-server, and restricted execution follow.
  A malformed-report allowance per turn is planned. The proposed response to exceeding it
  is one reopen, then failure on repetition.


## Left out, and to whom
Later services can provide memory, plans, to-do lists, skills, history and search over the record.
Admission by measured load will replace the count. Other open work includes carrying thoughts
across providers, helpers that outlive their parent, sharing one warm process among helpers, repository and
plugin rules, secrets and guarding Daoris from itself.
