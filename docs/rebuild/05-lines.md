# Wave 3: unit 5 (Lines)

Purpose: carry one quest's work across agent sessions (parts): start the builder on the session's own copy, hand it what it must
know, submit its commit, bring a red's findings back to it, keep every word until a turn takes it, move it at a limit,
hand it to another agent, and pick it up after a restart. Ceiling: see `tools/units.json` (3,341 / 4,089 lines at the last measure), the tests raised by the measured 68 over the 2,100 the M1 pass set,
for the one ruler's recogniser (D391): each way past it a review found is a case that must reach root; and by the measured 39
of Daoris's own tools' one test (every part served them, each call a row, a place beyond the copy and an undeclared check refused) and 18 of
the review's (a part that reports a read-only mode may not write). Tests at most 1.23
of production. The tests rose again by the measured 94 of the flow the second M2 run found and its review (root’s stop of a run, an ask that changes
nothing, a part once its line is Done, a stopped line's tidy), three tests that each hold a whole line; and by the measured 17 of the second M2 run's words and their review (the access line's mode in words with the agent's id under it, a card's evidence decoded but hiding nothing, a shell argv shown as its script, a moved gate's relay worded).
Builders read this note and `05-lines-harvest.md`.

## What stays from the old rules (the harvest has the sources)

- A line is one quest's work; each part is one agent conversation, resumed only by the id kept from the wire; a part left
  is never resumed again, going back opens a new part. The old part ends before the new one opens. A builder with nothing to do holds no process: its part ends `Parked` at the
  turn's settle, and a word opens a new part in the same conversation (`31-parking.md`, D404).
- One pure decision answers every trigger (a word kept, a turn's end, a limit, a red, a restart, a hand-over): resume,
  new part, wait (until when, why) or hold (why). It never walks accounts itself: it reads Agents' choice as handed. A walk
  happens once: the account judged is the account opened.
- Moves only at a turn's end, never mid-turn; an account root picked is never moved off; a limit waits for the
  earliest ready account, computed, never stored; transient failures retry in the same conversation (1, 2, 4, 8, 16
  minutes) with no move. A part that could not open for want of an account of its agent opens when one is ready, whatever its retry says: an account's change is the signal it waited for.
- A word is kept on the line before anyone is told it was said, and delivered once: at the next turn's end (ordinary) or
  by stopping the turn first (now, root only). A red's findings and any agent's answer are ordinary. Nothing an
  agent says starts, reopens or extends a line by itself; an answer may take a line on at most twice in a row.
- A new part is told a brief: a pure function of the line's facts, no model, opening by saying it is not the agent's
  memory: the ask as written, the session's brief, each earlier part's last message, the last red's
  findings, the copy's uncommitted paths and commits, and what was left out. Bound by weight (a Han, kana or Hangul
  character weighs 3), oldest turns cut first, the cut said. Never handed: thoughts, tool output (but the last red's,
  bounded), a model's summary, an account's name. The first prompt fits 32,767 characters; past 30,000 the brief goes to a
  file the prompt names.
- A line's look (at the start, and each time its timer on the bus wakes it, D387) never reads a tree, asks a check, makes a model call or
  probes an account; decisions that must outlive a look live in the line's facts, and what is due at a time is a bus timer, kept across a
  restart.

## The contract

```csharp
// A line is named by its session's id (`SessionId`, Kernel, minted `s-<8 hex>` by Work): its log is `sessions/<id>.jsonl`, its branch and its copy's holder are the id.
public enum Level { Ordinary, Now }

public sealed class SessionManager : IDisposable   // the unit itself: there is no interface over it, its one consumer is the host
{
    Task<SessionId> StartAsync(SessionId session, RepoId repo, CancellationToken ct);   // takes the session and its own copy, opens the builder
    Task SayAsync(SessionId line, string words, Level level, string by, CancellationToken ct);
    Task HandOverAsync(SessionId line, AgentId agent, string by, CancellationToken ct);   // the next part on another agent, briefed
    Task StopAsync(SessionId line, string reason, CancellationToken ct);
    Task<SessionId> StandAsync(StandingSession spec, CancellationToken ct);   // a conversation with no delivery: stands it (no part: its first word opens one, briefed), or resumes it from its log (below)
    Task TellAsync(SessionId line, string key, string words, CancellationToken ct);   // a word of Daoris's own, kept once under its key; a parked line wakes to it
    (int Word, string Words)? LastWord(SessionId line);                            // the newest word that is not Daoris's own
    bool Knows(string id);                                                         // whether the home has a log for the line (a standing line stood before is not new)
    event Action? Moved;                                                           // after each change of a line: what is wired to it reads cheaply and does nothing long
    IRowSource Rows { get; }                                                       // kind `line`, its parts as children, and kind `fact` rows about it
}
```

## Inside

- **Two pieces, two reasons to change.** A line is two pieces. `Session` is the conversation: its parts and pump, the words said and queued, parking and resume, moves at a limit, the scheduler's
  ask, the asks and answers of its builder, and the look and fault timer that repair what a failure left. `SessionDelivery`, which the line holds, is the delivery of a builder's work: the copy (its
  take, retake and return), the head submitted to Delivery, the watch of the landing, the landed exit, the tidy, the stop and finish exits, and the tools that act on the copy (`done`, `OwnTools`). The line
  calls into its delivery (submit the head, hold the copy, release; the delivery returns the copy itself) and the delivery calls back into the line (a fact, a held word, the end of the part, a fault).
  A builder's line holds a delivery; a standing line holds none (`Line.Delivery` is null, and the three places that asked the delivery ask it through `CopyHeld`, `SubmitAsync` and `Delivered`).
