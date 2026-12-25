# 36: the microkernel (D20)

Daoris is an operating system for agents from many makers working together on any of one person's projects.
See [the purpose](../purpose.md). This note covers its centre,
`src/Core/Daoris.Kernel`, which is mechanism only, and the layers around it that supply the policy.

## What the kernel promises the layers above (2026-12-19)

- A message is written to the record (SQLite, one writer, every commit synced; messages and decisions append-only) before
  anyone can read it or a caller has its answer.
- The gate judges every level of the sender's chain, the sender and each parent. A charter deny wins anywhere; a stored
  deny wins at a level the charter does not allow. Every ask rule left standing and every level no rule allows are
  asked in one `gate.ask`, answered refuse, once or always.
- A request ends exactly once: by an answer, its withdrawal, its maker's or subject's end, `unread`, a refusal (when
  its ask is refused, or it is judged again as its timer fires), its deadline while no one has taken it, or an
  interruption; a live maker is told which.
- A taking group gives a message to one take at a time; a watch reads without taking ([note 43](43-once.md) for once per group).
- An intercepting group has each request and call of its kinds after the gate and before anyone can read it
  ([note 100](100-plugin-services.md)).
- After a restart every consumer is new; the last run's unkeyed requests, held messages and timers have ended. A keyed
  request survives. A started take is held for resume in a group that starts at commit, any message's, unless it is of
  an unkeyed request; a direct take only of a keyed request. What no take started stays in, or returns to, its group's
  reading.
- Nothing is run again on a missing outcome: a started take that is lost is recorded interrupted (its request ends so)
  and is never handed out again.

The kernel knows no names and holds no policy: roles and settings reach it only as attributes and rules. The text below
is the reference for each promise.

## The layers, and what each does
- **0, the kernel:** consumers, messages, groups, the gate, requests and timers, reads and their takes, an act's start
  and its interruption, and its own record.
- **1, the platform (Hal, an abstraction and one implementation per system):** processes, files, the machine's load and
  the wall clock.
