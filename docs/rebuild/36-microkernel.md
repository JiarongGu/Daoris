# 36: the microkernel (D20)

Daoris is an operating system for coding agents, built from the inside out. This note covers its centre,
`src/Daoris.Kernel`, which is mechanism only, and the layers around it that supply the policy.

## The layers, and what each does
- **0, the kernel:** consumers, messages, addresses, the gate, requests and timers, reads and their takes, an act's start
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
  32 levels deep. A consumer lives one run: each open ends every consumer of the last, what it asked or left waiting (a
  held message, a timer), the requests about it and what was about it ending with it, then makes one consumer for each
  member of the charter, which lists them by their attributes, and gives the opener their ids in its order
  (`Microkernel.Members`).
  The opener attaches a live consumer's handle by its id (`Microkernel.Attach`; an id never issued, or a consumer
  ended, every one of the last run among them, is refused), one at a time: another, while one is attached, is
  refused. Disposing a handle detaches it, and a handle detached does nothing: what it is asked throws
  `ObjectDisposedException`, its reads end with nothing, and the loop drops what it asked as it detached, so nothing of
  it touches a take of the consumer's next handle.
- **Messages** (`Messages.cs`) have a kind, an address or the one consumer they are about (`About`, D26), a subject,
  attributes, text and a body; `Re` names the message one follows from, and a timer's `Due` when it may be read. An
  answer names neither an address nor a consumer: the kernel makes it about its request's maker, `Re` the request. What
  is about a consumer it alone reads, and no observer; one about a consumer that ended (or never was) is refused
  `unread` before the gate, so it is never held or kept as a timer, and one to no address, or about a consumer that
  ended while it waited, when it would be read. The sender is stamped from the handle. A note to `record` reports what
  already happened and is decided by no rule. The kernel's own kinds start with `kernel.`; each open first writes its
  own note, `kernel.opened`, so the record says where each run began.
- **The gate** (`Gate.cs`) judges each level of the chain by its rules:
  - a deny anywhere wins;
  - a level is allowed by a charter allow, or by a stored allow whose setter itself holds the act;
  - asks go to their holders, addresses (an answer discharges an ask at the level it was given for);
  - a level nothing allows asks the charter's fallback, an address.
  A test reads the sender's chain (`consumer.id`, `consumer.<attr>` at each level) and the message (`msg.*`, its
  `msg.to` or `msg.about` among them); a missing attribute matches nothing, and a test that cannot be evaluated never
  allows.
- **Verbs** (`Verbs.cs`) are messages to `kernel`, judged like any other:
  - open and end a consumer, and set its attributes; an end is the kernel's note `kernel.consumer.ended` (attributes
    `consumer` and `reason`), read by observers, so a service that holds things for consumers lets that one's go (the
    open's end of the last run's consumers is marked by `kernel.opened` alone);
  - register and retire rules (a set belongs to its setter and ends with it, so each open retires every rule the last
    run's consumers set);
  - bind an address;
  - withdraw what a sender left waiting.
- **Waiting** (`Core.cs`): a request ends once: by its taker's answer, by its asker's withdrawal (`kernel.withdraw`),
  with its asker, with the consumer it is about or at its deadline if no one has taken it, or interrupted once taken:
  its taker ends, its taker's handle detaches, its take's lease lapses, or the kernel stops (the next open interrupts
  it). An act interrupted is never handed to another, since it may have started; its asker is told `kernel.interrupted`.
  A deadline is a take-by time (D26): once taken, a request outlives it; given back, it is untaken, read again, and its
  deadline holds again. A request that ends is owed no more where it waits, taken or not: no read takes it again. A
  taken request that ends by its asker's withdrawal or with its asker's end is told to its taker, which the request
  records (`kernel.ended` about it, and its take's token fires; a sink's taker is the consumer bound to it), so an act
  no one waits for can stop (`38-hal-service.md`); its take lasts until the taker acknowledges it, and an answer then is
  refused late. A held message remembers what its holders approved and is asked only what is new; a request held is
  asked no longer than its own deadline, at which it ends timed out with its asks. An ask is a request: taken by reading
  it, its take-by time no longer runs; interrupted, the message it holds is refused. A timer is judged again when it
  fires; one refused then, or read by no one, is told to its sender as refused, as is a held message released to no
  reader or judged again into an ask no one reads. A sender that withdraws what it left waiting (a request, a held
  message, a timer) is told it ended. Expiry comes first: a request past its deadline that no one took ends timed out,
  its asker told so, whatever reaches it before the tick says so (its release, its withdrawal, a read, a late tick that
  would route it, so a sink never takes it). The kernel's notices (`kernel.refused`, `timed_out`, `ended`,
  `interrupted`, `released`) are about one consumer, the maker, and for `kernel.ended` the taker as well, and are
  written only while it lives.
