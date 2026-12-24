# Glossary: one word, one thing (D19)

The code's nouns. An OS name is taken only where the concept truly matches and it removes a wrong or colliding word;
it is refused where it would mislead or promise a guarantee Daoris does not give. Code is renamed, stored data is not:
a stored name (stream, folder, fact kind and property, id, route, command verb, act, catalogue key, `daoris.json` key)
keeps its word, and the glossary says where a kept word and its new name meet.

Rule for smaller nouns: a fact is past tense, a name never clashes with a BCL name, and an OS twin is used only when true.

## Decided names

|Was|Now|OS twin|Where it differs
|---|---|---|---|
|`Line` (a session)|`Session`, `SessionFact`, `SessionState`, `RuntimeService` (D27)|session, task|one agent on one piece of work across restarts. Each run is one provider conversation.
|`Rows.Act` (a row's button)|`Acts` on a `Row`|menu actions|the names of the verbs a page may press there now. What a press carries is the page's to send (`PressRequest`)
|the kernel's platform code (`Child`, `JobObject`, `HeldProcesses`, `ProgramResolution`, `WindowsMachine`)|`Daoris.Hal`, the contract, and `Daoris.Hal.Windows`, its implementation (D22)|HAL, the system layer|it abstracts the system's processes, files, load and watching, not hardware; the Hal service references the contract and every other layer asks it through Hal's protocol (D24); only the surface composes an implementation
|`LeaseEnd`, `LeaseActs` (watches' too)|a **lease**: `lease.open@1`, `ILease`; with the watch, `LeaseOrWatchEnd`, `LeaseAndWatchActs`|a directory capability (Capsicum's, a WASI preopen)|a service's own looks and writes under one folder, judged and recorded at its open alone, its uses never; no expiry or renewal: it ends when its holder lets go, its holder ends or Daoris stops (`38-hal-service.md`, section 8). A take's lease is the kernel's (below)
|`Programs.Watch` (it awaited a tree's exit), `HalProtocol.EndsWatch`, `HalProtocol.EndsObserves`|a **watch**: `watch.open@1`, `FolderWatch`; `Programs.TellExit`|inotify, `ReadDirectoryChangesW`|a folder's changes, at most `most` waiting untaken before one rescan; a tree's exit is awaited, not watched; the kernel's group that watches is a group (below), not a watch
|the kernel's `Principal`, `Seat`, `kernel.principal.*`, `principal.<attr>`|a **consumer** and its **handle** (D26): `Consumer`, `Handle`, `kernel.consumer.*`, `consumer.<attr>`|a message bus's consumer (Kafka's, JetStream's); a handle as Zircon's|a consumer is an id the kernel issues from a durable counter, never chosen or reused, with a parent and attributes (a role or a kind among them) and no name, and lives one run; its handle is the in-process object it appends and reads through, attached by id, one at a time
|a consumer's box (`Boxes`, `consumer/<id>`); `Message.Cause`, `NotBefore`; `Verdict.NoAddress`|**about** a consumer: `Message.About`; `Re`, `Due`; `Verdict.Unread` (D26)|a mail's `In-Reply-To`; a timer's due time|a message is about the one consumer that alone reads it, or a broadcast, and an answer names no one (the kernel makes it about its request's maker, `Re` the request); `Re` names the message one follows from; `Due`, when a timer may be read; `Unread`, a message about a consumer that ended, or a request no taking group reads
|the kernel's `Address`, `Watch`, `kernel.address.bind`, sinks, observers, `pending`, `Condition.Holder`, `Charter.Fallback`, `kernel.ask`; `HalProtocol.Address`, `Ends`|a **group** (D26) has kinds, a reading (`Reading`, `decisions.pos`) and, for a taking group, takes (`takes`) and messages given back (`given_back`). `kernel.group.create`, `join` and `leave` manage a `Group`. An ask is one broadcast, `gate.ask`.|Kafka's and Redis Streams' consumer groups|A group names the kinds it reads and outlives its members. One member takes each message under the group's limit and lease. Whoever takes an ask answers it. A watch follows broadcasts without taking, either from its stored cursor or from the start at each declaration (`fromStart`).
|the kernel's `Delivery`, `Handle.Inbox`, `Done`, `Take`, `Taken`, `Message.ReplyTo`, `kernel.answer`|a **read** that **takes** (D26): `Handle.ReadAsync`, `Read`, `Take` and its receipt; `Acknowledge` (a request's with its answer), `GiveBack`, `Renew`; a take's **lease**|JetStream's `Ack`, `Nak`, `InProgress` and `AckWait`; Redis Streams' pending list|a read takes the next message its consumer may read, and its receipt names that take alone; an answer is its taker's acknowledgement, never a send of its own; a take's lease is its taker's liveness, renewed while it works, whose lapse interrupts the take, never handing it to another
|the kernel's `Verdict.Delivered`|`Verdict.Admitted` (D26)|admission control|the gate's admission gives a message its read position, carries out a verb or accepts an acknowledgement; nothing is delivered on a bus its consumers read
|the kernel's asker of a request (`OpenRequest.Asker`)|its **maker** (`OpenRequest.Maker`; note 40's word)|a bus's producer|whoever made a request, told of its end; the requests table's stored column `asker` keeps its word (D19), and the Hal service and its note still call the one who asked Hal an act its asker
|scheduler `Place`, private `Verdict`|`Demand`, what work asks for; `Ticket`, the live wait or place `Scheduler.Ask` gives; `Grant`, its yes; `RoomWait`, why it still waits|scheduler admission|admitted on measured headroom, not a fixed quota. A session and a program are the two kinds of demand ([note 176](../rebuild/176-sharing-a-machine.md))
|`AcpDoor`, `CodexDoor`, `ProcessDoor`, `IDoor`, `DoorStart`|`IDriver`, which opens an `IRun`; `StreamRun` for one over a program's streams|device driver|one adapter for each maker's program, and one for any program that speaks ACP. How it speaks to its program is the driver's own
|`PermissionVerdict`, `VerdictKind`|`Cell`: `Refused`, `Ask` or `Allow`; `IRun.Decide` for one act|access decision|a role's rule for a class of acts, and the answer the program waits for ([note 80](../rebuild/80-effective.md))
|`SignInVerdict`|`AccountPhase`, in an `AccountReport`|login state|a provider account's sign-in, never an OS user
|`Views.Seat`, `HostRuntime.Seat`|`ViewsModule`, `ConsoleSeat`|shell|The window and the [explicit console](../rebuild/51-surface.md#3-console) take turns at the home's root entry through the same `WindowFeed`.
|the pipe's `Press(Verb, Args)`|`PressRequest` and `PressReply`|command line|a press at the window or the console, with the row it is on and an id a retry repeats

## Kept words, one line each

- **line** is the task's destination branch: the repository's registered main line when a task opens, or, for a split child, the parent's copy branch at split time (the parent's own line if it has no copy yet).
  It can also mean a line of text. Notes written before R3 (`docs/rebuild/`) say *line* for a session.
