# 43. Once per consumer group (D29)

Design 64 extends the [bus](40-bus.md). A parent may lose its connection after a worker answers
but before the parent records the answer. Restarting either side must still leave one question,
one worker responsible for it and one answer the parent can use.

**Once means one committed handling per taking group.** Members compete within a group. Each group
subscribed to a broadcast has its own reading. A watch competes with none of them. Several attempts
can precede a commit. A request has one ending across all groups.

## One step, one unit

In [the kernel](../../src/Core/Daoris.Kernel/Unit.cs), `Unit` collects a handling's facts,
disposition of the input and outgoing messages. `Microkernel.cs` commits them in order.
Each member keeps its handle's permissions, even across service and consumer handles.
Later members see earlier ones. A refusal leaves only the evidence the refusing member
would have written alone. An approval or timer can decide a committed send's fate later.
[Note 40](40-bus.md#reading) defines the API and [note 36](36-microkernel.md#the-kernel)
describes commit and undo. A watch advances at read. Storing its cursor with outputs remains deferred.

A unit can wait again for an earlier call by key with `Rejoin`. The kernel judges the original
message for the current caller, as on a resend. A missing key returns `Unread` with sequence zero
and writes nothing. A `Call` that names a receipt can commit only while that take and its
revision still hold. `Forward` makes the same check and passes the work on. Committing retires its take-by deadline
on the open request. The original message stays the same for a retry by key. While collecting
answers an interrupted reader can give the request back, even overnight. A refused unit rolls
back that change. A call that only checks a receipt, such as asking for admission, leaves
the deadline alone. [Group sends](152-several-in-one-chat.md) use forwarding and rejoining together
to recover all their answers after a restart without issuing a second round.

In [the runtime](41-runtime.md), `Machine.Step` projects the transition.
[`Commit.cs`](../../src/Daoris.Runtime/Commit.cs) adds the bus operations in `ApplyAsync`
and reserves new inboxes in `WriteAsync`. Only a successful `CommitAsync` updates the
live fold, using each returned sequence, and lets a new life start.
Driver actions follow. A step with nothing to write acts directly.

| Boundary | What commits together |
|---|---|
| Start | A single start commits `session.requested` with `session.started`. A [group opening](231-opening-a-group.md) commits the first session with the calls to the guests, then rejoins those calls to finish `session.started` |
| Attempt | `session.opened`, first entries if any, keyed calls to rejoin, any replacement reset and the resume reply if due |
| Verb | The first step starts a receipt if an answer must wait. The answering step acknowledges it alongside its facts |
| Turn | `turn.started` names the input before dispatch. The end includes any partial text, cut-offs, work reply and change of state |
| Decided act | `act.intent` and the consumer's keyed publication. Its `re` points to the intent |
| Question | `session.asked` and the work call. Later `session.answered` removes the open question and queues its answer as one fact |
| Helper | The child's `session.requested` also records its id against the parent act. The parent's later `act.outcome` links to the child close and queues its result |
| Stop or close | Entering `Stopping` withdraws outstanding plugin calls in the same commit. Settlement puts `run.closed` before terminal facts, any receipts due and withdrawal of outstanding questions. A terminal step also withdraws any remaining plugin calls |
| Idle | The step that makes a resident run parkable also sends its park timer |

A refusal identifies the member. A refused fact leaves the fold unchanged. The life discards
any staged result and reports failure unless only the exit wait notice was refused.
A refused settlement leaves its unmatched openings for
[replay](47-run-settlement.md#3-one-settlement-input). For a denied publication the machine folds the answer
into the proposed step and records the refusal before telling the driver. A refused withdrawal
retries the terminal unit once without withdrawals. A prior ending stands. For a stale receipt,
`Work.cs` releases the lost work or reservation. A stop, including a policy change that stops,
can retry without a work reply lost to withdrawal. An offer or lost verb is not replayed.

What a notice said is kept. A session gets three: `work.reset`, `runtime.park` and `work.ready`. The kernel gives each out once, for one lease that nobody
renews. A session with something else in hand, or a machine that slept, can outlast it. The stale receipt then undoes the
step it belongs to, but what the notice said still holds. Without it the session would wait for a reset that is over, keep a program
open, or leave the person's words unread. So `Life.Repeat` puts it first in the inbox again, with nothing left to
acknowledge, and the session decides anew. It is not decided on the spot, because the refused write can still hold the account's reset.

## One key for the life of a request

`Core.cs` finds the original append by its record-wide key. An allowed resend can change
the maker of an open request or retrieve a linked answer. It cannot create a second request,
approval or ending. See [the bus contract](40-bus.md#requests-answers-and-notices) (D26).

- A door uses `act/<session>/<run>/<turn>/<id>`. At preparation the replacement consumer
  rejoins each unsettled door without a child, even to settle an inactive session. Match the
  original subject, intent sequence, key, door and input. Settle a recorded answer before
  admission. A request that ended after a service took it, with no reply, leaves a cut-off. One that
  nobody took is a refusal ([note 104](104-recovery.md)). Own permissions end with the run.
- A question uses `question/<id>`. Only a question without a recorded send still needs routing.
  The gate judges the recorded request and takeover. The asker can rejoin before or after
  the reply, even when a direct reply was invisible to its replay watch. Only an open question
  accepts an answer. Stopping also attempts withdrawal under a previous maker's key.

## When work starts

`Takes.cs` distinguishes start at take from start at commit. Before a group's start a lost
reading can go to another member. After start the same attempt may resume or end interrupted.
A stale receipt cannot commit. `Life.cs` renews each receipt at half its own lease, including
time in admission, behind a verb, in a summary or parked with work in hand.

- **Role work** starts with the question's `turn.started`. Before then a stop returns it to
  the group and replay drops the old reader's queued input. **Direct work** starts at take.
  An untaken direct request ends with its consumer. A taken one can wait across admission.
- A deadline governs taking. Once taken, the lease governs the work. A yield replies
  `work.answer` with the last completed text or an empty body. A wait or move keeps the take.
  Other final ends reply `work.interrupted`. Withdrawal drops only that input, ends a summary
  holding it or interrupts its running turn. A stale notice cannot interrupt later work.
- During the kernel's hold at open, `Preparation.cs` calls `kernel.take.resume` with group
  and sequence from the question entry. A direct take can precede that entry. Replay also
  looks up held direct requests by the session attribute on the last taker, even
  across a second crash before `session.opened`. It skips the sequence already in
  the entry and takes started through the last committed Stop, even after Resume.
  The start and the Stop fact's admission share the kernel's decision order. This keeps
  a request published before Stop and taken after Resume. The new consumer reclaims
  and renews remaining reads in the order of their current takes. A replacement
  life inherits both pending approvals and renewed reads. Delivery waits for the opening,
  so a Stop interrupting any approval precedes even the reads already renewed.
  A queued direct input stays queued. A cut turn can continue the same question. A missing
  or refused take drops that input or continuation. An unclaimed hold expires interrupted.
- `RuntimeService.ClaimAsync` reclaims started keyed verbs under the new declaration.
  `Replay.cs` matches the request sequence and key
  when it folds a [recorded stop](47-run-settlement.md#4-answer-the-stop), including a
  policy stop. It answers after settlement. A replacement life in the same runtime inherits the receipt and renewal directly.
  A lost interrupt or resume without an outcome
  is refused. Unstarted verbs remain available.

## A limit across a crash

The [policy](44-limits.md) supplies the choice. The limited end or change of policy commits
with that decision and its state change.

- A move records `session.moved` and one continuation before closing the run. Restart follows
  the recorded destination without choosing again. During a live switch the consumer keeps
  the started receipt. A racing offer goes back on its own receipt.
- A wait records `session.waiting` and a due `work.reset` about that consumer. Kernel open
  ends old timers. A listening attempt's opening re-arms an outstanding reset at the recorded
  `next`, even without queues.
- Accepting the timer commits its acknowledgement with the reset entry and any move. Where its
  receipt has lapsed by then, [the entry and the move commit without it](#one-step-one-unit).
  A parked session enters `Starting` in that commit. If the limited run is still resident,
  the runtime starts closing it after the commit and waits for `run.closed` before seeking
  admission. The accepted input survives a crash during close or in the queue. No further
  timer is due.

## Where the guarantee ends

SQLite cannot commit a provider turn or a file change through Hal. The driver must commit a start
before dispatching outside work, then record its outcome afterwards. The kernel cannot check the
dispatch. After a crash use the recorded ending or report interruption. Never run the effect again
on the strength of a missing outcome.

## Borrowed and rejected

- Kafka's consume-transform-produce commits offsets and outputs together per group. One SQLite writer
  needs no coordinator, epochs or fencing between writers. The transactional outbox is the unit itself.
  The record holds both state and messages, so there is no relay.
- JetStream message ids and SQS FIFO deduplication give a resend the same identity. The append-only
  record needs no deduplication window. Temporal supplies the distinction between returning a recorded
  result and running an outside effect, which Daoris dispatches at most once.
- Keeping interruption for every lost take would lose a group's work if its reader died before
  committing anything. A new key per attempt could send a long question to a second worker while
  the first worker's answer waited in the record. Anchors and bindings would give another name to
  a request the record-wide key already identifies. See D29 and the dated notes on D26's rejections 4 and 5.
