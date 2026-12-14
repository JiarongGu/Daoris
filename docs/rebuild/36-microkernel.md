# 36: the microkernel (D20)

Daoris is an operating system for coding agents, built from the inside out. This note covers its centre,
`src/Daoris.Kernel`, which is mechanism only, and the layers around it that supply the policy.

## The layers, and what each does
- **0, the kernel:** consumers, messages, groups, the gate, requests and timers, reads and their takes, an act's start
  and its interruption, and its own record.
- **1, the platform (Hal, an abstraction and one implementation per system):** processes, files, the machine's load and
  the wall clock.
- **2, system services:**
  - the Hal service: the one holder of the platform, which every other layer asks (`38-hal-service.md`);
  - configuration: who each consumer is, and the charter the surface opens the kernel with;
  - outside rules: a repository's or a plugin's, within their scope;
  - record readers: search, history, resume, retention;
  - admission: how many sessions run, from measured load.
- **3, the agent runtime:** one model of how an agent runs, and the driver interface.
- **4, drivers:** one per provider. A driver catches each act and carries it through the kernel.
- **5, programs and plugins:** version control, workspaces, delivery and the map; the work flow; plugins.
- **6, the surface:** the host, the window and the console.

References point inward only. Every act crosses the kernel's gate. Policy lives in the layer that owns it.

## The kernel
- **Consumers** (`Identity.cs`, D26) have an id the kernel issues from a durable counter, never chosen and never
  reused, a parent and attributes, and no name. A new consumer (`kernel.consumer.open`) is its opener's child, at most
  32 levels deep. A consumer lives one run. Each open ends the previous consumers, their held messages,
  timers and unkeyed requests. A keyed request survives its maker at open. A direct request still needs
  a take to survive the loss of its reader. The open then makes one consumer for each
  member of the charter, which lists them by their attributes, and gives the opener their ids in its order
  (`Microkernel.Members`).
  The opener attaches a live consumer's handle by its id (`Microkernel.Attach`; an id never issued, or a consumer
  ended, every one of the last run among them, is refused), one at a time: another, while one is attached, is
  refused. Disposing a handle detaches it, and a handle detached does nothing: what it is asked throws
  `ObjectDisposedException`, except that `ReadAsync` ends with nothing. The loop drops what it asked as it detached,
  so nothing of it touches a take of the consumer's next handle.
- **Messages** (`Messages.cs`) have a kind, the one consumer they are about (`About`, D26) or none (a broadcast), a
  subject, attributes, text and a body; `Re` names the message one follows from, and a timer's `Due` when it may be read.
  An answer names no consumer: the kernel makes it about its request's maker, `Re` the request. Who reads a message is
  note 40's (D26): what is about a consumer it alone reads, and no group; one about a consumer that ended (or never was)
  is refused `unread` before the gate, so it is never held or kept as a timer, and one about a consumer that ended while
  it waited when it would get its read position. The sender is stamped from the handle. The kernel's own kinds start
  with `kernel.` (its ask is `gate.ask`), and a sender sends only its verbs among them; each open first writes its own
  broadcast, `kernel.opened`, so the record says where each run began. The kernel's own messages are judged by no rule.
  A message may carry a `Key` unique across the record. A permitted resend from any consumer returns the first send's
  sequence and verdict without another append. The writer looks up each key through the unique index as needed
  and keeps only the current batch's keys in memory. An undone send leaves its key free.
- **The gate** (`Gate.cs`) judges each level of the chain by its rules:
  - a deny anywhere wins;
  - a level is allowed by a charter allow, or by a stored allow whose setter itself holds the act;
  - every ask left standing, and every level nothing allows, is asked in one ask, `gate.ask` (an answer discharges an
    ask at the level it was given for).
  A rule matches a kind and its tests. A test reads the sender's chain (`consumer.id`, `consumer.<attr>` at each level)
  and the message (`msg.*`, its `msg.about` among them). Checking a setter's chain keeps the original
  `msg.sender`. Only `Missing` matches an absent attribute. A test that cannot be
  evaluated never allows.