- **2, system services:**
  - the Hal service: the one holder of the platform, which every other layer asks (`38-hal-service.md`);
  - configuration: who each consumer is, and the charter the surface opens the kernel with;
  - outside rules: a repository's or a plugin's, within their scope;
  - record readers, starting with [task history](49-layer-5.md#reading-the-record) in layer 5 slice 11. Search, resume and retention follow their callers.
  - [admission](50-admission.md): which sessions and programs can run from measured load.
- **3, the agent runtime:** one model of how an agent runs, and the driver interface.
- **4, drivers:** one per provider. A driver catches each act and carries it through the kernel.
- **5, programs and plugins:** version control, workspaces, delivery and the map; the work flow; plugins.
- **6, the surface:** the host, the window and the console.

References point inward only. Every act Daoris carries out, and every act a maker's program asks about before it
happens, is judged by the kernel's gate and recorded; an act a program only reports, which cannot be held, is recorded
(`act.intent@1`) and not judged ([note 42](42-claude-driver.md)). What a program does without telling is bounded only by the maker's own
permission system: Daoris sets no wall outside it (2026-12-19). Policy lives in the layer that owns it.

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
  For a keyed send the writer loads the first send, verdict and any ending by index. The core
  sees these and those made earlier in this batch in the same maps. Undo frees the keys of undone
  sends. At open a request row needs only a flag for whether it is keyed. On a permitted transfer
  the core sets `Maker` on the open request. The stored sender and the gate's rules stay as they were.
- **The gate** (`Gate.cs`) judges each level of the chain by its rules:
  - a deny anywhere wins;
  - a level is allowed by a charter allow, or by a stored allow whose setter itself holds the act (D13);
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
  - say a consumer is away (`kernel.consumer.away`, `Away.cs`): requests only it, or one it opened, could take are refused
    `unread` with the reason, those waiting and those that come, until it sends or reads again. Plain messages and cursors stay.
    It is kept in memory only ([note 100](100-plugin-services.md#when-a-service-falls));
  - register and retire rules (a set belongs to its setter and ends with it, so each open retires every rule the last
    run's consumers set);
  - make a group (`kernel.group.create`), and join a consumer to it or let it leave (`join`, `leave`), each judged.
    The gate reads the declaration's fields, including `kinds`, `watches`, `intercepts`, `fromStart` and `startAtCommit`, and a
    join's group, its kinds, whether it intercepts and the consumer joined. A group keeps the consumer that declared it last;
  - resume a held take by group and sequence, or withdraw what a sender left waiting.
- **Waiting** (`Core.cs`): a request ends once: by a taker's answer, by its maker's withdrawal (`kernel.withdraw`), with
  its maker or the consumer it is about (with the exceptions at open above), `unread` at once where no taking group reads it, at its deadline if untaken,
  or interrupted when a started take is lost. An interruption records the decision and tells a live maker.
  A deadline is a take-by time (D26). Any take stops it, even before work starts. A give-back restores it
  once no take holds the request (two taking groups may each hold one). A [committed forward](43-once.md)
  retires the take-by deadline so the next taker can collect the replies. A request that ends is in no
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
  told to its sender as refused, with the reason, and so is a held message released unread. A sender that withdraws what it left waiting
  (a request, a held message, a timer) is told it ended. Expiry comes first: each step first settles what has fallen
  due, the earliest first, as steps on time would have, so a request past its deadline that no one took ends timed out,
  its maker told so, whatever reaches it (its release, its withdrawal, a read), and one whose timer a late step fires
  times out in that same step, before any group could take it. The kernel's notices (`kernel.refused`, `timed_out`,
  `ended`, `interrupted`, `released`) are about one consumer, the maker, and for `kernel.ended` the taker as well, and
  are written only while it lives.
- **Interception** (`Interceptors.cs`) follows [note 100](100-plugin-services.md). A message with an interceptor is held as one
  with an ask is, and each time it goes on it is judged again. `offers` keeps which group has it, so an open can end it.
  `amended` links a changed message to the one that carries its new content.
- **Standing** (`Standing.cs`) answers who stands in which group now, for the charter's services with a handle attached. The loop
  answers it from the last written batch, and it leaves nothing in the record.
- **Reading** (`Takes.cs`, `Microkernel.cs`) follows notes 40 and 43 (D26, D29), in read-position order across what is
  about a handle's consumer and the groups it joined. The gate's admission gives a message its read position
  (`decisions.pos`). At open the kernel rebuilds each taking group's rows past its cursor, beside its takes (`takes`)
  and what it gave back (`given_back`). A watch holds rows only while it has members. The first join or a reset
  of an active `fromStart` watch holds reads of that watch until the loop commits the batch and rebuilds the rows past
  the cursor. Each turn loads at most one batch of positions, leaving room for renewals and reads of takes alone.
  Broadcasts during the rebuild join the same reading at later positions. A watch keeps each admission even
  when its request ends before the read. Only taking groups skip ended work. Unread rows about a consumer stay in memory.
  [Request history](../../src/Core/Daoris.Kernel/RequestHistory.cs) looks up one sequence at a time. It supplies the
  predecessor, ending order, latest late answer, ending, admission and direct start. The link and its wake
  are read together. The reader chooses what to follow and decodes bodies outside the store lock.
  A taken message leaves its reading for its take, kept in one place (`State.Takes`). A read takes:
  `Handle.ReadAsync` waits until the consumer may read something, the loop steps its take, and the reader has a `Read`
  once the batch commits. Cancelling the wait before the take returns no message. A racing committed
  take still reaches the reader, which must settle it. Direct takes of non-requests stay in memory. A read gives the message, its read position, group if any,
  receipt (unique across runs for recorded takes), attempt number and any attachment.
  Only a request's take sets `Read.Request` and carries a cancellation token.
  A watch takes nothing and has no receipt.
  Only a take sets `Read.Sender`. It identifies the consumer recorded in `Stored.From` and
  supplies its attributes at read time. A redelivery can show newer attributes for the same
  sender. A watch leaves `Read.Sender` unset. A kernel notice has no sender.
  A taking group's limit counts both outstanding takes and given-back messages. A take still counts if
  its request ends first. At a limit of one a message given back holds the group until its time. The
  record keeps whether a request is taken separately from whether each take has started.
  [Note 40](40-bus.md#reading) defines the start and give-back rules. `Takes.cs` keeps the group's
  start mode and each receipt's start bit. A lapse comes first in a step, so a late start, renewal,
  acknowledgement or give-back finds a stale receipt. The kernel gathers takes lost together before
  ending a request. It returns unstarted work at its original position and fires any request token.
  At open it retains committed starts in groups that start at commit, and recorded direct takes
  (requests only, with a null group). A request must still be open and keyed. Each retained row
  counts against its group until resumed or removed. The first open sets its expiry from the group
  lease or the opener's direct lease. A further open sees a dead taker and leaves the expiry alone.
  Resume replaces the receipt and moves a direct request's reader to the new consumer. Removing
  a hold also ends any pending approval to resume it. On expiry an open request ends interrupted.
  Other work gets an interruption decision naming its group.
  `Attachments.cs` handles live objects on messages and answers. [Note 40](40-bus.md#live-objects)
  defines which reader gets each object, who owns it and who disposes it.
  An act caught in place is a broadcast no group reads, its verdict its permit.
- **A call** (`Handle.CallAsync` or `Unit.Call`) sends a message and awaits its answer or the kernel's word on it
  (refused, timed out, ended, interrupted, released or refused for a held message that is no request).
  The core registers callers by the original send's sequence (`State.Calls`). A permitted call with the same key
  joins that wait. Once the batch commits, the loop (`Waits.cs`) gives every caller the same answer or word.
  If the maker sent without calling, its ordinary read brings the answer. A unit returns the answer task
  alongside the member index. Commit arms the wait and its cancellation,
  even if the sender has yet to await the commit. A timer that asks nothing answers at once, and a later refusal
  of it is the caller's to read. A verb asks nothing whatever its flag. A call on a verb ends with what it made (a
  new consumer's id, say), carried out at once or released by its ask. A request's take hands its reader a token
  that the end of its request without that reader's answer fires (its maker's withdrawal or end, or another taker's
  answer), and the notice of it is the take's, no read's and no call's: a caller that took its own broadcast in one
  group, answered by another group, has its call end with that answer. An answer already written wins over
  [a caller's cancellation](40-bus.md#requests-answers-and-notices). A failed withdrawal write
  retries at the next retry tick and checks again for the maker's last waiting call.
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
  ending keyed by its sequence. The `endings` row names the answer by sequence or records the
  kernel word and any refusal text. Ordinary messages can share the answer's `About` and `Re`.
  A keyed non-request held for approval also records its ending, including a released verb's
  `Made` value. Release to a timer settles that wait once.
  A unit ([note 43](43-once.md), slice 1) gets a batch of
  its own. The loop steps its members in order into one change set and writes it in one transaction. At commit
  it fires tokens, settles calls and returns results for the fold. Reads that include a replaying watch wait for it.
  A fault while stepping, settling or replaying stops the loop and ends outstanding waits. Results already
  delivered stand. On refusal the loop restores the unit's starting state from its immutable collections and
  retains the original judgement without judging again. A denied or unread new send keeps its
  message and decision. A late answer keeps both and ends the take if the request had ended before
  the unit. A stale receipt adds no decision. A reference to an undone member loses its `Re`.
  The refusal reason identifies any rule registered inside the undone unit. The writer persists
  the last rule id issued even when that is its only write, so a restart cannot reuse the id.
  Only a failed write makes the loop reload the record and restore the readings' rows, replay cursors, group
  memberships, takes, calls, last receipt and the waiting messages a live object goes beside. A failed write
  throws to the senders and a read in that batch waits on. After a write failure the kernel spaces its own ticks
  by at least the retry span its opener gives until a batch is written. It still tries a handle's send at once.
  A batch with nothing to write leaves the wait in force. A take whose write failed waits for a tick
  at or after the retry deadline, even if a send succeeds in the meantime. The handle's other reads wait
  with it in order. The next successful write can wake empty reads and watches on handles without a
  failed take, including those in the failed batch.

## Store compatibility
The record's version is `Version` in [`Store.cs`](../../src/Core/Daoris.Kernel/Store.cs), moved here from note 46 on 2026-12-19
and belongs to the record. Version 47 adds `act.reassign@1` to Work's stored request group ([note 226](226-taking-up-unfinished-work.md))
and lets a group stand without kinds until its service first declares it, which only an [imported record](227-bringing-an-earlier-home.md) has.
A person can bring a home of version 42 to 47 into a new folder with `daoris-host import`. Version 46 records the scheduled time on [a retry of a call](56-sustained-use.md).
Use a new home and keep the previous one with the build that wrote it.
Version 45 removes the unused blob request from the stored Copies group. It also separates the Hal groups for
file operations, leases and watches, and programs so a blocked folder does not delay a first chat. Retained
results still carry their Git blob ID. Use a new home for this build and keep the previous home with its build.
Version 44 has a conversation opened from another one name [where its first lines were told](179-told-once.md)
instead of holding them again. Version 43 adds `session.compact@1` to the runtime's stored request group.
An older group would be refused during startup. A new home leaves the previous record with its own build.
Version 42 records [where a run started](102-execution.md), keeps
[files](103-materials.md) relative to the home and links [actions and receipts](104-recovery.md) across a handover.
Version 41 keeps the [files handed back](101-results-kept.md) with a result, on the act, the
session's end and the draft, and adds `act.accept@1` to Work's stored request group. Version 40 records which groups intercept, who declared each group, what an interceptor
holds and what it changed ([note 100](100-plugin-services.md)). Version 38 records the tools available to a [reader](67-recall.md)
when its role permits them, independently of the tools its job requires.
Version 37 keeps the [original text](66-materials.md) supplied
at opening and on a change of direction, including the selection sent with an assignment.
Version 36 records a [request to create a project](65-origin.md)
and its progress through local creation and registration before the first checkout.
Version 35 records whether an assignment owes its result to the parent
(`Part` on `task.opened@1`) independently of the repository. Inferring that relationship from an empty
repository would lose the return path for a [website assignment](63-across.md).
Record version 34 gives `config.changed@1` the cause `starter` (the `session` that needed the role, the templates
copied, the templates left `unfilled` with a `reason`, and the `file`; [note 56 G](56-sustained-use.md#g-starter-roles-piece-5)).
Record version 33 stores the seat on a claim's staffing fact
([note 56](56-sustained-use.md) L). Record version 32 stores, on a task's copy, what Copies carried in and the
set-up made (`Brought`; a folder past its own 5000-file listing limit is one entry, and each fact of the copy from its
hand-out on repeats the list; the reservation facts, which come before it is computed, and the removal carry none).
Version 31 names the sessions whose makers a [reading](49-layer-5.md) avoids (`avoid`, in a reading request and a
reader's start) in place of one family, and
records a reader's `fallback` in place of `singleFamily`. Version 30 recorded the [seat](53-press-seat.md) of each press and of
what it writes beside the `person` stamp. Version 29 stored optional token counts and a provider's reported
amount and currency in turn usage. Version 28 stored the analysis flag and refresh failure separately
on task openings, submissions and checking facts. Version 27 added `copies.blob@1` to the Copies request group
and recorded the blob ID alongside each retained result. Browse replies keep references only.
Version 26 added `copies.browse@1` to the Copies request group
and `turn.reported@1` to the session facts. Version 25 distinguishes a prepared merge from a replay and
records the target and reason for reusing evidence. It also stores page visits in
window navigation. Version 24 added `act.land@1` to Work's stored request group.
Delivery records the expected commit on resubmission, the checks behind fixes and the landing
proof method. Version 23 added requirements, pause and resume to Work's stored request group
and recorded the initial waits of split children. Version 22 added the grants retained by live sessions after
failed switches and the change that clears each failure. Version 21 records the asking role, the answer's author
and the approved declarations at load and on grant changes. Version 20 added the account fingerprint to runs and waits
and the driver's blocking verdict to quota reports. Version 19 added `config.read@1` to the stored
configuration subscription and `config.rejected@1` to the window watch. Group subscriptions are fixed for
the life of a record. Keep an incompatible home for its original build and choose a fresh folder for this one. Opening refuses
an earlier format before creating tables. The native dialog or the console explains why
in the system language. Returning to an older build on the new store is unsupported
([D2](../decisions/D2.md), [build policy](../entries/compatible-builds.md)).

## Tests
The tests use the test stub's fake clock and exercise group and direct leases. They run in memory except for file tests of exclusive
access, restart and a record cut between a unit's inserts. Tests exercise the core on a table (`Bench`) and the
loop through handles. Each open on the bench reads back the record of what changed, as a restart does.
`HoleTests`, `CoreTests`, `GroupTests` and `GateTests` cover the two reviews' findings.

## Moved out (kept in the reference area for the services that will need them)
Search, the command pattern grammar (`Argv`), path globs, the wait helper, roles and casts,
and fixed retry times.
