# 41: the agent runtime and the driver interface (D27)

Layer 3 is Daoris's one model of how an agent runs, the same for every provider. It plays the part an operating
system's process manager plays. It was designed in design 62 from a purpose brief by two designers of different
families. Fable's design was taken. The stronger designer was asked once more with the evidence it lacked, the bus
and configuration as built, and it agreed with all four departures (below, "Settled with evidence").

## In a few sentences
A **session** is one agent on one piece of work. It is a fold over what the record keeps about it, nothing more. A
session is resident only while it has a **run**, which a stopped session never keeps: one life of a provider's
conversation, which a driver opens from a **context** the runtime assembles out of the session's kept **entries**. A
run does **turns**. In a turn the agent proposes **acts**. Each act is written as an intent and settled by an
outcome or a cut-off. Every discontinuity is the same operation: close the run, assemble the context, open a run. That
covers a crash, a restart, a long wait, compaction and a move to another provider. The provider's own memory of the
conversation is a cache; the entries are the truth.

## Its parts
Five parts, each with one reason to change:

| Part | Job | Follows |
|---|---|---|
| **Sessions** (the supervisor) | The session table and its state machine. It takes the `session.*` requests, opens and closes runs, and recovers after a restart. | A process table and scheduler; Erlang's supervisors (restart policy as data); event sourcing |
| **Context** | Entries, the window (which entries a run is opened from), its fill, trimming and compaction | A write-ahead log with a materialised view; an operating system's paging |
| **Acts** | The intent, decision and outcome of every act, and the cut-off rule | Durable execution (Temporal's activities: at most once, never replayed blindly) |
| **The driver interface** | The contract and the card every provider's driver fills | Device drivers; the capability declarations of the language-server and debug-adapter protocols |
| **Waits** | What a session waits for and what wakes it; parking | Unix `wait`; the kernel's own requests and timers, not a second scheduler |

The nesting, outer to inner:
- **session**: it lives for days;
- **attempt**: configuration's (one consumer, one set of givens);
- **run**: one provider conversation in memory;
- **turn**: one input, until the agent yields;
- **act**.

A session's `State` is what the person reads: queued, starting, working, acting, waiting on a question, waiting on the
person, waiting on a limit, done, failed or stopped. `Resident`, meaning a run exists, is separate from it. So "waiting,
costing nothing" is a waiting state with no run. A failure or a wait carries its reason in plain text.

The runtime keeps no number of its own. Its numbers form one `Policy` record, given when the runtime opens, as the
kernel's retry span is: how long before a waiting run is parked, the compaction thresholds, the turns kept, retries
and their back-off, the malformed reports allowed per turn, how many runs may be resident (admission's stand-in), how
long to wait for any interrupted turn to end and for a run to close, the most of an act's result an entry holds
whole (slice 3 chose 16,384 characters), and how many tokens to reserve when opening a run (slice 5).
`Policy.Ending` must be positive and exceed the longest close of any configured driver.
Claude can spend six two-second waits finishing stdin, requesting stop, waiting for exit,
requesting a kill, waiting again and draining output. Allow more than 12 seconds. A shorter
bound can turn an orderly stop of a stubborn tree into `CloseFailed`.
`OnLimit` and the compaction cast are a person's choices, and move into the settings with the limits and compaction
slices.

## The life of a session
- **Start.** `session.start` (a role, a place, a brief, an optional cast) is a request that the runtime's taking group
  takes. The runtime writes `session.requested` with those inputs before answering with the session's id.
  It asks configuration to prepare (the session's id, attempt 1, the role, the place), then writes
  `session.opened` and the first entries, the instructions from the givens and the brief. If as many runs
  are resident as the policy allows, the session is queued, first in, first out.
- **A run opens.** The wiring passes the drivers to `RuntimeService.OpenAsync`. The runtime indexes them by
  `Describe().Provider`. Configuration resolves `cast.provider` from the defaults and role settings. A cast on
  `session.start` replaces that whole cast. Context assembles the window against the selected driver's card.
  When the driver launches a program, the session's consumer asks Hal so the gate judges the start like
  any other act. At Ready the runtime writes `run.opened` with the run's number, cast, window, how it opened,
  the new mark and Hal's tree name where there is one.
- **A turn.** An input arrives: the brief, a message, an answer, a taken piece of work, a helper's hand-back, or the
  runtime's own `continue`. The runtime writes `turn.started` and gives the input to the run.
  - As each thing the driver reports completes, it is written as an entry. Live text is shown to watchers as
    `session.stream`. The fold holds the fragments until the text completes or the turn ends.
  - The driver reports `Ran` only from provider output. Each `turn.ran` tells what is known of the provider,
    account, model and effort that actually ran. Later evidence refines the fields it names.
  - `turn.ended` keeps the best evidence of what ran and why the turn ended. A turn can yield, be
    interrupted, limited, cut, overflow or end malformed. A provider failure can end just the turn
    (`providerFailed` with its detail). The run can take the next input.
- **An act.** The driver proposes an act during a turn. A decided act follows these steps.
  1. `act.intent` is written.
  2. The decision is a publish by the session's consumer, which the gate judges.
     - For one of Daoris's doors, it is a request `act.<door>` that the door's service takes and carries out.
     - For the provider's own tool, held by the driver, it is a message `act.own.<class>` that nobody takes: being
       allowed to publish it is the permission.
     - A denial becomes the act's result, refused with the reason, so the agent can do otherwise. The session stays
       acting during an ask. Configuration reads the kernel's `gate.ask` and puts a full session's `config.ask@1` to
       the window.
  3. `act.outcome` is written, and the result becomes an entry. For a large result the entry holds its head and
     either a reference to the file kept through the Hal service or the reason the write failed.

  An act the driver could only see, not hold, gets its intent and outcome written after the fact, marked `seen`.
- **The person's verbs.**
  - `session.say` goes to the run at once if the driver can take a message mid-turn. Otherwise, or if that
    turn misses it, it is the next turn's input. Either way there is one entry.
  - `session.interrupt` ends the turn. Unless a hand-back closes the session, a timely turn end keeps
    the run. Past the deadline the runtime closes the run. An open hand-back settles before another run starts.
  - `session.stop` closes the run and its helpers.
  - `session.resume` opens a run again.
- **A question to another agent.** The door `ask` takes a text, a role or one session, and a deadline. Its durable
  identity is the question's id in the record; the request `work.ask` by the session's consumer is only its live
  carrier.
  - The door returns at once with the id, and the agent may keep working.
  - The answer, the timeout or the interruption is a fact read by that id, and it becomes the asker's next turn
    input.
  - After a restart, the runtime makes the request again for each question still open, with the deadline left.
  - On the other side, the runtime takes from a session's queues only while that session is between turns, so pulling
    is the backpressure. The taken message is the turn's input, its lease is renewed while the turn runs, and the
    turn's last text is the answer.
- **A helper.** The door `helper.start` opens a consumer with `kind=helper` under the session's, and a child session
  whose givens are the parent's, with only the cast replaced. A helper is its session (`32-helpers.md`).
  - The child's window is its instructions and brief alone.
  - Its hand-back, the fact `session.closed` about it, is the late outcome of the parent's open `helper.start` act.
    That act is exempt from the cut-off rule, since the child supplies its outcome.
  - The parent's stop or end closes the child and the child's children. The tree is the sessions' parents.
- **A long wait and the wake.** When a session has yielded and only waits, and the policy's park time passes, the run
  is closed: no process and no thread remain. What it waits on is already a kernel thing: a request's answer or
  timeout, a message, or a timer set for a limit's reset. Each of these is read by the runtime and opens a run that
  starts a turn with it as input.
- **A move.** `session.move` takes a cast, or "as the settings say". The runtime closes the run, releases the attempt,
  prepares attempt n+1, opens a run on the new driver from the same window, and writes a note entry saying what
  changed.
  - Another agent takes over by a new session started `from:` the other. Its window begins as a copy of the other's,
    with its own instructions and brief. No one writes a summary.
- **The end.** The door `hand_back(result)` writes `session.closed {result}`, closes the run, and asks configuration
  to release. Whoever started the session reads the hand-back by the session's id. A turn that yields with nothing
  open and no hand-back is waiting on the person. A session ends only by handing back, failing or being stopped.

### Failures
- **A step fails.** The life feeds the error back to the machine once. If that step also fails,
  the life closes the run, gives up its place and attempts release even if the record is unavailable.
  It closes its inbox and refuses outstanding and later verbs. Recovery sees the last committed fact.
- **The provider's process dies mid-turn.** The runtime keeps the fragments since the last completed text together
  as one `partial` entry and ends the turn `cut` with what ran. It closes the run with its reason and cuts off
  the provider's own acts with their notes. Acts on Daoris's doors go on. Their outcomes still land as entries, even
  during back-off. The attempt keeps its consumer and gives up the run's place. After the policy's back-off the
  session seeks a place again and opens a new run with `continue`. A retry that dies before Ready counts too
  and leaves the same input waiting. Past the retries the session fails with the last run's reason.
  If the run dies with a person's interrupt in hand, its turn ends `interrupted`. The run keeps its
  reported reason and exit. Only waiting or new input can open another run, with no retry or `continue`.
  A hand-back already landed wins, and a stop in hand stays a stop. A hand-back that lands with no
  turn running closes the session at once with its result, even during back-off.
- **Daoris restarts mid-act.** The runtime folds its kinds from the record's start through the position at open (E3).
  - Every consumer lived one kernel run (D26), so no session holds one now. The kernel ended their requests.
  - The runtime writes `run.closed` with reason `lost` for each resident session without calling Hal.
    Any running turn first gets the same partial entry and `turn.ended` cut as on a provider death, even during a stop.
    A tree named in `run.opened` cannot outlive the Hal that started it. On stop the service
    [drains its table](38-hal-service.md#6-groups-and-programs) and disposes every tree. On a crash
    Windows closes the last handle on the [kill-on-close job](../../src/Daoris.Hal.Windows/SystemProcesses.cs#L172).
    The new Hal starts with an empty table.
  - The runtime cuts off open intents, including a door's and one left after a run closed, except for
    `helper.start` whose child supplies its outcome. It never publishes one again. All sessions' cut-offs
    are written before any run reopens.
  - A start recorded before its first opening prepares attempt 1. Working and acting sessions prepare attempt
    n+1 and reopen with `continue`. Starting and queued sessions keep the input waiting for them. A session
    waiting on the person prepares only at the next `say` and starts its turn with that message. Stopped,
    done and failed sessions stay so.
  - The fold recovers each opening and the last run's coverage across a restart. Slice 7 adds parking and wakes.
  - An update takes the same path politely: `runtime.drain` interrupts at turn boundaries and parks everything first.
- **A limit is hit.** The turn ends limited, and `account.limited` is written. Then the session either waits (a timer
  at the reset, or a probe when the provider gave no time), or moves: a new attempt whose prepare is told which
  account is limited.
- **The provider sends something malformed.** Decoding is the driver's. What it cannot decode it reports as
  `Malformed(raw)`, and the raw text is kept. The runtime never guesses an act from it. Beyond the policy's allowance,
  the run is closed and opened once again. If that fails too, the session has failed, saying the provider spoke out of
  form.

## Context
- **What a session is given, most stable first**, so that a provider's prefix cache holds:
  1. the role's and the place's instructions, from configuration's givens (pinned);
  2. the doors in the givens, passed beside the context with descriptions and input schemas written by the runtime;
  3. sources other services offer (memory, the plan, skills), each a door, and one line in assembly when built;
  4. the brief (pinned);
  5. the conversation.
- **Assembly.** The pure function `Window.Assemble` takes the entries, their numbers in delivery order and the seed format.
  `RunPlan.Decide` takes the folded session, card, givens, reserve and working folder. It returns the window, opening fact
  and driver input, or the reason opening failed. The limit is the model's window on the card less
  `Policy.Reserve`. The reserve defaults to 4,096 tokens, room for a reply
  about the size of one whole result (slice 3) and the provider's framing. The first model on the card is the
  default for a cast without a model. The same model sets the limit and appears in `RunStart`,
  `run.opened` and the cast compared for resume. A cast with no matching window fails before the driver opens.
  - For native entries, `Text`, `Thought` and `ActDone` can report the token count of their text. Otherwise count one token per four UTF-8
    bytes, rounding each piece up. This keeps slice 3's approximation for English and gives more weight to
    multibyte text without needing a provider's tokenizer. A shortened result counts its head and the path or
    write error afresh. The call input counts beside its result or cut-off.
  - For plain seeds, count the entire rendering at one token per four UTF-8 bytes rounded up, including
    labels, act ids, door names and separators. Each block contributes the increase in that total.
    The driver takes the next input separately through `Turn`, so that input counts as a native entry.
  - A waiting input joins the window at `turn.started`, after any reports that arrived while it waited.
    A mid-turn message joins only at `context.taken`. A confirmation after turn end can extend
    the covered prefix if no uncovered entry intervened. A miss puts the original entry back in the queue.
    A cut or run close returns every outstanding offer in message order. Each span groups consecutive
    numbers in delivery order.
    The full window must fit, including on a warm open. The next input must fit beside it. Either
    excess fails the session with the limit before the driver opens.
- **Trimming and compaction** (slice 9) follow one rule for every provider, at a turn's boundary, when the fill passes the
  policy's threshold. The cheapest steps come first:
  1. old act results become their heads and references;
  2. old thoughts leave the window;
  3. the oldest unpinned span is replaced by a summary, written by a one-turn run whose cast is told.

  Pinned entries, open questions, open acts, cut-off notes and the last turns are never touched. Nothing leaves the
  record, since compaction changes only spans. A driver turns the provider's own compaction off, or says on its card
  that it cannot.
- **Passing to a provider.** `RunStart.Doors` carries the offered doors beside either seed.
  A native driver translates `RunStart.Window` to the provider's own turns. A result or cut-off
  names its `ActId`. The fold joins the intent's class, door and input to either entry before retiring the act.
  A plain driver gets only the runtime's rendering in `RunStart.Plain`. Each block starts with the entry
  kind in brackets and a newline, with a blank line between blocks. A call and its result or cut-off share one block,
  labelled with run, turn and id so a reused id stays unambiguous. The labels leave authored text intact.
  - A cold open sends the whole window. Only `Ready` with `Seeded` confirms that whole window at open.
    Until then a warm mark keeps its previous prefix and a cold or refused opening covers nothing.
    At `turn.ended` the fold advances coverage through delivered entries only if `Ran` confirmed the
    input and any deferred seed. A cut before that evidence leaves the previous prefix in force.
    Coverage stops at the first entry the run never received. A cut-off or a door result that missed
    its originating turn stays in the next seed with everything after it, even when another turn ran.
    This includes outcomes arriving between assembly and Ready.
    `RunPlan.Decide` chooses warm only if the card takes marks, the last opening has one for the same
    provider, model and effort, and the covered entries form an exact prefix in delivery order.
    The driver receives that mark and the remaining suffix. A driver unable to restore that window refuses the mark
    with `MarkRefusedException` before reporting anything. The life opens cold once with the same run number.
    Other failures take the usual failure path.
- **What the person sees.** `session.context@1` names the session as its subject. The runtime answers
  `session.window@1` from the fold even after the session ends, or refuses an unknown id.
  - `entries` gives each number, author, size, source kind, how the size was counted, pin, text and act
    details where present. `fill` is their sum. The latest run opening supplies the `limit` in tokens
    once a run has opened. The provider's `live` count and window stand beside that estimate while known.
    `waiting` lists the inputs still to go to a turn.
  - `runs` gives each opening's cast, fill, limit, full `window` and the ranges actually `sent`, with
    `seeding` (native or plain) and `how` (cold, warm or refused). Slice 9 adds the compactions and what each dropped.

## The driver interface
A driver translates and decides nothing. It holds no session state. There is one per provider (layer 4).
`IDriver.Describe` gives its card. `Open(start, sink, machine, ct)` gives one `IRun`, disposed to close it.

- **The start.** The wiring resolves the place's folder. The attempt supplies `Given.Env` and its offered
  doors. The driver calls `RunDoor.ReadInput` on the provider's argument object once. The string
  in `result` for `hand_back` or `input` for other text doors becomes `ActProposed.Input` and passes
  unchanged to the request body and, for a successful hand-back, the session result.
  Beside the session and run numbers, cast, harness, seed and mark, `RunStart` gives that folder,
  environment and each door by name, with its kind, description and input schema. A refused door is left
  out. `RunMachine` implements `IMachine` with a Hal client on the session's consumer. Hal replies to
  `proc.start@1` with `ProgramStarted` carrying the tree name and pid. The `ProgramStreams` attachment lets the
  driver write stdin and read stdout and stderr directly, keeping the bytes off the bus record.
  The start asks Hal to tell the runtime about exits. Its request loop routes `proc.ended@1` by starter
  and tree, including during shutdown. `EndedAsync` waits for that code without taking anything from
  the session's queues. `RunEnded` carries the code and last lines into `run.closed`.
- **The opening.** The life reads its inbox while the opening is under way. A stop cancels it and gives up
  its place even if no Ready came. Reports made inside `Open` are delivered in order when it returns
  or ahead of its error. Only that opening can use them, since a cancelled opening leaves its number free.
  Close waits at most `Policy.Ending`, including at shutdown. The close task owns disposal even if
  the cancelled driver returns a run after that deadline.
- **The calls.** `Turn(number, input)`, `Say(number, message)` and `Interrupt(number)` name the turn.
  `Decide(act, allow, reason)` and `Result(act, end, text)` name the act. Each takes the run's token.
  A driver that honours an interrupt reports the turn's end and keeps the run ready for another turn.
  The runtime bounds every interrupt by `Policy.Ending`. A late interrupt or decision does nothing.
- **The reports**, in order through `IRunSink`:

  | Report | Where it goes |
  |---|---|
  | `Ready(mark, tree?, seeded)` | The opening with its mark, the launched tree and whether the provider confirmed the seed |
  | `Ran(provider, account, model, effort)` | Each observation in `turn.ran`, the latest known fields together at turn end |
  | `Partial`, `Text`, `Thought` | Live text to the stream, completed texts and thoughts to entries by the agent |
  | `SayTaken(entry)` | `context.taken` records the provider's confirmation of this offer |
  | `SayNotTaken(entry)` | `context.deferred` puts that entry back among waiting inputs even if the turn has just ended |
  | `ActProposed`, `ActDone` | The intent and the provider's own outcome |
  | `Usage(input, output)` | `turn.usage` with the turn's totals so far, excluding cache tokens |
  | `Fill(tokens, window)` | `context.fill` with the live count and capacity, cleared on the provider's compaction or close |
  | `ProviderCompacted` | `context.compacted` records where the provider compacted |
  | `LimitHit(account?, resets?)` | `account.limited` with the account and reset where known |
  | `Malformed(raw)` | `run.malformed` keeps the line whole |
  | `TurnEnded(reason, detail?)` | The end of this turn alone, including a provider failure |
  | `RunEnded(reason, exit?, last lines)` | `run.closed` keeps the evidence even on the last retry |

**Its rules.**
- Ready comes first unless the run dies opening. `Ran` comes from the first evidence in the provider's
  output and can be refined. A turn cut before that evidence has no `Ran`.
  There is one `RunEnded` per run. The runtime records one end per turn, taking the driver's
  `TurnEnded` or supplying `cut` on death or `interrupted` at the interrupt deadline or death during an interrupt. With no turn
  running it ignores a late `TurnEnded` and still reads `RunEnded`.
- A decided act waits for its decision or its result. A seen act never waits.
- A refused mark starts no run.
- It shows the provider the given doors and nothing else of Daoris.
- Bytes it cannot decode become `Malformed`, never a guessed event.
- It never retries, waits out a limit or restarts by itself.
- Inside, it is a pure codec plus a launch description, so recorded provider output tests it without a process.

**The card.** It holds the provider, its models with their windows in tokens, how to seed a run, whether it
takes a resume mark, whether a message can be taken mid-turn and whether the provider is restrictable.
The contract checks the refusal reason sent to the provider for every decided class.
Efforts and control of the provider's own compaction join as their slices need them. For each act class
(`read`, `write`, `run`, `fetch`, `door`, `helper`, `other`), the card says how far it is caught.
- `Decided`: Daoris decides before it happens.
- `Seen`: reported, but it cannot be held.
- `Unseen`.

`door` is always decided. The driver promises to use each act id only once within a turn and to perform an act of
its own in a decided class only after `Decide` allows it. The runtime trusts both promises.
In restricted mode the driver switches the provider's own tools off. A provider that cannot
is not restrictable, and a restricted session on it fails at its start, never running looser. In full mode the
provider's tools stay as they are, and a tighter setting bites exactly where the card says decided. The window shows
the card, and marks each act in the feed as decided or seen.

## On the bus
The runtime is one consumer, `runtime`, a charter member like the Hal service and configuration. Its taking group
takes the requests. For recovery it declares a watching group with `fromStart` at each runtime open to read the
facts from the beginning and follow new ones. Each session's attempt has its consumer, opened by configuration
and held by the runtime, and the driver and the agent act through it. Each helper has a consumer opened under
its session's.

| Kinds | Made by | Read by |
|---|---|---|
| `session.start`, `resume`, `stop`, `interrupt`, `say`, `move`, `context` | the window; sessions through doors | the runtime takes |
| `runtime.drain` | the updater | the runtime takes |
| `session.requested`, `opened`, `state`, `closed`, `stream`; `run.opened`, `closed`, `malformed`; `turn.started`, `ran`, `usage`, `ended` | the runtime | the window watches and the runtime folds |
| `context.entry`, `taken`, `deferred`, `fill`, `compacted`; `act.intent`, `outcome`, `cutoff`; `account.limited` | the runtime | the same |
| `act.<door>` (a request), `act.own.<class>` | the session's consumer | the door's service takes; the window watches |
| `work.ask` (a request) | the session's consumer | a role's queue, or one session |

The runtime asks for configuration's prepare and release, its write lease on the folder for large results
and kernel timers. It watches configuration's changes and the kernel's interruptions.
Drivers make program and file requests as the session. Configuration reads `gate.ask` and the window reads
`config.ask@1`. The gate decides whether a session may publish each `act.*`, `work.ask` and Hal request,
and take from each queue. The runtime adds no judgement of its own.

## Settled with evidence (asked of Fable once)
- **E1. A take does not outlive a run (D26).** `session.start` is answered as soon as its inputs are recorded, and the hand-back is a
  fact read by the session's id. A question's identity is its id in the record, made again after a restart. A
  helper's hand-back is the late outcome of the parent's act.
- **E2. Consumers do not outlive a run either.** After a restart a session prepares a new attempt, and only once it
  reopens or is woken.
- **E3. The fold needs the record from its start.** The watching group starts at the first read position, as with
  Kafka's `earliest`. Each declaration resets the cursor (note 40) because the fold is lost whenever the runtime
  stops. The replay carries only broadcasts, which cover all the kinds the runtime folds.
  `DeclareAndJoinAsync` returns the record's last read position at the reset. The runtime folds
  `ReadThroughAsync(group, end)` through that position until it returns null. Only then does it serve requests
  and follow new facts with `ReadAsync`. A marker fact would duplicate the position the kernel already knows.
  A table kept beside the record was rejected, since it would be a second truth. A snapshot that bounds the
  replay comes when replay time is measured as a problem.
- **E4. The runtime's numbers** come as one `Policy` at its open, and move into the settings once a person needs them
  per role.

## Tests
The tests run the real kernel on an in-memory record, a fake clock, the Hal service over the platform's
stand-ins and configuration over in-memory settings. The **scripted driver** can die, stall, hit a limit
or speak out of form. The same rig takes a real driver with a recorded program in `FakeProcesses` (note 42).
- **Decisions in tables:** the state machine, assembly, opening and trimming are pure and tested in tables, without the bus.
- **The bus:** one case per promise of the service. Each failure is one bus case. Drop the runtime and build a new one
  on the same record in the middle of an act: the act is cut off, and nothing is performed twice.
- **One contract suite** that every driver passes, first the scripted one, then each real codec on recorded output.
  Each decided class of the provider's own exercises both decisions. A refused act stays undone and
  an allowed one happens once. A completion must follow its proposal. Cancellation during launch
  returns promptly with no run, reports or program left behind.

## Slices
1. **One turn end to end.** `session.start` is taken, answered and prepared. The scripted driver opens and does one
   turn. Entries and `turn.ended` with what ran are on the record. The hand-back is `session.closed`, followed by the
   release. Folded live, the session comes back. Built 2026-12-13: `RuntimeService`, the fold `Session.Fold` over
   `SessionFact` and the driver interface (`IDriver`, `IRun`, `IRunSink`, `Report`, `Card`) in `Daoris.Runtime`; the
   scripted driver is the tests'. Settled:
   - The runtime's taking group, `runtime`, reads every request this note names, by its kind, since a group's kinds
     never change under its name: `session.start@1`, `resume`, `stop`, `interrupt`, `say`, `move` and `context`,
     `runtime.drain@1`, and its doors' `act.hand_back@1`, `act.ask@1` and `act.helper.start@1`. Never `session.*`, which
     would take the runtime's own facts, as configuration's `config` is never `config.*`. One not served yet is refused
     `runtime.refused@1`.
   - A start carries the role and the place as prepare names them, a cast where it asks one (`provider`, `model`,
     `effort`), which replaces the settings' whole, and the brief as its body. The runtime writes these as
     `session.requested@1` before answering `session.started@1`, its `session` the seq of the start itself,
     which the record issues once. A refused answer (withdrawal or lapsed take) closes the start failed before
     prepare. Recovery takes a recorded start with neither an opening nor a close as work to prepare, even if
     the runtime went down before its answer.
   - Each fact is a versioned kind whose subject is the session and whose body is the fact: `session.opened@1` (the
     attempt, the role, the place, the cast the start asked and the consumer),
     `context.entry@1` (number, kind, text, pin and any reported count), `run.opened@1` (the run, cast,
     opening, limit, mark, seed confirmation and program tree where one was launched),
     `turn.started@1` (the input's entry), `act.intent@1`, `act.outcome@1`, `turn.ended@1` (what ran, why),
     `session.closed@1` (the result, or `failed` and why) and `run.closed@1` (why, exit and last lines where reported).
   - The fold keeps the role, the place, the cast asked and every run opening. A later `session.opened` gives
     the same session its new attempt and consumer. Its entries, runs and turns stay with it.
   - Once prepared, a session is always released. A failure ends it inside its own life as `session.closed` with
     `failed` and the sentence: a cast with no provider, a provider no driver serves, a refused prepare (which leaves
     nothing to release), a run that reports work before Ready, a call that throws. A run the runtime closes itself is
     written `run.closed`, closed by the runtime.
   - Each session lives on its `Life`, which holds its run's sink, where the reports are read in order, and the token its run's
     calls take. The runtime waits on what is reported, never on a call returning: a call that fails is read as the next
     report, and one that stalls holds nothing up. The runtime is stopped by a token before its handle goes; each life
     then closes its run and releases its attempt. The lives are kept by session, so slice 2's verbs reach a session
     while its turn runs.
   - The instructions are the first entry, pinned, with no text until configuration gives a session instructions.
     The first run opens with the instructions and takes the pinned brief as its first turn's input.
   - A door's act is the request `act.<door>@1`, `re` its intent, published by the session's consumer; its outcome
     follows from that request. The gate's decision is the first the record takes about the request. A refusal, the
     gate's or the door service's, is the act's result.
   - When the hand-back lands during its turn, the run receives its result. The turn's end is followed
     by `session.closed`, the run's close and configuration's release. If the turn ended before the outcome,
     a successful hand-back closes the session even if the run has already closed. No turn is left without its end.
   - A run opens while fewer are resident than `Policy.Resident`; otherwise its session waits, first in, first out.
   - Slice 2 added `Say`, `Interrupt`, the card's `MidTurn` and the report `Partial`. Slice 3 added `Decide`,
     the card's `Restrictable`, `Catches` and `ActDone`. Slice 6a added `IMachine`, the remaining reports,
     exit and last lines.
   - The runtime reads prepare's reply with `Given.FromBody`. Configuration's kinds and `Given` stay in its project,
     which the runtime references; their move into a protocol project (note 39) is a change of its own.
2. **The person's verbs and the feed:** say, interrupt, stop, resume, `session.state` and `session.stream`. Built
   2026-12-13: the state machine `Machine.On`, the verbs `Verb`, its inputs `Input` and its actions `Do`, and the driver
   interface's `IRun.Say` and `IRun.Interrupt`, which with `Turn` name their turn, the card's `MidTurn` and the report
   `Partial`. Settled:
   - The verbs are requests whose subject is the session's id: `session.say@1` (its body the message), `interrupt`,
     `stop` and `resume`. Each is answered `runtime.done@1` once carried out, or refused `runtime.refused@1` with the
     sentence its session's state gives: any verb once the session is done or failed, a resume of a session not
     stopped, any other verb of a stopped one, an interrupt with no turn running, and a verb naming no session. A say
     is carried out once its entry is written, an interrupt once its turn's end is, a stop once its run is closed
     and its place released, and a resume once the next attempt is prepared and opened. A refused prepare returns
     its sentence, and the session stays stopped.
   - The runtime's group takes as many requests at once as come, since a verb is held while it is carried out and a
     session's hand-back must still be taken meanwhile. The runtime renews each verb's take every half lease on
     the kernel's clock from receipt until answer, including time in the queue. A session's `Life` lasts from its
     start until it is done or failed, its stops and resumes within, and carries out one verb at a time, in order: one
     that comes while another is in hand waits behind it. A verb is taken into hand before anything is carried out for
     it, so one whose driver call throws is still answered once. A verb about a session no life holds is refused as its
     state gives.
   - **The machine is the one place a session's transitions are decided.** `Machine.On` is a pure function: from a
     session as folded, the verb in hand and an input (a verb, a run's report, a prepare's outcome, an admission,
     a failure, a deadline or the last fact of a replay) to the facts written, the next state among them, and
     the actions the life carries out. These include prepare, admit, open, turn, say, interrupt, publish, decide,
     result, close, leave, back-off, release, answer and refuse. **`session.state` is written where the machine
     decides a state, and the fold's state is derived from it alone**, never from the other facts: queued and stopped have no
     other fact to be read from, and a state read two ways could disagree.
   - A step's facts are separate commits, so recovery (slice 4) finishes a step it finds cut short by running
     `Machine.On` again on that step's last fact.
   - The runtime reads a run's reports and call failures by run number until `run.closed`, even after closing the
     driver and cancelling the run's token. With no turn running it writes an intent and cuts it off at once, even
     for a door, since nothing was asked. The machine tells the life to drop reports on close when it
     has already settled the run. A throwing close detaches the run. Where the machine still expected
     its end, the error fails a stop or closes an already completed session's run. Either way the place
     is released. A run's
     first report is Ready unless it dies first. A death mid-turn or during a retry launch follows slice 4's
     retry policy. A death during the initial launch fails the session with the run's reason.
     An unexpected end between turns still fails the session.
   - Each attempt is prepared from what the fold keeps: its role, its place, the cast asked and the attempt after the
     last. Prepared, the session is starting, and queued where no run may open yet. A session already queued
     stays queued across a recovery prepare until admission, keeping its first queue position. A run's place belongs to its
     attempt: an admission for an earlier attempt, or one that reaches a stopped session, is passed by, and a queued
     session that is stopped leaves the queue, handing on a place given to it as it left; resumed, it queues again.
   - The brief and each message queued as a turn's input wait oldest first. `context.entry@1`
     carries `turn` for a message offered to a running turn. After a yield or interrupt the oldest waiting input starts
     the next turn unless the session is stopped, has handed back or awaits a hand-back after the deadline.
     With none, the session waits on the person.
     The window excludes the inputs still waiting.
   - **Every interrupt waits at most `Policy.Ending` for its turn to end**, including the interrupt a stop sends.
     The deadline names the run and turn so it cannot end a later turn. Past the bound the runtime writes
     `turn.ended` with reason `interrupted` and closes the run because the provider may still be running that turn.
     The runtime answers a person's interrupt once it has written the turn's end and any hand-back that
     closed the session, before waiting for the run to close. Without a hand-back the session stays open
     and takes the next verb in order, even a stop. The next input, including one already waiting, opens a new run.
   - The machine decides a stop as the life reads it, even with an act in flight (slice 3). It interrupts a running turn,
     closes the run and releases its place. A stop can wait twice, at most `Policy.Ending` for the turn's
     end and then at most `Policy.Ending` for close. A queued session leaves the queue. If the provider exits first,
     the turn ends cut and the session stays stopped. The hand-back wins.
     A stop or interrupt while `hand_back` is open is refused with "it is handing back". After it lands, a stop is
     refused with "it has already handed back". A hand-back that lands while a stop waits for the turn to end still
     closes the session with its result, the stop refused the same way. A result left pending never crosses attempts.
   - **A resume with no input waiting opens its run and waits on the person; it never starts with `continue`.** The
     person stopped the session, and the stop left it as an interrupt does, waiting on them; resuming restores that.
     `continue` stays the runtime's input for reopening work nobody halted (slice 4's recovery). An input waiting, the
     brief of a session stopped before its first turn or a message said while a turn ran, starts the turn.
   - A resume prepares attempt n+1. Its `session.opened` folds onto the session, which keeps its entries, runs and
     turns. Its run opens from the assembled window (slice 5).
   - The fold keeps the driver's `Partial` fragments (`session.stream@1`) until a completed `Text` becomes an
     entry or the turn ends. Before a cut or an overdue interrupt, including a stop's, the runtime writes
     any unfinished text as one `partial` entry. Folding it clears the fragments so a crash before
     `turn.ended` leaves the text once.
   - Since 6a the driver confirms or returns each mid-turn offer once. The machine starts a missed
     message's turn at once if the session already waits on the person. Reporting either answer
     without a pending offer breaks the card and fails the session.
3. **Acts:** the outcome as an entry, one held act of the provider's own, and the card, with its decided and seen marks.
   The act path for Daoris's doors, intent, decision through the gate and outcome, is slice 1's, with `hand_back`.
   Built 2026-12-13: the card `Card` with its act classes `ActClass` and catches `Catch`, `IRun.Decide`, the reports
   `ActProposed` with its class and `ActDone`, the run's harness in `RunStart`, the fact `act.cutoff@1`, the machine's
   input `Published` and actions `Publish` and `Decide`, and the policy's `Whole`. Settled:
   - An act is named throughout by `ActId`, the run, the turn and the driver's id within that turn. The driver gets
     the run number at open and the turn number at its start. Both act reports, `Decide`, `Result` and the three act
     facts name the same act, so a later turn can reuse the id. The fold keeps each open until its outcome or cut-off.
     The driver reports each act it sees as `ActProposed`, of its class (`read`, `write`, `run`,
     `fetch`, `door`, `helper`, `other`), with its door where it is a door's. `act.intent@1` keeps the class beside the
     door, in place, and `caught`: `decided` where the card's `Catches` say so of the class, a door's always, and
     otherwise `seen`. The feed marks each act by it.
   - **A running turn's decided act is published** by the session's consumer, `re` its intent: a door's as the request
     `act.<door>@1`, the provider's own as the message `act.own.<class>@1`, which nobody takes, so being allowed to
     publish it is the permission. Allowed (it went, or its ask released it), the run is told `Decide(act, true)` and
     the provider does it. Its outcome is written at the driver's `ActDone`. A refusal is written as the outcome,
     `re` the message. The result carries the kernel's word with the rule's reason or the person's sentence. Then
     the run is told `Decide(act, false, reason)`, so the agent can do otherwise. Configuration reads `gate.ask`
     and sends `config.ask@1` to the window for a full session. The session stays acting while the person decides.
   - **A seen act**, of a class the card calls seen or does not name, is written as the driver reports it, its intent
     marked `seen` and its outcome at its `ActDone`, and never published: the gate does not decide it. A driver reports
     it as it reports a held one, without waiting.
   - A setting holds a class of the provider's own acts by declaring `"is": "own"` on its kind (`act.own.run@1`,
     for example) and setting its cell as for a door (note 39). Explain shows the cell. The run's doors omit it. In full mode
     every other class stays allowed by `full`'s allow of everything else.
   - **The outcome carries its result as an entry** (`result`) naming its act. The fold adds it to the session's
     entries with the call from the intent. A running turn also receives its door's result through `Result`.
     The provider holds its own.
   - **A large result.** An entry holds at most `Policy.Whole` characters of a result, 16,384 (`Policy.WholeResult`).
     Before writing the outcome the runtime tries to keep a longer result in `results/<session>/<intent-seq>.txt`
     under Daoris's home, through its own write lease on `results`, taken at its open. The entry holds the head and
     either the path in `kept` or Hal's reason in `notKept`. Either way the act settles and a running turn gets
     the whole result.
     The fold keeps the intent's seq, so recovery can remove the file if the outcome never landed. The fold reads
     the record from its start at every open (E3) and the window watches every fact, so an entry's size is paid at
     each replay and by each watcher. One result should fill a small part of a window. 16,384 characters is about 4,000
     tokens, a fiftieth of a 200,000-token window. Below it a result is held whole, needing no second read. Characters,
     not bytes, since a window is counted in text. The lease is the runtime's own, not the session's, since keeping
     the record is the runtime's act: a restricted session's results are kept as a full one's.
   - **The act's wait is beside the loop.** A publish's answer reaches the machine by the act's full id, so `stop`,
     `interrupt` and `say` reach a session while its act waits, on the person or on a door's service. A session working
     while an act is open is acting, and acting while none is open, working.
   - **A turn's end cuts off the provider's own open acts from that turn**, in intent order, before another turn
     starts. Each `act.cutoff@1` names the act and adds a note entry (`cutoff`, "this act was cut off; its effect
     is unknown; look before doing it again"). A late answer finds no open act and does nothing. Only a running
     turn receives its own decisions and door results.
     A stop interrupts the turn and closes the run. Once the stop is accepted, the run receives no decision, even
     while its interrupted turn is ending. Closing the run withdraws a permission still waiting (its call takes the
     run's token) and cuts off any remaining acts of the provider's own. The withdrawal's `kernel.ended` leaves
     the act for the cut-off. Waiting for the gate first would hold the stop on a person. A session failure and
     the runtime's own shutdown take the same close step. Shutdown leaves the session's state for recovery.
   - **A door's request takes the session's cancellation token** (`life.Token`) so it survives the run's close and can
     still be cancelled at runtime shutdown. When the run closes, it gives up its place and a stop in hand is answered.
     A door still at work keeps the attempt's consumer until the last outcome lands, even after a failure, since
     release would interrupt the call. After an overdue interrupt, input can use that same attempt for the next
     run while a door is open. An open `hand_back` holds both queued and new input until it settles. Success
     closes the session without another turn. Refusal lets the oldest waiting input open the next run.
     Until the door closes a resume is refused with "a door of its last attempt is still open".
   - **The card** holds the provider, `MidTurn`, `Restrictable` and `Catches` per class, with `Models`,
     `Seeding` and `Resumes` added in slice 5. The scripted driver
     fills it. A run opens with the attempt's harness, as configuration gives it. A restricted session on a driver that
     is not restrictable fails at its start, before a run opens, with the sentence "it is restricted, and the driver of
     `<provider>` cannot switch its provider's own tools off", so it never runs looser.
   - `DriverContract` calls the driver directly for each class. On the bus, `ActTests` covers the gate's
     allow, ask, release and refusal through the session's consumer. A driver reporting `ActDone`
     after a refusal has broken its card. The session fails with the
     sentence naming the act and the refusal stays its only outcome.
4. **Recovery.** Built 2026-12-14. The kernel supplies the bounded replay (note 40). The runtime restores the
   sessions and retries a dead run. Settled here.
   - At each open the runtime declares and joins its taking group first, so requests wait even during the
     first replay. It reads only `runtime.facts` from the start through the watch's opening position and writes
     all repairs before taking a request. Replay and live writes use the same `Session.Fold`, including the
     intent's seq. Live writes fold as they land, so the runtime passes over their copies on the watch.
   - The fold's end gives `Machine.On` each session's last fact, already folded. A live report comes inside
     `FromRun`, so the fact alone tells the machine to finish the step without repeating its effects. For example,
     a yield with no input waiting still needs its waiting state if the crash came before `session.state`.
     The fold holds the brief from `session.requested` until its entry lands after the first `session.opened`.
     A failing `run.closed` carries `failed` until the session closes. A cut past the retries carries the same
     failure on `turn.ended` itself so even a crash before `run.closed` leaves no retry.
     Only the current record shape is read (D2). Older builds over a purged store are unsupported.
   - A resident fold has lost its run. Every session settles its open acts in intent order, including those
     left between `run.closed` and `act.cutoff`. The runtime reserves places for active sessions first and
     then for queued sessions in order of their `session.state` seq. Neither a new `session.opened` nor a
     second crash while preparing the queue replaces that seq.
   - At the end of replay each life has its recovery actions ahead of its verbs. Each prepares and opens
     its own run beside the request loop. A stalled launch holds its place while the runtime serves requests
     and can still stop. A place that comes before prepare finishes waits for that attempt. A refused prepare
     fails the session with configuration's sentence and hands its place on. A prepare withdrawn by runtime
     shutdown leaves the session for the next replay.
   - `continue` is an entry waiting ahead of new messages because it takes up the interrupted work first.
     A second crash before `turn.started` leaves that input waiting once. A stop drops it from the queue,
     so the undelivered `continue` never enters the window.
   - `Input.Died` brings the reason and the retry allowance. The fold keeps `turn.ran@1` so a cut after a
     restart names what actually ran if the report landed. `Policy.Retries` defaults to two retries, enough
     to try again after a transient fault and confirm a repeat without keeping a broken provider in a loop.
     A retry that dies before Ready writes `run.closed` with its number and reason. It has no turn to end.
     A turn that ends normally or a fresh attempt resets the count.
     `Policy.Backoff` defaults to two seconds, a short pause between process starts with four seconds of
     waiting in all. The life uses the same clock as a stop. Its deadline sends `Input.Retry` through the
     inbox with the attempt and run numbers, so the life can still take verbs and a stale timer cannot
     reopen a stopped or resumed session. Admission applies again because another session may have its place.
5. **Context.** Built 2026-12-14. `Session.Assemble` gives `Window.Assemble` the delivery order and keeps waiting
   inputs separate. `Life` opens from the window or additions after a mark as described under Context.
   Native and plain seeds carry the call with its result or cut-off. `run.opened@1` keeps
   ranges of entry numbers so the fold can answer `session.context@1` without copying the conversation
   at each opening. The scripted driver exercises both formats, resume across a restart and a refused mark.
6. **Claude Code over stream-json** (layer 4, design 63, D28, `42-claude-driver.md`). Prove the interface in
   full mode with recorded output. **6a built 2026-12-14.** The interface above and the shared
   `DriverContract` run with the scripted driver. **6f built 2026-12-14.** The configured driver runs through
   Hal, which owns the tree until it ends. Recovery records the lost run without sending a kill.
   Note 42 tracks the recordings and the pending desktop check.
   Codex over app-server comes second.
7. **Questions, queues and waits:** `ask`, taking between turns, parking and waking.
8. **Helpers and the tree.**
9. **Compaction.** Its two steps without a model come first, then the summary run. A span will carry its
   replacement entry when compaction replaces that part of the window.
10. **Limits and accounts:** wait, then move; usage as folds; `OnLimit` in the settings. Prepare then takes the cast
    asked: configuration sets the consumer's `provider` from the settings' cast, while a start's cast may name another,
    and nothing reads it before this slice. With that, the runtime's merge of the two casts goes.
11. **The other drivers and restricted mode.**

## Left out, and to whom
Each of these is a small piece added later:
- memory, plans, to-do lists, skills and history as services; the runtime keeps only their slot, a door and a context
  source;
- admission from measured load; a count stands in;
- search over the record;
- carrying thoughts across providers;
- helpers that outlive a turn as background work;
- sharing one warm provider process among helpers;
- rules a repository or a plugin brings;
- anything about secrets, or guarding Daoris from itself.
