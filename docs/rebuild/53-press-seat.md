# 53. The seat a press came through

Each press is recorded with the seat it came through, `desktop` or `console` ([D40](../decisions/D40.md)). From this
step an agent presses at the console too, so the record must tell its presses and words from the person's. Both seats
judge a press once as root ([D8](../decisions/D8.md)), so the seat names a channel, never an actor. The count of
step-ins by seat starts at record version 30 and cannot be repaired backwards. Version 30 changes the record's shape:
before it starts on a home holding real work, write the step-in count and the board out as text
([D2](../decisions/D2.md)'s note).

## What is recorded

- **The press.** The entry names the seat: the desktop starts its feed as `desktop`, and only `serve --seat console`
  starts it as `console` ([ViewsModule](../../src/Daoris.Desktop/ViewsModule.cs),
  [ConsoleSeat](../../src/Daoris.Host/ConsoleSeat.cs)). The [Host](../../src/Daoris.Host/HostWindow.cs) sets the
  `seat` attribute on every message a press sends (an act, a navigation edit, a history bookmark), after the payload's
  fields. A payload field named `seat` never reaches the attribute: a send keeps only its text, and a Work act's door
  refuses a field it does not declare. A retry of a committed key from the other seat compares the
  envelope with the first send's seat and rejoins it, and the record keeps the seat the first send came through.
- **What it writes as an author.** [`Services.Seat`](../../src/Daoris.Configuration/Services.cs) reads the seat of a
  root window-service request alone; any other sender's attribute, or a value naming no seat, gives none. Beside the
  `person` stamp, an answer's `config.answer@1` carries the seat, a Work fact carries it beside `author` (a claim's
  staffing fact too, from record version 33, so the count of step-ins by seat and by cause is a reading of Records,
  [note 56](56-sustained-use.md#l-the-count-as-a-reading-piece-10)), and a note, a
  redirection, a Map correction and a say's message entry keep it in their body.
- **What Views shows.** The label follows the seat an entry recorded, not the seat now viewing it: root's words from the
  desktop read as "You", and from the console as "Console" at either seat. "Console" is the smallest true thing, since
  anyone at the console may have pressed, and a seat says nothing of who.

Presses that write no message (the folder dialog, accounts, a terminal's input) and reads through Hal or Copies carry
no seat. A terminal `run` press does write one, the session's own Run act, and that act carries no seat, since only
a root window-service request may name one; the answer to its card carries the seat it came through. Counting step-ins
by seat counts the answer, not the run ([S3](../../ROADMAP.md#s3-daoris-carries-one-piece-of-its-own-work)).

## What was rejected

- *The seat as the author stamp* (`person` at the desktop, `console` at the console): Work lets only `person` steer,
  land or preview, and the runtime keeps a hold and frames an agent's input by that stamp, so the console would lose
  root's powers, against D8.
- *A consumer per seat* (the window member's attributes naming the seat): the charter would differ by seat, and both
  seats share one window member and the kernel, which is frozen.
- *A seat named by the press*: any line could claim the desktop.
