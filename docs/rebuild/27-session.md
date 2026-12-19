# Session: the session is the task (kernel route, slice 6)

> **History (2026-12-19).** The old design of one id per piece of work, whose code is not in the solution. Current truth: [note 41](41-runtime.md).

Read at 34e9130; nothing built or run. Purpose: one piece of work is one record with one id. Today it is an ask, a
quest, a line and a run, whose ids are one string spelled three ways: a line's id is its quest's (`Lines/Lines.cs:127`,
`:188`), its branch is too (`:179`), and a run's is a hash of it (`Delivery/Delivery.cs:94`).

## Where the comparison's slice 6 is wrong against the code

- **"Said and Opened" is one fact short.** The exit has three readers outside the session's log: the part's reply
  (`Work/Work.cs:176-182`), the thread's progress (`WorkRows.cs:65`) and the restart of a start cut short
  (`Work.cs:353`, `Host/Units.cs:98`). The ledger keeps `said`, `opened`, `exited`, as the comparison's own map row says.
- **`Taken` goes only by half.** Its copy half goes (`CopyId`, `CopyPath`, `Quest`). Repo, branch and line stay as the
  act's opening fact: about thirty reads of `run.Taken.Repo` and `.Line` need them, and the judge is pure over the log.
- **`Return` does not stay.** Its one job is returning the builder's copy (`Delivery.cs:271-277`). Once the session
  holds its copy there is nothing to return: `Step.Return`, `Returned` and `Freed` go with `Build`.
- **`Request` never gained an asking session** (`Kernel/Due.cs:4`). After (a) it needs none: the asking session is the
  asker's `Actor.Session`.
- **A published quest nobody took is never restarted** (only `Phase.Taken` is, `Units.cs:98`): a host that ends between
  `PublishAsync` and `TakeAsync` on the path with no intake (`Verbs.cs:144`) leaves it "waiting for someone to take it"
  for good. (b) closes this by deleting the take.
- **`Requirement` is dead weight.** The one caller passes the words themselves and no `Shows` (`Verbs.cs:144`).

## 1. What a session is

`SessionId(string Value)` in `Kernel/Identities.cs`, minted `s-<8 hex>` by Work when it writes `opened`. It names
everything the session owns:

| Owned | Where | Key |
|---|---|---|
| its record: words, title, brief, repository, who asked | Work's ledger, `opened` | the id |
| its line of parts, words, turns | `sessions/<id>.jsonl` (today `lines/<quest>.jsonl`) | the id |
| its copy | Copies' lease, holder the id (today the run's, `Delivery.cs:97`), branch the id | the id |
| its asks | Work's `Question`, subject the id, behind a bus request | the id |
| the parts it asked | `opened` facts whose `From` is the id, each with a `part` request | the child's id |
| its landing | `landings/<id>.jsonl` (today `runs/run-<hash>.jsonl`) | the id |

**`Actor.Session` is the same id.** Today a part's `Session` is its first part's actor id (`Actors.cs:67`) and the line
is a second field, `Actor.Line` (`Line.cs:213`): two spellings of "which session". `ActorScope.Line` becomes
`ActorScope.Session`; an actor minted with it has that `Session`, and any other actor's is its own id. `Actor.Line` and
`Mint`'s `inheritSession` flag go (its one true caller is `Line.cs:213`): a hand-over part is minted with the same
scope, and a helper (slice 10) with its parent's. `InSession => Session != Id` replaces the `Line: not null` reads
(`Work.cs:107`, `Actors.cs:103`). The session's two asking jobs (`Asking.cs:172`, `Reviews.cs:22`, which passes a run id
as a line today) carry it too; they only ask. A reader or holder is minted with no scope session, so it is its own
(`DeliveryProve.cs:130`, `HolderRunner.cs:87`), and `Separation.Allows` is unchanged.

**Root’s words open one.** Until slice 7 the door is still `Verbs.cs:139` and `Intake`: `SayAsync(words, by)`
writes `said`; `OpenAsync(said, repo, title, brief)` (since slice 7, `Work.PartAsync`) writes `opened` with a new id; the host hands it to
`SessionManager.StartAsync(session)`, which takes the copy and writes its first fact. No take stands between.

## 2. The map