- **A line's kind.** What differs between a builder's line and a standing one is one internal record, `SessionKind`, made when the line is made (`SessionKind.Builder` from its copy and session, `SessionKind.Of(StandingSession)`) and
  taken by the `Session` constructor: the role, the folder, the tools, the brief, the commit identity (the folder and the commit identity are read live from the delivery's copy, which a retake may put at another path), the repository (none for a standing line), the seat and the place its asks sit at, the card's name, whether the line
  opens at a look or at its first word, asks other repositories' parts, exits with its Work session, takes the machine's admission, keeps every message, is told the place root looks at, and its delivery (none for a standing line). `Session`, `Asking` and
  `SessionManager` consult it and never branch on the kind; adding a difference adds a field. It is derived, never stored: `Started.Standing` is the one persisted mark (a restart skips a standing log), and the pure judges and rows
  that read a state (`SessionState.Owes`, the decider, the rows' acts and titles, the story's window) keep reading it.
- **Standing lines.** A line with a conversation and no delivery (the assistant's, D405): `SessionManager.StandAsync(StandingSession)`. It has no repository, copy, landing or Work ledger
  session (D401 rejected a ledger session for her): it is named by the id its owner gives, which is its log's name (`sessions/<id>.jsonl`), and nothing but that log records it, so Work's ledger,
  `Restore` (which skips a standing log) and the exit (its kind never exits with a session) do not know it. Its owner gives, at every start, what the line does not store: its role (the seat that casts its
  agent, model and effort, the scheduler's role, the actor's scope), its working folder, the tools each part is served (as that part's actor; a builder's `ask`, `ask_part`, `say`, `done`
  and git tools are not served), and the brief a part with no memory of the line opens on. Its place is the machine. Its kind is read by the pure judges and rows from `Started.Standing`: the decider
  (`SessionState.Owes`: no commit is owed, so a turn's end nudges and asks no one, and an idle part parks), `StandAsync` and `Restore`, the brief (no ask), and the rows (no *Finish* or *Stop*, no `repo` fact; *Stop turn*,
  words queued, withdrawn, reworded and sent now, limits, moves, parking, resume and the scheduler's wait are the builder line's own pieces). A restart resumes it where a turn was cut when its owner stands it again.
  Every message is kept as a `Spoke(part, text, rest)` fact, written as the message ends (a call, the turn's end, a stop or a limit cuts it), its text bounded as a turn's last message is (4,000, the whole in a file
  beyond it, in `sessions/<id>.spoke-<guid>.txt`, which the fact names relative to the line's folder; the file stays with the line's log, and a standing line has no end, so nothing else removes it); its tier is the part's `PartTier` that
  the agent reports at the turn's end, which each message's row reads (the first one after it in its turn; a message a stop, a limit or a restart cut has none reported, and its row says so, never an earlier turn's). The turn's end writes no row of its own (it repeats the last
  message); a long life shows the newest 200 messages as rows and the line's row counts the earlier (`spoke-earlier`); the fold carries a count of them, never their text, so a fold costs no more for what was said. **A long life costs no more per change.** The log is read once, at the line's first look; every fact written after is folded onto the state kept (`SessionState.Step`, of which `SessionState.Of` is the aggregate), and `Facts()` is the kept list, so a change reads no log and walks no history. The story is built from the newest 200 messages on (`StoryRows.Window`, found from the end) and the calls from the end of the log (`Newest`), the part names read from the fold, so the rows too cost what the window holds, never what was said. What the state still grows by is one small record for each word, part and turn.
  A standing line's row is the owner's main session: class `main`, its title a catalogue key (the owner gives `StandingSession.Title` as the key), the cast of its newest part as its detail, and a `say` on it answers `Made`, `session/<id>`. Its owner tells it words of Daoris's own with `TellAsync` (a note of an end, keyed by the session: read again it tells nothing, and a parked line wakes to it once), reads root's newest word with `LastWord`, and `Knows` tells a new line from one stood before.
  A standing line opens no part when stood: its first word (a word said, or one told) opens the first, with its brief before that word, so no turn is spent before anyone speaks, a look opens none, and a fresh home with no account shows no wait for one. Its asks (a permission ask, a stall's or a failed open's question to the supervisor) are judged at the machine and for its role (the actor's scope carries the role; the act has no repository), never at a repository of no name; `Started.Standing` is the one source of the kind (`StandAsync` writes it, refuses a log whose first fact is not a standing `Started`, and writes it once for two concurrent stands of an id).

- **Facts.** A fact log per line (the kernel's): `Started(…, standing)`, `Spoke(part, text, rest)` (a standing line's every message), `PartOpened(agent, account, conversation, why, access, mode, preAllowed)` (the mode the agent reported once open,
  and `PartMode(part, access, mode, preAllowed)` for one it reports later), `PartNoted(part, key)` (a run's `Notice`, a step of the story in the reader's language), `Said(words, level, by)`,
  `Delivered(said)`, `TurnEnded(part, used)` (its last message built from the message chunks of the turn's last message, bounded, the whole spilled to a file past
  the bound, which the brief names and a row shows as an ellipsis; a turn that says nothing has none), `SaidDone(why)` (the builder's `done`), `LandedFiles(commit, message, files)` (what the landing brought, read
  from the commits, the line before it landed to after, in Lines' own record), `Tidied(kept)` (the line returned its copy at its landing or its stop, what Daoris made for it was removed, and the branches that stay),
  `PartEnded(part, kind, used)`, `Submitted(commit)`, `Moved(why)`, `Stopped(reason, said, unchanged)` (`used` is what the agent
  reported its turn spent, in Lines' own `Spent` record mapped at the part's pump, so a name changed in Agents never changes a stored fact); for a queued word root takes back,
  changes or sends now, `Withdrawn(word)`, `Reworded(word, words)` and `Hastened(word)` (one fact raises it to `now`, under the gate hold the decision runs in); and
 root’s acts, each recorded with their actor: `Finishing(word, by)` (Daoris's words to wrap up, a held word like any other: told at a running turn's end, and a parked line wakes for them) and
  `TurnStopped(part, by)` (the part's turn is cancelled and nothing is told: the line waits for root’s next word, which goes on in the same conversation; a
  word of anyone else is held, and the stopped turn counts toward no streak). Daoris's words to an agent are never kept as root’s.
- **Start.** No take: the session is open in Work's ledger from its `opened` fact (a start of one that exited is refused); the line's own copy (`ICopies.TakeAsync` on the line `IDelivery.LineOf` names, holder and branch the id; Delivery has no part in it); the builder from the `builder` role's casting (Work, the one name `CastRoles.Builder`), in the harness mode its row names (`own`, setting none, unless it says `full` or `ask`; picked in set-up and Settings' *Roles*, a change applies from the
  next part)
  and Agents' account choice; the first prompt is the standing words (the session, the copy's branch,
  "commit your work on this branch and end your turn when it is ready"; no commit trailer, the repository's own brief and the agent's harness say that) and the brief. A start heard again
  is the line there is (or the start in flight), and one opened and not exited whose line never began is started; a start runs for the
  unit's life, the caller's token ending only its own wait.
- **Permission asks.** An ask the builder's harness raises (`ask` and `own` whenever their harness asks; `full` never) is
  lowered by `Patterns` to argv, a simple command each (a shell tool's text by its shell's recogniser, only in Codex's literal
  subset; its own argv only as exactly a shell and its script; a known file tool and the places it names; any other tool, its
  name and its arguments; a tool with no name, nothing), placed from the directory the ask says (one outside the copy matching
  nothing, none placing only whole paths), and put to Work's one ruler for commands for the `builder` role at the line's place
  (`06-work.md`, D391): there is no second ruler, no kind a command is classed into. Rules that allow every part pass it at
  once, with nobody asked, counted by its tool on the session's Decisions pane; a part a rule gives a role puts it to that role's
  holder; a part no rule matches, or an ask that could not be lowered, is root’s, on a card that offers a rule a part, its
  pattern prefilled with Claude Code's narrow suggestion. An answer allows the ask once, never for the run. What it asks to run is shown decoded (`Patterns.Readable`, `09-rows.md`), and in a holder's prompt it stands between two fence lines made fresh for the ask, named as the agent's words, so none of it can pose as Daoris's own line.
- **Daoris's own tools** (`OwnTools`, root 2026-12-02: "when a class of shell commands turns out to be common, make it an MCP tool"). Every builder
  part is served six beside `ask`, `ask_part`, `say` and `done`, on its own connection, so each passes the permission door unasked as a tool the run serves (D391): they
  put back, as windows that cannot be bent, the shell seeds D391 took out. Each is typed (Agents' `Field`: text, a flag, a number, a list; optional where it
  says), done by Daoris on the line's copy and nowhere else, and shaped after Claude Code's own tools: snake_case fields, an optional `description` the Calls
  row shows first, a description written for the model (what it does; use it instead of the shell; its limits), and refusals and failures as the tool's
  error in a sentence the model can act on (`No check named "x". Declared checks: a, b.`, `"../a" is not a place inside this copy …`).
  - `git_status`, `git_diff { staged?, paths? }`, `git_log { count? (≤ 50, 20 if left out), paths? }`: Copies' git, in-process on the held copy (`ICopies`
    `StatusAsync`, `DiffAsync`, `LogAsync`), opened only where the library can be trusted with it (as a commit is), so no `--no-index` fallback, `--output`,
    external diff or pager exists to be asked for; a path is read by the ruler's own place classifier (`Patterns.Inside`, the one that places a rule's
    `{repo}` token), and one that names no place in the copy (beyond it, `..`, a wildcard, or a path with a part named `.git`, `.claude`, `.codex` or
    `.mcp.json` at any depth) refuses the call with nothing run. Paths reach git taken literally (no pathspec magic).
  - `run_check { name, timeout? }`: a gate the repository declares in its `daoris.json` at the main checkout's committed head (as a landing runs it, never the
    copy's own), by name, through Delivery's gate runner (`CheckAsync`) in the session's copy (the path it passes) with its declared command, once the scheduler admits it (`30-scheduler.md`), the timeout covering the run alone (the answer says how long it waited). It keeps no log (a run's row shows a gate's newest log as its output). Never free text; an
    unknown name is refused naming the declared ones. The command is the repository's, but the code it runs is the copy's, which the builder may have
    changed: the same trust as the gate a landing runs, so it is not confined to the copy.
  - `commit { message }`: Copies' `CommitAsync`, everything changed (changes, deletions, new files not ignored) on the line's branch, in-process with no
    hook, the message as written, by the repository's own identity else Daoris's, never the machine's global one (Copies' `CommitIdentity`); an empty change, a copy off its branch, an open operation or a link is refused. The
    next turn's end submits it as any commit.
  - `run_script { path, timeout? }`: Copies' `ScriptAsync`, a `.ts`/`.mts`/`.cts`/`.js`/`.mjs`/`.cjs` file of the copy, run through the kernel's one bounded
    run with `--permission`, `--allow-fs-read` set to the copy and `--allow-fs-write` to each entry at its top but the places the ruler guards
    (`CopyPaths.Guarded`: `.git`, which would point the git tools at another repository, and `.claude`, `.codex`, `.mcp.json`, where the agent's asks could
    be switched off; Node has no denial, so a script makes no new entry at the copy's top, and a guarded name deeper inside an entry it may write, which no
    harness and no git of the copy reads, is not denied), nothing else allowed, and an environment of exactly PATH and SystemRoot (no `NODE_OPTIONS`).
    Measured on Node 26.13.1 under that alone: a read or write beyond the copy, a child process, a worker, an addon, the inspector, a symbolic link made,
    `process.binding`, `process.report.writeReport`, `v8.writeHeapSnapshot`, `process.loadEnvFile` and `process.chdir` beyond the copy, `module.register`,
    UDP, a named pipe and the network (`net`, `fetch`, `dns`, which Node 26 closes unless `--allow-net` is given; none is) all fail with
    `ERR_ACCESS_DENIED` (an addon `ERR_DLOPEN_DISABLED`). A review found three ways out of that model, and `run_script` passes the door unasked only with
    all three closed:
    1. `node:sqlite` opens and writes a database anywhere, `vacuum into` included: `--no-experimental-sqlite` switches it off.
    2. `process.kill` and `os.setPriority` reach any process of the user (and `process.abort`, `process.execve`, `v8.setFlagsFromString` and
       `module.registerHooks` stay open): a preload (`--import=data:…`) replaces them, `process._kill` and `process.dlopen` with refusals and syncs the
       builtins' named exports (`syncBuiltinESMExports`). What it leaves open, measured: `trace_events` (written to the working directory, which cannot
       leave the copy), reading the environment it was given, `eval`, and type stripping.
    3. The Node is not whatever comes first on a later PATH: Copies resolves it once (the toolchain keeps no Node of its own, so PATH's first, as the agents'
       programs find it), and the preload refuses one older than `LeastNode` (26) from `process.versions.node`, with no second start.
    Node calls its model a seat belt for trusted code, not a sandbox against malicious code, and so does this note: Node checks a path as named, so a
    junction or link already in the copy that leads out would carry a read or a write past it, and no script runs while one stands anywhere in the copy (an
    ignored folder too); a hard link to a file beyond it is not seen. The hard wall is the Docker tight mode.
  - A part whose agent reports a mode that must not write (read-only) may read with the git tools and is refused `commit`, `run_script` and `run_check` at
    the call, with nothing run: the tools are fixed when the part opens, before its agent says the mode it runs in.
  - Bounds, as Claude Code's: `timeout` in milliseconds, 120,000 if left out, at most 600,000 (the tree ended at it); output whole up to 30,000 characters,
    past that a 2,000-character preview with the rest said cut, and a failure its first and last 5,000 characters (`ToolOutput`); a line past 30,000
    characters is said cut and its stream read on, so it never stalls the script (the kernel's one bounded run, which the gates run through too).
  - Rows: each call is a `Called` fact and a row on the session's Decisions pane, as `ask`, `say` and `ask_part` are: the tool, its arguments worded (paths as
    `Patterns.Shown` gives them, relative to the copy or `…/<name>` beyond it), the outcome and the output through the shared path rewrite
    (`CopyPaths.Scrubbed`) folded to the story's bound; a refusal is the row's reason in the catalogue's words (Lines' or the copy's own), and any other
    failure is a row too, its outcome broken and its reason as the agent reads it.
