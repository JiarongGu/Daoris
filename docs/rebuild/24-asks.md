# Asks: one way for a line to ask (kernel route, slice 4)

Purpose: a line asks others in two ways today. A builder's permission ask and its `ask` go through Work's question
(`IWork.AskAsync`, `Asking.PutAsync`); the line's own asks (a stall, a failed place, a provider that kept failing, a builder's
`say`) go through a second port, `ISupervision`, which Work answers by wrapping the same question again
(`SupervisorQuestions`), and the line keeps four facts of its own for them (`Asked`, `Decided`, `OwnerAsked`,
`OwnerAnswered`) beside the call's answer fields. This slice makes it one way, as slice 3 did for the part.

## Design

- **One port.** `ISupervision`, `NobodySupervises`, `SupervisorQuestions`, and `LinesOptions.Supervision` are deleted (the kernel's
  `HolderAnswer` went with `IAnswerers` at slice 5: Delivery reads a review's reply from its bus request through `IReviews`). A line asks the supervisor as it asks the owner
  for a grant: one `Asks` in Lines puts a `Question` through `IWork` and reads its `QuestionAnswer`. Whether anyone
  supervises is read from the seats port the line already holds (`ISeats.Of("supervisor", repo)`), as the line's own
  repository's place is; nobody seated is still said at once, as the owner's row (`lines.waits.nobody`), and a say still stands
  vacant until the owner's exit.
- **One fact pair.** `Requested(Topic, Question, Until, Request)` is written when the line asked, naming the question's bus request, which the line
  reads the reply of again after a restart; `Replied(Question, Outcome)` when the line read the answer (no receipt follows it). `Topic` is `grant`, `stall`, `place`, `transient`. They replace
  `Asked`, `Decided`, `OwnerAsked` and `OwnerAnswered`; a line's state keeps one list of asks, from which its rows read what it
  waits on (the owner's permission card, the supervisor's turn, a spent provider). A `Requested` with no question is "nobody
  was seated".
- **The ladder.** A question whose holder failed no longer walks up the line to a wider seat (`Casting.Above`, `Work.Next`, the walk in `MoveUpAsync`, now
  `FailedAsync`): it is at its exit at once, the owner's to answer, with what was tried. Nobody above it is asked in its place: `RevisitAsync`
  asks it again only where the narrowest seat of its own role is cast to someone new (never a wider row, never the holder that failed), also across a restart.
  The request row's "next" is always the owner. A question's first walk (the role, then the supervisor of its repository, group and machine) is the casting's
  reading and stays. A `say`'s deadline is a day past its vacancy's exit, as it was.
- **Kept.** The permission card (once, always at repository, group or machine, review, no), a role holder's answer under
  the separation rule, the deadline, a supervisor's answer to a `say`, and the gate's decided record (D396).

## Not done here, and why

- `Called`'s answer fields, `QuestionAnswer` and the second receipt shapes stay. They carry the tier that ran, who answered
  and the bus requests a story row shows, read by rows that are pure functions of a line's facts; reading them from the
  kernel instead needs a payload on `Request` that only a question uses (the card's `IfYes`, `IfNo`, evidence, suggestion,
  makers). That is a kind-specific record, the retire criterion of the trial, so it is reported rather than built.

## Old homes

A home's old ask facts (`asked`, `decided`, `owner-asked`, `owner-answered`) are not read (compatible-builds): an old line's open
transient ask is asked again once its tries are spent, and an old stall question lapses at its own deadline. Nothing converts them.

## Tests

- Lines: a stalled line whose supervisor is seated asks through Work and the answer reaches it; a spent provider asks once per
  episode, a yes is another round and a no is the owner's; a say is told its answer; one list of asks is what the rows read.
- Work: a holder that failed leaves the question vacant, never at a wider seat; the owner then answers it.
