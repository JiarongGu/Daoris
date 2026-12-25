# 39: configuration (D25)

Layer 2's second service says who each consumer is and what it is given: the settings, by scope, become the
attributes, rules and groups the kernel reads, and what a session is handed at its start. Designed in design 60
from a purpose brief by two designers of different families, the stronger asked once more with the evidence it lacked
(the kernel's seats and charter as built, our old policy designs).

## Actors
An actor is whoever acts through Daoris. The window or the [explicit console](51-surface.md#3-console)
judges a press once at entry as root, with every act. Both use the charter's `window` consumer. An agent acts through its
driver as a consumer (D5) and may do what the rules compiled from the settings allow. Configuration opens a top-level
session's consumer with attributes (`kind`, `role`, `place`, `session`, `provider`, `account`, `profile`).
Each session opens its own helpers under that level. An agent a person lets operate the machine
itself holds what root gave it: root granting another root, nothing for Daoris to judge. The kernel and Hal have no
actors. The kernel gives each consumer an id and records its parent and attributes.

## Its shape
- **One service.** A charter member, configuration's consumer, reads the kinds it serves through a group of its own,
  `config` (note 40). Its handlers supply the exact prepare, release, read, write and explain kinds
  for both the subscription and the reserved queue names. A role can serve
  `config.session.review@1` without competing with configuration. See the
  [store policy](36-microkernel.md#store-compatibility) for homes with the former wildcard group. For each
  attempt it prepares, configuration opens or reuses the consumer, sets its attributes, registers the rules its settings
  compile to and joins the consumer to the queues its role serves. The parent opens its helpers (note 41).
  Configuration resolves [helper and summary casts](44-limits.md#which-account-runs) from the attempt's
  givens and, for a different provider, the settings. Only configuration reads the settings.
- **Pure pieces beside it.** Resolving a profile, compiling a rule set, building the charter, previewing an
  attempt and judging a request for permission can all be tested without a bus. An ask identifies the session,
  its doors and the scopes offered, or the reason for refusal. An answer determines the grant to write and
  how to settle the kernel's ask.
- **One executor for a session.** [Sessions](../../src/Daoris.Configuration/Sessions.cs) opens, switches
  and ends consumers. It joins queues, records the resulting attempt and retires the rule set after its
  last user is gone. Each change waits for the kernel's verdict. Tests exercise those transitions on the
  bus and observe the order of registrations and releases, including a refused queue and a late answer.
  [Note 70](70-scale.md) explains the removal of the intermediate plan.
- **Its files are its own.** Configuration holds a write lease and a watch on its folder under Daoris's home, through
  the Hal service (`38-hal-service.md`, section 8). It reads repository declarations and outside rules
  through separate read leases and writes only under that home.
- **Until it runs end to end, only permissions are judged** (`AGENTS.md`): a driver owns its agent's access to its
  provider, a plugin its tokens.

## The settings
- **Where.** `settings/machine.json`, `settings/workspaces/<name>.json`, `settings/repositories/<name>.json`,
  `settings/rooms/<workspace>/<name>.json` for [project rooms](135-rooms-and-replies.md) and
  `settings/rooms/<name>.json` for a scope with no workspace. Each has a `<name>.grants.json` beside it (an "always" writes it, and a write may), which
  holds each role's approved door declarations under `roles.<role>.doors.<name>` (a scope whose name ends `.grants` is refused).
  Each approval holds only the declaration's `kind` and `is`. A grants file holds only
  `version` and `roles`. Purge earlier grants files before use (D2). Older builds over a purged store are unsupported.
  The files are plain JSON with a `version`. Another
  version is refused for it whatever else the file holds, and a key held twice, a key the shape does not hold or a
  value of the wrong kind with one sentence naming the file, the key's path and what was expected.
- **Shape.** Every scope takes `{ "version": 1, "defaults": {...}, "roles": { "<role>": {...} }, "doors":
  {...}, "queues": {...}, "plugins": {...}, "outsideRules": [...] }`. Only a repository file takes
  `repositoryFolder`, the checkout whose `daoris.json` contributes doors, rules and outside
  files to this scope. `plugins` turns an [installed plugin](49-layer-5.md#install-a-plugin) on or off here by its id. With that registration it can also name its `workspace` and `mainLine` for
  [Map](49-layer-5.md#map). See [installation and file formats](49-layer-5.md#plugins-and-map).
  Write `repositoryFolder` as the system shows it or with `/`, by hand, in Settings or through the console.
  Paths in `outsideRules` take either spelling too. Only the file edited by hand can set those rules. On Windows
  `"C:\\work\\ledger"` (JSON doubles each `\`) and `"C:/work/ledger"` are one folder. The file keeps what was written. Configuration spells it with `/`
  as it reads (`IPaths.Portable`), so the registration it tells, and its check for a folder already taken, see one spelling. Elsewhere `\` stays part of a name.
  Only the machine's own file also takes `general`, `accounts` ([note 44](44-limits.md), D30) and `companions`.
  Each of `companions` has a nonempty `name` and optional `instructions`, `avatar` and `met` under an id that stays when the name changes. It says
  [who does the work](151-companions.md) and grants nothing. The `avatar` is [a small picture](162-a-face-for-a-companion.md) and `met` [the conversation they were kept from](167-taking-somebody-along.md), both for the window alone.
  A workspace, room or repository also takes `regulars`: [whom the person usually works with there](156-usual-companions.md), by
  companion id, each with an optional `role` and `for`, or `false` to leave out one a wider scope names. It grants nothing either.
  The optional keys of `general` control the [window](51-surface.md#scoped-settings-slice-2).
  `language` accepts `system`, `en` or `zh-Hans`. `theme` accepts `system`, `light` or `dark`.
  Both follow the system by default. `layout` selects `reading` (the default) or `wide`.
  `notifications` is a boolean, true by default. It controls the title bar's unread count and the [reminder](119-coming-back.md) when something needs the person while they are away.
  Under `accounts` each provider names an ordered list of accounts with a distinct nonempty `name`, an `env` object
  of text values, an optional boolean `enabled` (true by default) and an optional `site`, the id of
  [the system it lives in](102-execution.md) where that is not the one Daoris runs on. A block (`defaults` or a role's) holds:
  - `harness`: `"full"` (the default: the agent's own harness, as free as without Daoris) or `"restricted"` (the
    agent works only through Daoris's doors and is never asked);
  - `instructions` gives the role's standing text. A narrower block replaces it whole. An empty
    string clears inherited instructions.
  - `description` says in a sentence what the role does for others. A delegator reads it; the role's
    `instructions` stay its own session's.
  - `delegates` lists the roles that can take assignments. An exact entry names a `role` and optionally a
    `workspace`, a `repository` or both. An omitted workspace comes from the named repository's registration
    or, for ordinary assignments, the sender. Both place names follow the existing scope name rules.
    An entry with [`projects: true`](65-origin.md) names a role and a workspace. It covers the repositories
    registered in that workspace and allows the role to take on a new repository there.
    With `"projects": "any"`, give just the role. It can receive work in any existing or new workspace or repository.
    A narrower block replaces the whole list. The default is empty. The
    [starter roles](56-sustained-use.md#g-starter-roles-piece-5) include contacts for writers and builders across projects.
    The role also needs the `split` action. Its card in Settings edits the list and says so when that is missing.
    The sender sees the public duties and destinations. Each colleague keeps its own instructions.
    The session and Work use the same target text to compare the place and role. A slash in a role name
    cannot change its place.
  - `reviseOnce` (a boolean, `false` when omitted) lets the role take a reader's `fix` of its plain result
    back once before the person sees it ([note 49](49-layer-5.md)). It is resolved for each attempt like
    any other key: Runtime records the value the running session opened with on `session.opened@1` as
    `reviseOnce`, and Work holds the draft's writer to it, so an edit after the session opened does not
    change that draft. A fresh starter writer takes one revision unless a setting already supplies the policy.
    Existing roles stay as written. For example, `"roles": { "writer": { "reviseOnce": true, "delegates": [...] } }`.
  - `doors`: per door, `false` (not provided, refused), `"ask"` or `"allow"`;
  - `askSeconds` gives a person 1 to 86,400 whole seconds to answer. It defaults to
    300. A narrower block replaces the wait for all the profile's asking rules.
  - `env`: per variable, a text, or `false` to unset an inherited one;
  - `cast` gives the `provider`, `model`, `effort` and optional `account` pin. Its `next` key gives an ordered
    list of whole casts, each requiring a provider. The list defaults to empty. Write `false`
    for the primary cast's `account` to restore automatic selection or for `model` or `effort` to clear a wider choice.
    Omission inherits. Scope reads return the effective casts and ordered alternatives for defaults
    and each role, keeping an automatic account empty even when explain has a provisional choice.
  - `onLimit` lists one or more steps in order from `account`, `agent`, `wait` and `stop`. It defaults to `["account","agent","wait"]`.
    A narrower block replaces each of `onLimit` and `cast.next` independently, each list whole.
  - `compaction` overrides the runtime policy (note 41). Its optional keys are `threshold` (integer percent from 1 to 100),
    `retain` (positive whole turns) and `cast` (provider, optional model and effort). Each wins separately.
    A narrower summary cast replaces a wider one whole so a change of provider leaves no model from another.
  - `setup` says what the role's agents bring of the setup their own programs already have. `personal` and `project` each
    list any of `instructions`, `skills`, `plugins`, `mcp` and `settings`. A narrower list replaces a wider one whole. Its
    defaults, and what a reader gets, are in [note 117](117-your-own-setup.md).
  - `queues`: per queue, `true` (the role serves it) or `false` (it does not).
  Each declaration under `"doors"` at a scope's top names a bus entry by `kind` and says what it `is` (`"tool"`,
  `"mcp"`, `"plugin"` or `"own"`). Optional `description` text tells the agent what the
  tool does. Optional `input` gives the JSON Schema for its argument object.
  MCP requires an object input schema. Configuration supplies `"type":"object"` at
  the root when omitted and refuses any other root type. The given hash and both
  drivers use this same schema. Nested schemas can leave the type open. Door equality
  compares the resulting schema text across reads. Grant matching compares only `kind` and `is`.
  [DoorSchema](../../src/Daoris.Runtime.Protocol/DoorSchema.cs) checks the declaration and
  the arguments locally. The platform exports JSON schemas but has no validator.
  The JsonSchema.Net source is MIT. Its binary package requires acceptance of the
  Open Source Maintenance Fee agreement, which Daoris cannot accept for its users.

  Daoris supports these draft 2020-12 keywords in schema objects.

  - `type` names one of `object`, `array`, `string`, `integer`, `number`, `boolean` or `null`.
  - `properties` maps names to schemas. `required` lists distinct names. `additionalProperties`
    takes a boolean and defaults to true. `items` gives one schema for every array element.
  - `enum` lists one or more JSON values. Equivalent alternatives are allowed. `description` holds text.
  - `minLength` and `maxLength` count Unicode code points and take nonnegative integers.
    `minimum` and `maximum` give inclusive numeric bounds. All number comparisons use
    the exact JSON digits and exponent. Thus `10e-1` is an integer and `15.0e-1` is fractional.

  An unknown keyword, including any reference, or an invalid value refuses the file
  with a sentence naming the door's `input` and the offending part of the schema.
  Each occurrence of a field in an argument object must satisfy its schema.
  The runtime defines the argument shapes of `ask`, `helper.start`, `hand_over` and `hand_back`
  and the settings reader refuses an `input` override on those names. `hand_over` is offered
  only to a role that declares it, and only while a `cast.next` cast is left ([note 41](41-runtime.md)).
  The runtime publishes an offered door as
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
  one field is its kind, so its name maps to it, where a door's fields make an object; a role serves it by name as a
  door's cell is set, so a narrower block can stop serving it; and its limit and its lease are configuration's, not a
  setting's. Rejected: a list of kinds, since work for a role is one kind (note 40) and a glob reads its versions; and
  a block's list of the queues it serves, which a narrower block could only replace whole.
- **Combining.** Machine, workspace, repository or room, each scope's file then its grants; within each, `defaults`
  then the role's block; later wins by key. Environment names follow the system's comparison in both the effective settings and their history. A variable's `false` in `env` removes it and a narrower entry restores it; a
  door's `false` stays in the profile, refused, for the compiler's deny, until a narrower cell says otherwise; a
  queue's `false` leaves it out of the profile, unserved, and a narrower `true` serves it again. Each resolved key
  keeps its origin (the file and the key's path in it, as `roles.<role>.doors.<door>`), so a loosening is never
  silent. Defaults give the full harness, allow declared doors, serve no queue and set no environment.
  Before any file every role holds the built-in doors `hand_back` and Work's `status`
  ([BuiltIn.json](../../src/Daoris.Configuration/BuiltIn.json)), each allowed and with no origin,
  as no other default has one. A block's cell refuses or asks for one, and a file's declaration replaces it.
  Work's `reassign` is there too and asks the person each time, until a cell says otherwise ([226](226-taking-up-unfinished-work.md)).
  The doors a starter role holds, `split` among them, are there in the same way but refused, until a cell gives one to a role.
  Their declarations are those of whoever serves them, and no checkout or outside file may declare one
  ([224](224-handing-work-on-from-settings.md)).
  `redirect` and `stop` take the cell and the origin of `split`, as the strictest rule on it has it, while no file speaks of them.
  An outside rule contributes an independent constraint after all settings and grants.
  Only ordinary settings can replace a wider door declaration. Its origin stays under
  `declared.doors.<door>`. Every declaration of a
  queue says one kind, and its origin is the narrowest's, `declared.queues.<queue>`, kept whether the role serves it or
  not, as a door's is; a cell of a door, or a queue served, that no file of the place declares is not in the profile, except the
  built-in doors, `reassign` and the starters', which are in it with no declaring file.
- **Reading to edit.** The gate judges `config.read@1` with `scope` named as for a write and an optional
  `workspace` for a repository or room. Omit the scope for the initial machine read. Supply `scopeKind`
  and `name` to open a new scope. A repository defaults to its registered workspace. Configuration
  answers `config.scope@1` with the [scope reading](../../src/Daoris.Configuration/SettingHistory.cs).
  `text` and `hash` come from the same disk read under the lease, both empty for an absent file.
  The hash covers all bytes, including any UTF-8 preamble. The editable text omits the preamble.
  `activeHash` identifies the selected file in force. Each entry in `settings` gives the effective
  value and the declarations behind it, with file, path and contribution. The profile resolver
  records which cells set or remove a value, which were overridden and which never applied.
  Repeated queue declarations contribute the same kind. Plugins contribute distinct tools.
  Each `outsideRules` list applies independently, including one from the checkout's `daoris.json`.
  An edit changes only the selected file's contribution.
  The reply includes General, current file and folder refusals, scope choices grouped by kind and
  the workspace names available to a room or repository. A grants file alone supplies a workspace.
  A read opens no consumer. An invalid scope or failed read returns `config.refused@1`.
  The reply carries the active revision. Supply `permissionRole` (empty for defaults) for a
  [permission reading](../../src/Daoris.Configuration/Permissions.cs) with the companion scope,
  declarations, independent constraints and decisions. An undeclared role inherits defaults.
  The optional `requestKind` tests one publication as written. Both this reading and explain use
  [Plans.Judge](../../src/Daoris.Configuration/Plans.cs) with the compiled profile and charter.
  It maps the gate's deciding ids back to doors and their winning origins, the harness or the numbered
  charter rules. It reports an ask refused by the restricted harness and levels without an allow.
- **Who changes them.** Root through either seat, or a role the settings give `config.write@1` (an `own` rule on it, or `full`'s
  allow of everything else where no door refuses it), sends it: the file by its scope's name (`scope`: `machine`,
  `workspaces/w`, or `machine.grants` for the grants beside it), the hash of the file's bytes it replaces (`replaces`,
  empty for a file that does not exist yet) and the proposed text as its body. The window marks
  every Settings write with `editor=settings` and requires the draft's original `revision`.
  A different revision in force refuses the write with
  `currentRevision` even if the selected file still has that hash. The gate judges the sender, and
  nothing else does. The hash is checked against the file on disk now, not the one in force, so an edit on disk before
  the write is not overwritten, one the watch has yet to report or one that does not parse; a save that lands between
  the check and the write is lost. A stale hash is refused `config.refused@1` with a sentence naming the file's hash
  now. For Settings, [the editor](../../src/Daoris.Configuration/SettingsEditor.cs) leaves
  `outsideRules` out of the draft. After the hash check Configuration restores that list from disk.
  It refuses attempts to insert it. A scope can switch a registered plugin on or off with a boolean.
  Rules from outside the scope still apply to the plugin's tools. A repository scope with `repositoryFolder` registers its
  destination. The person can set the folder. An authorised [assignment](65-origin.md) can also register
  a newly created local repository. Configuration refuses a registration unless
  the folder holds a readable `daoris.json` (a missing folder is not a repository) and no other name is registered at
  that folder (a task would have two destinations), whichever name leads there: [a mapped letter, its share or a
  link](160-repositories-on-a-share.md). Other writers supply the whole file.
  Invalid text, unreadable outside files and conflicting extensions give the reader's reason before writing. Otherwise the
  file is written whole through the lease and configuration reloads, its cause the write and its sender, answering
  `config.written@1` with the revision then in force. `inForce` requires a successful reload with the
  written bytes active for that file. Session switches are reported separately.
  A write whose reload cannot read is on disk only until a reload
  reads (A change while running). A grants file a write names is read in the grants'
  shape, and such a write is how the window undoes an "always": a scope's own file is read before its grants, so no
  cell there takes a matching grant back. An "always" merges into the grants file on disk, retaining
  the approved declarations for other roles and doors even when they no longer match. If the file cannot
  be read or parsed, the approval applies once and the answer explains why. A person may also edit any file by hand.
  The watch sees it, and a file that does not parse keeps the last good
  one in force and is told `config.rejected@1`.
- **What applies, and why.** `config.explain@1` names a role and a place as a prepare does (`role`, `workspace`, and
  `repository` or `room`; one naming no role, or both a repository and a room, is refused as a prepare is), and the
  gate judges it as it judges a write. It takes the same optional whole cast and `except` list as prepare.
  This lets the runtime check a move or resolve a helper or summary cast without opening a consumer.
  The reply `config.explained@1` gives the settings in force for that role and
  place, including the provider's own classes. Its `effective` decisions judge each offered
  action through the gate with the role's harness and all applicable outside rules.
  If prepare would refuse the account choice, explain keeps
  the cast and gives the reason in `refusal`. Explain opens no consumer. It judges each concrete offered
  publication under the compiled profile and charter with the same parent as a prepared session.
  `asking` excludes denials and [asks refused without a card](#asks-and-always). Configuration answers
  with a `LaunchCheck` in `launch` for the runtime's [registered driver card](41-runtime.md#the-driver-interface),
  reporting harness support, model availability and missing launch variables.
  A missing driver leaves `launch` absent. The reply includes each key's origin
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
  Configuration resolves discovery and launch from the same profile. For each account it overlays
  the account variables after applying defaults, roles and removals at every scope of the place.
  Runtime checks the model and any account requirements the driver declares. Among enabled accounts for the provider
  outside `except`, Configuration skips any that need sign-in, a completed discovery after
  an interruption, a home or the requested model. It takes the one with the fewest live sessions, breaking ties
  in file order. The runtime sends [the counts](44-limits.md#which-account-runs) in the body
  of prepare and explain as a list of `provider`, `account` and `sessions`. An absent count
  is zero. A pin needs a provider and admits only its named account. With no eligible
  account prepare refuses before opening anything, giving the known reason or “no account ready”. With no declaration for this
  provider and no pin, the driver uses its own defaults. A prepare first copies the starter templates into the machine file
  ([note 56 G](56-sustained-use.md#g-starter-roles-piece-5)) only where a machine file is on disk with no `roles` in it,
  no settings at any scope declare a role and a cast is ready. The catalog's `ReadyWithoutAccount` includes an
  explicitly chosen [driver with no sign-in](73-ports.md). A person who deletes every role gets them again, and
  once any role is declared none is copied. The casts are chosen from the settings in force, so a machine file edited on disk ahead of its reload can be
  given roles cast to an account it no longer declares, and the prepare is then refused until the reload. An account variable overrides every spelling
  the system takes for the same name. Explain gives the winning spelling and its machine file origin.
  Configuration registers the rule set if no live session carries that profile yet. It opens the session's
  consumer as its own child, living at most one kernel run. Its attributes are `kind=agent`, `role`,
  `place` (the named scopes widest first, omitting the machine), `session`, `profile` (the profile hash), `revision`
  and `provider` and `account` where the resolved cast names them. Configuration joins the consumer to
  each queue the role serves (Queues, below). The `config.session.prepared@1` reply gives the consumer's
  id, harness mode, doors including their descriptions and input schemas, `askSeconds`,
  environment, cast, `pinned`, `onLimit`, `next` (the role's `cast.next`),
  compaction, `setup` and `readerSetup`, queues, any `instructions`, the two hashes and the revision.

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
- **Queues.** Each name declares a [taking group](40-bus.md#consumers-and-groups)
  `queue/<name>`. Names cannot collide with service group names. Coverage depends on the
  kind. [Services.Conflict](../../src/Daoris.Configuration/Services.cs) rejects a kind or glob
  matching any reserved broadcast or service request, including `gate.ask`. Every read and
  replacement requires the composition, including a grant preview. A refusal names the first
  matching kernel kind in declaration order, then the first service kind in ordinal order.
  It also rejects
  exact runtime wake, reset and park kinds because a role question can publish an exact kind.
  A glob such as `work.*` can cover those spellings safely. Direct notices bypass groups.
  Two role queues can still overlap. [Each group can take the request](40-bus.md#requests-answers-and-notices),
  but only the first ending wins.
  At startup and before resolving a reload, declare new queues with
  [start at commit](43-once.md#when-work-starts). Redeclaration keeps the cursor and updates the
  limit and lease. With no member, eligible work waits from the group's declaration until a
  member reads it. A request must still be open and within its take-by time. Work addressed to a
  consumer and broadcasts before the group began are outside that guarantee.
  A queue is one name across the settings: one the machine declares is shared by the sessions of every
  workspace whose role serves it, and the runtime is given no work filtered by place. A queue's kind is fixed under its
  name for as long as the record keeps the group, since the kernel refuses a group made again with other kinds (a new
  subscription is a new group). Configuration reports a refusal as `config.rejected@1` with the group and
  the kernel's sentence unless startup was cancelled during the declaration. A prepare whose role serves that
  queue is refused with that sentence. To read another kind a setting names a new queue.
  Its takes hold configuration's lease, which the session's
  runtime renews, and it lets as many be taken at once as the kernel lets a group hold: each member takes only when it
  reads, and how many sessions read at once is bounded where sessions are admitted. Rejected: a limit of one, under
  which one session of the role would work at a time. Who may put work into a queue is the gate's to judge, by the
  sender's rules on the queue's kind; configuration judges nothing.
- **Helpers.** A helper is its session (`32-helpers.md`). It acts with its session's permissions,
  nothing narrowed for it. A session opens each helper with `kind=helper` and the helper's
  own `session` id and the inherited `place`. A move keeps that place so a helper can
  [read the same repository](49-layer-5.md#reading-the-record) under the parent's rules. The session's consumer carries `kind=agent`.
  Configuration registers at its start one standing allow of every kind at any level whose consumer carries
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
  (note 41). Two can reclaim their own previous keyed requests: the window when it
  [retries a press](46-thin-window.md#presses), the runtime when it waits on for the receipts of
  [words to several](152-several-in-one-chat.md).
  A standing allow when `consumer.session = msg.previous.session` leaves
  the profile's asks and denials in force.
  Configuration reserves `kernel.consumer.attrs` for its own consumer because it replaces
  all attributes, including the session. The charter binds request keys to `place`,
  so replacing attributes must keep the stamped scopes. The gate judges each parent
  level as usual. For example, if session `17` took work from `queue/reviews`, its next
  consumer can resume it. Session `18` on that same queue cannot.
- **Two hashes.** The profile hash covers door names, kinds, types and cells, the harness
  and the answer time. The given hash covers tool descriptions and input schemas, the
  selected cast, its account fingerprint and pin status, the merged environment, the two limit lists, the compaction
  overrides, the setup the role brings, the queues it serves and the standing instructions. `Given` computes this hash from its current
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
- **The host composes the charter** once in [Wiring.Compose](../../src/Daoris.Host/Wiring.cs).
  Each module declares its name, exclusive publications, served requests and exclusive direct notices.
  The same composition supplies the kernel, the settings reader's queue reservations and the
  gate rules for explain. A service's firm wildcard allow requires both membership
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
  attribute replacement for configuration among the services. Each open makes them afresh.
  `Services.Attach` pairs the charter with `Microkernel.Members` and attaches every handle by name.
  The host uses those names for startup and for reporting a reader that stops early. Every ask is one `gate.ask`, which
  configuration's group `config.asks` reads. The charter names no actor (Actors, above).
  The kernel's retry span is a default the surface gives at the open.
- **Start.** Host opens the kernel with the charter (`kernel.opened` first). It wires
  `hal`, `config`, `runtime`, [`window`](46-thin-window.md#opening-and-quitting),
  [`admission`](50-admission.md), [`copies`](49-layer-5.md#copies),
  [`work`](49-layer-5.md#work), [`delivery`](49-layer-5.md#delivery),
  [`records`](49-layer-5.md#reading-the-record), [`plugins`](49-layer-5.md#plugins-and-map) and [`map`](49-layer-5.md#map) in that order.
  Each member declares and joins its own groups (Hal's
  `hal.folders`, `hal.leases`, `hal.programs` and `hal.ends`, in `HalService.OpenAsync`; configuration's `config`, a taking group on the kinds it serves,
  and `config.asks`, a taking group on `gate.ask`, its limit as Asks and "always" says). Configuration
  (`ConfigurationService.OpenAsync`) registers the standing rules for helpers and continuing sessions, takes its write lease on `settings`
  under Daoris's home through the Hal service,
  making the folder on a first run, opens its watch there (`watch.open@1`, `most` one) before it reads, so no edit
  after the read goes unseen, reads every settings file there (an empty folder is the defaults; a file that does not
  parse is told `config.rejected@1` with its sentence), declares
  the queues they declare (Sessions, Queues), tells `config.loaded@1` and serves.
  Without an earlier good file a rejected file normally counts as absent. A failed installation
  or outside rule read blocks preparation at that scope instead, preserving the refusal reason.

## A change while running
A write (Who changes them), a grant (Asks and "always"), a starter copy or the watch reloads. Configuration's one loop
(`ConfigurationService.RunAsync`) waits for whichever comes first, its handle's next read, its watch's next change
or the window's answer to an ask. A single writer orders scope reads, edits, grants and watch reloads.
The `config` group accepts concurrent takes so prepares and explains can read the published
snapshot while a write or a watch reload waits on Hal. Publishing the new snapshot
and switching live sessions serialize with prepares. Each watch change reads the folder again
whole (`Folder`). With `most` one, a second change waiting becomes one rescan. Each reload
rereads bound checkouts and outside files even if their settings file is unchanged. Only the
settings folder is watched. Check machine settings first, then workspaces, then repositories and rooms,
putting unchanged declarations first at each level and breaking ties by name. Reuse the
parsed text of an unchanged self-contained file but check
it against its peers again. A repository extension that conflicts with a workspace denial belongs
to the repository. On an unreadable or conflicting extension, including a queue clash in its
settings, keep that scope's last good snapshot where it fits. Without one, refuse preparation
there with the reason. A read of the settings folder the platform refuses (on Windows an editor often
holds the file while it saves) changes nothing and is told `config.rejected@1`, its subject the folder, with its
sentence; the save's end is a change of its own, which reads again, so nothing retries. A write's, a grant's or a starter
copy's reload so refused keeps its cause, and the next reload that brings a change into force (the watch's report of the write's own
change, once the file is let go) is told with it, so the record still says who. A watch that ends (its folder
gone, or the system losing it; Hal records why, `watch.ended@1`) is told `config.rejected@1`, its subject the folder,
and configuration serves on without a watch: an edit on disk no longer reloads until it starts again, though a write's,
a grant's or a starter copy's reload still reads the folder whole.

Then the queues new since the last read are declared (Sessions, Queues), and each live session not resolved from the
revision now in force is resolved again, at its role and place. Configuration registers a new
rule set where needed, then sets `profile`, `revision` and `delegates` together with `kernel.consumer.attrs`.
Even a command edit that leaves the rules unchanged switches the revision. The next message
is judged under the new settings. `delegates` is not in the profile's hash, so an edit to it alone still switches:
the consumer's list is replaced by the one now in force, and dropped where the role names no one, so the session's
next `split` is held to the narrower list, and a revoked target is refused. Its next attempt, reusing the consumer,
opens with the list then in force too. The instructions a root took at its first preparation, and the delegates'
descriptions listed in them, stay as they were; whom it may hand work to is the consumer's list alone. Its
`reviseOnce` stays the value its running session opened with (Runtime's record), as `reviseOnce` above says. Configuration retires the set no one carries any more and
keeps the updated given for a resend.
A running harness keeps the settings it launched with. A reload keeps the
[attempt's whole cast and home](44-limits.md#which-account-runs) while applying ordinary environment and permission changes.
A root takes its instructions at its first successful preparation. Later attempts and
helpers use the [recorded instructions](41-runtime.md#following-one-session) even after an edit.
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
`config.rejected@1` with the session, reason and effective profile. A failed switch carries
`switch=failed` so the window can keep all affected sessions visible while it awaits the listing.
Later prepares resolve from the files in force. The next reload retries a failed switch because
the session still carries the old revision.
A switch refused because the session's consumer ended (a session may end itself) is told as any other; the
session is forgotten at its release, which finds the consumer ended. Rejected: undoing the sessions already switched
when a later one fails, which adds steps that can fail and leaves the new settings in force for no one; and stopping
at the first failure, which leaves every later session on its old set for one session's refusal.

## Asks and "always"
Every ask is one `gate.ask`, which configuration's group `config.asks` reads. A restricted session's is refused at once
with a sentence, the session found by a level the ask names (a rule asked there, or none allowing there), so a helper's
is found by its session's level. Otherwise configuration sends `config.ask@1` with `re` pointing to the ask.
The [active seat](46-thin-window.md#permission-answers) takes it through `window.asks`.
Its body records the held input and sequence, kind, subject, session, role when known, names and declarations
of the doors reached, flags for `once`, `refuse` and delivery of refusal reasons, and the
names of the scopes for `always`. The page supplies the labels. Each scope is offered only where the session's cell resolves to `allow` with the grant written there, since a cell set after it, in a
narrower file, overrides it. An ask that names no session configuration prepared is offered no scope. The window
acknowledges its take with `config.answer@1` and stamps `author=person` at that entry, with the
[seat](53-press-seat.md) the answer came through ([D40](../decisions/D40.md)).
Its `answer` is `once`, `refuse` or `always`. Only `always` carries
`scope`, one of those offered. The optional text is the person's sentence. The window uses the same
offered answer and scope pairs to draw buttons and judge a press. An absent choice leaves the take open.
- **From a rule to its door.** The compiler puts the doors' rules first, in the profile's order of its doors, and
  `Sessions` keeps the id the kernel gave each registered set's first rule, so an asked rule's place in its session's
  set names its door.
- **The answers.** Once discharges the ask and stores nothing. No refuses it, with the person's sentence. Always writes
  each door's declaration shown to the person for the role into the grants file of the scope chosen (`<name>.grants.json`, whole, through
  the lease), reloads with the grant and ask as cause, then answers the
  [kernel ask](40-bus.md#where-the-gate-sits) with `once`. The gate rejudges the held act under the new set.
  The scopes are offered again from the settings in force when always is carried out, with the doors
  the ask reached when it was asked: an edit while the person thought may have set a narrower cell, which would override
  the grant. In that case configuration writes nothing and reports the reduction to once.
  It compares each named declaration's kind and type with the original. A changed declaration
  gets no grant. The reply marks `changed` and the kernel judges the act again under the new rules,
  asking again for a new asking rule. At every resolution, including another workspace's, a grant sets
  `allow` only if the final declaration matches both fields. Otherwise the ordinary cells still apply.
  If the door asks again, the card includes the earlier declaration, even for equivalent globs
  such as `act.*` and `act.**`. That explanation leaves the profile hash unchanged.
  After writing the file, configuration prepares `config.grant@1` with `inForce` false.
  Only a successful reload that confirms the session allows the approved declarations
  sets it true. If reload throws, the grant and the gate answer report the failure.
  Configuration commits the grant evidence and the gate acknowledgement in
  [one kernel unit](../../src/Core/Daoris.Kernel/Unit.cs). A record failure loses both, with no retry.
  If the ask ended during reload or the kernel refuses the unit, configuration sends the grant evidence
  alone once, then acknowledges the take as usual. The evidence names the window card in `re`, the scope
  in `grant` and the result of that check in `inForce`. A later reload leaves the receipt intact.
  If Daoris crashes between the grants-file write and the unit, the next start loads the grant from disk.
  The [kernel](../../src/Core/Daoris.Kernel/Takes.cs) interrupts the started gate take and refuses the held act.
  No new card appears for that ask. The [window receipt](46-thin-window.md#permission-answers)
  uses the recorded answer and gate ending.
  What always stores is the grant in the settings, the one place a permission
  lives. Rejected: the kernel's own `always`, a rule for that exact act which would allow it for the run whatever the
  settings say after.
- **The loop stays free.** The window's answer is waited for beside the loop, so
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
the revision (the SHA-256 of `files` as told) and the full `repositories` list with name, folder, line
and workspace. A valid registration remains visible when an unreadable checkout blocks its scope.
At load, on a grants file change and when failed switches change, `grants` lists every stored
approval by scope, role, door and approved kind and type. A shadowed or ignored approval remains listed.
Each change also reports `switchFailures` from the live attempts. Each failure names the session,
the reason and the exact grants that supplied allows in its installed profile. A successful switch
uses the current listing, so only an older profile can still carry a removed grant. A retry at the
same revision, a consumer's release or a new attempt can clear the failure without a file edit.
Views follows each approval on a card from `config.grant@1` until it leaves both the stored list
and the rules in force for every session. History records the change that first confirms both.
A removal between runs first appears at the next load. A later approval leaves the earlier revocation intact.
Each outside hash is keyed by
`outside/<scope>/<absolute path>` so two repositories can hold different snapshots of the
same file. The listing also includes scope files held in refusal at start. A rejected change keeps the last good
snapshot where it still fits. Clearing a file or folder refusal also produces `config.changed@1`,
even if the edit restored the exact earlier bytes and `changed` is empty.
`config.changed@1` identifies the cause in `cause.is`. An edit on disk gives `edit`. A `write`
names the sender's consumer id in `by`. A `grant` names the `gate.ask` sequence in `ask`.
A release or new attempt that clears a failed switch gives `session`. A starter copy gives `starter`, naming the
templates copied, the templates left `unfilled` with a `reason` when no account is ready (said once each time the
service starts, `changed` empty), the `file` and the `session` that needed the role. The `changed` map carries
the text of each changed settings file, the hash of each changed outside file and null for each
removed file. The consumer's attributes name its profile at open and at each switch. The prepare reply names the
profile and the revision too, so the record says which settings a session ran under and when they changed; a rejection,
an ask, its answer and its grant are linked by what each follows from: `config.ask@1` follows from its `gate.ask`, the
window's answer from `config.ask@1`, and a grant's cause names the `gate.ask`.

## Projects

`Daoris.Configuration` uses the kernel and the Hal and runtime protocols. The shared
[RuntimeProtocol](../../src/Daoris.Runtime.Protocol/RuntimeProtocol.cs) names the runtime
subscriptions, publications and notices used by the charter. Runtime references configuration for
its service kinds and `Given`. Configuration tests use the Hal service on platform stand-ins.
The nine slices completed on 2026-12-13. [Its shape](#its-shape) describes the current implementation.

## Left out, and to whom
How many sessions run (admission), applying what
is given to a harness (the runtime, drivers), secrets and tokens (drivers, plugins),
the [settings editor](51-surface.md#scoped-settings-slice-2), [permission history](51-surface.md#permissions-and-history-slice-4)
and the assistant's conversation (the surface).