- **Submit.** At each turn's end the line reads the copy's head (Copies gains `HeadOfAsync(copy)`); a commit beyond the
  last submitted is submitted to Delivery. A turn that ends with no new commit while the session has nothing landing gets one
  ordinary word saying the run waits for a commit; after two such turns in a row the line asks the `builder` role's
  supervisor through Work, never waiting silently. Neither comes once the builder said, through its `done` tool, that its ask needs no commit (refused,
  said so, where its copy holds a change, committed or not), until a commit is submitted after all; the line then needs root (`lines.waits.done`: Finish
  ends it). Root’s stop of the run is a red no streak counts: the builder waits for root’s word. The session has nothing landing while nothing is submitted, or once a red about the last submit was said since it (a
  red about a candidate since replaced counts for nothing); where a supervisor was asked, the line waits for its holder's turn (the casting's `turnMinutes`), its
  wake set again at each look and settling (a sooner wake takes the line's one timer), and at its end, with no commit since, it needs root (`lines.waits.stalled`).
- **Reds.** The line reads its run's facts (Delivery's `Watch`); a red's findings become an ordinary word; a parked line
  is woken with them at once. A red on a gate the candidate moved in its own `daoris.json` says that the line's declaration runs it, in the word and in
  the story (`lines.story.red.gate-moved`). Findings past their bound are cut, the whole in a file the word names and the builder's brief keeps; the story row
  shows an ellipsis, never the file. A red is Delivery's `Red` fact, which every end of the act for a candidate writes (a check's or a review's, a check's
  on the merge result, a landing conflict's, a decision's yes), so each is said once. A press that stops the run is such a red (`stopped`), whose findings name who pressed: the story says the run was stopped in the catalogue's words
  (`lines.story.red.stopped`), and what the builder commits next is submitted again. A review's red is marked `:review` in its word's key, so the story names it a review by that mark and never by its name. Only the line's own *Stop* ends the line, its reason the catalogue's and by who pressed
  (`lines.stopped.root`, `lines.stopped.by`).
