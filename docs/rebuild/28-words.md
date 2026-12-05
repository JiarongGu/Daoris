# Words: root’s words become sessions one way (kernel route, slice 7)

Read at fd262d3; nothing built or run. Purpose: root’s words reach work by one door with no model in it. Said at a
repository, they open a builder's session there. Said anywhere else, they go to the assistant, a role like any other,
whose asking a repository and whose `configure` the gate decides. Today a second door stands between: an `intake` role's agent reads the
ask, splits it and routes the pieces (`Work/Intake.cs`, 193 lines), while the assistant's own tools act with no
decision at all. Written in the words of the two branches in flight (`Separation.Allows(checker, session)`, `opened`
and `exited` carrying `by`; session and landing for quest, run and lane).

## Where the comparison's slice 7 is wrong against the code

- **"The root-only check at `Pdp.cs`" is gone already.** D397 made it `grant` with a boundary. What is left of it
  is the second half of `Gate.Grants` (`Access/Gate.cs`): a rule of an act that is not held (`land`, `ask.part`,
  `run`, `*`) is for an unrestricted holder alone, because nobody else "holds" one. That residue is what this slice replaces.
- **Her `configure` is not decided today, it is skipped.** `add_repository` and `add_account` call the writers directly
  (`Host/DeskTools.cs`), `sign_in` too, and the set-up presses go straight to the source,
 past the `operate` check Views makes (`ViewService.cs`). `SetupRows` asks for no act.
- **The split has a second root already.** A builder asks another repository for a part (`Lines/Asking.cs`), with
  its cycle check and its reply. Nothing new is needed for a session to split its own work.
- **The fallback already is the design.** With no intake cast, the ask is one session for the named repository, titled
  from its first line, its brief the words (`Intake.cs`). That path stays; the rest of the file goes.
- **A repeated title is refused** (`Work/Ledger.cs`), and only intake's `Unique` (`Intake.cs`) kept root
  from meeting it. With intake gone, root saying the same first line twice would be refused.

## 1. Where a say goes

**At a repository** means the say names a registered repository: the window's composer with its repository picked
(`Host/RootRows.cs`), or the console's `open <repository> <words>`. Nothing guesses a repository from the words.
The pipe stays anonymous and reads rows (`Verbs.cs`); the console has no path to the assistant (`17-assistant.md`,
rejected there).

`Verbs.OpenAsync(repo, words, by)` replaces `AskAsync` (`Verbs.cs`): `Work.SayAsync(words, by)`, then the one
open path of section 3, `Work.PartAsync`, which root passes undecided. It answers `session s-…` at once. No question
is asked and no agent runs before the builder's.

- **Title**: the first line of the words, cut at eighty columns. `Intake.Titled` (`Intake.cs`) moves to
  `Ledger.TitleOf`, unchanged. No model titles it, so no tier is said.
- **Brief**: the words, verbatim. The builder reads the repository; a brief a model wrote was a second telling.
- **A title names nothing; the id does.** The refusal of a title another session holds (`Ledger.cs`) goes, with
  `work.refused.title` and `lines.call.refused.title` (`Asking.cs`). A part asked again is still found by its
  asker, repository and title, under the said it was asked in (`Ledger.cs`); the cycle refusal stays.

**Anywhere else** is the assistant's session, whose say already carries the place
in view (`Agents/Desk.cs`). One line is new: the Home composer sent with the door *Assistant* picked puts its
words to her, where today it is refused (`RootRows.cs`). Her conversation is her standing session, with a
stable id (section 3) and no row in Work's ledger.

## 2. The map

