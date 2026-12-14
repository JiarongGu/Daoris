# 43. Once per consumer group (D29)

Design 64 extends the bus of [note 40](40-bus.md). When a parent asks a question, a restart must neither
make a second agent work on it nor leave the parent waiting for an answer already given. The runtime
commits each step in one unit. The question's key recovers a reply already in the record even if the
parent has yet to write `session.answered` ([note 41](41-runtime.md)). An open request keeps the same key.

Once means **one committed handling per group**. Members of one taking group compete for one message.
Every group subscribed to a broadcast gets its own reading. A watch takes nothing from any of them.
More than one attempt may be needed to commit a handling. A request still has only one ending.

## One step, one unit

A handle collects everything the consumer writes in response to one message. The runtime can write its
facts and answer a verb through its own handle, and reply to work, give it back or publish a request
through the session's handle. Both handles belong to the same kernel. Each member uses its own handle's
consumer except for a withdrawal on behalf of a request's current maker, described below.
The gate judges each send as usual. The taker's receipt suffices for a start, an
acknowledgement with or without an answer, or a give-back. There is no permission to judge on the unit itself.

The loop steps the members in order into one change set. As with commands sent in order, later members
see a rule registered, a consumer ended or a key used earlier in the unit. A send or call with `re:` set to an
acknowledgement's index follows the answer if there is one, otherwise the taken message.

The record's one writer commits the change set in one SQLite transaction. A denied or unread member or
a stale receipt restores the unit's starting state without reading the record. No proposed answer reaches
its caller and no fact reaches a fold on that path. Only the refusing index returns the refusal and its reason.
Every other member returns `Undone` with sequence zero, including those after the refusal.
The unit keeps exactly what the refusing member would keep alone. A denied or unread first send keeps its message
and decision. A late answer keeps both and ends its take if the request had already ended before the unit.
A withdrawal undone with the unit leaves its request and take open. A stale receipt adds no decision. The loop keeps
the original judgement without judging again after undo. If the decision names a rule registered in the
undone unit, its reason identifies that rule. The record keeps the last rule id issued so a later registration
cannot reuse it, even after a restart. This holds even when the id is all the unit writes. The result names
the recorded sequence. An earlier member followed by index leaves no `re` if its message was undone.
A failed write of the decision throws like any other record failure.

A held send commits with its ask and a scheduled one with its due time. Their later
decisions stand on their own. On success each member returns its result, including its sequence, so
the runtime can fold the facts in order after commit and only then act on them. The loop settles
calls and results at commit, before replaying a watch. A failed replay stops reads and leaves the
committed answers and results intact.

### A runtime step in slice 5

The runtime writes a fact and answers a verb. The session publishes a keyed act following that fact.
The call's waiter belongs to the session from the start. Commit arms it and its cancellation before
any reader can answer.

```csharp
using var unit = runtime.BeginUnit();
var fact = unit.Send(kept.ToMessage(re));
var ack = unit.Acknowledge(verb.Receipt, reply);
var (publish, answer) = unit.Call(act with { Key = key }, by: session, re: fact, cancel: ct);
var results = await unit.CommitAsync();
```

Check for `Denied` or `Unread` at the member indices before folding. A refusal at `ack` belongs to the
receipt or its answer. One at `publish` belongs to the act. On success fold the admitted fact with
`results[fact].Seq` and hand the separate `answer` task to the session. The commit never waits for a
reply. On refusal the unit's own calls end with `kernel.refused`. If commit fails, their tasks fault too.
Disposing the unit before submission abandons it. Its calls end with `kernel.refused` and sequence zero,
and nothing is sent. Disposing it after `CommitAsync()` starts leaves its calls with the loop.

## One key for the life of a request

A key is unique across the record, even after the sender's run ends. The writer looks it up by index
as needed. At open, a waiting message needs only a flag saying whether its key still awaits an ending.
The writer also sees keys used earlier in the batch. Undo releases those keys except the key of a
refusal the record keeps. On a resend the gate judges the first message's stored kind, subject, `About`
and attributes as sent by the consumer sending it now. An allow returns the first send's sequence and
verdict. If the gate would ask, the original sender or its permitted successor gets that result. Its call
joins the wait while the message is held or the request is open, or returns the recorded ending.
A resend appends nothing and raises no new ask. A denial, or an ask for any other consumer, returns a
refusal with its reason and sequence zero. The consumer can send a new message under a new key.
The record has one current shape (D2). A change of shape requires a fresh
record. Running an older build over it is unsupported.

Closing a request records one ending in `endings`, keyed by the request's sequence. Its decisions can
describe several takes. Only the ending identifies the answer's sequence or the kernel's word, even
when the maker has gone and there is nobody to notify. An ordinary message may share the answer's
`About` and `Re`, so searching by those fields could return the wrong message.

A keyed call held for approval without a request records the word that ends its wait, including any
refusal text or the `Made` value of a released verb. Release to a timer ends that wait once.

`Handle.CallAsync` and `Unit.Call` return the linked answer or recorded word on a permitted resend. While the
request is open each caller waits on that same request. Cancelling a call removes just that wait and
returns `kernel.ended` to that caller. Only an explicit withdrawal or cancellation of the maker's last
waiting call sends the maker's `kernel.withdraw` through the gate. The last caller waits for that batch
to commit. If the write fails, the loop retries the cancellation at the retry tick and checks again
whether the caller is still the maker's last. An answer committed first wins. A permitted withdrawal
ends the request for everyone. The maker's first waiting call or ordinary read gets any live attachment.
A caller can recover an ending committed just before it lost its connection. At open only an admitted
keyed request survives its maker. A keyed request still held for approval goes with its sender and
the restarted asker reads `kernel.ended`. Untaken role work waits under its original deadline.
Untaken direct work ends with its reader. An explicit consumer end still closes the requests it made.

