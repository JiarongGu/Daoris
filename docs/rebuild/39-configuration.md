# 39: configuration (D25)

Layer 2's second service says who each consumer is and what it is given: the settings, by scope, become the
attributes, rules and groups the kernel reads, and what a session is handed at its start. Designed in design 60
from a purpose brief by two designers of different families, the stronger asked once more with the evidence it lacked
(the kernel's seats and charter as built, our old policy designs).

## Actors
An actor is whoever acts through Daoris. What enters through the window is root,
judged once at that entry (the surface's), and holds every act. An agent has no window entry. It acts through its
driver as a consumer and may do what the rules compiled from the settings allow. Configuration opens a top-level
session's consumer with attributes (`kind`, `role`, `place`, `session`, `provider`, `account`, `profile`).
Each session opens its own helpers under that level. An agent a person lets operate the machine
itself holds what root gave it: root granting another root, nothing for Daoris to judge. The kernel and Hal have no
actors. The kernel gives each consumer an id and records its parent and attributes.

## Its shape
- **One service.** A charter member, configuration's consumer, reads the kinds it serves through a group of its own,
  `config` (note 40). Its handlers supply the exact prepare, release, write and explain kinds
  for both the subscription and the reserved queue names. A role can serve
  `config.session.review@1` without competition. Purge homes with the former wildcard group. For each
  attempt it prepares, configuration opens or reuses the consumer, sets its attributes, registers the rules its settings
  compile to and joins the consumer to the queues its role serves. The parent opens its helpers (note 41).
  Configuration resolves [helper and summary casts](44-limits.md#which-account-runs) from the attempt's
  givens and, for a different provider, the settings. Only configuration reads the settings.
- **Pure pieces beside it.** The settings (their shape, the merge of scopes, a profile resolved for a place and a
  role, each key's origin), the compiler (a profile into one rule set), the charter (fixed) and the sessions' plans
  are functions with no bus, tested alone. A plan (`Plans`) says, from the sessions' state (the attempts live, the sets
  registered, the queues declared), what a prepare, a release, a reply refused late and a reload's switch are to do,
  its steps in order: the set to register or retire, the consumer to open, switch or end, the queues to join, the
  attempt as it is then kept, and the set a step refused after the open retires once that consumer is
  ended. An ask's plan is the session it reached, its doors, and the scopes offered or the sentence it is refused with
  at once; the window's answer, or the kernel's word where none came, comes to the grant to write and how the kernel's
  ask is answered or given back. `Sessions` carries a plan out on the bus and records what each step came to (a set's
  first rule, the consumer opened, the attempt kept), deciding nothing but which queues to declare, which stays inline:
  one loop over the queues the read found, declaring each new by its name or its kind. Rejected: the kernel's model,
  one pure step over the whole state (`Core.Step`), since each of configuration's steps waits on a kernel verdict
  before the next.
- **Its files are its own.** Configuration holds a write lease and a watch on its folder under Daoris's home, through
  the Hal service (`38-hal-service.md`, section 8); no setting lives in a repository.
- **Until it runs end to end, only permissions are judged** (`AGENTS.md`): a driver owns its agent's access to its
  provider, a plugin its tokens.

## The settings
- **Where.** `settings/machine.json`, `settings/workspaces/<name>.json`, `settings/repositories/<name>.json`,
  `settings/rooms/<name>.json`, each with a `<name>.grants.json` beside it (an "always" writes it, and a write may), which
  holds each role's approved door declarations under `roles.<role>.doors.<name>` (a scope whose name ends `.grants` is refused).
  Each value has the same `kind` and `is` fields as a door declaration. Plain JSON with a `version`; another
  version is refused for it whatever else the file holds, and a key held twice, a key the shape does not hold or a
  value of the wrong kind with one sentence naming the file, the key's path and what was expected.
- **Shape.** Every scope takes `{ "version": 1, "defaults": {...}, "roles": { "<role>": {...} }, "doors":
  {...}, "queues": {...} }`. Only the machine's own file also takes `accounts` ([note 44](44-limits.md), D30).
  Each provider names an ordered list of accounts with a distinct nonempty `name`, an `env` object
  of text values and an optional boolean `enabled` (true by default). A block (`defaults` or a role's) holds:
  - `harness`: `"full"` (the default: the agent's own harness, as free as without Daoris) or `"restricted"` (the
    agent works only through Daoris's doors and is never asked);
  - `doors`: per door, `false` (not provided, refused), `"ask"` or `"allow"`;
  - `askSeconds` gives a person 1 to 86,400 whole seconds to answer. It defaults to
    300. A narrower block replaces the wait for all the profile's asking rules.
  - `env`: per variable, a text, or `false` to unset an inherited one;
  - `cast` gives the `provider`, `model`, `effort` and optional `account` pin. Its `next` key gives an ordered
    list of whole casts, each requiring a provider. The list defaults to empty.
  - `onLimit` lists one or more steps in order from `account`, `agent`, `wait` and `stop`. It defaults to `["account","agent","wait"]`.
    A narrower block replaces each of `onLimit` and `cast.next` independently, each list whole.
  - `compaction` overrides the runtime policy (note 41). Its optional keys are `threshold` (integer percent from 1 to 100),
    `retain` (positive whole turns) and `cast` (provider, optional model and effort). Each wins separately.
    A narrower summary cast replaces a wider one whole so a change of provider leaves no model from another.
  - `queues`: per queue, `true` (the role serves it) or `false` (it does not).
  Each declaration under `"doors"` at a scope's top names a bus entry by `kind` and says what it `is` (`"tool"`,
  `"mcp"`, `"plugin"` or `"own"`). The runtime publishes an offered door as
  `act.<name>@1` using its whole name. The file reader requires a tool, MCP or plugin
  declaration to match that kind exactly or by glob. An `own` rule governs messages the
  consumer sends directly, including native acts, kernel calls and questions. It offers no
  tool. Every kind must be nonempty. Doors may overlap (`act.*` and `act.hand_back@1`): every
  door whose kind matches an act applies, and the strictest wins, a deny, then an ask, then an allow; a narrower kind
  does not win. To set a class of the provider's own acts, declare its kind there, for example
  `"run": { "kind": "act.own.run@1", "is": "own" }`, and set `run` in the role's or defaults' `doors` to
  `"ask"`, `"allow"` or `false`. The compiler, the ask and "always" use the same cell as for a door. The class
  stays in the profile and in explain. Prepare and reload omit it from the doors offered to the run.
  Only the compiler writes the gate's fields. A queue is declared
  once too (`"queues"` at a scope's top, each by its name, the kind it reads, a kind or a glob and never empty as a
  door's is): the work its roles' sessions take (Sessions, Queues). A queue is one name with one kind across the
  settings: a file that declares a name another file declares with another kind is refused when it is read, with one
  sentence naming both files (A change while running). This is the smallest shape that says it: a queue's
  one field is its kind, so its name maps to it, where a door's two make an object; a role serves it by name as a
  door's cell is set, so a narrower block can stop serving it; and its limit and its lease are configuration's, not a
  setting's. Rejected: a list of kinds, since work for a role is one kind (note 40) and a glob reads its versions; and
  a block's list of the queues it serves, which a narrower block could only replace whole.
- **Combining.** Machine, workspace, repository or room, each scope's file then its grants; within each, `defaults`
  then the role's block; later wins by key. A variable's `false` in `env` removes it and a narrower entry restores it; a
  door's `false` stays in the profile, refused, for the compiler's deny, until a narrower cell says otherwise; a
  queue's `false` leaves it out of the profile, unserved, and a narrower `true` serves it again. Each resolved key
  keeps its origin (the file and the key's path in it, as `roles.<role>.doors.<door>`), so a loosening is never
  silent. The defaults: `harness: full`, every declared door `"allow"`, no queue served, nothing in `env`. A narrower
  declaration of a door replaces a wider one whole, its origin kept as `declared.doors.<door>`; every declaration of a
  queue says one kind, and its origin is the narrowest's, `declared.queues.<queue>`, kept whether the role serves it or
  not, as a door's is; a cell of a door, or a queue served, that no file of the place declares is not in the profile.
- **Who changes them.** Root (the window), or a role the settings give `config.write@1` (an `own` rule on it, or `full`'s
  allow of everything else where no door refuses it), sends it: the file by its scope's name (`scope`: `machine`,
  `workspaces/w`, or `machine.grants` for the grants beside it), the hash of the file's bytes it replaces (`replaces`,
  empty for a file that does not exist yet) and the file's whole text as its body. The gate judges the sender, and
  nothing else does. The hash is checked against the file on disk now, not the one in force, so an edit on disk before
  the write is not overwritten, one the watch has yet to report or one that does not parse; a save that lands between
  the check and the write is lost. A stale hash is refused `config.refused@1` with a sentence naming the file's hash
  now, and a text that does not parse with the sentence a file's read gives, nothing written either way. Otherwise the
  file is written whole through the lease and configuration reloads, its cause the write and its sender, answering
  `config.written@1` with the revision then in force and whether the write is (`inForce`): one whose reload cannot read
  is on disk only until a reload reads (A change while running). A grants file a write names is read in the grants'
  shape, and such a write is how the window undoes an "always": a scope's own file is read before its grants, so no
  cell there takes a matching grant back. An "always" rewrites only the grants file, retaining the approved
  declarations for other roles and doors even when they no longer match. A person may also edit any file by hand.
  The watch sees it, and a file that does not parse keeps the last good
  one in force and is told `config.rejected@1`.
- **What applies, and why.** `config.explain@1` names a role and a place as a prepare does (`role`, `workspace`, and
  `repository` or `room`; one naming no role, or both a repository and a room, is refused as a prepare is), and the
  gate judges it as it judges a write. It takes the same optional whole cast and `except` list as prepare.
  This lets the runtime check a move or resolve a helper or summary cast without opening a consumer.
  The reply `config.explained@1` gives the settings in force for that role and
  place, including the provider's own classes. If prepare would refuse the account choice, explain keeps
  the cast and gives the reason in `refusal`. Explain opens no consumer. It judges each concrete offered
  publication under the compiled profile and charter with the same parent as a prepared session.
  `asking` excludes denials and [asks refused without a card](#asks-and-always). The host supplies the
  [registered driver](41-runtime.md#the-driver-interface) for `launch`, including harness support,
  model availability and missing environment variables. A missing driver leaves `launch` absent. It includes each key's origin
  (`origins`, the file and the key's path in it, by the profile's names of its keys), the two hashes, and
  every file in force by the SHA-256 of its bytes, with the revision, as `config.loaded@1` tells them, so a writer knows
  the hash it replaces. These are the hashes in force, while a write's stale refusal names the hash on disk: they
  differ where an edit on disk does not parse or the watch has yet to report it, and a writer that means to replace it
  sends again with the hash the refusal names. Rejected: a live session's consumer id, which explains only a place a session already runs
  at, while the window's settings and the assistant ask what a role would be given before any session runs there. A
  running session's consumer names the profile it is judged by (`profile`), which the answer's profile hash can be
  compared with, and `config.rejected@1` names a session a failed switch left on an older one.

## Sessions
- **Prepare.** The runtime sends `config.session.prepare@1`, its attributes the logical session's id (`session`) and its
  attempt (`attempt`, a number), and its role (`role`) and place (`workspace`, and `repository` or `room`, never both:
  prepare refuses a place that names both, as it refuses one that lacks its session, attempt or role, answering
  `config.refused@1` with a sentence). A resend is recognised by the session's id and attempt, opens no second consumer,
  and is answered with what its session is judged by at the resend: what is in force, unless a switch that failed left
  the session on an older profile (A change while running). Optional `provider`, `model`, `effort` and `account`
  attributes supply a whole cast in place of the role's. The role's `cast.next` still applies.
  To prepare or explain an already recorded automatic choice, the runtime names the selected account
  with `selection=automatic`. It must still be eligible. The given keeps `pinned` false.
  Configuration resolves the profile from the files in force. It selects the first enabled account for
  the provider outside the `except` list of names. A pin needs a provider and admits only its named account. With no eligible
  account prepare refuses with “no account ready” before opening anything. With no declaration for this
  provider and no pin, the driver supplies its usual home. An account variable overrides every spelling
  of the same name that differs only in case. Explain gives the winning spelling and its machine file origin.
  Configuration registers the rule set if no live session carries that profile yet. It opens the session's
  consumer as its own child, living at most one kernel run. Its attributes are `kind=agent`, `role`,
  `place` (the named scopes widest first, omitting the machine), `session`, `profile` (the profile hash)
  and `provider` and `account` where the resolved cast names them. Configuration joins the consumer to
  each queue the role serves (Queues, below). The `config.session.prepared@1` reply gives the consumer's
  id, harness mode, doors, `askSeconds`, environment, cast, `pinned`, `onLimit`, `next` (the role's `cast.next`),
  compaction, queues, the two hashes and the revision.

  A [move](44-limits.md#moving-and-measuring) names the consumer in `reuse`. The charter reserves
  this form of prepare for the runtime. The previous attempt must hold that consumer under the same
  session, role, place and permission profile. Configuration joins new queues and leaves old ones,
  replaces the attributes and keeps the consumer under the new attempt alone. Leaving a queue
  preserves an existing take. A helper's prepare with `reuse` and `kind=helper` only replaces
  the helper attributes. The parent still owns that consumer and supplies its permissions.

  A step that fails (a scope's name refused, a queue whose declaration the kernel
  refused, a verb the kernel refuses) is answered `config.refused@1` with its sentence. One before the open leaves no
  consumer, and a set the attempt registered stays: it tests a profile no live consumer carries, so it judges no one,
  and the next register of that profile replaces it. One after it, at a queue, ends the new consumer and retires the
  set the attempt registered where no live session carries it, so no failure leaves a consumer. The runtime, Daoris's
  own code, is given that consumer's handle by the wiring, by its id (`Microkernel.Attach`), as Hal's is. A reply
  (configuration's answer as it acknowledges its take of the prepare) the kernel refuses late (its request ended first: the runtime's call withdrawn, or its maker ended) reaches no one, and
  configuration ends only a newly opened consumer whose replies have all been refused. A move reuses a
  consumer the runtime already holds. A late reply leaves that consumer, its takes and its children
  with the new attempt. Two other cases keep the consumer as well.
  - the reply to a resend, refused after an earlier reply was read: the earlier reply handed the consumer to the
    runtime, which may hold its handle and run the session under it; the refusal says only that the runtime stopped
    waiting for a second answer;
  - a reply accepted but never read: configuration cannot tell it from one read, since the kernel tells no one whether
    an answer was read or a handle attached, and a timer would end a session whose attach is only slow. The runtime
    learns what it missed by sending again, which is answered alike, and ends what it prepared by its release; at the
    latest the consumer ends with configuration's at the run's end.

  To configuration the two are one case, taking one path: it learns only that the kernel accepted an earlier reply of
  the attempt, never whether the runtime read it. A prepare after its attempt's consumer ended (its first reply
  refused) is a first prepare: one consumer per attempt lives at a time.
- **Release.** `config.session.release@1` (the session's id and attempt) ends the consumer it opened, and its profile
  with it (a set no live session carries is retired), answered `config.session.released@1`; one naming no attempt
  prepared is refused `config.refused@1`. The attempt is forgotten only once its end is admitted, or refused because
  the consumer already ended (a session may end itself); an end refused otherwise is answered refused, the attempt
  kept. The consumer leaves its queues as it ends, and each queue stays.
- **Queues.** A queue is a taking group `queue/<name>` on its kind (note 40), in a namespace of its own, so that no
  queue named as a service's group (`hal.ends`, `config.asks`) takes its work. A role queue whose kind or glob
  matches a reserved service kind, including `gate.ask`, fails the file read at the queue declaration.
  A role can serve `work.*`. The runtime addresses wake, reset and park directly to
  a consumer, outside the taking groups. Refuse their exact names as queues because
  a role question can publish a queue's exact kind and only the runtime may send these.
  Configuration declares every queue the
  settings declare as it reads them: at its start, and at each reload for a queue new since the last read, before it
  resolves the live sessions again. The group starts work at commit so an agent can start its take
  with its work turn (D29). Made again with its kind, a group keeps its cursor and takes configuration's limit
  and lease. So what is put there before any session serves it, or while it has no member, waits for the next session
  configuration joins to it, which reads what waited (the kernel's, note 40's Consumers and groups).
  A queue is one name across the settings: one the machine declares is shared by the sessions of every
  workspace whose role serves it, and the runtime is given no work filtered by place. A queue's kind is fixed under its
  name for as long as the record keeps the group, since the kernel refuses a group made again with other kinds (a new
  subscription is a new group): a declaration the kernel refuses is told `config.rejected@1`, its subject the group,
  with the kernel's sentence, and a prepare whose role serves that queue is refused with it; to read another kind a
  setting names a new queue. Its takes hold configuration's lease, which the session's
  runtime renews, and it lets as many be taken at once as the kernel lets a group hold: each member takes only when it
  reads, and how many sessions read at once is bounded where sessions are admitted. Rejected: a limit of one, under
  which one session of the role would work at a time. Who may put work into a queue is the gate's to judge, by the
  sender's rules on the queue's kind; configuration judges nothing.
- **Helpers.** A helper is its session (`32-helpers.md`). It acts with its session's permissions,
  nothing narrowed for it. A session opens each helper with `kind=helper` and the helper's
  own `session` id (the session's consumer carries `kind=agent`), and
  configuration registers at its start one standing allow of every kind at any level whose consumer carries
  `kind=helper`, which ends with configuration's consumer as every stored rule does. A helper's own level then passes
  and its session's level judges what it does, through the meet, so every ask a helper raises names its session's
  level. Opening a helper is the session's own act, judged by its set: `full`'s allow of everything else allows it,
  and a restricted session opens one only through an `own` rule on `kernel.consumer.open`, since it works only through its
  doors. Rejected: the chain's ids in `gate.ask`, which changes the kernel, mends only the ask's sentence and leaves a
  full session's helpers asked for every act; a helper given its session's `profile`, since a change while running
  switches only the session's, so its helpers would keep a retired hash; and a child taking its parent's attributes,
  by which a session would take `service=config`.
- **Continuing a session.** For `kernel.take.resume` and `kernel.request.rehome` (note 43)
  the charter denies a missing or different session at the sending level (`consumer.id = msg.sender`).
  Two exceptions require [charter membership](40-bus.md#where-the-gate-sits) for the same service
  on both sides of a restart. The runtime can resume its previous takes to settle unfinished verbs
  (note 41). The window can reclaim its previous keyed requests when it [retries a press](46-thin-window.md#presses).
  A standing allow when `consumer.session = msg.previous.session` leaves
  the profile's asks and denials in force.
  Configuration reserves `kernel.consumer.attrs` for its own consumer because it replaces
  all attributes, including the session. The gate judges each parent
  level as usual. For example, if session `17` took work from `queue/reviews`, its next
  consumer can resume it. Session `18` on that same queue cannot.
- **Two hashes.** The profile hash covers what the gate reads (doors, harness and answer time). The given hash covers the
  selected cast, whether its account is pinned, the merged environment, the two limit lists, the compaction
  overrides and the queues the role serves. `Given` computes this hash from its current
  fields so a helper or summary with a different cast has its own hash. A given change
  registers no rule.

## Rules and the charter
- **One set per profile.** The compiler turns a profile into one rule set, each rule testing `consumer.profile` at the
  session's own level: a door `"allow"` an allow on its kind, `"ask"` an ask (the kernel's `gate.ask`, which
  `config.asks` reads), `false` a deny; `full` adds an allow for everything else, which a door's deny wins over and its
  ask stands beside, `restricted` does not. Between doors whose kinds overlap the gate does the same: every rule that
  matches applies, a deny over an ask over an allow, never the narrower kind over the wider. A set is retired at the
  release or switch that leaves no live session carrying it; one a failed step left stays, judging no one. A stored rule
  ends with its setter, at the open too, so the last run's sets ended with configuration's consumer of that run. At a
  start no session is live, since every consumer lives one run: a set is registered at the first prepare whose profile
  no live session carries.
- **The charter is fixed**, built from no file. A service's firm wildcard allow requires both membership
  and the matching `service` attribute. [Services](../../src/Daoris.Configuration/Services.cs) reserves each
  service's publications with firm denies. Only configuration publishes cards and settings facts, only Hal
  publishes its notices and only the runtime publishes session facts and its wake and timer messages.
  [RuntimeProtocol](../../src/Daoris.Runtime.Protocol/RuntimeProtocol.cs) supplies the charter and the runtime
  with the same facts, direct notices and served requests. A decoder set that differs from the
  charter's facts prevents replay.
  Calls to a service remain subject to the caller's permissions. The charter also gives every
  consumer a standing allow for `kernel.withdraw`. The kernel limits it to the sender's own waits.
  A profile cannot block a stop by asking for approval or denying that withdrawal. Only the runtime
  can withdraw for another maker in a unit (`kernel.withdraw.for`, note 43), and the maker's stored
  session must match the session being stopped. A firm deny reserves
  attribute replacement for configuration among the services. Each open makes them afresh, with new ids the surface
  attaches in the charter's order (`Microkernel.Members`); it has no fallback, since every ask is one `gate.ask`, which
  configuration's group `config.asks` reads. The charter names no actor (Actors, above).
  The kernel's retry span is a default the surface gives at the open.
- **Start.** The surface opens the kernel with the charter (`kernel.opened` first). The kernel creates
  `hal`, `config`, `runtime` and [`window`](46-thin-window.md#opening-and-quitting) in that order.
  Each member declares and joins its own groups (Hal's
  `hal` and `hal.ends`, in `HalService.OpenAsync`; configuration's `config`, a taking group on the kinds it serves,
  and `config.asks`, a taking group on `gate.ask`, its limit as Asks and "always" says). Configuration
  (`ConfigurationService.OpenAsync`) registers the standing rules for helpers and continuing sessions, takes its write lease on `settings`
  under Daoris's home through the Hal service,
  making the folder on a first run, opens its watch there (`watch.open@1`, `most` one) before it reads, so no edit
  after the read goes unseen, reads every settings file there (an empty folder is the defaults; a file that does not
  parse is told `config.rejected@1` with its sentence, and with no file good before it, it reads as absent), declares
  the queues they declare (Sessions, Queues), tells `config.loaded@1` and serves.

## A change while running
A write (Who changes them), a grant (Asks and "always") or the watch reloads. Configuration's one loop
(`ConfigurationService.RunAsync`) waits for whichever comes first, its handle's next read, its watch's next change or
the window's answer to an ask, each asked for once at a time, and carries it out to its end before asking that one
again: no pump and no second buffer, so its state has one writer and a reload never runs beside a prepare. Each change
the watch reports reads the folder again whole (`Folder`), which is why `most` is one: a second change waiting becomes
the watch's one rescan, and either says only "read again". A file whose bytes are those in force stays as it was, one
still broken is told again, and one no longer there leaves; the others are read in their names' order, and one that
declares a queue a file already in force declares with another kind is refused as one that does not parse, keeping
its last good where that clashes with none. A read the platform refuses (on Windows an editor often
holds the file while it saves) changes nothing and is told `config.rejected@1`, its subject the folder, with its
sentence; the save's end is a change of its own, which reads again, so nothing retries. A write's or a grant's reload
so refused keeps its cause, and the next reload that brings a change into force (the watch's report of the write's own
change, once the file is let go) is told with it, so the record still says who. A watch that ends (its folder
gone, or the system losing it; Hal records why, `watch.ended@1`) is told `config.rejected@1`, its subject the folder,
and configuration serves on without a watch: an edit on disk no longer reloads until it starts again, though a write's
or a grant's reload still reads the folder whole.

Then the queues new since the last read are declared (Sessions, Queues), and each live session not resolved from the
revision now in force is resolved again, at its role and place. Where its profile hash changed, configuration
registers the new set if no live session carries it, sets the session's `profile` attribute with `kernel.consumer.attrs`, its attributes whole as the open gave them (the one switch: the next
message is judged by the new set, never by both or neither), and retires the set no one carries any more; sessions on
one profile switch together, in one reload. Configuration keeps the updated given for a resend.
A running harness keeps the settings it launched with. A reload keeps the
[attempt's whole cast and home](44-limits.md#which-account-runs) while applying ordinary environment and permission changes.
A change to the role's queues is a given change: it applies at the session's next
attempt, whose prepare joins the queues then in force. A reload leaves the consumer in its
current groups until that prepare or release. Each session switched has its reply rebuilt from what is in force, so a resend
is answered with it; a session whose switch failed keeps its reply, what it is judged by. `config.changed@1` is told
last, with the files' revision; `config.rejected@1`, told before it, names each session still judged by an older
profile. A program already running behind a door later closed is the runtime's to stop.

A reload that fails partway leaves every session on one set. The new set is registered before the switch, and the
switch is one verb, so a session is on its old set until its switch is admitted and on the new from then. A step that
fails before the switch leaves its session as it was, on its old set (the set it registered judges no one, as at a
prepare). A failed retirement leaves the session on the new set. Either failure produces
`config.rejected@1` with the session, reason and effective profile. Later prepares resolve from the files
in force. The next reload retries a failed switch because the session still carries the old revision.
A switch refused because the session's consumer ended (a session may end itself) is told as any other; the
session is forgotten at its release, which finds the consumer ended. Rejected: undoing the sessions already switched
when a later one fails, which adds steps that can fail and leaves the new settings in force for no one; and stopping
at the first failure, which leaves every later session on its old set for one session's refusal.

## Asks and "always"
Every ask is one `gate.ask`, which configuration's group `config.asks` reads. A restricted session's is refused at once
with a sentence, the session found by a level the ask names (a rule asked there, or none allowing there), so a helper's
is found by its session's level. Otherwise configuration sends `config.ask@1` with `re` pointing to the ask.
The [window's entry](46-thin-window.md#permission-answers) takes it through `window.asks`.
Its body records the held input and sequence, kind, subject, session, names and declarations
of the doors reached, flags for `once`, `refuse` and delivery of refusal reasons, and the
names of the scopes for `always`. The page supplies the labels. Each scope is offered only where the session's cell resolves to `allow` with the grant written there, since a cell set after it, in a
narrower file, overrides it. An ask that names no session configuration prepared is offered no scope. The window
acknowledges its take with `config.answer@1`. Its `answer` is `once`, `refuse` or `always`. Only `always` carries
`scope`, one of those offered. The optional text is the person's sentence. The window uses the same
offered answer and scope pairs to draw buttons and judge a press. An absent choice leaves the take open.
- **From a rule to its door.** The compiler puts the doors' rules first, in the profile's order of its doors, and
  `Sessions` keeps the id the kernel gave each registered set's first rule, so an asked rule's place in its session's
  set names its door.
- **The answers.** Once discharges the ask and stores nothing. No refuses it, with the person's sentence. Always writes
  each door's declaration shown to the person for the role into the grants file of the scope chosen (`<name>.grants.json`, whole, through
  the lease), reloads, its cause the grant and its ask, and discharges the ask: the held act is judged again by the
  session's new set. The scopes are offered again from the settings in force when always is carried out, with the doors
  the ask reached when it was asked: an edit while the person thought may have set a narrower cell, which would override
  the grant. In that case configuration writes nothing and reports the reduction to once.
  It compares each named declaration's kind and type with the original. A changed declaration
  gets no grant. The reply marks `changed` and the kernel judges the act again under the new rules,
  asking again for a new asking rule. At every resolution, including another workspace's, a grant sets
  `allow` only if the final declaration matches both fields. Otherwise the ordinary cells still apply.
  After writing and reloading, configuration publishes `config.grant@1` with `re` naming the window card.
  `grant` names the scope and `inForce` records whether reload succeeded and the session has those declarations
  allowed. This fact stands even if withdrawal during reload makes the gate answer late.
  Purge earlier stores and remove old name-only grants before use. Older builds over a purged store are unsupported.
  A later reload leaves that receipt intact. The gate answer for always is `once` too. What always stores is the grant in the settings, the one place a permission
  lives. Rejected: the kernel's own `always`, a rule for that exact act which would allow it for the run whatever the
  settings say after.
- **The loop stays free.** The window's answer is waited for beside the loop, a third thing `RunAsync` waits on, so
  prepares, reloads and other asks are served while a person thinks; what the answer calls for is carried out in the
  loop. Meanwhile configuration renews its take of the ask each half of its group's lease, and withdraws its request
  once the ask ends first (its held act withdrawn, or its maker ended), so the window's take of it ends too.
  Before applying a reply the loop checks the gate take's `Ended` token. If the ask has ended, configuration
  discards the reply and acknowledges the take without an answer. It writes no grant.
  `config.asks` takes as many asks at once as the kernel lets a group hold: each taken waits only on a person, and one
  left untaken would wait behind them, a restricted session's among them, which would then not be refused at once. How
  many acts are held at once is bounded where sessions are admitted, not here.
- **How long an ask waits.** The compiler sets each asking rule's `AskFor` from `askSeconds`.
  A reload changes future asks. An open card keeps its deadline. The runtime leaves a
  door request a day plus a service lease to be taken, so even a reloaded rule can
  use the whole range. The `gate.ask` deadline uses the shortest rule wait, a day where none is set,
  never past a held request's own deadline (the kernel's). `config.ask@1` carries it as its take-by time, and at it
  configuration withdraws the request. What the request ended with decides the ask. One no window reads ends `unread`,
  and the ask is refused at once with a sentence saying so, as the kernel refuses a held act when no group reads
  `gate.ask`. One whose take by the window went ends `interrupted`, and the ask is given back at once, so configuration
  puts it to the window again and a window that comes back sees it. At the deadline configuration gives back a
  still-open gate ask. The kernel ends the held act and tells its maker `kernel.timed_out`.
  Rejected: waiting until the deadline for a request no one reads; and letting the
  take lapse at the deadline, which ends the act interrupted a lease later.

## What the record shows
`config.loaded@1`, told at each start, carries each file in force by its name and the SHA-256 of its bytes (`files`),
and the revision, the SHA-256 of `files` as told. At a start no file was good before, so a file that does not parse is
left out, and one broken while Daoris was stopped changes the revision; while it runs, a file that does not parse keeps
its last good in force and moves neither. `config.changed@1` carries the same, the cause (`cause`, an object whose `is`
names it: `edit`, an edit on disk; `write`, a write, with `by`, its sender's consumer id; `grant`, an "always", with
`ask`, the `gate.ask`'s seq) and each file that differs from what was last told whole (`changed`, its text by its name, none for one
that left). The consumer's attributes name its profile, at its open and at each switch, and the prepare reply names the
profile and the revision too, so the record says which settings a session ran under and when they changed; a rejection,
an ask, its answer and its grant are linked by what each follows from: `config.ask@1` follows from its `gate.ask`, the
window's answer from `config.ask@1`, and a grant's cause names the `gate.ask`.

## Projects
`Daoris.Configuration` (the pure pieces, which reference nothing but the kernel's types the charter is made of, and the
service, which references the kernel and the Hal and runtime protocols) and its tests, which start the Hal service as the surface
will. Its message kinds and the shape of the prepare reply and of explain's answer (`Given`, which `Given.FromBody` reads
back) are to move into a protocol project, as Hal's did. The runtime (layer 3), the first caller outside it, references
`Daoris.Configuration` itself until that move, a change of its own.

## Slices
1. The kernel: nothing. A maker's seat was built and removed on 2026-12-12 (D25's note): the wiring attaches a
   session's consumer by id.
2. The settings (pure): the shape, the merge, a profile with origins and its two hashes, a version refused with a
   sentence. Built 2026-12-12: `SettingsFile.Read` (a text, its scope and whether it is grants) and `Profile.Resolve`
   (the files, a place and a role) in `Daoris.Configuration`, each hash a SHA-256 over the resolved content.
3. The charter and the start: the fixed charter, `config` loading through its lease, `config.loaded@1`, the group
   `config.asks` joined and every ask answered no with a sentence. Built 2026-12-12: `Services.Charter` and
   `ConfigurationService` in `Daoris.Configuration`. The start reads the files in the folder and in each folder in it,
   and leaves out a file named as no scope's is; every ask `config.asks` takes is answered `refuse` (`config.answer@1`,
   its text saying asks come later, or from slice 5 a restricted session's that it is never asked), so the held
   message's maker is told `kernel.refused`, until slice 7.
4. Prepare and release: the consumer per attempt, its attributes, the open profile's rule set, its id in the reply.
   Built 2026-12-13: `Sessions` and `Compiler` in `Daoris.Configuration`, and the group `config` on all its kinds;
   the group now subscribes only to served kinds. The compiler then held what the
   defaults need (`full` an allow of everything else, `restricted` nothing); the doors came with slice 5.
5. Doors in full and restricted mode; a restricted session's ask refused. Built 2026-12-13: `Compiler` turns each
   declared door into one rule on its kind, an allow, an ask or a deny as its cell says, beside `full`'s allow of
   everything else, so only a restricted profile with no door registers no set; `Sessions` answers every ask, a
   restricted session's refused at once with its sentence (`ConfigurationService.Never`) and any other answered no
   until slice 7; and configuration's start registers the allow a helper (`kind=helper`) passes by at its own level.
6. A change while running. Built 2026-12-13: `ConfigurationService` opens its watch at its start and reloads in its one
   loop; `Folder` reads the settings again, a broken file keeping its last good; `Sessions` keeps each session's role,
   place and attributes, resolves each live session again, switches the one whose profile changed and updates
   the reply it keeps. `config.changed@1` carries the cause, `edit` (writes come
   with slice 8, which reload the same way).
7. Asks: configuration's request `config.ask@1`, which the window's group reads, and "always". Built 2026-12-13:
   `ConfigurationService` puts each ask that is not a restricted session's to the window and waits for the answer beside
   its loop, renewing its take; `Sessions` maps an asked rule back to its door by the ids its registers keep;
   `Profile.Offered` finds the scopes a grant would allow at; `SettingsFile.Granted` makes a grants file's text, which
   `Folder.WriteAsync` writes through the lease before the reload, its cause `grant`; `config.asks` takes as many asks
   as the kernel lets a group hold.
8. Write and explain, for the window and the assistant (`config.write@1`, `config.explain@1`). Built 2026-12-13:
   `ConfigurationService` serves both in its one loop; `Scope.Named` finds the file a write names, a scope's own or its
   grants; `SettingsFile.Replacing` checks the hash it replaces against the file's bytes on disk (`Folder.OnDiskAsync`)
   and its text as a file's read takes it; `Folder.WriteAsync` writes it before the reload, its cause `write` and its
   sender; explain's answer is `Given` with no consumer, with the profile's origins and the files in force
   (`Folder.Hashed`); a prepare and an explain read the role and the place alike (`Sessions.Where`).
9. Queues. Built 2026-12-13: `SettingsFile.Read` reads a scope's queues and a block's, and `SettingsFile.Clash` finds
   a file declaring a queue another declares with another kind, which `Folder` refuses; `Profile.Resolve` merges them
   into the queues a role serves, part of `Given` and of the given hash; `Sessions` declares each queue as a taking
   group as the settings are read, and joins the session's consumer to its role's queues after the open, a queue
   refused ending that consumer and retiring the set its prepare registered where no live session carries it. With it
   every slice is built, and this note's design is done.

At configuration's end (2026-12-13) the decisions those slices built into `Sessions` and the ask's loop became the
plans (Its shape): `Plans.Prepare`, `End`, `Late` and `Switch`, which `Sessions` carries out step by step, and
`Plans.Ask` and `Answered`, which find what an ask reached and what the window's answer or the kernel's word comes
to; the sentences an ask is answered with (`Never`, `NoWindow`, `Overridden`) moved into `Plans` with them. Their bus
cases became tables, a bus case or a table row kept per promise of the service.

## Left out, and to whom
A repository's and a plugin's own rules (outside rules, this layer); how many sessions run (admission); applying what
is given to a harness (the runtime, drivers); secrets and tokens (drivers, plugins); the settings screens and the
assistant's conversation (the surface).
