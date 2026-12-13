# Glossary: one word, one thing (D19)

The code's nouns. An OS name is taken only where the concept truly matches and it removes a wrong or colliding word;
it is refused where it would mislead or promise a guarantee Daoris does not give. Code is renamed, stored data is not:
a stored name (stream, folder, fact kind and property, id, route, command verb, act, catalogue key, `daoris.json` key)
keeps its word, and the glossary says where a kept word and its new name meet.

Rule for smaller nouns: a fact is past tense, a name never clashes with a BCL name, and an OS twin is used only when true.

## Decided names

|Was|Now|OS twin|Where it differs
|---|---|---|---|
|`Line` (a session)|`Session`, `StandingSession`, `SessionKind`, `SessionFact`, `SessionState`, `SessionRows`, `SessionDelivery`, `ISessionDeeds`, `SessionManager`|session, task|a session lasts across restarts and holds parts (conversations); it is not a login
|`Rows.Act` (a row's button)|`RowAction`|menu action|it carries no arguments: a verb, its label, and what it opens or asks
|`Shape.Line`|`Shape.Inline`|inline element|one row in a flow, not a block
|the kernel's platform code (`Child`, `JobObject`, `HeldProcesses`, `ProgramResolution`, `WindowsMachine`)|`Daoris.Hal`, the contract, and `Daoris.Hal.Windows`, its implementation (D22)|HAL, the system layer|it abstracts the system's processes, files, load and watching, not hardware; the Hal service references the contract and every other layer asks it through Hal's protocol (D24); only the surface composes an implementation
|`LeaseEnd`, `LeaseActs` (watches' too)|a **lease**: `lease.open@1`, `ILease`; with the watch, `LeaseOrWatchEnd`, `LeaseAndWatchActs`|a directory capability (Capsicum's, a WASI preopen)|a service's own looks and writes under one folder, judged and recorded at its open alone, its uses never; no expiry or renewal: it ends when its holder lets go, its holder ends or Daoris stops (`38-hal-service.md`, section 8). A take's lease is the kernel's (below). The old scheduler's `AdmissionLease` is not one
|`Programs.Watch` (it awaited a tree's exit), `HalProtocol.EndsWatch`, `HalProtocol.EndsObserves`|a **watch**: `watch.open@1`, `FolderWatch`; `Programs.TellExit`|inotify, `ReadDirectoryChangesW`|a folder's changes, at most `most` waiting untaken before one rescan; a tree's exit is awaited, not watched; the kernel's group that watches is a group (below), not a watch
|the kernel's `Principal`, `Seat`, `kernel.principal.*`, `principal.<attr>`|a **consumer** and its **handle** (D26): `Consumer`, `Handle`, `kernel.consumer.*`, `consumer.<attr>`|a message bus's consumer (Kafka's, JetStream's); a handle as Zircon's|a consumer is an id the kernel issues from a durable counter, never chosen or reused, with a parent and attributes (a role or a kind among them) and no name, and lives one run; its handle is the in-process object it appends and reads through, attached by id, one at a time
|a consumer's box (`Boxes`, `consumer/<id>`); `Message.Cause`, `NotBefore`; `Verdict.NoAddress`|**about** a consumer: `Message.About`; `Re`, `Due`; `Verdict.Unread` (D26)|a mail's `In-Reply-To`; a timer's due time|a message is about the one consumer that alone reads it, or a broadcast, and an answer names no one (the kernel makes it about its request's maker, `Re` the request); `Re` names the message one follows from; `Due`, when a timer may be read; `Unread`, a message about a consumer that ended, or a request no taking group reads
|the kernel's `Address`, `Watch`, `kernel.address.bind`, sinks, observers, `pending`, `Condition.Holder`, `Charter.Fallback`, `kernel.ask`; `HalProtocol.Address`, `Ends`|a **group** (D26) has kinds, a reading (`Reading`, `decisions.pos`) and, for a taking group, takes (`takes`) and messages given back (`given_back`). `kernel.group.create`, `join` and `leave` manage a `Group`. An ask is one broadcast, `gate.ask`.|Kafka's and Redis Streams' consumer groups|A group names the kinds it reads and outlives its members. One member takes each message under the group's limit and lease. Whoever takes an ask answers it. A watch follows broadcasts without taking, either from its stored cursor or from the start at each declaration (`fromStart`).
|the kernel's `Delivery`, `Handle.Inbox`, `Done`, `Take`, `Taken`, `Message.ReplyTo`, `kernel.answer`|a **read** that **takes** (D26): `Handle.ReadAsync`, `Read`, `Take` and its receipt; `Acknowledge` (a request's with its answer), `GiveBack`, `Renew`; a take's **lease**|JetStream's `Ack`, `Nak`, `InProgress` and `AckWait`; Redis Streams' pending list|a read takes the next message its consumer may read, and its receipt names that take alone; an answer is its taker's acknowledgement, never a send of its own; a take's lease is its taker's liveness, renewed while it works, whose lapse interrupts the take, never handing it to another
|the kernel's `Verdict.Delivered`|`Verdict.Admitted` (D26)|admission control|the gate's admission gives a message its read position, carries out a verb or accepts an acknowledgement; nothing is delivered on a bus its consumers read
|the kernel's asker of a request (`OpenRequest.Asker`, `TellAsker`)|its **maker** (`OpenRequest.Maker`, `TellMaker`; note 40's word)|a bus's producer|whoever made a request, told of its end; the requests table's stored column `asker` keeps its word (D19), and the Hal service and its note still call the one who asked Hal an act its asker
|scheduler `Place`, `Ask`, private `Verdict`|`AdmissionLease`, `AdmissionRequest`, `AdmissionDecision`|scheduler admission|an exclusive key (a landing's) waits for its holder whatever the headroom; the rest is admitted on measured headroom, not a fixed quota
|`AcpDoor`, `CodexDoor`, `ProcessDoor`, `IDoor`, `DoorStart`|`AcpTransport`, `CodexTransport`, `ProcessTransport`, `ITransport`, `TransportStart`|device transport|the connection a driver speaks over
|Access `Verdict`|`Decided`|access decision|the stored property `PolicyFact.Verdict` keeps its key
|`PermissionVerdict`, `VerdictKind`|`PermissionReply`, `ReplyKind`|reply|the answer to an agent's permission request
|`SignInVerdict`|`SignInResult`|login result|a provider account's sign-in, never an OS user
|`Views.Seat`, `HostRuntime.Seat`|`OwnerSurface`|shell|the window's: its views and root's actor. The headless host's console (`--seat console`, its standard input) has a seat of its own that presses as that root; the command line's pipe is anonymous and holds none. Not `Console`, which shadows `System.Console`
|Get Started's `Machine`|`SetupStatus`|setup|what Get Started shows about this machine's setup
|the pipe's `Press(Verb, Args)`|`PipeCommand`|command line|not `Command`: the process `Command` and `Shape.Command` exist

## Kept words, one line each

- **line**: the configured integration branch (`daoris.json` `delivery.line`, `Land.Line`, `Started.Line`, the route's
  `RouteCall.Line`), and a line of text (a log line, a map's text line). Also the row kind value `"line"` and ids
  `line/<id>` that the window compares, and the stored `Said.By = "lines"`.
  Notes written before R3 (`docs/rebuild/`) say *line* for a session.
- **part**: one conversation of a session. `PartAsk` and the act `ask.part` stay: the act is in the owner's rules and
  `ask_part` in stored facts.
- **seat**: a window word, and the headless host's console seat (`--seat console`); the kernel's is a handle.
- **place**: the policy's scope (machine, group, repository) and the window's places; the old scheduler's slot is an `AdmissionLease` (not yet rebuilt), not Hal's lease.
- **door**: an entrance into Daoris (the pipe, the window, a served tool), and Get Started's row class `door`.
- **verdict**: a check's or a reviewer's judged answer (Doctrine `Verdict`, the reviewer patterns). The stored
  `Called.Verdict` keeps its name but holds who a permission ask was put to (`root` or `role:<r>`); its answer is the
  call's `Outcome`.
- **act**: what a consumer asks to happen: a message the microkernel's gate decides; one with an effect is a request, whose start and end
  the kernel records (D20, `docs/rebuild/36-microkernel.md`).
- **machine**: the machine's reading is the system layer's (`WindowsMachine`); the "machine" place, `WorkOptions.Machine`.
- **usage**: `AccountUsage` is a provider's limits and spend; `Tokens`, `Spent` and the fact `Used` are clear.
- **press**: the row's press and a button's act.
- Actor, role, rule, gate, copy, bus, request, fact log, row, driver, account (a provider credential, never an OS user),
  delivery, land and question keep their meaning.

## Names taken where the first choice was used

- `SessionManager` is the unit's manager (not `Sessions`, which is the namespace). Its words and options are
  `SessionManagerWords` and `SessionManagerOptions`: `SessionWords` is Work's.
- The session's own id is `Session.Key`: `Id` is already the string form.
- The row-kind constant `"line"` is `SessionRows.SessionRowKind`; the value stays for the window.
- A scheduler's `Standing.Position` is a place in a queue; `AdmissionLease` is what a granted request holds.
- Where a session meets Work's session of the same id, Work's is the *ledger session* (a test holding both names it
  `ledger`). A held `SessionManager` is `manager`; the row a session is drawn as is its row (a test's `SessionRow`);
  `SessionOf` (Views', Sessions') answers the session id a row is about, not the row.
- Work's fold of the ledger is `LedgerState` (it folds the ledger session), so `SessionState` is Sessions' alone.
- `Decided` is the gate's record of a decision; the methods `Gate.Decided(Rule?)` and `AuditRows.Decided` keep their
  names: a method beside a type, not a second meaning of the word.