- **part** was the old Sessions unit's word for a conversation. Work opens a **task** on a repository's board.
- **seat**: a window word, and the headless host's console seat (`--seat console`); the kernel's is a handle.
- **place** names a policy scope, a window location or the capacity an admission ticket holds for a session or program.
- **door**: something an agent can ask of Daoris, offered to it as a tool (`RunDoor`), and more widely an entrance into Daoris.
- **verdict**: a check's or a reviewer's judged answer (Doctrine `Verdict`, the reviewer patterns). In the kernel,
  `Sent.Verdict` reports the outcome of a send or acknowledgement.
- **act**: what a consumer asks to happen: a message the microkernel's gate decides; one with an effect is a request, whose start and end
  the kernel records (D20, `docs/rebuild/36-microkernel.md`).
- **machine** names the platform whose load Hal measures and the configuration scope `Scope.Machine`.
- **usage**: `AccountUsage` is a provider's limits and spend; `Tokens`, `Spent` and the fact `Used` are clear.
- **press**: the row's press and a button's act.
- **person**: the one a project's work is for, and the only one agents bring in (`docs/purpose.md`). Older code and
  notes say *owner* (the owner's home, the owner's surface); no code is renamed for it. Never an OS user, never an agent.
- **maker**: the company whose models and program an agent runs on (the purpose's goal 4: makers differ, and Daoris
  pairs them). In code a maker is a **family** (`Card.FamilyOf`, `Review.Family`, `ReaderCompletion.Family`; `ReadingRequest.Avoid` names sessions whose makers a reading avoids).
  A **provider** is the program a cast names, with one driver each: `Daoris.Driver.Claude`, `Daoris.Driver.Codex`, `Daoris.Driver.Grok`, and `Daoris.Driver.Acp` for any
  program [described for it](../rebuild/120-acp-programs.md). One provider can serve several makers' models, and an account is a provider's. Not the
  request's **maker** (`OpenRequest.Maker`, above), who made one request: where both could be read, say *family*.
- **wish**: what the person says they want, in plain words, once (purpose, goals 2 and 6). No code names it: agents
  turn a wish into tasks on a board (Work's `BoardItem`), and a task's brief is their reading of the wish, not the wish.
- **goal**: one of the purpose's eleven, the person's confirmed words for what Daoris is for (D38); what a design is
  judged against. Not a task or a wish, and not Claude Code's `/goal`, which the Claude driver leaves out (note 42).
- Actor, role, rule, gate, copy, bus, request, fact log, row, driver, account (a provider credential, never an OS user),
  delivery, land and question keep their meaning.

## Names taken where the first choice was used

- `RuntimeService` handles session requests on the bus. `Session.Fold` builds a session from its `SessionFact` records.
  `Session.Id` is its string id and `Session.State` holds its `SessionState`.
- Work's `Board` folds each task into a `BoardItem` with its title, brief, role, status, pause, dependencies, holding session, notes and requirements. Each ancestor's revision follows changes anywhere in its subtree.
- `RecordService` reads the kernel record for a `RecordQuery`. Work supplies each change as `TaskHistory`.
  A retrospective is a `BoardItem` carrying its source query.
- Delivery's `Candidate` records the task commit and tree alongside the destination head, program checks and role readings.
  A `Review` records the verdict, findings, reader session, actual model and family for one scope and patch.
- In Views, `SessionOf` finds the session id a row is about.
- The kernel's `Gate.Decide` returns a `Decision`. Its `Judged` value is `Allowed`, `Asked` or `Denied`.