| Today | Becomes | Act |
|---|---|---|
| `QuestId`, `RunId` (`Identities.cs:6-7`), `LineId` (`Lines/Contract.cs:11`) | `SessionId` | merge (a) |
| `Actor.Line`, `inheritSession` (`Actors.cs:8`, `:11`, `:23`, `:67`) | `Actor.Session` | merge (a) |
| `MakersOfRun` (`Lines.cs:230`, `Units.cs:70`) | `MakersOf` | delete (a) |
| `Started.Quest`, `.Run`, `.Branch` (`Lines/Facts.cs:44`) | the log's name | delete (a) |
| `AskFact`, `AskState`, `AskId` (`Ledger.cs:7`, `:12`, `Contracts.cs:17`) | `Said(Id, Words, By)` | rename (b) |
| `Requirement`, `Briefed`, the `need` rows (`Contracts.cs:19`, `Ledger.cs:91`, `WorkRows.cs:228-249`) | nothing | delete (b) |
| `QuestFact`, `QuestState` (`Ledger.cs:9`, `:13`) | `Opened(Session, Said, Repo, Title, Brief, From?)` and `Exited(Session, Landed?, Reason?)` | merge (b) |
| `Phase`, `taken`, `Ledger.TakeAsync`, `IWork.TakeAsync`, `SessionManager.Taker`, `Work.Held` (`Ledger.cs:5`, `:94`, `Contracts.cs:63`, `Lines.cs:117`, `Work.cs:353`) | open is "opened, not exited" | delete (b) |
| `Closing`, `BoundWitness`, `CloseAsync` (`Contracts.cs:28-33`, `Identities.cs:13`, `Work.cs:188`) | `ExitAsync(session, landed line@tip, or reason, or neither)` | merge (b) |
| two logs, two locks, the version sum (`Ledger.cs:23-24`, `:38-45`) | one log, `ledger.jsonl` | merge (b) |
| `Started.Title`, `.Brief`, `.AskWords` | read from `Opened`, handed to the line once | delete (b) |
| `QuestOf`, `PartOf` (gone in slice 7), `PartsOf`, `AskPartAsync` (since slice 7, `PartAsync`), `ReplyAsync` (`Contracts.cs:46-58`) | the same over `SessionId` | keep |
| lane (the old product's `AskPage.cs:53-69`, `Shape.Lane`, long gone) | a session row under its repository | rename (b) |
| `IDelivery.StartAsync`, `SubmitAsync` (`Delivery/Contract.cs:22-24`) | `LandAsync(session, repo, branch, commit)` | merge (c) |
| `Taken` (`Delivery/Facts.cs:21`) | `Land(Repo, Branch, Line)`, written at the first candidate | shrink (c) |
| `Step.Build`, `Step.Return`, `Returned`, `Freed`, `ReturnAsync` (`Contract.cs:12`, `Judgement.cs:11-15`, `Facts.cs:35`, `Delivery.cs:271`) | steps `Prove`, `Land`; ends `Landed`, `Red`, `Stopped` | delete (c) |
| `SessionManager.TakenAsync`, `retaken`, `ReturnRetakenAsync` (`Lines.cs:243`, `Line.cs:53`, `:710`) | the session takes and returns its own copy | delete (c) |
| `IDelivery.CheckAsync` reading `Taken.CopyPath` (`DeliveryChecks.cs:34`) | the caller passes its copy's path | keep (c) |
| `Watch`, `Candidate`, `Requested`, `Red`, `Deciding`, `Routed`, `Landed`, `Stopped` | the land act's own record | keep |

After (c), "line" in code means only a repository's line (`declaration.Line`), never a session.

## 3. The landings

Four, not three. Each lands on its own.

**(0) CHECKSLINES1, first** (Lines, Work). See section 4. It deletes two `IWork` members before (a) renames them and
(b) rewrites the contract.

**(a) One id** (Kernel, and every unit by name). `SessionId` replaces the three id types (about 190 mentions in 31
files); `Delivery.StartAsync(session, repo)` names its log by the id, with no hash; the copy's holder and branch are the
id; the actor change of section 1. Folders become `sessions/` and `landings/`. **Deletes:** `QuestId`, `RunId`,
`LineId`, `Actor.Line`, `inheritSession`, `MakersOfRun` and its late wiring, three `Started` fields. Not here: the names
of the unit and its classes (`Lines`, `Line`). That is a rename-only landing after (c), so this diff shows the id alone.

**(b) The ledger** (Work, Lines, Host, Views, Page). One log of `said`, `opened`, `exited`. `ExitAsync` is today's
close: the same landed reference never exits two sessions (`Ledger.cs:117`), the same exit twice is one, a different one
is refused (`Work.cs:167-193`), and it ends the part's request. At its start the host starts every session opened, not
exited, that has no log (in place of `Units.cs:98`). `Intake` stays over the new ledger until slice 7. **Deletes:** the
rows marked (b) above, `need.tsx`, `work.waits.taker` and the `need` words.

**(c) The land act** (Delivery, Lines). `SessionManager.StartAsync` takes the copy itself, on `IDelivery.LineOf(repo)` (new: the
declared line), and writes `Started(Base, CopyId, CopyPath, Agent)`. Each new commit is `LandAsync`; the first writes
`Land`. A session that never commits has no landing log, and `StopAsync` of one is a no-op. A red ends the act for that
candidate; the next commit is the next candidate in the same log. The session returns its copy at its exit and tidies
then (today on `Returned`, `Line.cs:791`). `Watch` stays the one way the session hears its landing. **Deletes:** the
rows marked (c).

(b) and (c) depend only on (a) and may be built side by side; both edit `StartNewAsync` (`Lines.cs:175-189`), so the
second rebases there.

## 4. Where CHECKSLINES1 fits

Before (a), as landing (0). Delivery hears a question by the bus request Work opens for it (`Reviews.cs:36-37`,
`Question.Reviewed`, `Questions.cs:135`); Lines, the panel and intake hear by `AnsweredAsync` and write a receipt with
`TakeAnswerAsync`. One way:

- Every question opens its `review` request; `Question.Reviewed` goes. `IWork.AskAsync(Question, asker)` returns the
  question's id and its request's.
- An asker waits on the request (`Bus.WaitAsync`) and reads outcome, words, who and tier from its `Reply`. It withdraws
  by ending the request, which withdraws the question (`Questions.cs:238-240` does this already). The two fields a reply
  lacks, the catalogue reason and the holder's requests, are read once from the question (`QuestionOf`): its record
  behind the envelope, per the trial's verdict.
- No receipt. Lines' `Requested` gains the request's id, as Delivery's has (`Delivery/Facts.cs:26`), so after a kill the
  line reads the reply again and its own `Replied` says whether it acted. The same key asked again finds the question
  only while it is open.
- Sites: `Asking.cs:155-166`, `:196-198`; `RoleAsk.cs:34-36`; `Line.cs:322-332` (`TakeOwedAsync`, `Owed`), `:590`,
  `:895`; `Panel.cs:65`, `:78`, `:89`; `Intake.cs:82`, `:86`, `:91` (three lines: "untaken" becomes "unanswered";
  its publishing is already idempotent).
- **Deletes:** `IWork.AnsweredAsync` and `TakeAnswerAsync` (`Contracts.cs:80-83`), `Questions.AnsweredAsync`
  (`Questions.cs:315-325`), the receipt half of `Questions.TakeAsync`, `Reviewed`, `TakeOwedAsync`, `State.Owed`.

## 5. Stored data

No reader, converter or guard for an earlier shape (compatible-builds). At each landing the stores below are purged;
an older build over a purged home is not supported.

| Landing | Store | Change |
|---|---|---|
| (0) | Work's question log | `taken` means withdrawn only; every question has a request |
| (0) | a line's log | `requested` gains `request` |
| (a) | `actors.jsonl` | `minted` loses `line`; a session actor's `session` is `s-…` |
| (a) | `lines/<quest>.jsonl` | `sessions/<id>.jsonl`; `started` loses `quest`, `run`, `branch` |
| (a) | `runs/run-<hash>.jsonl` | `landings/<id>.jsonl` |
| (b) | `asks.jsonl`, `quests.jsonl` | one `ledger.jsonl`: `said`, `opened`, `exited` |
| (b) | a session's log | `started` loses `title`, `brief`, `askWords` (built in the word clean-up after (c): see the as-built paragraph) |
| (c) | a landing's log | first fact `land {repo, branch, line}`; no `taken`, no `returned` |

**What an old home loses (landing (a), as built):** every line's story (`lines/lines/`) and every landing record (`delivery/runs/runs/`), which nothing reads
and which stay on disk for the developer to delete. Its branches
keep their commits in the repository, and Copies frees the slots of a host that ended (`Line.cs:697`). Rules, seats,
accounts, repositories and plugins are untouched. Root says the words again. Land with no session in flight.

**What an old home loses (landing (b), as built):** Work's ledger. Between (a) and (b) its asks and quests (ids `q-…`) were still read and a taken one started
again as a new session; (b) reads neither `asks.jsonl` nor `quests.jsonl`, so every ask, every quest (taken ones included) and the asks page's rows of them are
gone, so the host's start restarts no session of an old home. `SessionManager.Restore` asks the ledger once: a line in flight in an (a)-era home has no open session in the new ledger, so it is held, resumed by nothing, and a look of it (a saved timer, an account change) opens nothing (it did fault on its exit, a wait retried every sixteen minutes, until the restart walk asked the ledger once). "Land with no session in flight" is still the guard; an old
home is emptied of in-flight lines first. The old files stay on disk for the developer to delete, and root says the words again.

**Landing (b), as built, and the word clean-up after (c).** (b) left `started` carrying `title`, `brief` and `askWords`, and the lane, row and page ids with their old
names (`lane/…`, `Shape.Lane`, row kind `quest`): only the words changed. The clean-up after (c) finished both. `Started` is `(Repo, Base, CopyId, CopyPath, Agent, Line, Standing)` (a session's line has `Standing` false; a standing line, which has no session, repository or copy, is `docs/rebuild/05-lines.md`'s):
the ledger's `opened` and `said` hold the title, brief and words, and `SessionManager` reads them once into a `SessionWords` (`Work.SessionOf`) that the line is made with, at its
start and at a restart (a log whose session the ledger does not hold is not read). The pure folds are handed them: `Brief.Standing(branch, title)`,
`Brief.Of(state, words, bound)`, `SessionRows.Describe(line, title, state, …)` and `StoryRows.Of(line, title, facts, who, parts)`. The words `quest`, `run` (for a landing) and `lane`
are gone from code, rows and both catalogues: Work's row kind and id prefix are `session`, Delivery's kind is `landing` (`LandingFact`, `LandingState`, `Shape.Landing`),
the asks page's row is `session/<id>` of kind `session` (`Shape.Session`, group `session-group/…`), a landing's card is `landing-card` in the page, and a builder's ask is
asked as `session:<id>`. The rest is as written: the ledger is `said`, `opened`, `exited` in one `ledger.jsonl`; `SessionManager` refuses to start a session that exited (the
take's one other job); `Shape.Need` and the `need` and `proof` rows went with the page's `need.tsx`.

**What an old home loses (the word clean-up, as built):** a pending question's asker `line:<id>` (a question asked since is `session:<id>`); no reader for it. A session
log whose session the ledger lacks (an older home's, from before (b)) is skipped by `SessionManager.Restore`, which reads the ledger once for all of them: the line is not held, not
drawn and not tidied; delete such files by hand (`lines/sessions/`). A session log written since (b), whose `started` still holds the three copies, reads on: the reader
ignores them.

**What an old home loses (landing (c), as built):** a landing log written before it (first fact `taken`, last `returned`) is not read: it has no `land`, so its row is
not drawn and nothing acts on it, and a landing that was still proving is not landed. Delete such files by hand (`delivery/landings/`), as with the earlier ones. A copy
held by an old run is the session's to return, as the holder is the same id. Land with no session in flight.

**As built (c).** `LandAsync` takes `(session, repo, commit)`: the branch is the session's id, so the note's `branch` parameter and `Land`'s `Branch` field are left out.
A declaration refused at the first commit refuses that commit (the session's submit faults and tries again), where it used to hold a run on a requirement nothing
meets; once `Land` is written the line is the one it names. A session's `started` gains `line` (the line its copy was taken on, which its tidy reads); an older session log lacks it and is not read. `Step` is `Prove, Land, Red, Done, Stopped`. Delivery's `LineOf(repo)` is the declared line.

## 6. The window

Only the words this slice makes false; slice 11 redraws the places.

- **(b)** The Asks place stays, and what it lists is what you said. On its page *Requirements* goes; *Lanes, by
  repository* becomes *Sessions, by repository* (各仓库的会话); "{done} of {total} quests closed" becomes "{done} of
  {total} sessions ended" ({total} 个会话中已结束 {done} 个); "No quest yet…" becomes "No session yet…";
  "Waiting for someone to take it" goes. Every *quest* in a refusal or a story is *session*, 任务 becoming 会话
  (`Work/Words.json:11-16`, `Lines/Words.json:90`, `:95`, `:137`, `:147`, `Delivery/Words.json:5`). The composer's verb
  is *Say* (说).
- **(c)** The session's run card loses "Waiting for the builder's commit" (`delivery.waits.builder`): with no commit
  there is no card. A red shows as the landing's end, Red.
- **States** as the naming table has them: Queued (waiting for a copy), Running, Waiting, Done, Gave up, Stopped.
- **For slice 11 to settle:** the Asks place is 请求 today, and the naming table gives 请求 to Request. A thread list
  needs a noun the table lacks; proposed *Said* / 说过的.

## 7. Behaviours to prove (one test each)

- **(0)** A say is heard by its request across a restart, told once with no receipt; a grant waits in memory (a kill ends
  its part, and a question whose asking agent ended with the host is withdrawn at the next start), and a stall's answer is
  never read (the line waits for the holder's turn, and a commit withdraws it). What is heard is what Work recorded: a request
  any other caller ended is no answer, and an answer to a question whose request ended is refused. Only the asking session
  withdraws, and a withdrawn ask ends its request and its question. The panel's round and synthesis are heard, and an asker
  that leaves withdraws them all. An intake answer heard twice publishes once, and a piece answered but not yet routed is
  still in flight.
- **(a)** A part, its hand-over and the session's jobs carry `Session` equal to the id; a reader minted for it does not,
  and Separation refuses the first three. A start heard again is the same session and takes no second copy.
- **(b)** Words open one session (`said`, `opened`), and a restart before its first fact starts it. An exit ends the
  part's request (landed reference, nothing to land, or reason); the same exit twice is one and a different one is
  refused. A cycle is refused before anything is opened (a taken title was too until slice 7: a title may repeat). A thread's row counts its ended sessions.
- **(c)** No commit, no landing log, and stopping such a session returns its copy. A red ends the act and the next
  commit is judged in the same log. The session returns its copy at its exit and retakes it after a restart, and
  Delivery never returns one. `run_check` runs in the path the session passes.

## 8. Rejected

- **Every session a bus request, its exit the reply.** A session root opened has no asker waiting and no honest term;
  the part's week, reopened at each timeout (`Work.cs:146`), would become every session's.
- **The ledger as `said` and `opened` alone.** Three readers need the exit, and Work cannot read Lines.
- **`opened` in the session's own log, Work keeping `said`.** The cycle check and the thread rows would need a port
  from Work into the unit it authorises.
- **`land` as a bus request.** Its reply would need the tip before, moved, review and the catalogue reason: a payload
  one kind uses, the trial's retire criterion, with `Watch` still beside it.
- **`Actor.Session` kept as the first part's actor id beside `SessionId`.** Two names for one session.
- **`Step.Return` kept.** Nothing is left to return.
- **`Taken` kept whole, the run still taking the copy.** The session would own everything but its working copy.
- **The unit renamed in (a).** It hides the id change.
- **A converter for old ledgers and logs.** Compatible-builds; the only homes are the developers'.
- **`Requirement` kept "for later".** Nothing writes a second one.

## 9. Risks, and retiring a landing

- **(a) is wide** and collides with any branch in flight: land it at idle. Retire by reverting; the stores purge again.
- **Session-scoped jobs now share the session.** A reader given the scope by mistake could never answer, so every
  check would go to root: wrong, but toward root. Test (a) holds it.
- **(b)'s restart rule** starts a session whose log alone was lost. `StartPart` bounds it: four tries, then it exits as
  given up (`Lines.cs:135-160`).
- **The exit is written twice** (Work's `exited`, the session's `Closed`). Work's first, as today (`Line.cs:813`,
  `:817`); the look redoes the second after a kill (`:928`).
- **(c) moves the lease.** A kill, or a fault, between the take and `Started` leaves a lease held by the id; the next start in the same process takes it again: Copies gives a holder that takes
  the same branch the slot it holds, never a second. After a restart Copies has freed the slot, and the line takes a copy again. Proved by the retried-start test.
- **Intake is edited in (0) and (b) and deleted in slice 7.** Kept to the lines named; if either grows past that, slice
  7 goes first.
- **Size** is a signal. Expected: Work and Delivery smaller, Lines about level (it gains the copy, loses the receipts),
  Kernel smaller. Each ceiling is set to the measure at its landing.
- **Each landing retires alone:** (0) restores two `IWork` members; (a) is a revert; without (b) the product runs with
  quests keyed by `SessionId`; without (c) the run still takes the copy. None leaves a half-state in a store, since each
  purges what it reshapes.
- **A line's said word is stored under its speaker's actor id** (`Said.By`; a word of Daoris's own stays `lines` or `delivery`), where it was stored under the speaker's name (`root`, a role). By `compatible-builds` nothing reads the old: a line an earlier build wrote loses the speaker of its queued words (an old word names no actor of this home, so the story words it `actor.unknown`, the brief says `someone says:`, and only a holder of `interrupt` acts on it), and a line stopped before keeps its older wording, the actor's name untranslated. No reader, no migration.
