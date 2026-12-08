# Glossary: one word, one thing (D411)

The code's nouns. An OS name is taken only where the concept truly matches and it removes a wrong or colliding word;
it is refused where it would mislead or promise a guarantee Daoris does not give. Code is renamed, stored data is not:
a stored name (stream, folder, fact kind and property, id, route, command verb, act, catalogue key, `daoris.json` key)
keeps its word, and the glossary says where a kept word and its new name meet.

Rule for smaller nouns: a fact is past tense, a name never clashes with a BCL name, and an OS twin is used only when true.

## Decided names

|Was|Now|OS twin|Where it differs
|---|---|---|---|
|`Line` (a session)|`Session`, `StandingSession`, `SessionKind`, `SessionFact`, `SessionState`, `SessionRows`, `SessionDelivery`, `ISessionDeeds`, `SessionManager`|session, task|a session lasts across restarts and holds parts (conversations); it is not a login
|`Rows.Act` (a row's button)|`RowAction`|menu action|it carries a verb and arguments to the host
|`Shape.Line`|`Shape.Inline`|inline element|one row in a flow, not a block
|`LinePeer`|`JsonLinesPeer`|pipe reader|a peer speaking one JSON object per text line
|scheduler `Place`, `Ask`, private `Verdict`|`AdmissionLease`, `AdmissionRequest`, `AdmissionDecision`|scheduler admission|admission is by measured headroom, not a fixed quota
|`AcpDoor`, `CodexDoor`, `ProcessDoor`, `IDoor`, `DoorStart`|`AcpTransport`, `CodexTransport`, `ProcessTransport`, `ITransport`, `TransportStart`|device transport|the connection a driver speaks over
|Access `Verdict`|`Decided`|access decision|the stored property `PolicyFact.Verdict` keeps its key
|`PermissionVerdict`, `VerdictKind`|`PermissionReply`, `ReplyKind`|reply|the answer to an agent's permission request
|`SignInVerdict`|`SignInResult`|login result|a provider account's sign-in, never an OS user
|`Views.Seat`, `HostRuntime.Seat`|`OwnerSurface`|shell|window or pipe; not `Console`, which shadows `System.Console`
|Get Started's `Machine`|`SetupStatus`|setup|what Get Started shows about this machine's setup
|the pipe's `Press(Verb, Args)`|`PipeCommand`|command line|not `Command`: the process `Command` and `Shape.Command` exist
|the kernel's `Usage`|`ProcessUsage`|rusage|CPU and memory of a held process

## Kept words, one line each

- **line**: the configured integration branch (`daoris.json` `delivery.line`, `Land.Line`, `Started.Line`, the route's
  `RouteCall.Line`), and a line of text (a log line, a map's text line). Also the row kind value `"line"` and ids
  `line/<id>` that the window compares, and the stored `Said.By = "lines"`.
  Notes written before R3 (`docs/rebuild/`) say *line* for a session.
- **part**: one conversation of a session. `PartAsk` and the act `ask.part` stay: the act is in the owner's rules and
  `ask_part` in stored facts.
- **seat**: the casting of a role (Kernel `Seat`), a window word.
- **place**: the policy's scope (machine, group, repository) and the window's places; the scheduler's slot is a lease.
- **door**: an entrance into Daoris (the pipe, the window, a served tool), and Get Started's row class `door`.
- **verdict**: a check's or a reviewer's judged answer (Doctrine `Verdict`, the reviewer patterns, the stored
  `Called.Verdict`).
- **act**: the operation named in a rule (`Call.Act`, `Rule.Act`) and Map's stored `Act`.
- **machine**: the kernel's `IMachine` (to move to the system layer), the "machine" place, `WorkOptions.Machine`.
- **usage**: `AccountUsage` is a provider's limits and spend; `Tokens`, `Spent` and the fact `Used` are clear.
- **press**: the row's press, a button's act, and the kernel row `Press`.
- Actor, role, rule, gate, copy, bus, request, fact log, row, driver, account (a provider credential, never an OS user),
  delivery, land and question keep their meaning.

## Names taken where the first choice was used

- `SessionManager` is the unit's manager (not `Sessions`, which is the namespace). Its words and options are
  `SessionManagerWords` and `SessionManagerOptions`: `SessionWords` is Work's.
- The session's own id is `Session.Key`: `Id` is already the string form.
- The row-kind constant `"line"` is `SessionRows.SessionRowKind`; the value stays for the window.
- A scheduler's `Standing.Position` is a place in a queue; `AdmissionLease` is what a granted request holds.
- Where a session meets Work's session of the same id, Work's is the *ledger session* (a test holding both names it
  `ledger`). A held `SessionManager` is `manager`; the row a session is drawn as is its row (Views' `SessionOf`, a
  test's `SessionRow`).