- **Reading** (`Core.cs`, `Microkernel.cs`) is from the record, at least once, in the record's order across what is
  about a handle's consumer and the addresses bound to it. What is at an address is owed in the record; what is about a
  consumer is owed in memory only, since it lives one run. A read takes (D26): `Handle.ReadAsync` waits until the
  consumer may read something, the loop steps its take, and the reader has a `Read` once the take is in the record: the
  message, its receipt (a take id, unique to the take), the how-many-th read it is, what its sender attached, whether it
  is the take of a request where it waits (`Read.Request`; an observer's copy is not), and for that take a token. A
  taken message is read again only once it is given back or, until slice 6, when its take lapses or its handle detaches;
  the take of a request records that its act started. The taker ends the take by its receipt:
  `Acknowledge(receipt, answer?)`, a request with its answer, which ends it answered and is about its maker, and
  anything else with none; or `GiveBack(receipt, at)`, read again no sooner than the time given. A receipt not of a take
  the consumer holds changes nothing, so a late acknowledgement never ends a later take. A take holds a lease, the
  length its opener gives (`Microkernel.Open`, until groups give their own), which its taker renews (`Handle.Renew`)
  while it works; a lapse is its taker going: a request it took is interrupted, and, until design 61's slice 6, anything
  else is read again, as a take whose handle detached is read by the consumer's next handle. A lapse comes first: a
  renewal, an acknowledgement or a give-back that reaches a take past its lease ahead of the tick finds it released, as
  the tick would have left it, and neither revives it, answers it nor puts it back. A sender may attach a live object to
  a message (`Attachments.cs`; a stream, say), and a taker to an answer: kept in memory only, it is given to the reader
  whose take of it the kernel accepts where it waits, never an observer, and taken back with a give-back for the next
  take, an answer's to the call it ends, and disposed when its message ends first or the kernel stops
  (`38-hal-service.md`). An act caught in place (an address bound as a sink) is taken by the sink's holder as it is
  written, its verdict its permit; where the holder sent it, its send's answer carries the take's receipt (`Sent.Made`).
- **A call** (`Handle.CallAsync`) sends a message and awaits its answer or the kernel's word on it (refused, timed out,
  ended, interrupted; released or refused for a held message that is no request). The core registers it at the send's
  step (`State.Calls`) and, as the request's answer or the kernel's word on it is written about the caller, gives it to
  the call and to no read, so a caller needs no loop; the loop completes the call (`Waits.cs`) once that batch is in
  the record. A call on a message that asks nothing (a verb to `kernel` asks nothing, whatever its flag) and is
  scheduled for later (a timer) answers at once, and a later refusal of it is the caller's to read. A request's take
  hands its reader a token that the end of its request without that reader's answer fires (its asker's withdrawal or
  end), and the notice of it is the take's, no read's. A call's cancel sends its consumer's own `kernel.withdraw`,
  judged like any message: carried out, the call ends `kernel.ended`; an answer already written wins. Calls and takes
  are the run's: a handle detaching, its consumer ending or the kernel stopping ends its calls interrupted and fires
  its takes' tokens, and an answer still owed at a restart is read by no one, its caller ended with the run. A handle
  detached has what it held cut: the loop steps its own `Command.Cut` (its takes and calls as it detached) in its next
  batch, and again until a batch with it is written, so an answer that comes after is its consumer's next handle's to
  read; its leave is queued before its consumer may attach another, so the cut holds nothing of the next handle's. A
  call whose request is interrupted ends `kernel.interrupted`. Of what one batch ends, the loop fires the takes'
  tokens before it ends the calls, so a caller never hears its request's end before the taker's token fires.
- **The record** (`Store.cs`) is SQLite: WAL, full sync, one exclusive writer, group commit. Messages and decisions are
  append-only, and the kernel's state sits beside them. A batch the record refuses is undone and its senders told, and
  what memory alone keeps (what is about each consumer, the takes, the calls) is kept as it was before it; a read in it
  waits on. The kernel's own tick then waits no less than the retry span its opener gives (configuration will seed it)
  until a batch is written, while a handle's send is still tried at once. A batch that writes nothing does not end that
  wait, so while the record refuses, a read whose take it refused, or a message given back, is taken again no sooner
  than the span either.

## Tests
All of them run in memory with a fake clock and one lease, except four cases on a file, for durability. The core is
tested on a table (`Bench`) and the loop through handles. `HoleTests` and `ReviewTwoTests` hold the two reviews'
findings, and each test failed before its fix.

## Moved out (kept in the reference area for the services that will need them)
Search and queries over the record, the command pattern grammar (`Argv`), path globs, the wait helper, roles and casts,
and fixed retry times.
