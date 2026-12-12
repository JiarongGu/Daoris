# 36: the microkernel (D20)

Daoris is an operating system for coding agents, built from the inside out. This note covers its centre,
`src/Daoris.Kernel`, which is mechanism only, and the layers around it that supply the policy.

## The layers, and what each does
- **0, the kernel:** consumers, messages, addresses, the gate, requests and timers, delivery, an act's start and its
  interruption, and its own record.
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
  `ObjectDisposedException`, and the loop drops what it asked as it detached, so nothing of it touches a take of the
  consumer's next handle.
- **Messages** (`Messages.cs`) have a kind, an address or the one consumer they are about (`About`, D26), a subject,
  attributes, text and a body; `Re` names the message one follows from, and a timer's `Due` when it may be read. A
  reply names neither an address nor a consumer: the kernel makes it about its request's maker. What is about a
  consumer it alone reads, and no observer; one about a consumer that ended (or never was) is refused `unread` before
  the gate, so it is never held or kept as a timer, and one to no address, or about a consumer that ended while it
  waited, when it would be read. The sender is stamped from the handle. A note to `record` reports what already happened and is
  decided by no rule. The kernel's own kinds start with `kernel.`; each open first writes its own note,
  `kernel.opened`, so the record says where each run began.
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
- **Waiting** (`Core.cs`): a request ends once: by its reply, by its asker's withdrawal (`kernel.withdraw`), with its
  asker, with the consumer it is about or at its deadline if no one has taken it, or interrupted once taken: its taker
  ends (it read the request about it or at an address bound to it), its taker's handle is disposed, or the kernel
  stops (the next open interrupts it). An act interrupted is never handed to another, since it may have started; its
  asker is told `kernel.interrupted`. A deadline is a take-by time (D26): once taken, a request outlives it, and no
  time runs for the take; given back, it is untaken, read again, and its deadline holds again. A request about a
  consumer that ends untaken is owed to it no more: its reader skips it (note 40). A taken request that
  ends by its asker's withdrawal or with its asker's end is told to its taker, which the request records
  (`kernel.ended` about it; a sink's taker is the consumer bound to it), so an act no one waits for can stop
  (`38-hal-service.md`). A held message remembers what its holders approved and is asked only what is new; a request
  held is asked no longer than its own deadline, at which it ends timed out with its asks. A timer is judged again
  when it fires; one refused then, or read by no one, is told to its sender as refused, as is a held message released
  to no reader or judged again into an ask no one reads. A sender that withdraws what it left waiting (a request, a
  held message, a timer) is told it ended. Expiry comes first: a request past its deadline that no one took ends timed
  out, its asker told so, whatever reaches it before the tick says so (its release, its withdrawal, a late tick that
  would route it, so a sink never takes it), and a take of a request already taken is refused as taken, whatever its
  deadline. The kernel's notices (`kernel.refused`, `timed_out`, `ended`, `interrupted`, `released`) are about one
  consumer, the maker or, for `kernel.ended`, the taker, and are written only while it lives.
- **Delivery** (`Microkernel.cs`) is from the record, at least once, in the record's order across what is about a
  handle's consumer and the addresses bound to it. What is at an address is owed in the record; what is about a
  consumer is owed in memory only, since it lives one run, so settling it writes nothing. A reader settles each
  message, or gives it back with a time. A reader takes a request (`Handle.Take`) before acting on it; giving it back
  untakes it, and a restart, its handle's detaching or its consumer's end interrupts a taken act instead of running it
  again. A sender may attach a live object to a message
  (`Attachments.cs`; a stream, say): kept in memory only and never handed with a delivery, it is given to the reader
  the message was sent to, never an observer, when the kernel accepts that reader's take (`Taken`) or settling (what
  `Handle.Done` returns), and disposed when its message ends first or the kernel stops (`38-hal-service.md`).
- **A call** (`Handle.CallAsync`) sends a message and awaits its reply or the kernel's word on it (refused, timed out,
  ended, interrupted; released or refused for a held message that is no request). The loop registers it (`Waits.cs`) at the send's
  step and matches, where it hands rows out, what is about its caller: the reply to its request or a notice whose
  `Re` names it. The loop settles such a row itself, in memory, and completes the call, the reply's attachment
  then the caller's: nothing of a call reaches the
  caller's inbox, so a caller needs no loop. A call on a message that asks nothing (a verb to `kernel` asks nothing,
  whatever its flag) and is scheduled for later (a timer) answers at once, and a later refusal of it reaches the inbox. A take hands its reader a token that the notice of its request's end
  fires (its asker's withdrawal or end), a notice the loop settles too. A call's cancel sends its
  consumer's own `kernel.withdraw`, judged like any message: carried out, the call ends `kernel.ended`; a reply already
  written wins. Calls and takes are the run's: a handle detaching, its consumer ending or the kernel stopping ends its
  calls interrupted and fires its takes' tokens, and a reply still owed at a restart is read by no one, its caller
  ended with the run. A handle disposed has its takes interrupted too: the loop steps its own `Command.Interrupt` for
  each in its next batch, and again until a batch with them is written, save a batch of its own settlings alone, which
  writes nothing and so is never refused; a call whose request is interrupted ends `kernel.interrupted`.
- **The record** (`Store.cs`) is SQLite: WAL, full sync, one exclusive writer, group commit. Messages and decisions are
  append-only, and the kernel's state sits beside them. A batch the record refuses is undone and its senders told, and
  what is about each consumer is owed as it was before it and handed out again at once: its settling writes nothing,
  so a reply whose settling the batch held still ends its call while the record refuses. The
  kernel's own tick then waits no less than the retry span its opener gives (configuration will seed it) until a batch
  is written, while a handle's send is still tried at once. A batch that writes nothing does not end that wait, so while
  the record refuses, a message given back is handed over again no sooner than the span either.

## Tests
All of them run in memory with a fake clock, except two cases on a file, for durability. The core is tested on a table
(`Bench`) and the loop through handles. `HoleTests` and `ReviewTwoTests` hold the two reviews' findings, and each test
failed before its fix.

## Moved out (kept in the reference area for the services that will need them)
Search and queries over the record, the command pattern grammar (`Argv`), path globs, the wait helper, roles and casts,
and fixed retry times.
