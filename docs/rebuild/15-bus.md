# The bus, plugins and agents' talk (D387)

Purpose: one mechanism by which a fact wakes the work it makes due, an obligation always ends, a plugin extends the product
from outside the Host, and agents ask one another, every producer an actor the core minted (D380). Designed from the old
designs (D356, D64 and its siblings, FOUNDATION1, the event hook and channel designs, the fabric events, co-working, the
cross-agent brainstorm, the session lifecycle) by Fable and Sol; their answers and the old designs' table are kept in the
steward's scratch. Budget about 2,000 production lines across the Kernel, a new `Daoris.Plugins` unit and the wiring.

## The bus (Kernel)

- **Envelope.** A fact appended to a unit's `FactLog` carries `kind` (`name@version`), `subject`, `actor`, `causes` and
  `correlation` (the first cause's correlation, read from its pointer; a fact with no cause is its own). The unit's log stays the
  truth. A question's facts each cite the one before (or the bus fact that caused them), and the requests and timers opened for it
  cite the fact that put it there, so a question is one correlation: its `asked` fact's.
- **Journal.** `bus/journal.jsonl`, one pointer per fact (`n, unit, stream, seq, kind, subject, actor, correlation`), ids and
  codes only, written after the fact by the host holding the lock and repaired at start from the logs. One order, one cursor.
- **Router.** A subscriber is a name, a set of kinds and a durable cursor; delivery in memory, serial per subject, parallel
  across subjects; the cursor is written after the handler returns. A handler re-reads its subject's facts; the pointer is a
  hint. A consuming fact keyed by its cause is the receipt, so a second delivery decides the same. A handler that throws, or runs
  past two minutes, parks its subject alone: logged with the subject and why, listed (`Bus.Parked`, drawn by the Host as one `stalled`
  row per subject), what follows on that subject held, and delivered again in order by a bus timer a minute later, then every five.
- **Requests.** `request { answerer: actor | role, deadline, subject }`, answered by one of the five outcomes; at its deadline
  the bus writes `TimedOut`, and Work's chain names who is next. Every wait names a request or a timer, and may also name a
  fact about its subject that ends it sooner (an asker waits on `question.answered` and the question's deadline).
- **Timers.** Due times are facts in one file (`bus/due.jsonl`, a request's deadline among them); one waiter sleeps to the
  earliest, a minute at most (a clock that jumped or a machine that slept is read again within one), and an item it cannot read
  or act on is logged and passed over; deadlines, retries (1, 2, 4, 8, 16 minutes) and account resets are timers. A unit wakes a subject
  through one timer (`Wake`): a pending one due sooner stands, a later one is cancelled for the new time, and a restart finds the one there is,
  so no subject gathers a chain of them.
- **Growth.** An append reads only its log's tail for the next sequence, and `due.jsonl` is folded once in memory and carried
  forward; compacting the journal and `due.jsonl` is later.
- **Outside effects.** Intended under a key before sending, closed by an observed receipt; uncertain is reconciled by asking.
- **Readers.** The window reads rows; local programs read `events --after <n> --once` on the anonymous pipe.

## Plugins (`Daoris.Plugins`, referencing the Kernel only)

A folder with `plugin.json`: `id`, `version`, `wire` (an integer), the command that starts it, and its sections (`agents`,
`servers`, `tools`, `routes`, `subscribes`, `rows`), all read before anything runs. A plugin that speaks runs beside the Host
on JSON lines over stdio (the line peer of the ACP door, moved to the Kernel): `deliver` to it, `answer` and `emit` from it.
Each start mints a `Plugin` actor; its kinds are prefixed with its id. Installed from a folder at the seat (`plugin add`), off
until switched on, its source recorded, its declared surface granted by digest; its data folder survives updates. The two
pull-request plugins become routes; the event relay ends; the in-app browser waits for a desktop browser window.

## Agents' talk (Work, Lines, Agents)

`ask { role, words }` is a request to a role; `say { words }` is a word. Roles that answer: `helper` (read-only, once),
`reader` (reviews), `panel` (a brainstorm: holders of different makers answer the same words on their own as a list of idea,
reason, effort, risk and reversible; a synthesiser dedupes, ranks and marks the hard to reverse unverified; one round). A builder
may also publish a linked quest for another repository (`quest { repository, title, brief }`, judged as `quest.publish`).
Holders get no tools. An answer counts from another family, and another maker where casting says so. A thread is the read of an
ask's correlation, drawn as story rows.

## Slices

1. **The bus's core and the first path off polling.** Envelope, journal, router, timers and requests in the Kernel; a builder's
   ask to a role's holder travels as a request, Work's 250 ms polling of holders and answers deleted on that path. Proofs: a
   kill between a fact and its journal line is repaired; delivery is serial per subject and parallel across, and a fact whose
   handler had not returned comes again after a restart; a kill before a due time keeps it; an unanswered request ends
   `TimedOut` and moves up the chain (a holder's turn: the casting's `turnMinutes`, 30 unless it says, never past the question's
   deadline); a wait with neither a request nor a timer is refused; an answer given while nobody waits is never lost: asking again with the same
   asker, role, place and subject returns the same question, answered or not, until its asker writes `question.taken` (the
   receipt) once it has acted on the answer, so a look cancelled mid-wait or a restart reads the answer it missed (Delivery's,
   Intake's and Lines' asks take what they read; a supervision ask reads none, so the next one takes the last unread); a
   question's deadline and vacancy are timers, and a holder cast while a question is vacant takes it through a watch on
   `casting.json` (a touch, or an error of the watch, is one read on a bus timer two seconds later, read again a few times while
   the file cannot be read).
2. **Delivery and Lines off the look**, one obligation at a time; the Host's periodic look deleted with its last duty. Proofs: no look awaits a
   holder: Delivery's holder asks and its landing-conflict decision are work-unit questions the run waits on as facts, its act returning at
   once and the answer waking the run, so no stage bound cancels them and Lines never waits behind Delivery; the run's own fact names the
   question and is written before `question.taken`, so a kill between taking an answer and recording it loses nothing; a question is about
   one candidate (Delivery's) or one transient episode (Lines'), so a yes to one never passes the next, and the asker takes the one a new
   candidate, a turn that ended well or the end superseded, which withdraws it unanswered; a holder's question is asked whoever holds the
   role, its vacancy carrying it to the owner, never re-asked on a timer; the ask press returns at once, the intake's question keyed by the
   ask, its answer publishing the quests once (an answer heard again publishes nothing more) and its deadline falling back to one quest for
   the named repository, its receipt written by the actor that asked; the quests' lines start outside the bus's handler for the host's
   life, a start heard again is the line there is, and a quest the lines took whose line never began goes on at the next start; after five
   transient tries the build supervisor's answer is read (yes: another round; no or `TimedOut`: the owner), and a word said after them tries
   at once; Lines' retries, waits on an account's reset (a parked line opens at it, an account's change wakes the lines that wait on one, no
   recheck polls), tries after a failed open and a fault's look again (1, 4, 16 minutes, then every 16) are bus timers that a restart
   keeps, their due times read where the bus keeps them; a subject whose subscriber throws is one `stalled` row through the views. A run's
   other wakes (a submitted candidate, a broken answer's retry, a block looked at again) are its bus timers, one per run, which a restart
   finds rather than adds to; a run's act runs for the unit's life whoever woke it, and a cancellation that is not the unit's end is a block
   looked at again; the start judges each open run and line once.
3. **Plugins**: the unit, the manifest, install and grants, the process and wire, a stub plugin answering `route.perform` and
   subscribing; then the pull-request route for real.
4. **The panel and the linked quest**; a plugin's rows in the Studio.