| Today | Becomes | Act |
|---|---|---|
| `Intake`, `Routed`, `Routing`, `Piece`, `Instruction` (`Work/Intake.cs`, whole) | `Verbs.OpenAsync`; the assistant's `open_session` | delete (a) |
| `Units.Intake` and its wiring (`Host/Units.cs`) | `StartLine` alone | delete (a) |
| the `intake` role (`Kernel/Actors.cs`, `Ports.cs`, `Work/HolderRunner.cs`, `SettingRows.cs`, `Work.cs`) | nothing | delete (a) |
| `Question.Routing`, `Question.Shown` (`Work/Question.cs`; `HolderRunner.cs` reads `Detail`) | nothing | delete (a) |
| `QuestionsAbout`, `SaidOf`, `SessionTitles` (`Work/Work.cs`) | nothing | delete (a) |
| the title refusal (`Ledger.cs`) | the id | delete (a) |
| console verb `ask` (`Verbs.cs`) | `open` | rename (a) |
| `IWork.OpenAsync`, `AskPartAsync` (`Work/Contracts.cs`; `Work.cs`) | `PartAsync(ask, by)`: decides, opens, starts, requests | merge (a) |
| the builder's own decision, question and start (`Lines/Asking.cs`) | the call; `Asking` keeps its `Called` fact and its hearing | merge (a) |
| the two starts of a session (`Units.cs`, `Asking.cs`) | `WorkOptions.Start`, wired to `Lines.StartPart` | merge (a) |
| the said read from the asker's row (`Ledger.cs`) | the caller's said where the asker has no row | fix (b) |
| root alone skips `ask.part` for a routed piece (`Intake.cs`) | root passes `PartAsync` undecided | move (a) |
| the seed `* ask.part machine ask(supervisor)` (`Gate.cs`) | `builder ask.part machine ask(supervisor)` | narrow (b) |
| her actor minted anew each host, its `Session` its own id; the conversation in memory (`Agents/Desk.cs`) | one session id and the agent's conversation kept in the desk's folder; her actor minted again with that `Session` | fix (b) |
| "only root writes a rule of an act that is not held", and "hold the act you give" (`Gate.cs`) | one bound: no role left looser than the writer (section 4) | replace (b) |
| a held act is `ask(root)`, reason `unknown`, when decided (`Gate.cs`) | allow where held, deny where denied, else `ask(root)` | fix (b) |
| her tools act undecided (`DeskTools.cs`) | each is `configure` at its place | add (b) |
| her harness asks are decided at `machine` (`DeskTools.cs`) | at the repository of their paths | change (b) |
| `Suggestion(Role, Patterns)` (`Work/Contracts.cs`) | gains `Act`; an always on a held act writes its allow | widen (b) |

## 3. The assistant's acts at a repository (B2 folded in)

She is the role `assistant` cast at the machine. Nothing below names her: each is a rule of a role at a place.