- **Limits and moves.** A part that ends limited (Agents' `Ended(Limit)`) gets the next part on another ready account of
  the same agent, briefed (carrying the conversation file across accounts is a later member of Agents); none ready → the
  role's next agent, briefed; none → wait for the earliest reset (its timer), or for an account to change (Agents tells the lines of each change). A change also looks again at a line whose ask waits
  for the machine, however it came there (a limit's move, or a parked line's reopen): it was judged on the accounts as they were, and gives up its ask and
  its wait when no account is ready now.
- **Hand-over.** The next part on the named agent, briefed, the same copy; a turn that runs finishes first and its end is settled (head
  read, commit submitted) before the part opens. Refused for the same agent and account, a closed quest, a stopped line, an agent with no
  account. Where no account of the agent is ready the hand-over waits like a limit (woken by its timer at the computed earliest reset, or by any change of an account) and a held
  word meanwhile goes on the agent the line is on (a part still running takes it at its turn's end; a parked line wakes on its own account where one is ready, and waits with the
  hand-over only while none is, the part that opens then told it); a hand-over asked while a limit ends the turn, or while the line waits to be placed, is honoured
  when the next part opens, which is at once where an account of the named agent is ready (root’s *Go on now with…* is such a hand-over), and a line whose
  turn root stopped is handed over at once. An account root picked is never left by a limit or a restart, nor by a hand-over of a caller not holding `operate` (the act a pick is); Lines' own
 hand-overs hold no act, so they never leave it.
- **Parking.** A turn that settles with nothing to tell (`Wait`, the stall `Ask`, a hand-over's `Move`) writes `PartEnded(part, "Parked")`, then finishes its run, and the place goes back; a word held at the
  turn's end is told in the same process. Only the idle open part parks, and only at a turn end the agent reported: an ask to a role and a permission put to root wait inside a running
  turn. A word kept for a parked line, Finish's words included, wakes it through the
  place walk (why `wake`): its own account, ready, resumes the same conversation told the held words alone; a limited account goes through the `Decider`; a refused resume is today's briefed part. A move
  parks an idle part before the next asks for its place. A landing seen while parked, or a session exited, opens nothing. A part opens only on a copy the line holds (one a restart freed
  is taken again), and words told to a part whose run ended at its open stay held for the next. Its row says it is parked and what it waits for (`lines.waits.landing`, `.part`, `.say`,
  `.parked`); a part between turns says `lines.waits.word`.
- **End.** Once a session's exit is in the ledger, `SessionManager.EndOf` says how it ended for whoever asked for it (the assistant's hand-back, D405): landed (its line and full tip), finished with nothing to land, stopped by root, refused at its landing (Delivery's stop, in its own words), given up (another actor's stop, with its reason) or failed (its line never started), with the builder's last message as its closing words. Lines' own stop is told apart by its actor's kind and role (`Job`, `lines`), since its actor is minted again at each start; `EndingTests` holds landed, stopped, given up and refused (before and after a restart).
- **Restart.** At start, each open line whose part's process is gone is read from its facts: a part that was mid-turn, or whose ended turn was not yet decided, ends as lost (an idle one whose turn settled ends parked, and nothing is told until a word comes), the copy (its lease died
  with the host: Copies saved and freed it) is taken again from the line's branch once, at the line's resume and outside its gate (a part that needs it waits until the take ends), and returned by the line when it is over, and the
  conversation of a lost part resumes on its own account with a restart word when the account is ready, else a briefed part opens. A resume the agent
  refuses (lost, gone, not resumable) goes on as a briefed part on root's pick, else a ready account, else its own (the back-off its refused resume left is the conversation's), told what the lost one was told (on a busy machine it waits as any part does; a look that then places the line elsewhere withdraws it, and a part placed on its own account once the back-off ends opens briefed, without the lost words); only a conversation
  held elsewhere waits for the person. A line whose start died before its first part gets its builder then.
