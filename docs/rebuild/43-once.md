# 43. Once per consumer group (D29)

Design 64 extends the [bus](40-bus.md). A parent may lose its connection after a worker answers
but before the parent records the answer. Restarting either side must still leave one question,
one worker responsible for it and one answer the parent can use.

**Once means one committed handling per taking group.** Members compete within a group. Each group
subscribed to a broadcast has its own reading. A watch competes with none of them. Several attempts
can precede a commit. A request has one ending across all groups.

## One step, one unit

A handling commits its facts, its disposition of the input and its outgoing messages together.
This holds even when a service and the consumer it serves contribute different members. Each keeps
its own permissions. Later members see earlier members in order. Only committed effects reach the
fold, callers and readers. A refusal leaves just what the refusing member would have recorded alone.
An approval or timer committed with a send can decide its fate later.

At a [provider limit](44-limits.md) the turn's end commits with its decision and state change.
A move records the destination and one continuation before closing the run. Recovery follows
that destination without repeating the decision. A wait commits its visible time and
`work.reset` timer together, along with parking when the run becomes idle. The question's
started receipt stays open and renews across a wait or move on the same consumer. An offer
read during the switch goes back with its own receipt. A stop still interrupts started work.
If the asker withdraws during close, admission drops the continuation. Accepting the reset
commits its acknowledgement with the input entry and the start of work or admission.
Recovery of an outstanding wait sends the replacement timer with `session.opened` on the
new consumer at the same due time. A reset names the run and turn whose wait it can spend.
After acceptance the input survives a restart in the admission queue without another timer.

[Note 40](40-bus.md#reading) defines the unit API. [Note 36](36-microkernel.md#the-kernel) describes
commit, undo and the evidence a refusal retains.

**Slice 4 remains deferred.** A watch advances at read. Coupling a stored watch cursor to the
handler's unit would let the handler commit its outputs and position together. A watch from the
start already supports rebuilding an in-memory fold.

## One key for the life of a request

One key identifies one append across the record. An allowed resend finds that append, whether
it is still waiting or already settled. It cannot create another question, approval or ending.
A change of maker changes who owns the open request. The original send still identifies it.

See [the bus contract](40-bus.md#requests-answers-and-notices) for resend, withdrawal and cancellation,
and [runtime recovery](41-runtime.md#failures) for the two sides of a question.

## When work starts

Each group chooses the point after which a lost reader might already have acted. Before that point
another member can try. A stale receipt cannot commit any part of a handling. After it, recovery
can continue the same attempt or report interruption. Loss alone never authorises a fresh dispatch.
[Note 40](40-bus.md#reading) defines both start modes.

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

## Slices and their proofs

1. **The unit.** Refuse a member or cut the record between writes. Check rollback and the
   permissions and stamps of both handles.
2. **Keys and endings.** Resend from a new consumer after restart and check the original sequence
   and ending.
3. **Start at commit.** Lose the reader before start. Only a new receipt can commit.
4. **Watch cursor in the unit (deferred).** The proposed proof loses a reader on either side of
   commit and compares the outputs with the stored position.
5. **Runtime steps.** Refuse a write and check that the fold stands. Recover a reply committed
   just before the asker could write `session.answered`.
6. **Long questions.** Restart both sides before a reply. Check both orders of rejoining and
   the expiry of an unclaimed take.
7. **Limits.** Cut the limited end before commit. Check that no wake survives. Restart after
   commit and check one wake at the recorded time. Park or move across a lease and answer the same
   request. Restart at the move, close and next attempt to check one cold continuation.