- **Verbs** (`Verbs.cs`) are the kernel's acts, messages of its `kernel.` kinds, judged like any other:
  - open and end a consumer, and set its attributes; an end is the kernel's broadcast `kernel.consumer.ended`
    (attributes `consumer` and `reason`), so a service that holds things for consumers, reading it through a group,
    lets that one's go (the open's end of the last run's consumers is marked by `kernel.opened` alone);
  - register and retire rules (a set belongs to its setter and ends with it, so each open retires every rule the last
    run's consumers set);
  - make a group (`kernel.group.create`), and join a consumer to it or let it leave (`join`, `leave`), each judged.
    The gate reads the declaration's fields, including `kinds`, `watches`, `fromStart` and `startAtCommit`, and a join's group, its
    kinds and the consumer joined;
  - resume a held take by group and sequence, or withdraw what a sender left waiting.
- **Waiting** (`Core.cs`): a request ends once: by a taker's answer, by its maker's withdrawal (`kernel.withdraw`), with
  its maker or the consumer it is about (with the exceptions at open above), `unread` at once where no taking group reads it, at its deadline if untaken,
  or interrupted when a started take is lost. An interruption records `kernel.interrupted` and tells a live maker.
  A deadline is a take-by time (D26). Any take stops it, even before work starts. A give-back restores it
  once no take holds the request (two taking groups may each hold one). A request that ends is in no
  reading any more, taken or not. A taken request that ends
  without its taker's answer (its maker's withdrawal or end, or another taker's answer or interruption, where two taking
  groups read its kind) loses any holds awaiting resume. A live taker gets `kernel.ended` about it, and its take's token fires, so an act no one
  waits for can stop (`38-hal-service.md`); its take lasts, holding its place in its group's limit, until the taker
  acknowledges it or gives it back, and an answer then is refused late. A held message's one ask, `gate.ask` with no
  consumer it is about, shows the act in its body and lists there each rule asked with the level it stood at (`asked`)
  and the levels no rule allowed (`lacking`), so an "always" may name a rule it asked; it is refused at once where no
  taking group reads `gate.ask`. When the answer refuses the act, its text reaches the sender on `kernel.refused`
  and a caller reads it as `Answer.Reason`. Each held or scheduled decision records all earlier approvals for that message,
  each rule at its level and each level. The next ask covers only what is new, such as a rule that now stands at
  another level too. A request held is asked no longer
  than its own deadline, at which it ends timed out with its ask, taken or not. An ask is a request: taken by reading
  it, its take-by time no longer runs; interrupted, the message it holds is refused; ended first by its held message's
  end, its taker is told. A timer is judged again when it fires; one refused then, or unread then (only a request no
  taking group reads, or one about a consumer that ended: any other broadcast no group reads stays in the record), is
  told to its sender as refused, and so is a held message released unread. A sender that withdraws what it left waiting
  (a request, a held message, a timer) is told it ended. Expiry comes first: each step first settles what has fallen
  due, the earliest first, as steps on time would have, so a request past its deadline that no one took ends timed out,
  its maker told so, whatever reaches it (its release, its withdrawal, a read), and one whose timer a late step fires
  times out in that same step, before any group could take it. The kernel's notices (`kernel.refused`, `timed_out`,
  `ended`, `interrupted`, `released`) are about one consumer, the maker, and for `kernel.ended` the taker as well, and
  are written only while it lives; `kernel.interrupted` is also broadcast for each take interrupted (Reading).