A restarted session has a new consumer. The fact
naming the question and the send enter the record together, so the restarted session knows which key to
send. The previous consumer still ends. When the session's next consumer rejoins the open request, the
same step sets `Maker` to that consumer and extends the original sender's resend rule to it.
Its lifetime and right to withdraw then govern the request, and the reply decision, notice and live
attachment follow it. No second member of a role queue takes a new copy of the question.

The runtime commits a stop and the withdrawals of its outstanding questions in one unit.
A refused resend settles the question for the session but can leave the original request open.
The fold keeps the refused key for the next stop, including across another restart.
A prior ending stands.

`Unit.Withdraw(key, by)` withdraws a send still waiting under `by`. If a request waits under
another maker, the runtime can act for that maker by supplying the session id as `forSubject`,
even when it has no session handle. The kernel checks `kernel.withdraw.for` for the unit's owner,
a live charter member, with that subject, the sequence and the maker's attributes under
`msg.previous.*`. [Configuration](39-configuration.md) permits only the runtime and requires
the maker's session to match. This check grants no right to rejoin the request.

The kernel then judges and records `kernel.withdraw` as the **current maker**, even if that
consumer ended at open. Retrying as the new consumer could never reach a request whose transfer
was refused. A denial or need for approval refuses the unit. Cancelling a call still checks the
caller's own identity.

When the maker has gone, the resend must pass the gate for `kernel.request.rehome` to take over
an open request or recover an asked result. The kernel makes this judgement inside the resend,
without appending a verb. It supplies the original subject and sequence and the former maker's
attributes under `msg.previous.*`. A refusal or an ask leaves the maker unchanged. An allowed
resend while a maker lives joins the wait and leaves that maker in place.

## When work starts

A taking group declares when a take counts as started, alongside its limit and lease. The record keeps
the group's `startAtCommit` flag under its name and the start of each take by receipt.

- **At take** (`startAtCommit` false or omitted). Hal keeps D26's rule. Losing the taker interrupts the
  take. A file operation might already have reached the machine. The taker can still give the message back.
- **At a committed start** (`startAtCommit` true). A record-only reader can finish in one unit without
  a separate start. Until it commits a start or finishes, a lease lapse, handle detach, consumer end
  or kernel open returns the work to that group as an immediate give-back. The next take gets a fresh
  receipt. Only the current receipt can commit, so even a slow reader that finishes later loses its
  whole unit. Losing an unstarted take fires the request's token. For a non-request the reader gets
  no signal until it tries to commit with the stale receipt. A give-back after `Start` is refused,
  even in the same unit. The taker ends a started take by acknowledging it, with an answer for an
  open request.

Taking a request stops its deadline in either mode. The deadline holds again as soon as the last take goes back.

For outside work, check `Read.Started` on the take. If false, commit `unit.Start(read.Receipt, by: taker)`
before dispatch, alone or with other members. `Start` returns a member index. On commit its result
names the taken message's sequence and the take keeps its lease. A second start or a start after the
request ended refuses the unit. Losing a started take interrupts it except for the hold at open.

At open the kernel holds a committed start for one group lease. Of direct takes, only requests
have rows in `takes`, with a null group, and use the opener's lease for a hold.
A held take counts towards the group limit. Another open leaves its expiry unchanged.
The session's next consumer calls `kernel.take.resume {group, seq}` through the gate. The group
identifies the take when two groups hold the same broadcast. Omit it for a direct take. The gate
gets the former taker's stored attributes under `msg.previous.*`. Success returns the same position
and attempt with a fresh receipt, lease and token in `Answer.Resumed` on the calling handle.
A replacement handle cannot inherit a pending call's token. The consumer can then answer
the original request. A direct resume also moves the open request's reader, so a give-back and
the request's end use the same queue. An unclaimed take interrupts at expiry. If the request ends first the hold goes too.
When the hold goes, the kernel ends any resume still awaiting approval for that take and closes its ask.
[Configuration](39-configuration.md) requires the sender's session and `msg.previous.session`
to be present and equal for both permissions. Only configuration can replace a session's attributes.
The kernel supplies the stored attributes and knows no session.

In slice 4 a watch with a stored cursor commits its advance in the unit that handles the broadcast. A refusal
leaves it at the previous position. A watch from the start still replays into memory on each declaration.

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

1. **The unit.** Cut the record or refuse a member between writes. Check the step's effects against
   the refusal rule above. Two handles retain their
   own permissions and stamps. A held member stays held. Even a fast answer reaches only its call.
2. **Record-wide keys and returned endings.** Send the key from a new consumer after a restart.
   The same sequence and recorded answer or kernel word return without a second append.
3. **Start at commit and redelivery.** Lose a taker before start. The next receipt can commit and
   the old one cannot. Hal's groups still interrupt. Other groups keep their own readings.
4. **The watch cursor in the unit.** Lose a reader either side of commit. Its outputs and stored
   position agree on restart. A watch from the start can still replay everything.
5. **One runtime unit per step.** Commit the facts, receipts, replies and keyed asks and acts together.
   A refused write leaves the fold untouched. Recover the recorded reply across the gap before
   `session.answered`. Delete the partial-write failure handling and the chance to ask twice there.
6. **Long questions across an open.** Restart both sides with the request still open. The maker waits
   on its key and the resumed taker answers the original. An unclaimed take interrupts after one lease.
   Delete the runtime's reissue on prepare.
