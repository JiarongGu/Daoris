Read at b8c6344.

# Parking: a waiting session holds no process (kernel route, slice 9)

Purpose: a session whose builder has nothing to do holds no agent process and no
place of the machine. Today a part stays open and idle from its turn's end until the next word, for the session's whole
life: it keeps its memory while its own commit's checks ask for memory, it switches off "nothing held admits" for every
other session (`30-scheduler.md` rule 3), and at every start of the host each idle session is resumed and told to "go on
with the work", a turn nobody asked for. After this slice a turn that ends with nothing to tell ends its process; the
next word resumes the same conversation on the same account.

## Where the brief and the route are wrong against the code

- **Only one wait holds a process: the idle open part.** A limit, a transient failure, a stopped turn and a machine wait
  have already ended the part (`Line.cs:318-329`, `:479-491`, `:240`). So parking is one site, the turn's settle
  (`Line.cs:340-354`), not one rule per wait.
- **A question to a role, and a permission put to a holder or root, wait inside a running turn**, in a tool call, for at
  most ten minutes (`RoleAsk.cs:18`, `Asking.cs:35`, `:76`). They are not idle and are not parked. What is idle is what
  returns at once and is answered by a word: `ask_part`, `say`, a landing's red (`Line.cs:66-78`, `:860`, `:982`, `:1002`).
- **A `Parked` fact with the conversation and the account would be a second copy.** A part is one process life already
  (a restart, a retry and a reopened turn each open a new part in the same conversation), and `PartOpened` holds the
  agent, account and conversation (`Facts.cs:49`). Parking is the part's end, `PartEnded(part, "Parked")` (`Facts.cs:83`).
- **`Park` is taken**: `Decision.Park(Until)` means "no account is ready" (`Decision.cs:38`, `:105`, `Line.cs:599`). It is
  renamed `Decision.Later`, so the word has one meaning.
- **The finish is not a close.** `Run.FinishAsync` waits for the turn to settle, then ends the process tree
  (`AgentFleet.cs:139-145`, `HeldProcesses.cs:172-180`); the door has no close to send. It is the end a hand-over uses today.
- **The prompt cache's time to live bounds nothing here.** The cache is the maker's, keyed by the request's prefix; a
  live process does not keep it warm. What an idle process buys is the seconds of a resume and the risk of a refused one.
- **The restart turn** (`Line.cs:794-800`, then `:710`, `RestartWords` `:37`) spends tokens on every idle session at
  every start. Parking deletes it for them; a restart in the middle of a turn keeps it.

## 1. When a session parks

At the settle of a turn, under the gate, when the decision tells the open part nothing now: `Wait`, `Ask` (the stall put
to the supervisor), and a hand-over's `Move`. `Resume` and `Nudge` start the next turn in the same process, as today.

| Wait | Today | After |
|---|---|---|
| its landing's checks and reviews; a part's reply; a `say`'s answer; the supervisor about a stall; the owner's next word | idle open part | parked at the settle |
| `ask` to a role, a permission put to a holder or root | inside a turn, at most ten minutes | unchanged: the turn runs |
| an account's limit, a provider's retry, a stopped turn, the machine | no process | unchanged |