- **Reading** (`Core.cs`, `Microkernel.cs`) follows notes 40 and 43 (D26, D29), in read-position order across what is
  about a handle's consumer and the groups it joined. The gate's admission gives a message its read position
  (`decisions.pos`). For groups with a stored cursor the open rebuilds the rows after it, beside the takes (`takes`)
  and what the group gave back (`given_back`). A `fromStart` watch keeps its cursor in memory. At each declaration
  its reader waits until the loop commits the batch and rebuilds the watch's rows from the start, so even a broadcast
  in that batch follows the earlier ones. Unread rows about a consumer stay in memory.
  A taken message leaves its reading for its take, kept in one place (`State.Takes`). A read takes:
  `Handle.ReadAsync` waits until the consumer may read something, the loop steps its take, and the reader has a `Read`
  once the batch commits. Direct takes of non-requests stay in memory. A read gives the message, its read position, group if any,
  receipt (unique across runs for recorded takes), the how-many-th read it is, what its sender attached, whether it is the take of a request
  (`Read.Request`; a watching group's read, which takes nothing and has no receipt, is not), and for that take a token.
  A taking group's limit counts both outstanding takes and given-back messages. A take still counts if
  its request ends first. At a limit of one a message given back holds the group until its time. The
  record keeps whether a request is taken separately from whether each take has started.
  `Read.Started` says whether work started at take, the default. A watch takes nothing and reports false.
  With `startAtCommit` the taker can finish in one unit or commit
  `Unit.Start(receipt)` before outside dispatch. The taker ends a take with `Acknowledge(receipt, answer?)`
  or `GiveBack(receipt, at)`. Acknowledging an open request requires an answer, which ends the request
  and is about its maker. A give-back lets the group read the message again at or after the time given.
  A group with `startAtCommit` refuses a give-back after `Start`, even in the same unit.
  Either can share a unit with the writes that handle the message. A receipt the consumer
  no longer holds refuses that whole unit, so a late acknowledgement never ends a later take or publishes its results.
  A take holds a lease, its group's length (`kernel.group.create`), or for what is about the consumer the
  length the opener gives (`Microkernel.Open`), which its taker renews (`Handle.Renew`) while it works.
  The taker goes when its lease lapses, its handle detaches, its consumer ends or the kernel opens with
  the take in the record. An unstarted take goes back at once to its own group at the same read position.
  Its old receipt expires and its request token fires. The next take gets a new receipt and counts another
  attempt. A started take ends interrupted except at open, which holds committed starts and direct
  requests for one lease while their work is still open ([note 43](43-once.md#when-work-starts)).
  A permitted `kernel.take.resume` call gets a fresh receipt and token for that work. Its group never reads
  it again. On expiry a request ends interrupted and anything else has a decision saying `interrupted` that names the
  group in its reason. The kernel gathers takes lost together before ending a request and announces each
  interrupted take with a `kernel.interrupted` broadcast naming the message in `re` and the group in `group`.
  A request that ended first stays closed. A lapse comes first in a step, so a late start, renewal,
  acknowledgement or give-back finds a stale receipt. A sender may attach a live object such as a stream
  to a message and a taker to an answer (`Attachments.cs`). The object lives in memory only. It goes to
  the taker or the call the answer ends. A give-back returns it to the kernel. With `startAtCommit` the
  reader borrows it until the start or acknowledgement commits. On loss before start the next reader
  gets the object and the stale reader must never dispose it. The kernel disposes what it still holds
  when the message ends or the kernel stops (`38-hal-service.md`). A message carrying one needs exactly one
  possible reader, the consumer it is about or the one taking group that reads its kind, else it is refused; one held or
  scheduled is checked again when it is admitted, and refused `ambiguous` where another taking group now reads its kind.
  An act caught in place is a broadcast no group reads, its verdict its permit.
- **A call** (`Handle.CallAsync` or `Unit.Call`) sends a message and awaits its answer or the kernel's word on it
  (refused, timed out, ended, interrupted, released or refused for a held message that is no request).
  The core registers callers by the original send's sequence (`State.Calls`). A permitted call with the same key
  joins that wait. Once the batch commits, the loop (`Waits.cs`) gives every caller the same answer or word.
  The maker's first waiting call gets any live object attached to the answer. If the maker sent without
  calling, its ordinary read still brings the answer and the object. A unit returns the answer task
  alongside the member index. Commit arms the wait and its cancellation,
  even if the sender has yet to await the commit. A timer that asks nothing answers at once, and a later refusal
  of it is the caller's to read. A verb asks nothing whatever its flag. A call on a verb ends with what it made (a
  new consumer's id, say), carried out at once or released by its ask. A request's take hands its reader a token
  that the end of its request without that reader's answer fires (its maker's withdrawal or end, or another taker's
  answer), and the notice of it is the take's, no read's and no call's: a caller that took its own broadcast in one
  group, answered by another group, has its call end with that answer. An answer already written wins over
  [a caller's cancellation](43-once.md#one-key-for-the-life-of-a-request).
  The live waits belong to the run. A handle detaching, its consumer ending or the kernel stopping ends its calls
  interrupted and fires its takes' tokens. A new consumer can call with the key after a restart to take over
  as maker through the gate or recover the recorded ending. A handle detached has what it held cut: the loop steps its own `Command.Cut` (its takes and calls as it
  detached) in its next batch, and again until a batch with it is written, so an answer that comes after is its
  consumer's next handle's to read; its leave is queued before its consumer may attach another, so the cut holds nothing
  of the next handle's. A call whose request is interrupted ends `kernel.interrupted`. For each committed batch the
  loop registers pending callers, fires the affected takes' tokens and wakes waiting callers. Only then does it
  complete immediate answers, including a `Unit.Call` that withdrew a request.
- **The record** (`Store.cs`) uses SQLite with WAL, full sync, one exclusive writer and group commit. Messages and decisions
  are append-only, and the kernel's state sits beside them. Closing a request replaces its open row with one
  ending keyed by its sequence. It holds the answer's sequence or the kernel's word and any refusal text.
  A unit ([note 43](43-once.md), slice 1) gets a batch of
  its own. The loop steps its members in order into one change set and writes it in one transaction. At commit
  it fires tokens, settles calls and returns results for the fold. Readers wait for watch replay to succeed.
  A fault while stepping, settling or replaying stops the loop and ends outstanding waits. Results already
  delivered stand. On refusal the loop restores the unit's starting state from its immutable collections and
  applies [note 43's refusal rule](43-once.md#one-step-one-unit).
  Only a failed write makes the loop reload the record and restore the readings' rows, replay cursors, group
  memberships, takes, calls, last receipt and the waiting messages a live object goes beside. A failed write
  throws to the senders and a read in that batch waits on. After a write failure the kernel spaces its own ticks
  by at least the retry span its opener gives until a batch is written. It still tries a handle's send at once.
  A batch with nothing to write leaves the wait in force. A take whose write failed waits for a tick
  at or after the retry deadline, even if a send succeeds in the meantime. The handle's other reads wait
  with it in order. The next successful write can wake empty reads and watches on handles without a
  failed take, including those in the failed batch.

## Tests
The tests use the test stub's fake clock and exercise group and direct leases. They run in memory except for file tests of exclusive
access, restart and a record cut between a unit's inserts. Tests exercise the core on a table (`Bench`) and the
loop through handles. Each open on the bench reads back the record of what changed, as a restart does.
`HoleTests` and `ReviewTwoTests` hold the two reviews' findings, and each test failed before its fix.

## Moved out (kept in the reference area for the services that will need them)
Search and queries over the record, the command pattern grammar (`Argv`), path globs, the wait helper, roles and casts,
and fixed retry times.