- **Failures.** A part that cannot be opened (a move, a restart, a hand-over, the first part) is a `MoveFailed` fact and a wait with its
  reason; its timer tries again after 1, 4, then 16 minutes counted from the last failure, and after the third the `builder` supervisor is asked
  once. Any other failure (a turn's end that could not be settled, a submit, a quest's close, a stopped line's release) is a fault: a wait with
  its reason whose timer looks at the line again 1, 4 and 16 minutes after the fault's own fact, then every 16 (the count starts again once the
  line moves on), and the look does again what was left undone. A failure never leaves the line without a next attempt.
- **Transient failures.** A part that ends `Transient` writes `Retrying(try, at)` (1, 2, 4, 8, 16 minutes after the end, the count reset by
  a turn that ends) and the line waits, Waiting with the time; its timer at `at` opens the next part in the same conversation, on
  its account, told that the request failed and every held word with it (a word said meanwhile is held, so none is lost). Only after the five
  tries are spent does the line wait on the `builder` supervisor, asked once, whose answer wakes the line and is recorded (`Replied`) before the
  line takes it: a yes is another round of five tries; a no, or no answer by its deadline, and where nobody supervises, root sees it
  (NeedsYou), the final exit. A word said after that tries once more, at once. The question is the episode's own (about the part that spent
  the tries): a turn that ends well, or the line's end, takes it, which withdraws it where it is unanswered, so a late answer never reaches the
  next episode.