**At once, with no span.** No number is fixed or learned. Most of these waits outlast any grace (a landing's checks and
reviews, another repository's work, the owner away), and the moment a builder commits is the moment its checks want the
memory it holds. The cost is a process start and a resume before each word to a resting session, seconds, shown as the
part opening. The place goes back with the process (`RunCore.cs:90-108`), and the session's cost is taught at each
park (`RunCore.cs:106`), so it is learned per turn stretch, not per life.

## 2. What parking is

`WriteEnd(part, "Parked")`, then `part.Run.FinishAsync()`: the fact before the act, as everywhere in a line. The part's
actor ends with it, as at any part's end; no question of an agent actor is open between turns (`Questions.cs:249`).

- **A kill between the two** leaves the fact, and the process dies with the host's job: parked.
- **A restart while parked** finds no open part: nothing is ended `Lost`, nothing opens, nothing is told. The look
  re-arms what it re-arms today (the `say`s and parts it hears, the stall's timer, `Line.cs:1041-1043`).
- **A finish that throws** still ends the run (`AgentFleet.cs:144`); the fault's timer has nothing left to redo.
- `LineState.Parked` is `Open is null`, not over, and the last part ended `Parked`. Nothing else is stored.

## 3. Waking

A word kept is the wake, whoever said it: a red, a part's reply, a `say`'s answer, root's word (all `Keep`,
`Line.cs:495`). `Decider` at `WordKept` returns `Reopen` for a parked line with a held word (today `Hold`,
`Decision.cs:68`), and for a parked line `Reopen` is the place walk that exists (`PlaceHeldAsync`, `Line.cs:588-600`),
with why `wake` (`Decision.cs:95`):

- **Its own account ready:** `Move` on it, which goes on in the conversation (`Line.cs:702`, `:710`), told the held
  words and nothing else: no brief, no restart words. The part asks for a ticket as any part does; waiting, it returns,
  and the scheduler's grant wakes the look, whose route asks again (`Line.cs:1036`, `:814`).
- **Its account limited:** the walk as for a limit: another ready account of the agent or the role's next agent,
  briefed; else `Later(reset)`, `Waits(place)` and the timer. A line root picked an account for waits for that one.
- **The conversation gone or refused:** the briefed part that exists (`Line.cs:323-327`, `RetryBriefedAsync` `:676-687`),
  told what the lost part was told.
- **A landing seen while parked** closes the session and opens nothing.
- **A hand-over of a parked session** is judged as one of a stopped turn is (`Decision.cs:57`): the named agent's
  briefed part opens when one of its accounts is ready.

A session thus never holds a place while it asks for one: the turn's hand-over parks first, then moves. `first:` and
`EndOld` go (`Line.cs:226`, `:241`, `:703-708`).

## 4. The window

The session's row says what it waits for; its last part's row says it is parked. The row's default arm
(`LineRows.cs:113`) gains parked arms, split by what is open (an asked part not yet heard is read by the caller, as `limit` is), and the default itself says what is true of a line
that is not parked (its part between turns). The arms
that already name their wait (supervisor, nobody, stalled, done) keep their words. The part row of a `Parked` end is
Done, not Failed (`LineRows.cs:241`). `Lines/Words.json`:

| Key | English | Chinese |
|---|---|---|
| `lines.end.parked` | parked: its turn ended with nothing to tell it | 已挂起：本轮结束时没有要告诉它的话 |
| `lines.waits.landing` (rewritten, `:3`; parked with a commit submitted) | Parked: waiting for its landing's checks and reviews | 已挂起：等待落地的检查与评审 |
| `lines.waits.parked` (parked, nothing else to say) | Parked: waiting for the next word | 已挂起：等待下一句话 |
| `lines.waits.word` (the default: a part between turns) | Waiting for the next word | 等待下一句话 |
| `lines.waits.part` | Parked: waiting for the session it asked of {repo} | 已挂起：等待向 {repo} 请求的子会话 |
| `lines.waits.say` | Parked: waiting for the supervisor's answer to what the builder said | 已挂起：等待主管答复构建者说的话 |

A session's rows gain a part at each wake, as they do at each retry. Folding the parts of one conversation into one row
is slice 11's.

## 5. The deletes, and the size

| Unit | Goes (file:line) | Comes | Net production |
|---|---|---|---|
| Lines | the idle open part as a resting state; the restart turn of an idle session; `first:` and `EndOld` (`Line.cs:226`, `:241`, `:703-708`); the name `Decision.Park` | the park at the settle (about 8), `Parked` and the decider's two arms (about 6), the look's and the hand-over's branches (about 5), the row's three arms and the words (about 14) | about +22 |
| Agents | the exit watch of a kept run and `OneShot`, since no run rests between turns (`AcpDoor.cs:58`, `:62-72`; `Contract.cs:58-62`; `DoorSupport.cs:27`; `AgentFleet.cs:237`; `Inquiry.cs:28`) | nothing | about −14 |
| Kernel | to weigh at the build: the judge's own-holder exemption (`Scheduler.cs:302`), which a session's readers may still need | nothing | 0 |

About +10 production in all. Lines is at its ceiling (3019/3019), Agents too (3307/3307); each is set to the measure at
the landing. The slice deletes a state and a turn, not many lines. Tests: Lines about +110 for section 6, and the tests
that count parts change, since every word after a rest opens a part (`PartOpened` is named 69 times in eight files;
`MovesTests.cs:132`, `:188` are the pattern); Agents −12 (`SessionAdmissionTests.cs:73`). No sleep is added: a park and a
wake are facts a test waits on.

Stored: `part-ended.how` gains `Parked`, `part-opened.why` gains `wake`. No reader for an earlier shape: a session an
older build left with an idle open part is ended `Lost` and resumed once, as today.

## 6. The landing

One (Lines, Agents). The stub agent, a test machine and the fake clock; no real agent. One test each:

- a turn that ends with nothing to tell ends its part `Parked`: no process, its place back (a second session waiting on
  memory is admitted), its row saying what it waits for; a turn that ends with a word held tells it in the same part;
- a word to a parked session opens one part in the same conversation on the same account, told that word alone; two
  words while its ticket waits open one part;
- a restart while parked opens nothing and tells nothing; the next word wakes it;
- a wake whose account is at its limit waits with the limit's row and goes on at the reset;
- a wake whose resume is refused opens the briefed part, told the word (`MovesTests.cs:188`, its whys now start, wake, retry);
- a landing seen while parked closes the session with no part opened;
- Agents: a say to a run whose agent has exited ends the run (in place of the idle-exit test).

**Flip 6** (`comparison.md` section 5): does a resumed conversation still hit the maker's prompt cache? It needs signed-in accounts and spends the owner's model usage, so only the
owner starts it. The slice is built without it and no real agent is run; flip 6 is measured at the owner's next real run, before this ships to an install: end an idle agent and
resume it twenty times per kind, read the first resumed turn's cached share (`Spent.Cached`), and check that the resumed conversation holds its last turn (ask the agent what it last
said), since a finish is a kill with no close. Under nineteen in twenty resumed, parking waits for the neutral context. Resumed but the cache missed inside its time
to live: add a grace equal to the adapter's declared cache life, as a bound, and nothing else changes.
The measuring tests are `RealAgentTests.Claude_resumed_after_its_process_ends_hits_the_cache_and_recalls_its_last_turn` and its Codex twin: set `DAORIS_REAL_AGENTS=1`, `DAORIS_HOME` and optionally `DAORIS_FLIP6_N` (default 3 Claude, 1 Codex) for the process, and read the `flip6` summary line.

