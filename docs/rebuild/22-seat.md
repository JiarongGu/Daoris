# One seat: a role at a place, and who may fill it (kernel route, slice 2)

> **History (2026-12-19).** The old seat record and its rename map over deleted records, whose code is not in the solution. Current truth: [note 39](39-configuration.md).

A seat is `Seat(Role, Place, Agent, Account, Model, Effort, Mode)`: a role at a place and who fills it. Casting grew eight records for it: `Holder`
(Work), `CastRow` (the file's row), `Casted` (the filler alone), `Seated` (a place and a filler), `CastSeat` (own and wider rows), `CastOffer`,
`MachineCasting` (the machine's assistant form) and `DeskSeat` (the assistant's turn). They carry the same four to seven fields; each only
converted to the next. This slice leaves one record and one port, and the word *room* becomes *group*.

## What it is

- **Kernel**: `Seat` replaces `Holder`, `CastRow`, `Casted`, `Seated`, `CastSeat` and `DeskSeat`. `ISeats` replaces `ICasting` and `ICastSetup`:
  `PlaceOf(repo)`, `Read()` (the seats as one `SeatTable`: the rows, whether they are a fresh home's and whether they can be read; its `Own`,
  `Wider` and `Of` answer from that one reading, so a plan reads once), `Of(role, repo)` (`Read().Of`) and `Write(repo, put, removed)`. Every member has the
  default of nobody seated, so a test's stand-in and `NobodySeats` give only what they use.
- **Work**: `casting.json` keeps the shape it has (`roles`, each row `role`, `place`, `agent`, `account`, optional `model`, `effort`, `mode`; the
  two numbers); its rows now read straight into `Seat`. `Casting.Seat`, `Work.Seat` and `Work.Cast` go (`Work.Seated` answers whether a role has a holder; the supervisor walk is `SeatWalk.Walk` over the one `SeatTable`): `Seats` answers
  `ISeats` from the table. The machine form takes its roles and offers as one option, `Machine` (a tuple), not
  `MachineCasting` and `CastOffer`.
- **Agents**: the assistant's `Cast` option returns a `Seat`; the turn converts its account (`any` is none) once, where it starts the agent.
- **Delivery, Host, Lines**: the wiring says `ISeats`; Setup plans `Seat`s and writes them with the roles it removes.
- **Group**: a workspace, the level between the machine and a repository, is a *group* in code (the `group` scope, the word
  `work.rule.scope.group`), in Settings' rules (*in the group …* / *在分组 …*) and in the documents; the card's answers have no group verb.

## What stays

The narrowest covering row wins; a same-agent recast keeps the model, effort and mode, another agent keeps the mode alone; the machine form
casts the assistant; the set-up casts; the builder is taken from its row. No reader for an older file or fact: the verbs and keys that said
*room* are not read (compatible-builds); the verb that said *room* is stored, as the words of an answer, and never read.

## Tests

A rename keeps today's tests as they are, with the new names; the words that said *room* are asserted as *group* (red until the code). No new
behaviour is added, so no new test is.

## Measure

The change is net negative in production lines. Ceilings go to the measured sizes; a unit that grew by a line is raised to its measure alone.

## Found on the way

`Daoris.Views` had a `Seat` (the window's pair of the view service and its root); it is now `OwnerSurface` (D19). A seat is the casting seat (Kernel `Seat`) and the headless host's console seat (`--seat console`); the window's is `OwnerSurface`.