- **The scheduler's wait (kernel slice 8, landing (b)).** A part that should open asks the scheduler, under the gate, as a `session` of its repository (`Seating(id, repo,
  builder, turn minutes)`), through `IAgents.Admit`, and keeps its one ticket; it never awaits it. Granted, the part opens at once on the line's state then; waiting, it opens nothing,
  and its row is Waiting with the scheduler's words and bound, read live from the ticket (no fact keeps them), ahead of the line's own waits. `SessionManagerOptions.Scheduler`'s change
  wakes each line whose ticket it granted, through its look. A look whose route opened no part withdraws the ticket at its end; a stop, a hand-over (which then looks once, so the
  named agent asks for itself) and the line's end withdraw it at once. A finish while the next part waits and the copy is unchanged ends the line
  Done with nothing to land.
- **Rows.** Kind `line`: Title the quest; State Working (a turn runs), Waiting (on a turn's end, an account's reset, the
  run's next step, the instant in its Deadline), NeedsYou (a question of root’s, a turn they stopped), Done, Failed; Since the moment it came to stand
  where it stands (a word or a tier does not move it). Acts `hand-over:<agent>`, one for each other agent with an account ready now, as the items of one *Hand over* menu (so no act is offered that can only refuse, and no press names an agent of its own), `finish` (until one is held; where the builder said `done` and the line is idle with its copy unchanged, it ends the line Done with
  nothing to land, decided and written in one hold of the gate, the session exited by root’s act, an exit with neither a landed reference nor a reason, its story `lines.story.unchanged`), `stop-turn` (while a turn runs), `stop` (confirm) and,
  where the last part ended at its limit and another account of the agent is ready, `go-on`; that limit wait names the account, its reset as the Deadline (or
  says none is known). The form sends `say` at the turn's end, and its urgent send `say-now` now. A refusal is `lines.refused.<verb>.<reason>`. Children: one
  `part` row each (agent, tier ran, account by its name, started, ended with its kind; what it does now as WaitsOn: thinking, a permission, at
  its limit; a part ended `Parked` is Done; `stop-turn` while it runs; its last message as an `output` row), and beside them a `word` row for each word root has queued (their own,
  ordinary, held: `send-now`, `remove`, `edit`), labelled with what it waits for; Delivery's findings and Daoris's own words to a builder (its supervisor's answer, a part's reply) are never offered: removing one would keep the builder from ever hearing it. A standing line's `ended/` words alone are, each with *Remove* only, titled in the catalogues' words (`SessionState.Told`). In the story a
  word taken back says so, a changed word shows what was told, and root’s presses are window words. Beside them stand `Fact` rows (kind `fact`, about the line by `Subject`, no state mark) for the session's panes: the repository, the access the builder
  runs with (the mode its agent last reported for the part that last opened, named in words by what its asks come to: full, ask, its own, read-only; Codex's own review worded as its
  own, and whether its own settings allow some acts unasked; the agent's own id for the mode only in a row under it) and, once it has landed, where. Each act is a short word with its sentence as the tip (`lines.act.<verb>` and `.tip`), and a
  word Daoris said itself (a nudge, a red gate it passed on, and that a moved gate runs as the line declares it, which the builder is told in English) is worded in the story, not named by its raw author. Words in `src/Daoris.Sessions/Words.json`. Once the line
  landed and its copy is returned it states what landed as kind `change` rows (the commit and each file, as a held copy's), and a story rule names a commit by its short id, the whole
  in its detail. A builder's `say` is its own question to the supervisor (`Asking.TellAsync`, act `line.say`), its words as rows show them (`CopyPaths.Scrubbed`):
  agents' talk while a supervisor holds it, and one nobody answers is, at its exit, root’s card with the words as written. The say's own fact (`Called`) keeps
  the question, so a restart's look waits on it again; the answer comes back to the builder as an ordinary word that does what the card says (a yes goes on, a no
  waits for the next word) and that the story names by who answered, root or the supervisor (`lines.story.heard.*`); then it is taken. A line that lands or
  stops withdraws a say still open, ends its part at once (a turn that runs is stopped) and withdraws each permission ask of its builder still waiting; an ask after
  that is refused unasked, so no card comes from a Done line's part. Once the line has returned its own copy, at its landing or its stop, it has Copies remove what
  Daoris made for it (`TidyAsync`: the proof copy's branch whatever its tip, its own where its work is on the line) and writes `Tidied` with the branches that stay,
  each a fact row saying it is kept and why (`lines.fact.kept`: it holds work not on the line, never lost); a line found over without it is looked at again at a
  restart (it returns its copy and tidies), and only then does a landed one state what landed, so no file is listed twice.

## Behaviours to prove (with the stub agent, scratch repositories, and Work, Delivery and Copies wired)

1. M1's spine: an ask, published as a quest, started as a line: the stub builds and commits, the line submits it, the
   run proves, lands and returns, the quest closes Done.
2. A red's findings reach the builder at its turn's end; its fix is submitted as a new candidate.
3. A turn with no commit gets one word; two in a row ask the supervisor role; nothing waits silently.
4. A limit at a turn's end opens a briefed part on another account of the same agent; the brief holds the ask, the last
   message and the red, and fits its bound.
5. A word said while a turn runs waits for its end and is delivered once; a `now` word stops the turn first.
6. A restart in the middle of a turn resumes the same conversation with a restart word; a restart while parked opens nothing.
7. A standing line (a conversation with no copy, repository or ledger row) runs a turn in its folder with its own tools and owes no commit; a word said mid-turn is a queued word that can be withdrawn and is never said; *Stop turn* cancels the
   turn and nothing restarts until root speaks, then what was kept is answered; at a limit it moves to another ready account briefed with its own brief and what it said; a restart resumes it; its turn waits for the
   machine's place and says why; every message is a fact and a row naming the tier that ran.

## Follow-ups

- A part's end at Done races the landing (the review of the second M2 run, NIT 8): a turn's end that comes as the line closes may still settle once. It is
  older than this flow and left as it is.

## Slices

1. The facts, the decision, start, submit, reds, words, the rows: behaviours 1, 2, 3, 5 (M1 is behaviour 1).
2. Limits, moves, hand-over, restart, the brief's bound: behaviours 4 and 6.