It retires by a revert: a part ended `Parked` reads to the old code as a line with no part, which holds until a hand-over.

## 7. Decided here, with why

- **Park at the settle, at once.** One site, no number; the waits are long and the memory is wanted then.
- **Parking is a part's end.** One fact that exists; the conversation and account are the part's own.
- **The wake is the place walk.** The account judged is the account opened, and a known limit is not started into.
- **Any held word wakes**, as any held word resumes an idle part today. Only a stopped turn waits for root alone.
- **Turns in a row share a process.** A word held at the turn's end goes at once; nothing is parked to be woken.
- **The finish as it is.** A settled turn's process is ended as a hand-over ends it; flip 6, at the owner's next real run, measures whether that loses a conversation.

## 8. Rejected

- **An idle span, fixed or learned.** A tuned number, a timer per session and both paths kept, to save seconds.
- **The cache's time to live as the idle bound.** It bounds what a resume saves, not what a process holds. Kept as the fallback above.
- **Parking only under pressure** (when a session ask waits). The scheduler would have to ask lines to yield: a second direction between them, for the same end.
- **A `Parked` fact, or an open part with no process.** Two new states beside "a part is one process life".
- **Parking inside a turn** (cancel at a role's question, tell the answer as a word). A permission cannot be granted to a call that was cancelled, and the wait is ten minutes.
- **Waking a parked session to tell it its landing passed.** A turn for no work.
- **Close the agent's input and wait before ending it.** No evidence a settled turn's conversation is lost; flip 6 says.
- **A compact hand-over or Daoris's own context here.** The route's later items; this slice resumes the agent's own conversation.

## 9. Risks

- **A resume is slower than a say.** Each word to a resting session waits for a start; with a busy machine, for a ticket. The row says which.
- **A resume may miss the maker's cache** if a new process changes the prefix (the agent's own opening context, the served tools' order). Flip 6 reads it; the tools are constants in a fixed order (`Line.cs:62-94`).
- **Tokens reported after a quiet end** (`Line.cs:305`) are lost if they come after the park. The part's end takes what has come (`:281`).
- **A quiet end is not the agent's end.** Codex says no end; the door takes 60 s of quiet as one while its prompt may still run. Parking there would end the agent mid-work, so a
  quiet end settles without parking and its process stays until the next word or a move.
- **A finish is a kill with no close.** The process tree is ended at the settle; a resume may lose the turn the agent had not yet written down. Flip 6 checks it.
- **A held word taken back while the wake waits** leaves a place wait with nothing to tell: the walk must end it, not open an empty part.
- **Actors and part rows grow by one per wake.**

## 10. Questions for the owner

None. At once against a grace is decided by the standing rules (no fixed numbers, measured room, saving tokens), and 挂起 for "parked" is a catalogue word slice 11 may change.

## As built

- **Where it parks.** `SettleAsync` writes `Settled`, then parks when the decision was `Wait` or `Ask` and the part is idle (`Line.ParkAsync`: `PartEnded(part, "Parked")`, the part marked superseded so what its ending process says is no turn's end, then `Run.FinishAsync`). `MoveAsync` parks an idle part first, so a hand-over's `first:`/`EndOld` are gone.
- **A restart finds an idle open part ended `Parked`, not `Lost`** (the note said `Lost`, resumed once): a part whose turn had settled has nothing to resume, so no restart turn is told; a part mid-turn, or whose ended turn was not yet decided, is still `Lost` and told the restart words.
- **The own-holder exemption is deleted** (`Scheduler.Against`, after the wide review): a reader's holder is `{session}:{role}`, never its builder's, so it never matched, and after
  parking no part asks while the one before it holds a place.
- **Fixed after the wide review.**
  - *A parked line takes its copy back.* A restart frees every held slot, and a parked line with no word never reaches the restart's recovery. Every part opens through
    `OpenPartAsync` and the unchanged check reads the copy, so the line takes it again once, at its resume and outside its gate (`Line.Retake`; a take can wait in the keeper's queue for
    minutes): until it ends a part that needs the copy waits the way a ticket waits and the take's end looks again, and a finish waits for that take alone, outside the gate. A take that fails is a fault, and the fault's timer looks again and takes it again (no supervisor is asked for it: a failing take is the drive's or git's, shown as the fault's words); a finish while it has failed is refused with words. A line the take finds over returns what it took.
  - *A restart that finds a turn ended and not settled* (killed between `TurnEnded` and `Settled`) ends that part `Lost`, not `Parked`: it resumes, so its turn is decided.
  - *Finish wakes a parked line*: its words are a held word like any other.
  - *Only a turn end the agent reported parks.* A turn the quiet bound ended (`TurnEnded.Quiet`, Codex) settles and keeps its process.
  - *A word taken back while its wake waits at a limit* clears the line's wait for a place in the fold, so the row and the stall see a parked line.
  - *Words told to a part whose run ended at its open* (`Run.Ended`, a resume refused) stay held: the briefed part after it is told them, and nothing it never took is carried as told.
  - *No part opens for a session that exited*, whatever asks for it (a word, a hand-over), as the look already held.
  - *A word marked `Sending` runs nothing until its part opens*: a kill between leaves a parked line idle, not running.
  - *Accepted:* an idle part whose settle faulted is no longer watched for an exit; the fault's timer bounds it (1, 4, 16 minutes).
- **The wait on an asked part** comes from `Line.AskedOf` (Work's parts the line asked and has not heard), passed to the row as the reader of a limit is; `AtLimit` reads a `Parked` last part as it reads a `Limit` one. A word taken back while its wake waits leaves the line parked with nothing to tell (the walk returns, and the fold clears its wait for a place).
- **The exit watch is gone** after tracing it: a say to a run whose agent exited fails its request with the exit (`LinePeer.RequestAsync`), `AcpDoor.Turn` reads it and ends the run, so nothing was lost; the Agents test now says that.
- **Flip 6 is not measured here** (steward's decision: it spends the owner's model usage). It is measured at the owner's next real run, before this ships to an install; if resumes miss the cache, a grace before parking is added.
- **Size.** Lines production +42 (3,061), tests +308 (3,500: the seven-behaviour file, the review's eight, and the existing tests that now see a part per wake); Agents production
  -7 (3,300: `Run.Ended` and `TurnEnded.Quiet` came back after the review), tests +1; Kernel production -3 (2,514, the exemption gone).

**Flip 6, measured (2026-12-05, the owner's go-ahead):**
- Each run ended an agent's process as parking does (a finish at the settle, a kill), then resumed its conversation on the same account and asked for a word told before.
- Claude Code (a Daoris account home, `DAORIS_FLIP6_CLAUDE_HOME`): 3 of 3 recalled the word. The resumed turn's cache share was 76 to 100% (about 44 to 58k of 58k tokens read from cache).
- Codex (the machine's own sign-in): 1 of 1 recalled the word, with a 99% cache share.
- So a park loses no turn, and its resume reads the maker's cache. No grace is added before parking; the at-once park stands.
