# 40: the bus (D26)

Layer 0's bus is read, not delivered. A message goes onto the bus and consumers read it; nothing is sent to anyone. This
note replaces the addresses, the asks to holders and the delivery of `36-microkernel.md` (D20). Designed in design 61
from a purpose brief by two designers of different families (Fable and Sol), compared with each other and with the
kernel as built: Fable's design was taken, two details of Sol's folded in, and the person settled what was left (a
deadline is a take-by time, one small clock, what nobody answers seen by reading the bus, and a take's lease, "上个时限锁").

## The words
- **The record**: the append-only log on SQLite, as before. Each message has its `seq`, its place in the record.
- **Kind**: a dotted name of what a message is (`file.stat@1`). The kernel compares kinds and never reads their meaning.
- **Read position** (`pos`): a message's place in the order readers move over. Only the gate's admission gives it: a
  message held, refused or not yet due has none.
- **Consumer**: one reader on the bus, and the one that appends through it. Its id is issued by the kernel from a
  durable counter, never chosen and never reused. It has attributes, whose meaning the kernel never reads, and a
  parent, the consumer that opened it. It lives one run.
- **Handle**: the in-process object a consumer reads and appends through. Holding it is being the consumer.
- **Group**: a durable, named reading its members share: the kinds it reads, its cursor, its limit (how many of its
  messages may be taken and not yet acknowledged at once), its lease length, when work starts, and its members while they live. It
  outlives them. A taking group's members take its messages. A watching group follows broadcasts from its stored
  cursor or replays them from the start at each declaration. It never takes, answers or interrupts, and is never
  counted as a possible reader of a live object. (Hal's process groups, its `group.*` kinds, are the platform's and
  another thing.)
  An intercepting group's members settle requests and calls before those are on the bus ([note 100](100-plugin-services.md)).
- **Take**: a read of what is about the reader, or by a member of a taking group. The kernel gives a consumer the next
  message it may read and marks it taken by it, with a receipt. A watching group's read is no take.
- **Lease**: the time-limited lock a take from a group holds, until a time its group's lease length sets. The taker
  renews it while it works. (Hal's leases on a folder, its `lease.*` kinds, are a service's and another thing.)
- **Acknowledge**: the taker says it handled the message. For a request, the acknowledgement carries the answer.
- **Give back**: the taker returns the message with a time; a member may take it again once that time comes.
- **Request**: a message with a deadline, the time by which someone must take it. It ends once.
- **Notice**: a message about one consumer that answers nothing ("the program you started ended").

Not used: deliver, send to, address, box, mailbox, inbox, recipient, seat, principal. The kernel holds no actor, owner,
root, agent or role: a consumer is an id with attributes, and who someone is and what they may do is configuration's.

## A message and who reads it
The kernel stamps `from`, the consumer that appended it (none for the kernel's own). The appender sets `kind`; `about`,
one consumer's id or none; `re`, the `seq` it follows from (the request an answer or a notice is about); a request's
`deadline`, its take-by time; and a timer's `due`, before which it gets no read position. Its subject, attributes,
text and body are as in note 36. An optional key names one append across the whole record. Even a new consumer
after a restart gets the first send's sequence and verdict when the gate permits its resend.
- **About one consumer.** Only that consumer can take it on an ordinary read, and no group sees it.
  A new message about an ended consumer is refused `unread`. A reply to an open request still
  settles it when its maker is gone. The maker's successor can recover the reply by key.
- **A broadcast** carries no id. Every group that reads its kind reads it: each taking group, one member of it takes it;
  each watching group reads it past its cursor. A request no taking group reads, or only one whose reader is away, ends `unread` at once. Any other
  broadcast nobody reads stays in the record: an act carried out where it was caught is one, its verdict its permit.
- **No message names a group.** A group names the kinds it reads as a rule names them: a kind, or a glob (`file.*`).
  Work for a role is a kind (`work.reviewer@1`), which the role's taking group reads. A watching group, a patroller's or
  the window's feed, reads the same kinds without the appender knowing and takes nothing from the taking group.

## Consumers and groups
Each of these is an act: a message of a `kernel.` kind, judged by the gate as any other and carried out by the kernel.
- `kernel.consumer.open {attrs}`: a new consumer, the opener's child, at most 32 deep. Its result carries the id, as does
  a call's answer where it went through an ask, by which Daoris's own wiring attaches its handle (`Microkernel.Attach`,
  D25's note), one at a time. The kernel updates the live consumers before the caller receives
  the id, including after permission is granted. Configuration opens a top-level session's consumer. A parent opens its helper's
  consumer on each attempt (note 41). A holder of a handle opens and attaches one in a single step with `Handle.OpenAsync`, and
  that consumer ends with its handle.
- `kernel.consumer.attrs {consumer, attrs}`: its attributes, replaced whole (configuration's one switch of a profile).
- `kernel.consumer.end {consumer}`: it ends, and the consumers it opened and the rules it set with it (a stored rule
  ends with its setter). The kernel then appends `kernel.consumer.ended {consumer}` with no id; a service that holds
  programs, leases or watches for consumers reads that kind and lets them go. Each open ends every consumer of the last
  run at once, and every rule they set, which `kernel.opened` marks.
- `kernel.consumer.away {consumer, reason}`: it reads nothing for now, nor do those it opened. An untaken request nobody
  else can take is refused with the reason, as is each that comes, until one of them sends or reads again. Its groups keep
  their cursors and plain messages. The consumer may be of an earlier run, whose groups nobody has declared since.
- `kernel.group.create {name, kinds, watches, intercepts, fromStart, limit, lease, startAtCommit}` makes a watching group with
  `watches`, an intercepting group with `intercepts`, else a taking group under its limit and its lease length. By default the cursor starts at the record's end and a
  later declaration changes only the limit and lease length. The kinds, `watches`, `intercepts`, `fromStart` and `startAtCommit` are fixed under
  the name. A new subscription needs a new group.
  - Taking groups start at take by default, as Hal's do. `DeclareAndJoinAsync` omits `startAtCommit` in
    that case so the gate sees the same fields. Only a taking group may set `startAtCommit` to true
    ([note 43](43-once.md#when-work-starts), D29). The group then returns lost takes until their start commits.
  - Only a watching group may set `fromStart`. It has one member. Each declaration by that member resets the
    in-memory cursor to the start. The watch reads the admitted broadcasts of its kinds in read-position order,
    including requests that have since ended, and follows new broadcasts. Joining leaves the cursor alone.
  - `DeclareAndJoinAsync(group, kinds, fromStart: true)` returns the record's last read position at the reset,
    before the join. The reader calls `ReadThroughAsync(group, end)` until it returns null. Each call reads
    only that watch, up to and including `end`. The last position may belong to another kind, so even an empty
    replay finishes without waiting for a new broadcast. A reader that loses membership before
    catching up gets an exception even if the watch has dropped its unread rows. By default
    `ReadAsync` merges later broadcasts and the consumer's other readings. A reader can separate
    `ReadAsync(watches: false)` for takes, even during replay, from `ReadAsync(watches: true)` for live watches.
  - [The runtime](41-runtime.md#settled-with-evidence-asked-of-fable-once) uses a single member
    for replay. A second declaration would repeat history for the first member.
- `kernel.group.join {group, consumer}` and `kernel.group.leave {group, consumer}`: the one acting and the one joined
  may differ. Leaving stops new takes from the group. Takes already held stay the taker's to acknowledge.
  When the last member leaves a watch or ends, the kernel drops its unread rows and keeps the cursor.
  The next member can catch up from the record, so the kernel queues nothing for an empty watch.
- `kernel.take.resume {group, seq}` claims a take held at open. Omit the group for direct work.
  The new receipt is in `Made`. A call also gets the original reading in `Answer.Resumed` with
  the same position and attempt, a fresh lease and a new token on the calling handle.

A consumer reads what is about it without joining anything: that is its default. The rest is the public area, read
through the groups it joins; it may be in several. Members compete for a taking group's next message, with no
rebalancing. A taking group with no members keeps its cursor, so work for a role waits for the role's next session.

Each open makes a parentless consumer for each charter member and gives the opener their ids in order.
[Daoris's charter](39-configuration.md#rules-and-the-charter) lists Hal, configuration, the runtime,
the window, admission, Copies, Work, Delivery, Records, Plugins and Map.
The window or the [explicit console](51-surface.md#3-console) takes the home's
[root entry](46-thin-window.md#presses). Both use the charter's `window` consumer.

## Where the gate sits
A consumer appends and reads under one id, the one the kernel issued. Permissions govern these operations.
- **appending**: whether a message may go onto the bus. A service's exclusive publications are
  [charter rules](39-configuration.md). A deny still wins over another service's wildcard allow.
- **subscribing**, which is joining a group: whether a consumer may read a kind. A join is judged over the group, the
  kinds it reads and the consumer joined, so a rule can say who may read what;
- **taking**, and a watching group's read: allowed by the subscription the gate already judged, or because the message
  is about the taker. Taking requires no further judgement.
- **continuing after an open** requires permission to resume the take or become the maker of the
  request. Both judgements expose the previous consumer's attributes as `msg.previous.<attr>`
  ([note 43](43-once.md#one-key-for-the-life-of-a-request)). The kernel derives `consumer.charter` and
  `msg.previous.charter` from each consumer's recorded parent. Only a parentless consumer gets `true`.
  These facts take precedence over attributes of the same name.

The kernel issued every id and judges every act, so it already holds what it needs to match an answer, a take or an
acknowledgement to the right consumer, and nothing else is needed. The person: "权限有没有 和自己发出去的Id就能对上
消费者用的也是一套Id", and "该不该发 对一下权限就知道了 甚至让不让消费者订阅都能处理".

An append is judged once, before a read position exists. In one step the kernel stamps `from`, writes the message,
judges it, and then:
- **allowed**: it gets the next read position (a timer when it comes due, judged again then, as now). A request or a call
  that an [interceptor](100-plugin-services.md) stands before goes there first;
- **refused** messages receive no read position. A call hears `kernel.refused`.
- **asked** (a rule asks, or a level of the chain no rule allows): it is held. The kernel appends `gate.ask` with no id,
  a request whose `re` is the held message, listing in its body each rule asked with the level it stood at and the levels
  no rule allowed. Its take-by time is the ask's wait. Without a taking group it is refused.
  Ending the held message ends the ask and tells its taker.

**The bus promises all three acknowledgements.** `refuse` ends the held act. `once` and `always`
rejudge it under current rules, asking only about newly reached rules or levels. Keep the
[kernel grant path](../../src/Core/Daoris.Kernel/Core.cs) for `always`. A carried rule must allow
and can answer only a rule reached by this ask. Without one the kernel grants this sender the
specific act at each asked or uncovered level. Both forms are bounded by the answerer's authority.
[Configuration's Always](39-configuration.md#asks-and-always) persists a scoped setting and uses
`once` on this bus.

The gate reads the appender's chain (`consumer.id` and `consumer.<attr>` at each level), the appender itself
(`msg.sender`, the same at every level, which an "always" grant tests), the kind, the subject, the attributes (a
`kernel.` act's body fields among them), `msg.about` and the time. A rule matches a kind and its tests;
`msg.to`, a rule's address and a principal's name are gone. The taker's receipt suffices to start work,
acknowledge it with or without an answer, give it back or renew the lease. Until Daoris runs end to
end only permissions are judged (`AGENTS.md`): the kernel does not guard Daoris's own code from itself.

## Requests, answers and notices
- **Admission revision.** The charter can name a text attribute on the maker's chain.
  The kernel saves its outermost value on the open request when it gets a read position,
  including on release after an ask. A take carries that revision across reload and restart.
  A service can bind a call to the take with `forReceipt`. The kernel checks that the request
  is still open, the caller holds its take and the maker still has the admitted revision
  in the same step that sends the call.
- **A request** ends once: every ending is one conditional change of its state, so a second ending finds it over.
- **The answer.** The taker acknowledges the request with its answer. The kernel ends the request answered and appends
  the answer about the request's maker, `re` the request. The ending records the answer's sequence.
  `Read.IsAnswer` marks that one answer, whoever gave it.
  An answer to a request already ended is refused `late`, and what it carried beside it is disposed.
- **Watched endings.** A gate ask or a request carrying `watchEnd=true` publishes
  `kernel.request.closed` in the ending's commit. Its `re` names the request. It carries the reply's
  attributes and text, or the kernel word in its body. For approval the gate publishes the ending
  after judging the held message again, adding that decision's `verdict` to the attributes.
  Only a take of a watched request publishes `kernel.request.late` after the losing answer's
  decision, with the request link and that answer's sequence. This order also holds when
  the late answer refuses a unit. Both notices use ordinary broadcast positions.
- **The take-by time.** If nobody has taken the request by its deadline, the kernel records
  `kernel.timed_out` and tells the maker if it lives (the person: "时间到了没人接手"). Only a real take stops this clock: a taking
  group's member's, or the take of a request about its reader; a watching group's read is none. Once taken, its
  deadline no longer applies; its take's lease is the taker's liveness, never the request's deadline (Reading). Given
  back, it is untaken again once no take holds it. The deadline holds again, including after a loss before start.
  If the last take lapses at or past the deadline, the request times out before timers due at that instant fire.
- **Withdrawal.** The maker withdraws its own wait with `kernel.withdraw {seq}`.
  `Unit.Withdraw(key, by)` does so by key and succeeds harmlessly if nothing waits.
  For a request still under another maker, pass `forSubject` even if no former handle remains.
  The gate must allow `kernel.withdraw.for` for the unit owner with that subject, sequence and
  maker's attributes under `msg.previous.*`. The kernel judges and records the withdrawal as
  the current maker. A denial or need for approval refuses the unit. This grants no right to rejoin.
- **Cancellation.** Cancelling a call drops its own wait with `kernel.ended`. Only cancellation
  of the maker's last waiting call also attempts withdrawal. It waits for that commit. An answer
  committed first wins. An allowed withdrawal ends the request for everyone.
- **At open** only admitted keyed requests survive the loss of their maker. Untaken direct work
  ends with its reader. An explicit maker end closes even keyed requests. A send awaiting approval
  ends with its sender (`kernel.ended`) unless the taken approval itself was interrupted, which
  refuses the held send (`kernel.refused`).
- **Resend.** The gate judges the stored kind, subject, `About` and attributes under the sending
  consumer. When the charter names a request scope attribute, each consumer keeps its value
  for life. A child inherits its parent's scope when set. Opening it with a different
  scope is refused. To join a request or retrieve its ending, the sender must match the original
  consumer's scope and charter membership, even after a restart. The desktop uses `place`.
  An allow returns the original sequence and verdict. A denial returns sequence zero
  with its reason. A judgement to ask can return the original result only to the maker or a
  permitted successor. Otherwise it refuses the resend. No resend raises a new ask.
  A live maker stays in place. To take over an open request from a lost maker or recover a result
  that would require approval, the sender also needs `kernel.request.rehome` on the original subject
  and sequence with the previous maker's attributes. This check appends no verb. Success transfers
  the open request, including the right to withdraw and receive the answer.
- **The taker learns it by its token.** When a taken request ends without its taker's answer (withdrawn, its maker
  ended, or another taker's ending came first), its take's token fires, so an act nobody waits for can stop. The kernel
  records `kernel.ended` about the live taker. No read takes that notice and no call ends with it.
  A hold awaiting resume ends with the request. A request that ends untaken is skipped by every taking group.
  A watch still sees its admission, including one recorded when a timer fired or a hold was released.
- **A call** waits for the request's answer or the kernel's word (refused, timed out, ended, interrupted).
  Another permitted call with its key waits on the same request or returns its recorded ending, even from another
  consumer after a restart. Ordinary messages with the same `about` and `re` never answer the call.
- **Notices.** A service that started something for a consumer appends its notices about it, `re` the request
  (`proc.ended@1` about the program's starter, or about the consumer its `tell` names).
- If two taking groups read one request's kind, a member of each may take it, and the request still ends once: the first
  ending wins, an answer or an interruption, and the other taker's token fires (its `kernel.ended` recorded); a
  give-back by one leaves it taken while the other holds it. [Configuration](39-configuration.md#sessions)
  reserves service kinds but permits overlapping role queues. Watchers neither answer nor interrupt.

## Reading
- **A read naming one group** considers that membership alone, both when waking a waiting reader
  and before committing the take or advancing the cursor. Direct messages stay where they are.
  The window can take cards while its separate history watch replays.
- **An ordinary read** takes the message with the lowest read position among what is about the consumer and untaken, and, for
  each taking group it is in that holds fewer takes than its limit, the oldest given-back message whose time has come,
  else the next open message of its kinds after its cursor; at a limit of one, a given-back message not yet due blocks
  the group's newer reads until its time. The take and the cursor are written before the reader sees the message. With
  nothing to read, the read waits until there is. A watching group's read moves its cursor past the next message of
  its kinds and takes nothing: there is nothing to acknowledge, give back, renew or interrupt.
- **Order and limit.** A taking group takes in read-position order. At a limit of one, handling is strict, as the read
  says. A wider limit lets members, or one member, work on several at once, and a given-back message is taken before
  newer ones. The limit is the group's one knob of order; there are no partition keys.
- **The receipt** is a take id, unique to the take, which the kernel issues at the take; never the message and its
  attempt, which two groups reading one message could share. Starting, acknowledging, giving back or renewing names it.
  Only the consumer holding the current take can do so. A stale receipt refuses the operation and any unit it belongs to.
- **Acknowledge** ends the take. **Give back** `(receipt, time)` ends it and lets a member take the message again once
  the time comes; attempts are counted for the next reader, and how many are too many is the reader's or a rule's.
  A group with `startAtCommit` accepts a give-back only before `Start`.
- **A unit** ([note 43](43-once.md)) begins with `Handle.BeginUnit()`. Collect `Send`, `Call`, `Start`,
  `Withdraw`, `Acknowledge` with an optional answer and `GiveBack`. Each takes an optional `by` handle of this kernel
  and returns its index. A send or call can refer to an earlier index with `re`. An acknowledgement
  refers to its answer if present, otherwise the taken message. Each handle supplies its
  own consumer. The same gate and receipt checks apply. `CommitAsync()` returns one `Sent` per member in order.
  Only the refusing member returns `Denied` or `Unread` and its reason. Every other index returns `Undone` with
  sequence zero, including members the loop never reached. Held and scheduled sends
  commit in those states. The take itself still precedes the unit, and a watch still advances at read.
- **A call in a unit** returns its index and a separate `Task<Answer>`. The wait and its cancellation take effect at
  commit, before a reader can answer. A refusal ends the unit's calls with `kernel.refused`. A failure to commit
  faults their tasks. Disposing before submission refuses the calls with sequence zero and sends
  nothing. After submission disposal leaves the calls with the loop. A plain `Send` of a request
  leaves the answer for ordinary reads.
- **The lease.** The taker renews its group's lease while it works. For a new or resumed take,
  `Read.RenewAfter(now)` counts down to half lease from the kernel's step, including the time
  spent committing and delivering the take. The kernel treats the taker as gone
  when the lease lapses, the handle detaches, the consumer ends or the kernel opens with the take in the
  record. The group's start rule decides what happens next.
- **Start.** `Read.Started` is true for work that starts at take and false for watches and
  unstarted work. A reader finishing in one unit needs no separate start. For outside work
  commit `Start(receipt)` before dispatch if the reading is unstarted. Its result names the taken
  message's sequence. It keeps its lease. A repeated start or a start on an ended request refuses the unit.
- **Loss before start.** The message goes back immediately at its original read position in that
  group alone. The next take counts another attempt and gets a fresh receipt.
- **At open** a group starting at commit can resume a started attempt with `kernel.take.resume`
  within the [hold](36-microkernel.md#the-kernel). For a request this requires an open, keyed request.
- **Other losses after start** interrupt the take. Its group never takes the message again. Each other group
  keeps its own reading of a broadcast. A request still ends once, its maker told `kernel.interrupted`
  if it lives.
- **What is about one consumer** starts at take. Unread messages go with that consumer.
  A taken direct request with a key can resume at open.
- **Borrowed.** Consumer robustness is a solved problem, and each move is a known one:
  - acknowledge is NATS JetStream's `Ack` and RabbitMQ's `basic.ack`;
  - give back with a time is JetStream's `Nak` with a delay and RabbitMQ's `basic.nack` with requeue;
  - interruption after start follows JetStream's `Term`, since an act may
    already have had effects. Before start the work returns as on RabbitMQ's requeue when a connection drops.
  - the lease is JetStream's `AckWait` with `InProgress`, SQS's visibility timeout and etcd's lease TTL with
    keepalive. Only a take lost before start can be redelivered on a lapse.
  - the table of takes not yet acknowledged is Redis Streams' pending entries list (`XPENDING`);
  - `attempts` is JetStream's delivery count; a cap and a dead letter are policy above the kernel.

For example, the runtime can answer a verb while the session publishes a request following an intent.
The three indices identify the member to handle on refusal. On success the fold uses `results[fact].Seq`.
The call's `answer` can arrive later.

```csharp
using var unit = runtime.BeginUnit();
var fact = unit.Send(intent.ToMessage());
var ack = unit.Acknowledge(verb.Receipt, reply);
var (publish, answer) = unit.Call(act with { Key = key }, by: session, re: fact, cancel: ct);
var results = await unit.CommitAsync();
```

## The one clock
One small clock: the earliest time across the tables, of the take-by times of untaken requests (asks and held requests
among them), timers' `due` times, the times given-back messages come back, the ends of takes' leases, and the ends of
rules. No heap is built: at this scale a scan is the clock. The loop sets one timer to the earliest, and each step first
settles every time that has come, the earliest first, so a loop that wakes late settles them as it would have on time.
Nothing else waits on time: a take's one time is its lease, which its taker renews, and no read blocks on an answer.
This is JavaScript's event loop: one queue, readers take work when they are ready, one list of times
(the person: "基本就一个小时钟。。其实这和js的那套内核有点接近").
The bus is asynchronous, as message buses are ("这是异步处理"); it does not borrow an operating system's synchronous
message passing.

## Live objects
A message, an answer or a notice may carry a live object beside it (a stream, Hal's open lease on a folder). It never
enters the record: the kernel keeps it in memory by its message's `seq`. The object moves to its reader and is never
shared, as a descriptor passed over a Unix socket.
- It goes to the taker of its message or, when the maker calls, to the maker's first waiting call.
  Another consumer calling by key, a watch and a replay of a recorded ending never bring it.
- It needs exactly one possible reader: its message is about one consumer, or its kind is read by exactly one taking
  group at the append; a watching group is never counted. Otherwise the append is refused and the object disposed. One
  held or scheduled is checked again when it is admitted, and refused `ambiguous` where another taking group now reads
  its kind.
- A give-back returns it to the kernel. With `startAtCommit` the reader borrows it until the start or
  acknowledgement commits. On loss before start the next reader gets it and the stale reader must never
  dispose it. If two takes of the same message occur in one batch, only the final receipt brings the
  object. An interrupted take keeps it.
- The kernel disposes it when its message is refused or `unread`, ends untaken, or is held and refused.
  It disposes everything it still keeps when it stops. A keyed request can survive an open, but a
  live attachment cannot. A reader that needs the missing object refuses the work (note 38, section 2).

## What a patroller can see

**Available now.** A [watch](#reading) reads admitted public history and
[request endings](#requests-answers-and-notices) in position order without competing for
a take. The [window](46-thin-window.md#one-stream-of-rows) rebuilds session rows and receipts
this way. A watcher cannot answer, interrupt or receive live objects. A request without a
taking group ends unread. A group without members can keep work waiting.

**Future inspection.** The proposed `kernel.look` would be a judged act reporting group kinds,
members, cursors and waiting counts, take ages and open requests with their take state.
A patroller could then decide how long is too long. The history watch exposes no such query.

## Cost
- **An append** writes the message, its decision with any read position, and an open request's row together.
  Ordinary commands share a transaction by batch. A unit has one transaction for all its members. The gate
  runs over rules in memory, indexed by kind; the kind is matched once against each group's kinds, and each group that
  reads it is woken once. A message is one row, however many groups read it.
- **A take** writes the take and any group cursor. Direct non-requests are taken and acknowledged in memory.
  The first take of a request records `started` if work
  starts at take, otherwise `taken`. A group that starts at take also records `started` when it joins
  only unstarted takes. A separate start updates its receipt's row and records `started` for a request.
  At open, a held direct request carries its latest `started` decision's position. Giving
  back and taking again records a new start. Resuming a hold keeps its original start.
  A reader can compare this position with the admission decision of a recorded message.
  **An acknowledgement** removes the take, including a direct request's take whose group is null.
  With an answer it adds the answer, its decision and the request's end.
- An act answered (a stat) is six message and decision rows, as note 38 measured, in three commits (the request,
  the take, the answer). The last commit replaces the open request with its ending. A broadcast read by one group is two rows in one
  commit, and its take and its acknowledgement a commit each, which group commit shares under load.
- **Memory** holds the groups and their members, each group's waiting read positions, each consumer's unread messages,
  the rules, the open requests and the live objects. The clock keeps nothing of its own. The open rebuilds
  taking groups from the admitted broadcasts after the lowest taking cursor. After a batch adds a watch's
  first member or resets an active watch, the loop rebuilds its reading from matching broadcasts past its cursor.
  Each turn hands over committed takes before scanning up to 256 positions through the join or reset,
  even for sparse kinds and globs.

## What stays from D20
- The gate's rules and levels: every level of the appender's chain judged by the same rules; a deny anywhere wins; a
  level is allowed by a charter allow, or by a stored allow whose setter itself holds the act; an error never allows; a
  missing attribute matches only the explicit `Missing` test. One `gate.ask` replaces holders and a fallback.
- The charter's firm rules: no rule change reaches them, and what they allow at a level no stored rule takes away.
- The record: SQLite, WAL, every commit synced, one writer, group commit; messages and decisions append-only; the retry
  span; `kernel.opened` first at each open. Its shape changes in place, with no migration
  (`docs/entries/compatible-builds.md`). A group with `from_start` stores a null cursor, so its reads write nothing
  and it leaves the lowest stored cursor alone. Older builds over a purged store are unsupported.
- Requests end once; timers are judged again when due; a key makes a resend the first append; the core is one pure
  function. The loop loads a replay after the step, once the batch is in the record.

## Projects
`Daoris.Kernel` alone holds the bus; no project is added. The Hal protocol's acts become broadcasts of its own kinds,
its answers and events messages about one consumer. The Hal service reads through two taking groups of its own, its acts
under a limit of how many it carries out at once and the consumers' ends apart, so an end never waits behind a long act.
Configuration's doors become kinds alone (note 39).

## Slices

The first six slices established take-by deadlines, consumer ids, direct delivery, receipts
with leases, group cursors and interruption on loss. [Note 43](43-once.md#when-work-starts)
adds start at commit. Slice 7 remains [future inspection](#what-a-patroller-can-see).