**Edit directly.** A rule allows it there: `assistant run "Edit {repo}/**" machine/<repository> allow` (and `Write`,
`MultiEdit`). No `write` act is added; the file tools are `run` patterns (`21-gate.md`). The one change is the place:
a harness ask of a role outside a session is decided at the repository whose root holds every place the ask names
(`Patterns.Read`'s `Places`, `Lines/RoleAsk.cs`), with `{repo}` that root; an ask naming no repository, or two, is
decided at the machine. The card's *always* then offers that repository, its group or the machine, as a builder's does
(`Work.cs`). This binds where her row's mode is `ask`. In `own`, the default, her harness decides and the gate hears
nothing (D396, root’s first question there); the note does not change that default.

A rule at a repository's place governs her file tools; her shell commands are decided at the machine, because the paths a shell command names are not parsed (a known limit, not built).

**Otherwise ask that repository.** Calling outside help is itself a permission, and it is one act for every role:
`ask.part`, the builder's (`Asking.cs`). No `open` act is added. Her tool is `open_session(repository, title,
brief)` in her catalogue, and it is the same call.

**One open path**, `Work.PartAsync(ask, by)`, where `ask` is the asker's session, the said, the repository, the title
and the brief. In order:

1. the cycle refusal (`Ledger.cs`), before anyone is asked;
2. the gate's decision of `ask.part` at the repository's place for the caller's role. Root is not decided
   (a decision by the gate, which allows root). Allow goes on, deny refuses with no card, an ask is put to its resolver
   and heard within the builder's ten minutes (`RoleAsk.Within`);
3. `opened`, with `From` the asker's session and `by` the caller;
4. the start, through `WorkOptions.Start`;
5. the `part` request (`Work.cs`), whose reply is the outcome: the landed reference, nothing to land, or the
   reason given up.

Three callers. `Verbs` for root's say: no `From` and no request, since nobody waits on it (D399 rejected a request
with no asker). `Asking.PartAsync` for a builder: it keeps the unknown-repository refusal, its `Called` fact and the
hearing of the reply (`Asking.cs`), and passes a callback so its `requested` and `replied` facts are
written around the question as today. Her tool.

- **Her session is stable.** Today her conversation lives in memory (`Desk.cs`): a restart mints a new
  actor whose `Session` is its own id, and the agent's conversation is forgotten. Now the desk keeps one record in
  its own folder (`desk/session.json`, the folder of `DeskTools.cs`): a session id, `s-<8 hex>`, minted when her
  first conversation begins, and the agent's conversation id beside it. Her actor is minted with that `Session`
  (`ActorScope.Session`, `Kernel/Actors.cs`), and again with it after a restart, as a session's supervisor is; the
  turn resumes the kept conversation (`Desk.cs`). Another agent cast in her seat starts a conversation of its
  own in the same session, as a hand-over does. So separation holds across restarts: nothing her session
  made is answered from it. Two readers see her as a session's agent from then on (`InSession`): `Work.Talk`
  (`Work.cs`) and the actor's wording (`Actors.cs`); both are checked in (b). Her story rows are kept in her
  state folder (`story.json`, `17-assistant.md`) and drawn again after a restart.
- **Her `From`** is that session id. `From` is an id, not a key into the ledger:
  the cycle walk finds no row and stops (`Ledger.cs`), and `PartsOf` compares the string (`Work.cs`). One
  reader does treat it as a row: `Ledger.OpenAsync` takes the said from the asker's session (`Ledger.cs`,
  `Find(from)`), which refuses her. Fixed: the said is the asker's row's where there is one, else the one the caller
  passes.
- **Rule rows**: `assistant ask.part machine/<repository> allow`, `ask(root)`, `ask(supervisor)` or `deny`. The
  starting rule for `ask.part` was written for builders publishing work elsewhere, agents reviewing agents, and only
  builders are served the tool (`Gate.cs`). It now names them: `builder ask.part machine ask(supervisor)`.
  She then falls to `* * machine allow`: what she asks of a repository is allowed by default, and root adds
  `assistant ask.part machine/<repository> ask(root)` or `deny` where wanted. Starting rules are data root
  edits; naming the role one was written for is configuration, not a branch on a role.
  A deny on her file tools there with `ask.part` allowed is "must send a task".
- **The card**, where the resolver is root: *The Daoris assistant asks {repository} for a part: {title}*, the
  brief as its evidence (the builder's card, worded by the caller's role). Yes: the session opens there and starts.
  No: nothing opens and she is told no. Look: her conversation. No *always*: the ask came from a rule, and its row in
  Settings is where it changes.
- **The record**: the sessions she asks for in one turn hang under one `said`, the words of that turn, by
  whoever spoke them, written at the first open that passes. The thread's row counts them as it did intake's pieces.
- **Her reply**: the tool answers at once, `asked part s-… of {repository}; it starts now`, or the refusal. The
  outcome arrives on the part's request, as any asker's does. She reads it at her next turn with `read_sessions`
  (new, read-only): the sessions whose `From` is her session (`PartsOf`), each with its request's reply, or its state
  where the request is still open. A session's end wakes her (D405,
  `17-assistant.md`): a note in her story starts her turn.

## 4. `configure`: asked for the first time, and never widening its holder

**The first time.** Each tool that changes configuration is decided for `configure` first, by the decide-then-ask
that step 2 above uses (`Work.ActAsync(call, card, asker)`, the body of `RoleAsk.PermitAsync`, `RoleAsk.cs`): at the machine for
`add_repository`, `add_account` and `sign_in`; at the repository's place for `set_setting`, `cast` and `apply_setup`.
`configure` stays a held act (allow or deny, D397), and the gate's `Decide` now answers a held act honestly: allow
where the caller holds it, deny where a rule denies it, else `ask(root)`. That last branch is "a role lacking a
permission asks for it". The card: *The Daoris assistant asks to change configuration at {place}: {tool} {arguments}*.
Once: it is done this time. Always (this repository, its group, or the machine): the rule `assistant configure
<place> allow` is written and she is not asked there again. No: not done, and she is told no. Look: Settings,
Permissions. Root's own presses never ask. The gate's ledger writes its `decided` fact as for any decision; nothing of
her own is recorded.

**Never wider.** Two tools give the tidying its first acts: `set_rule` and `remove_rule`, through the console's own parser (`Verbs.cs`) as her actor. One bound holds every write by anyone but root, for every role alike (D401), and it classes the change by its own rule's key (role, act, pattern, paths, place):

- A **tightening** is an added ask of root or deny, the removal of an allow, or a replacement of strictly higher rank (between two allows of one key, an end no later than the old one's: `29-lifetimes.md`). A **loosening** is everything else: a lower rank, the same rank put to another resolver, the removal of an ask or a deny, a new allow or ask of a role.
- A non-root writer must hold `grant` at the rule's place, with no rule of its own role or `*` stricter than allow for `grant` there or at any place below it (else it is refused as `Permission`).
- A tightening then passes, for any role. A loosening of a **held act** passes only where the writer itself holds that act at the place, with no restriction of its own on it there or below. A loosening of a **pattern act** (`run`, `land`, `ask.part`, `*`) passes only where the writer is unrestricted for it (an allow of every command at the place and below, and nothing stricter of its role or `*`), which root is: refused as `Wider` otherwise.

What falls out, with no case of its own: she may deny herself or another role, may not remove a deny or allow herself what she is only asked for, and her card's *always* for a pattern is refused when she presses it (root sets it). Delegating a pattern act waits for a named need: whether one pattern lies within another cannot be checked soundly (a narrower deny of the writer's own, a `!` token, another spelling of the same words, every place under the rule's place). Root's writes meet no bound. `grant` is not seeded; her first rule write asks for it as `configure` does. The bound is `Gate.Unbound`, called from `ChangeAsync` in place of both halves of `Grants`.

## 5. Who splits

Nobody splits before work starts. A say at a repository is one session; its builder asks parts of other repositories
(`ask_part`). A say at the machine is split by the assistant in the open, by the same act: several parts asked under
one `said`. Deleted with intake: the JSON array of pieces and its reader (`Intake.cs`), the per-piece
question to a role, the fallback bookkeeping, the thirty-minute patience, and the half-hour in
which an ask showed no session.

## 6. The landings

Two, in order. Each lands on its own.

**(a) The door and the one open path** (Work, Lines, Host, Kernel, Views). `Work.PartAsync` with its two callers,
`Verbs.OpenAsync` and `Asking.PartAsync`; `WorkOptions.Start`; the composer without a pick goes to the assistant;
`TitleOf`; the rows marked (a). **Deletes:** `Intake.cs`, `IntakeTests.cs`, the host test of a cast intake
(`Host.Tests/HostTests.cs`), the role's words, `IWork.OpenAsync` and `AskPartAsync`, the builder's own decision
and start. After (a) the assistant cannot yet ask a repository: asked for work there she says to pick it in the
composer.

**As built (a).** `PartAsk` carries `Card`, the `ActAsk` that says the question the decision names (its words, agent, deadline and evidence, the line's label and subject, and `OnAsked`, which a line uses to write its `requested` and `replied` facts around the wait), so Work's one `ActAsync` decides and puts it. `PartAsync` returns `Parted` (the session, what the resolver
answered, the outcome), so the caller words a refusal and writes its `Called`; the cycle is still the exception `Ledger.PartOf` throws. The request is opened before the start, not after, so a line that exits
at once finds it. Root's say gives `PartAsk.OfWords` no `From` and no `Card`. `PartAsk` names no role and no place: Work decides as the caller's own role (`by.Role`) at the repository's place (`WorkOptions.PlaceOf`), and `IWork.PartOf` is gone. The composer's no-pick route is in Views (`ViewService.PressAsync`), where the place the window shows is stamped on the words
for the assistant, not in `RootRows`; the composer's own press still carries its `repo` as before, and the row's id and verb stay `composer/ask` and `ask`. The empty-title refusal stays in `Ledger.OpenAsync`.
The rows in the note's section 8 changed as listed; the evidence key `work.evidence.piece` keeps its name and says "part". Work ended at 2106 / 2102 (from 2274 / 2292), not the 2125 estimated.

**(b) The assistant's acts** (Access, Work, Host, Lines, Agents). Her tool as the third caller, with the said fix; her
stable session; the seed named for builders; a held act decided; `configure` on her six tools; the one bound; `read_sessions`, `set_rule`, `remove_rule`; a harness
ask decided at the repository of its paths; `Desk` hands its tools the turn's words and who said them. **Deletes:**
`Grants`.

Without (b), (a) is whole: one door, one open path, no intake. Reverting (b) leaves her tools as they are today.

**As built (b).** The decide-then-ask is Work's own, not the body of `RoleAsk.PermitAsync`: `Work.ActAsync(ActAsk, by)` (allow goes on, root being allowed by the gate, deny refuses with no card, an ask is put) which puts the question through `Work.PutAsync(Question, by)` (ask, hear, withdraw if the wait is given up), the one put, also used by a builder's `ask` to a role; her `open_session` gives its part's words as `PartAsk.Card`; `ActAsk` carries the act, the repository (null: the machine; Work derives the place with `PlaceOf`, as `PartAsync` does), words, agent, term and evidence, and for a command (`run`) its parts, its suggested patterns, the asker's label and the subject, and `Acted` the outcome and the role the card went to; `PartAsync` decides through `ActAsync` too, and `RoleAsk.PermitAsync` and a line's builder's permission asks lower the harness ask to an `ActAsk` and call `ActAsync` too (a line only writes its own `requested`, `replied` and `called` facts around it). A held act's card is a `Suggestion` with an `Act`: its *always* writes `<role> configure <place> allow` and offers no reviewer variants and no pattern field. The bound is `Gate.Unbound`, refusing as `Refusal.Wider` (its message the role, said through `Wording.Role`; a missing `grant`, or a restriction of the writer's own on it at the place or below, is `Permission`); `Gate.WhyNot` is what a card's *always* is held to, in place of `Grants`. The first design (a probe deciding the rule as a call, comparing patterns by text) was unsound and is gone; section 4 says what replaced it. `Work.Talk` had to change (an actor is a line's agent only where its session is a ledger row; the actor wording needed none: `actor.agent` reads right for her), and `Work.ReplyOf` is the non-waiting reply `read_sessions` reads. `DeskTurn` carries the agent too. `RoleAsk.At` returns the place and the root, and `RoleAsk.Lower` reads the ask again against that root so `{repo}` is the repository. The settings row `policy/ask.part` reads and writes the `builder ask.part machine` rule, the seed's key; the tests that wrote `* ask.part allow` over the seed write `builder`. The stub agent answers one tool call a line, in order, so a turn can open two sessions. Her parts are governed by the rules for `assistant` in the Permissions list, not by the `ask.part` row of Settings, which is the builder's rule and is worded for what it governs (a builder's session asked of another repository, 子会话). The set-up's `set` and `apply` presses of any actor that is not root are decided by `SetupRows` through `Work.ActAsync` (`configure` at the repository's place, a landing of the declaration's files for what writes it), her tools and the window alike; an apply is applied only if its plan's digest is the one its card showed, else refused (`host.refused.plan-changed`). A non-root mode change of a role that is in `ask` to any other is refused (`Wider`: the gate would then decide none of its commands); toward `ask` it passes with `configure`. `set_rule` and `remove_rule` ask for `grant` at the rule's place through `Work.ActAsync` (once, always, no), then write as her with the answer counting only as the grant, so a pattern act's loosening stays `Wider`; a turn's said is written by its speaker (`DeskTurn.By`), never root, and her cards' evidence names the speaker. A match that overruns its time counts only for a rule that asks root or denies, never for an ask of a role. `read_sessions` scrubs exit reasons of repository, copies and home paths. **What an old home keeps:** a `policy.json` already written keeps its `*` rule for `ask.part` (her parts go to the supervisor there until that row names `builder` or is removed), and has no `configure` rule for her, so her first change asks. A part is found again only under its said (a later turn of hers asking the same title opens anew; a builder's said is its chain's); her said is written at the first open the gate lets pass (`PartAsk.Saying`); `read_sessions` reads the ledger's exit first (reasons scrubbed of repository paths) and a reply only while the session is open; her tools that write the declaration (`apply_setup`, and `set_setting` of `checks`) are also decided as `land` of `daoris.json` and `daoris.lock`, which the seed puts to root; `session.json` is kept in the desk's state folder, a kept id that is a ledger session is never taken (the host log says so), and a conversation the agent cannot resume is dropped, the session kept, as a recast to another agent or account starts a fresh one.

## 7. Stored data

No reader, converter or guard for an earlier shape (compatible-builds).

| Landing | Store | Change |
|---|---|---|
| (a) | Work's question log | `asked` loses `routing` and `shown`; no question has the role `intake` |
| (a) | `casting.json` | a row of `intake` is a role nothing asks |
| (a) | `ledger.jsonl` | no change of shape; titles may repeat |
| (b) | `ledger.jsonl` | an `opened` whose `from` is an actor's session with no row of its own |
| (b) | `desk/session.json` | new: her session id and the agent's conversation id |
| (b) | `actors.jsonl` | her actor's `session` is `s-…`, the same across epochs |
| (b) | `policy.json` | no change of shape; the starting `ask.part` rule names `builder`; a non-root `By` on rules of `run`, `land`, `ask.part` |
| (b) | `decided.jsonl` | decisions of `ask.part` for the role `assistant`, of `configure` and of `grant` |

**What an old home loses.** (a): an ask its intake was still routing stays a thread with no session; root says
it again at a repository. **An open `intake:` question** is not inert: if the home still has one and the `intake`
casting row, the holder runner holds it again and its prompt row shows the registered folders, which `Shown` used to hide.
Before upgrading, remove the `intake` casting row and let no intake question be open. **The `intake` row is not inert
either**: it is a role the workspace names, like any, so Settings gives it a mode row, review choices offer it and old
intake job actors are worded by the raw role id; root removes it. A rule written for the role `intake` matches no
call. Sessions, landings, rules, seats, accounts and plugins are untouched. (b): nothing is lost, and
one thing is kept: a home whose `policy.json` was already written keeps its rules as written, the `*` rule for
`ask.part` among them, so there her parts go to the supervisor until root changes that row to `builder`. Only a
home that never wrote its policy reads the new starting rules. A home with no `configure` rule for her gets the card
at her first change. Her conversation of before the landing is not resumed; her session begins at her next turn.

## 8. The window

Only the words this slice makes false; slice 11 redraws the places.

- **(a)** "No session yet: the intake is still splitting the ask" (`Views/Words.json`) becomes "No session was
  opened for these words" (这些话没有开启会话), and such a thread is idle, not waiting (`WorkRows.cs`). `role.intake`
  and `actor.job.intake` go (`Kernel/Words.json`). "The piece as the intake wrote it" (`Work/Words.json`,
 ) becomes "The part as its asker wrote it" (提出方写下的子会话（原文）). The composer's "Ask for work on one
  repository" (`Host/Words.json`) becomes "Say what you want: pick a repository to start a session there, or none to
  tell the Daoris assistant" (说出你要的：选一个仓库就在那里开启会话，不选则交给 Daoris 助手). The console's usage says
  `open`, and "asked the intake…" goes.
- **(b)** The part card's "Line {line}'s builder asks…" (`Asking.cs`) is worded by the caller's role, so it
  reads for her too; the `configure` card of section 4, in both languages. The refusal of a rule write says which
  role it would leave looser than the writer. Her opening brief (`Desk.cs`) names the new tools.

## 9. Behaviours to prove (one test each)

- **(a)** Words said at a repository open one session there at once: `said`, `opened` with the first line as title
  and the words as brief, its start handed on, no question asked. The same words twice are two sessions; a part asked
  twice is one. A say naming no registered repository opens nothing. The composer with the door *Assistant* picked reaches her session
  with the place in view. A thread with no session waits for nothing. A builder's `ask_part` through the one path
  behaves as before: decided, refused on a cycle, started, and its reply heard across a restart (the tests there
  are kept, not added).
- **(b)** Under the starting rules a builder's part is the supervisor's to review and hers opens at once, with `From`
  her session; under an ask rule for her the yes opens and the no does not, and a deny refuses with no card. Two in
  one turn share one `said` of root’s words. After a restart her actor is another and its `Session` the same:
  `read_sessions` lists the part asked before with its reply, the turn resumes the kept conversation, and an answer
  from her session to a question about her own part is refused. A configuring tool with no rule is root’s card: once does it and asks again
  next time, always writes the rule and does not, no leaves it undone, a deny refuses with no card. A rule at one
  repository's place covers neither another repository nor the machine. The bound: the four loosenings of a pattern act a text probe misses (a narrower deny of the writer's own, a `!` token, another spelling, a landing's paths) are refused; a deny of its own for `grant` at a place below, or at the place, refuses a write there; re-routing an `ask(supervisor)` to another role and removing the `builder ask.part` seed are refused; a tightening of another role passes; a held act is loosened where the writer holds it and refused where a deny of its own lies below; root is unbounded. A harness ask naming a path in one repository is decided at its
  place, and one naming none or two at the machine.

## 10. Size

Read from `tools/units.json`; counted again after the two branches land. Work 2278 / 2302, Host 1277 / 1117, Access
343 / 485, Lines 2966 / 2817 all sit at their ceilings.

| Unit | (a) production | (b) production | Tests |
|---|---|---|---|
| Work | −225, +50 | +20 | −235, +40 |
| Host | −25, +15 | +45 | −20, +65 |
| Access | 0 | −5, +30 | +55 |
| Lines | −15, +4 | +10 | +10 |
| Agents | 0 | +20 | +20 |
| Kernel, Views | −2 lines, −2 words | 0 | −1 id |

About 190 lines added and 270 deleted in production; tests about 190 added and 255 deleted. Work ends near 2125 and
Lines just under its ceiling (about 2965). Host (about 1310), Access (about 368) and Agents (about 3208 of 3188, by
the kept session) pass theirs, each set to the
measure at its landing. Size is a signal: Access grows by the bound, which is the one new mechanism of the slice;
Host grows because the assistant's tools live there, and that file is the next to split if it grows again.

## 11. Decided here, with why (no question is root’s)

- **Her default mode stays `own`.** Approving which repositories she edits directly binds in `ask` mode; making `ask`
  her default would put a card on every first command, against "never stricter than the agent's own harness". The
 root’s words make it a setting, and it is one: her mode row in Settings.
- **No seed of her own.** The `ask.part` seed names `builder`, the role it was written for, so she is allowed by
  the rule every role starts under; her `configure` asks root the first time. Nothing in the starting rules or
  the code names her.
- **Her session id lives with the desk, not in Work's ledger.** The desk already owns her conversation; Work would
  gain a session with no repository and no exit.
- **Root's say carries no `From` and no request.** Root is the head of the thread, not a session that waits; a
  request nobody hears would time out weekly on a session still running.
- **"Never wider" refuses a loosening, not a difference.** Read literally, "leave no role looser than the writer" would refuse tightening a role that stays looser than her. The bound classes the change instead: a tightening passes, a loosening of a held act needs the act held, and a pattern act's loosening is root's.

## 12. Rejected

- **An `open` act beside `ask.part`.** Two acts for calling another repository, told apart by who calls.
- **A ledger session for the assistant.** Not needed: `From` is an id, and the one reader that wanted a row is fixed.
- **Waking her when a session she opened exits.** A turn nobody asked for; it comes with parking (slice 9) if wanted.
- **A model that titles or briefs the say.** A model in the door again, and a tier to report for one line.
- **A `write` act.** The file tools are `run` patterns already; a second act would have no point of its own.
- **`configure` as a decided act with a seeded ask.** Strictest wins, so an always could never loosen the seed.
- **`grant` folded into `configure`.** D397 is a day old and "may hand it on" is root’s own distinction.
- **Keeping `Unique`'s suffixes for repeated titles.** A rename nobody asked for, to keep a refusal nobody needs.
- **One composer that reads the repository out of the words.** That is intake again.
- **A record of her acts beside the conversation and the gate's ledger.** Root: the conversation is the history.

## 13. Risks, and retiring a landing

- **Known consequences, not built.** `configure` at the machine includes registering a repository (`add_repository`), which widens every `{repo}` rule of hers to it. At a repository's place `{repo}` is the main checkout, where
  an edit of `daoris.json` is not a landing (Delivery reads the committed head, so it matters only with a commit allow). A rule at a repository's place written for `*` now also applies to her. Her shell commands are decided at the
  machine, because shell paths are not parsed.

- **A pattern act is loosened only by an unrestricted holder**, so a tidy she should have made (an allow for a role) is refused with `Wider`, never done by her. Widen the bound when a named need for delegating one is met.
- **An always beneath a stricter rule changes nothing, and the card no longer offers it** (`29-lifetimes.md`, D402):
  a `run` card's grants are tried against the call first, and where a stricter rule still decides the card offers once
  and no and names that rule. The two other cards cannot meet it (the part card has no always; the `configure` card
  appears only where no rule matched).
- **A home that wrote its policy keeps the `*` seed for `ask.part`**, so her default differs between an old home and
  a new one until root edits the row. Settings shows the row and who made it.
- **Her part's request runs a week** (`Work.cs`) and is reopened only by a waiter. Nobody waits for hers, so a
  session longer than that shows its state from the ledger, not a reply.
- **(a) moves the builder's decision into Work.** Its `requested` and `replied` facts are written through a callback;
  a kill between the question and the fact is the case the kept restart test holds.
- **In `own` mode nothing scopes her edits.** Said in section 3; the window's mode row is the switch.
- **A say at the wrong repository is built there.** The builder's `ask_part` moves the work; root stops the
  session. No model would have been certain either.
- **A kill between `said` and `opened`** leaves a thread with no session: an idle row, said again by root.
- **Grant lifetimes** (`29-lifetimes.md`, D402) add "this session", "1 hour" and "1 day" to the cards of sections 3
  and 4; the always written here is their last answer and does not change.
- **Each landing retires alone:** (a) by a revert (no store changed shape that a revert cannot read: the dropped
  question fields are simply absent); (b) by a revert: the sessions she asked for are ordinary rows whose `from` names
  no row, which no reader needs, and a rule she wrote stands with its `By`.
