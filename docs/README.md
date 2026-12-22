# Documentation router

Find a document here. The original rebuild established the layers (D4, D21). The current work starts from
the purpose and takes one complete responsibility at a time (D42). Paths are relative to this file.

## Start here

| Document | Purpose
|---|---|
|`../AGENTS.md`|The brief every session started in the checkout reads: the doctrine's help and this repository's own way of working
|`purpose.md`|What Daoris is for: the purpose and the eleven goals the person confirmed (D38)
|`../ROADMAP.md`|The responsibilities in order, the run that proves each, measures and earlier evidence
|`../TASKS.md`|Open work: the units' board and the open rows
|`../README.md`|Landing page
|`repository-settings.json`|This repository's `builder` and `reader` roles in Daoris's settings (D39): their casts and standing text. To register the repository, save a repository scope named for it from Settings (or the console's settings press) with its `repositoryFolder` and, optionally, `mainLine` and `workspace`; it is written to `settings/repositories/<name>.json` in Daoris's home and in force at once. Put a pinned account, `roles.<role>.cast.account`, in that scope too, never in the tracked file (note 39)
|`areas/doctrine.md`|The doctrine command: `daoris apply` and `daoris check`
|`areas/glossary.md`|One word, one thing: the code's decided names, the kept words and why (D19)
|`../examples/README.md`|Two example repositories adopted by the same command in a test

## The rebuild's design notes (`rebuild/`)

One note per slice, numbered as written (by unit and wave before D21). A current note is the contract of its slice until its area document is written in `areas/`; the table
below lists every current note, by subject. The order of the work is `../ROADMAP.md`'s alone; a route (slice order) inside any note, a current one included, is history. A note marked history
(next section) describes code that is not in the solution: read it for its reasons, never as a contract.

| Note | Subject
|---|---|
|`rebuild/36-microkernel.md`|**Start here for the kernel**: the microkernel, its mechanism, the record's versions and the layers that supply policy (D20)
|`rebuild/00-loop-kit.md`|How a slice is built, checked and landed
|`rebuild/12-doctrine.md`|The doctrine command's slice: its purpose, proofs and cut-over (D6); its contract is `areas/doctrine.md`
|`rebuild/33-map.md`|Map: which repository depends on which, with evidence
|`rebuild/37-platform.md`|Hal, the platform layer (D22)
|`rebuild/38-hal-service.md`|The Hal service on the bus (D24)
|`rebuild/39-configuration.md`|Configuration: settings become attributes, rules and groups (D25)
|`rebuild/40-bus.md`|The bus, read not delivered (D26)
|`rebuild/41-runtime.md`|The agent runtime and the driver interface (D27)
|`rebuild/42-claude-driver.md`|The Claude Code driver (D28)
|`rebuild/43-once.md`|Once per consumer group (D29)
|`rebuild/44-limits.md`|Continuing work at a provider limit (D30)
|`rebuild/45-codex-driver.md`|The Codex driver over app-server (D17, D28)
|`rebuild/46-thin-window.md`|The thin window: its messages, the Host, its lock, opening the record and the lifetime (D32)
|`rebuild/47-run-settlement.md`|Run settlement (D33)
|`rebuild/48-first-use.md`|First use with a signed-in Codex account
|`rebuild/49-layer-5.md`|Programs, plugins and the work flow from the board to a proven landing: Copies, Delivery, Work, Map (D34, D35)
|`rebuild/50-admission.md`|Measured admission (D16, D36)
|`rebuild/51-surface.md`|Layer 6, seeing and stepping into the agents' work from a session: the full window, console, component specification and slices (D37)
|`rebuild/52-real-run.md`|The real runs through the console: two changes from words to a landing, their step-ins and the defects they found
|`rebuild/53-press-seat.md`|The seat a press came through, recorded beside its author (D40)
|`rebuild/54-layers.md`|The layers, inside out (D21): what each took in and its state, the actors, and how the rebuild began
|`rebuild/55-own-work.md`|This repository's own work through the console (S3), three runs, the third landed, and S4's build so far, three runs: their step-ins and the next build list placed against the steps
|`rebuild/56-sustained-use.md`|The earlier S4 attempt, including the bounds, staffing and landing cases
|`rebuild/57-renewal.md`|One request across agents, with an amendment, independent judgement and recovery outside a repository (D42)
|`rebuild/58-team.md`|How a lead asks other projects for help and brings the answers back (D43)
|`rebuild/59-handover.md`|How agents pass unfinished work across makers and keep answers with the request (D44)
|`rebuild/60-continuity.md`|Who continues interrupted work, how accounts share demand and how quiet work becomes visible (D45)
|`rebuild/61-learning.md`|How one assignment teaches another, who receives each version and how to correct it (D46)
|`rebuild/62-correction.md`|How an authorised colleague corrects a shared instruction or directs delegated work (D47)
|`rebuild/63-across.md`|How a team carries one request across projects with different delivery requirements (D48)
|`rebuild/64-initiative.md`|How the team starts from a request and chooses whom to involve (D49)
|`rebuild/65-origin.md`|How an authorised team creates a local project and finds it again (D50)
|`rebuild/66-materials.md`|How a team carries the original text through an assignment, replacement and independent reading (D51)
|`rebuild/67-recall.md`|How a new team finds and checks earlier work in its project (D52)
|`rebuild/68-unfinished.md`|How a question survives a restart and one answer gets the card finished (D53)
|`rebuild/69-whole.md`|Where shared work, agent instructions and the name a person sees belong (D54)
|`rebuild/70-scale.md`|What rooms and checkouts share, and which repeated work the desktop and tests can drop (D55)
|`rebuild/73-ports.md`|How a third provider can take a reading and how the system supplies paths and variable names (D58)
|`rebuild/72-drivers.md`|Where a provider and platform enter the program and how starter roles choose providers (D57)
|`rebuild/71-relay.md`|How a question returns to the desk and the independent reader checks the answer (D56)

## The rebuild's old notes (history)

Each note below carries, under its title, a line marked **History**: it describes code that is not in the solution, and says where the
current truth is. A `-harvest` sheet lists the facts read out of the old product for that unit, with where each came from
(a fact found only there stays there); a `-pass` note is a review of a design before it was built.

| Note | Described
|---|---|
|`rebuild/02-agents.md`, `rebuild/02-agents-harvest.md`|Agents (drivers), the ACP transport and the makers' fact sheet
|`rebuild/03-copies.md`, `rebuild/03-copies-harvest.md`|Copies
|`rebuild/04-delivery.md`, `rebuild/04-delivery-pass.md`|Delivery, its design pass
|`rebuild/04-delivery-harvest.md`|Delivery harvest
|`rebuild/05-lines.md`, `rebuild/05-lines-harvest.md`|Lines (Sessions)
|`rebuild/06-work.md`, `rebuild/06-work-harvest.md`|Work and authority
|`rebuild/07-boundaries.md`|Two boundaries between units and the kernel
|`rebuild/08-host.md`, `rebuild/08-host-harvest.md`|The old Host
|`rebuild/09-rows.md`, `rebuild/09-window-pass.md`|The row contract and the window design pass
|`rebuild/10-real.md`|Real agents, M1.5
|`rebuild/11-actors.md`|Actors (D5)
|`rebuild/13-window.md`, `rebuild/13-window-harvest.md`|The previous window
|`rebuild/14-window-design.md`|The previous window's design
|`rebuild/15-bus.md`|The old bus, plugins and agents' talk
|`rebuild/16-setup.md`|The set-up editor
|`rebuild/17-assistant.md`|The assistant
|`rebuild/18-policy.md`|Access as one policy
|`rebuild/19-rail.md`|The right panel
|`rebuild/20-review.md`|Separation of work and review (D12)
|`rebuild/21-gate.md`|The gate's words and ledger
|`rebuild/22-seat.md`|One seat
|`rebuild/23-part.md`|A request carried to another repository
|`rebuild/24-asks.md`|One way for a line to ask
|`rebuild/25-grants.md`|Grants (D13)
|`rebuild/26-checks.md`|A check as a request
|`rebuild/27-session.md`|The session as the task
|`rebuild/28-words.md`|Words become sessions
|`rebuild/29-lifetimes.md`|Permission lifetimes (D15)
|`rebuild/30-scheduler.md`|The scheduler
|`rebuild/31-parking.md`|Parking a waiting session
|`rebuild/32-helpers.md`|Helpers
|`rebuild/34-acts.md`|Acts as data
|`rebuild/35-core-and-hal.md`|The core and Hal route of 12-08
|`rebuild/m1-pass.md`|The review at milestone M1

## The library

Read by identifier, for a reason, never to orient.

| Document | Job
|---|---|
|`decisions/README.md`|Every decision's state (live, superseded, wanted, history) and which current document cites it; generated
|`DECISIONS.md`|How decisions are written and cited
|`task-archive.md`|Finished rows, one line each
|`FIX-LOG.md`|Defects: cause and repair
|`../CHANGELOG.md`|Release-facing changes
|`model-roles.md`|Which model takes which role
|`entries/orca-index.md`|Orca, indexed by job: where another desktop for coding agents solved a mechanism, and where it stands here

## Before the rebuild (history)

The product before D4, its code and its documents (the dated designs, studies and evidence, the archive, the window review's
images, the adoption draft, the decisions no current document relies on, and the task archive, fix log and changelog as they
stood before the rebuild), is in the reference area outside the repository (`local/reference/`, with its index), at the
paths it had here. Anything old found later goes there too, so nothing new carries it. A decision, an archive line or a fix-log entry that names a `docs/…` path that is gone finds it there. Read
them for the reasoning behind a choice only; where they disagree with a rebuild note, the note holds.
