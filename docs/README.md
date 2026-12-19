# Documentation router

Find a document here. The product is being rebuilt layer by layer (D4, D21): the current truth is the rebuild's plan and its
design notes; everything written for the product before the rebuild is history, kept for the reasons it records. Paths are
relative to this file.

## Start here

| Document | Purpose
|---|---|
|`../AGENTS.md`|The brief every session started in the checkout reads: the doctrine's help and this repository's own way of working
|`purpose.md`|What Daoris is for: the purpose and the eleven goals the person confirmed (D38)
|`../ROADMAP.md`|The rebuild: the one order of the work (the layers), how a layer is built, risks
|`../TASKS.md`|Open work: the units' board and the open rows
|`../README.md`|Landing page
|`areas/doctrine.md`|The doctrine command: `daoris apply` and `daoris check`
|`areas/glossary.md`|One word, one thing: the code's decided names, the kept words and why (D19)
|`../examples/README.md`|Two example repositories adopted by the same command in a test

## The rebuild's design notes (`rebuild/`)

One note per slice, numbered as written (by unit and wave before D21); a unit's note is its contract until its area
document is written in `areas/`. The order of the work is `../ROADMAP.md`'s alone; a route inside a note is history.
A `-harvest` sheet lists the facts read out of the old product for that unit, with where each came from; a `-pass` note is a
review of a design before it was built.

| Note | Subject
|---|---|
|`rebuild/00-loop-kit.md`|How a slice is built, checked and landed
|`rebuild/02-agents.md`|Drivers (was Agents): the ACP transport, accounts, inquiry, the toolchain
|`rebuild/03-copies.md`|Historical slots and merge proof. [Note 49](rebuild/49-layer-5.md#copies) covers the current Copies service
|`rebuild/04-delivery.md`|Historical delivery loop. [Note 49](rebuild/49-layer-5.md#delivery) covers the current Delivery service
|`rebuild/05-lines.md`|Sessions (was Lines): facts, decisions, moves, permissions
|`rebuild/06-work.md`|Historical asks, quests and casting. [Note 49](rebuild/49-layer-5.md#work) covers the current Work service
|`rebuild/07-boundaries.md`|Boundaries between the units and the kernel's ports
|`rebuild/08-host.md`|The Host: one process over a home, its bus and its presses
|`rebuild/09-rows.md`|Rows: what the window shows, judged by the units
|`rebuild/10-real.md`|Real agents: the recorded shapes and the real set
|`rebuild/11-actors.md`|Actors: who acted is known by the channel the core opened to it (D5)
|`rebuild/m1-pass.md`|The review at milestone M1
|`rebuild/49-layer-5.md`|Programs, plugins and the work flow from the board to a proven landing (D34, D35)
|`rebuild/51-surface.md`|Layer 6, seeing and stepping into the agents' work from a session. The full window, console, component specification and slices (D37)
|`rebuild/52-real-run.md`|The real runs through the console: two changes from words to a landing, their step-ins and the defects they found

## The library

Read by identifier, for a reason, never to orient.

| Document | Job
|---|---|
|`decisions/README.md`|Every decision's state (live, superseded, history) and which current document cites it; generated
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
