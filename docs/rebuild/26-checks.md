# Checks: a run waits on requests, and a check is one (kernel route, slice 5; D398)

Read at 1ef1197; nothing built or run. Purpose: a declared check and a reading are both checks of a result. Each is one
bus `Request` of kind `check`, bound to what it judged, and its `Reply` is the verdict. The file, the code and the window
say Check (检查); "gate" is left meaning the permission gate alone (two `Gate` types exist today: Access's and
`Delivery/Declaration.cs:7`).

## Where the comparison's slice 5 is wrong against the code

- **`IAnswerers` cannot go whole.** Half of it is not about checks: `Reviewer` (`Kernel/Ports.cs:22`) is the gate's answer
  for `land`, and `AskAsync` with kind `land` (`DeliveryLand.cs:252`) is the supervisor's decision on a spent conflict or an
  abandoned route. Those are reviews of a request; by the trial's verdict their record is Work's `Question`. A two-member
  port stays (below).
- **`Deciding` does not duplicate the envelope** (`Facts.cs:45`). It is Delivery's record of what a landing decision was
  about (line, tip, paths, the route's words). It stays; its `Question` field becomes the request's id.
- **`NobodyAnswers` is already gone** (no occurrence in `src/`).
- **The doctrine cannot "then `daoris apply`" as it stands**: it reads neither key (`Doctrine/Declaration.cs:5-6`) and never
  writes `daoris.json`. The rewrite is new code there.
- **The canon holds no `gates` key.** Its one "gate" is ordinary English (`canon/entries/test-worth.md:31`).

## The design

**One list in the declaration.** A check runs a command or names a role whose seat reads the change:

```json
"checks": [
  { "name": "checks", "run": "node tools/rebuild-checks.ts", "heavy": true, "minutes": 15 },
  { "name": "reader", "role": "reader", "minutes": 20 }
]
```

`Gate` and `Readers` (`Declaration.cs:7-8`) become one `Check(Name, Run?, Role?, Heavy, Minutes)`; exactly one of `run`
and `role` is set, refused at the parse otherwise. `delivery.readers` goes whole. A `run` check is keyed by the tree, a
`role` check by the change (`RunState.KeyOf`, `Facts.cs:74`, reads the form). Three places tell the reader by the name
`"reader"` today (`DeliveryProve.cs:143`, `DeliveryRows.cs:96`, `:141-146`), against `Facts.cs:52-53`; they read the form.

**The envelope.** Delivery opens `Request(answerer, term, subject, "check")` (`Kernel/Due.cs:4`) as its own job actor:
answerer `check:<name>` or `role:<role>`, subject `<repo>/<name>@<tree or change>`. It ends it with the outcome, the
findings as words, the tier, and who answered. Kernel gains nothing: no field, no port.

**Delivery's own record behind it** is one fact, `Requested(Requirement, Request, Commit)`. The fold takes the bus's
`Request(id)` lookup, as the route's row already does (`DeliveryRows.cs:110`), and reads every answer from the reply. A
pass counts where the request's subject is the subject of the candidate now, so the same tree reuses a verdict and a
clean replay keeps its reading, as today.

**One wait.** Every thing a run waits on is a bus request whose end wakes it: a check (Delivery opens and ends it), a
review (Work opens and ends it, its `Question` behind), a route (Plugins; already so, `DeliveryLand.cs:177-180`). A reply
stays in the bus's log, so there is no receipt: after a kill the run reads it again, and its own `Red` or `Stopped` says
whether it acted. A superseded, stopped or landed candidate's open requests are ended by Delivery as withdrawn
(`Bus.End`, first end wins, `Due.cs:60`).

**The reader** is `Seats.Of(role, repo)` (`Ports.cs:53`): the seat's agent, account, model and effort, read afresh at
each ask, started by Delivery through `IInquirer` in the prove copy with the patch and the line's brief, as
`DeliveryReader.cs:17-24` does today (which passes no account). Nobody seated: nothing starts, and the check is not given.

**A check not given.** `Red` goes to Build. `Broken` is asked again after 1, 4 and 16 minutes. `Refused`, `TimedOut`, a
spent `Broken` and a vacant seat are root's at once, with what was tried: Work's card, where yes passes the check and no
sends the change back (`Work.cs:341`). The hops "one other answerer" and "the holder of a role named after the check"
(`DeliveryProve.cs:94-109`) go: that holder read words in the main checkout, never the candidate.

**The port that stays**, renamed `IReviews` (Kernel, Work implements): `Resolver(repo, line, paths, once)` (today's
`Reviewer`) and `AskAsync(...)`, which returns the id of the bus request Work opened for the question. Work ends that
request where the question is answered (beside `Questions.cs:284`) and withdraws the question where the request ends
first (it hears `request.ended` already, `Work.cs:51`). `AnsweredAsync`, `TakeAsync` and `HolderAnswer` go: the answer is
a `Reply`.

## What goes (each read in the code)

- Kernel: `HolderAnswer` (`Ports.cs:4`); `IAnswerers`' name, `AnsweredAsync` and `TakeAsync` (`:18`, `:20`).
- Delivery: `Asked`, `Answered`, `Response` (`Facts.cs:28`, `:31`, `:57`): answerer, deadline, outcome, findings, tier and
  time are the request's and the reply's. `Answerer` and `Answerers()` (`DeliveryProve.cs:15`, `:140-146`). The receipts:
  `answers`, `taken`, `Answer`, `HeardAsync`, `Taken`, `TakeAsync`, `TakeOwedAsync` (`Delivery.cs:58-59`, `:241-244`,
  `:258-291`), `Owed` and `Asks` (`Facts.cs:66`, `:79-82`, `:96-97`). `Readers`, `DeliveryOptions.Agents`
  (`Delivery.cs:16`) and the project's reference to Agents (only `IAgents` and `AgentId` are used). The set-up's `readers`
  key and its `Family` pattern (`Setup.cs:77`, `:82`, `:389`, `:414-417`). `Bus` becomes required in `DeliveryOptions`.
- Agents: `AgentInfo.Family` and each adapter's (`Contract.cs:67-68`, `Adapters.cs:52`, `:114`, `:180`, `:227`,
  `AgentFleet.cs:51`). Its only readers are the pick and the picker. `Limited.Family` is a usage limit's and stays.
- Work: `HolderAnswerAsync` (`Work.cs:285-289`); `Answerers.AnsweredAsync` and `TakeAsync` (`Answerers.cs:39-41`).
- Host: `ReaderOptions` (`SetupRows.cs:257-264`); the words `host.setup.key.readers` and three `host.setup.family.*`
  (`Words.json:25-28`).

**What stays, and why.** `Deciding` and `Routed`: Delivery's records behind a review and a route. `Need`, `Red`,
`Blocked`, the judge and the candidate's keys: the product's better half. `ProveCopy`, the check runner, `run_check`, the
`PASS`/`RED` prompt and parse. Work's `Reviews.Check`, `NoChecker` and the check card: root's answer to a check not
given, and a role's review of a landing, use them. `HeavyPlaces`: slice 8's.

## The rename

- **Code.** `Gate` to `Check`, `Declaration.Gates` to `Checks`, `DeliveryGates.cs` to `DeliveryChecks.cs`, the row class
  `gate` to `check` (`Views/SessionRail.cs:43`).
- **Words, both languages.** `delivery.requirement.gate`, `delivery.process.running`, `delivery.evidence.gate`,
  `delivery.requirement.reader` (`Delivery/Words.json:16-34`), `views.rail.checks` (`Views/Words.json:80`),
  `lines.story.red.gate*` (`Lines/Words.json:102-103`), `host.setup.key.gates` and `.cast.reader`
  (`Host/Words.json:24`, `:32`), the tools' words (`Lines/OwnTools.cs:43`, `Host/DeskTools.cs:129-136`). The Chinese is
  mostly 检查 already.
- **The set-up window** offers, in place of the family picker: *Changes are read before they land* (yes or no, which
  writes or removes the `reader` check), and the reader's seat under *Who drives*, which exists. A reading with nobody
  seated is a warning in the plan: root will be asked.
- **Old form.** `Declaration.Parse` refuses a file holding `gates` or `delivery.readers` with one sentence naming
  `daoris apply` (compatible-builds: a file a repository wrote is refused with what to do, never ignored). A run there is
  blocked and lands nothing; the set-up shows it as its existing stop. Read as absent, the checks would silently stop.
- **The doctrine.** `daoris apply` rewrites `daoris.json` with `System.Text.Json.Nodes`, which it uses already
  (`Doctrine/Declaration.cs:21`), so there is no new dependency and no reference to Delivery. `gates` becomes `checks`;
  `delivery.readers` becomes the `reader` check, keeping its minutes; every other key keeps its place; comments and
  blank lines are lost. `--plan` names the file. A file with both `gates` and `checks` stops. About 25 lines, deleted
  with slice 11 (a TASKS row says so).
- **This repository, same landing.** Build, run `daoris.dll apply`, commit what it writes (`daoris.json:17-19`, `:26-29`).
  By hand afterwards: the emptied `delivery` section goes, and its `_why`, now false ("another family"), is rewritten
  onto the `reader` check. Also `AGENTS.md:6`, `examples/README.md:12`, `docs/areas/doctrine.md:14`, `04-delivery.md`,
  `16-setup.md`, `20-review.md`, and `test-worth.md:31` (then apply again for the skill and the lock).

A repository with a declaration and no doctrine is rewritten by the set-up: its plan shows the old keys as a change to the new `checks` list and its Apply writes it. The run stays blocked, with the sentence naming the set-up or `daoris apply`, until the declaration is in the new form.

## Restart and separation

- **Restart.** An open check stands in the bus's log. Its term is the check's limit plus a minute, so the bus ends only
  an orphan, and a reply by the bus counts as `Broken`. The start's look ends, as `Broken`, each open check this process
  is not serving (replacing `DeliveryProve.cs:57-61`), and it is asked again. A reply written before the kill is read
  with nothing more written.
- **Separation, in one place.** Delivery's one function that ends a check request refuses an answerer whose session is a
  maker's (`Separation.Allows`, `Kernel/Actors.cs:121-124`). A declared check is answered by Delivery's job actor. A
  reader is minted as its own session, as a holder is (`Work/HolderRunner.cs:87`). The makers come through the hook that
  moves from `Answerers` to `DeliveryOptions` (`Host/Units.cs:71`). Makers unknown: no reader starts and the check is
  root's, as `Reviews.cs` does today. Root's answer and a role's review keep Work's check at
  `Questions.AnswerAsync`.

## Size (a signal, not a gate)

Planned for the whole slice: Delivery about 70 out and 40 in, Kernel about 8 lower, Work about 20 higher, Agents about 6 lower, Host about 10
lower, Doctrine about 25 higher. Measured after the form half, production / tests, before to after:

- **Delivery** 1914 / 2031 to 1970 / 2164 (the old-form refusal, the set-up's rewrite and warning, the guards; the receipts are still there).
- **Doctrine** 532 / 302 to 577 / 374. **Agents** 3193 / 2807 to 3188 / 2799. **Host** 1287 / 1096 to 1277 / 1096. **Lines** tests 2585 to 2589.
- **Kernel** and **Work** unchanged.

Measured after the bus half (CHECKSBUS1), against the ceilings the form half left: **Delivery** 2000 / 2277 (30 and 113 over: the receipts went, about 70 lines, but the request's
two ends, the fold over the bus's lookup, the withdrawal and the reader's own session cost more than the estimate of 40, and its tests, the fakes of a request and of a review among them,
grew with them), **Kernel** 2072 / 1098 (3 under), **Work** 2355 / 2137 (tests 31 over: the review's request and its withdrawal), **Host** 1277 / 1096, **Lines** 2933 / 2589. The two
Delivery figures and Work's tests were over their ceilings; the ceilings were raised to the measured 2000 / 2277 and 2137, and after the security review's fixes (a question keyed by what is asked, the reconcile at the start, who answered, the tests of each) to Delivery 2001 / 2319 and Work 2364 / 2180. The expected fall in Delivery did not happen: what grew is the bus half's tests (the fakes of a request and of a review, the restart, root and separation cases) and the separation at the check's end, with the request's two ends and the fold over the bus's lookup.

## Rollout

A repository is rewritten (by `daoris apply` or the set-up) only once the desktop running on it is this build: an older build reads no checks from the new form and would land with none.

A review's question is keyed by the candidate and what is asked of it (`run/commit/requirement`, `/land` for a landing's decision), so root's yes to one check never passes another. The change key ignores whitespace and hunk position (`Candidates.cs`), so a whitespace-only edit keeps a reading.

## Behaviours to prove (one test each)

1. A declared check is one `check` request bound to the tree; a candidate with the same tree reuses its reply.
2. A reading is bound to the change: a clean replay keeps it, a changed patch is read again.
3. The reader is the seat's agent, account, model and effort; a seat cast anew is read at the next ask.
4. A check not given is root's: refused, timed out or vacant at once, broken after three retries; yes passes, no is a
   red to Build. A no on a check is mapped to red once, in `Work.AnswerAsync`, whoever answers and through whichever channel (console, card or holder); Delivery
   reads only a red as a send back, and a review the bus ends past its deadline stays `TimedOut` (only a check's bus end reads as broken).
5. A kill while a check runs: after the reopen it is asked again; a reply written before the kill is read; an orphan
   the bus timed out is not root's.
6. A reply from a maker's session is never a pass; makers unknown, no reader starts (Delivery); the makers are wired
   as production wires them (Host).
7. A new candidate ends the old one's open requests, and the card of a withdrawn review goes (Work).
8. A question asked through the port ends its request with who answered and the tier (Work).
9. An old-form declaration is refused with the sentence; its run is blocked and lands nothing.
10. `daoris apply` rewrites the old form once, keeps every other key, names the file in `--plan`, and stops on both keys.
11. The set-up offers the checks and the reading, warns on a vacant reader, and shows no family.

## Rejected (for D398)

- **The check's payload in the kernel's `Request`.** Retired by the trial: a field only one kind reads.
- **The reading through Work's question and holder runner.** A holder reads words in the main checkout and answers yes
  or no; a reader needs the candidate's copy, the patch and the line's brief, which are Delivery's.
- **Keeping the receipt for reviews.** The reply is in the bus's log, and a withdrawal is an end.
- **`delivery.readers` kept with its minutes alone.** Two words for one thing, and code that tells a check by its name.
- **A family beside the seat, or `AgentInfo.Family` kept as a description.** Nothing reads it.
- **Reading `gates` as `checks`, or ignoring it.** One is the old reader; the other lands unchecked changes.
- **The doctrine reading Delivery's types.** The rewrite is its own, no dependency. (The set-up rewrites too, as the steward decided: a repository with a declaration and no doctrine is never left to rename keys by hand; both are deleted with slice 11.)
- **Separation inside `Bus.End`.** The kernel knows no makers.

## Not yet

- Lines, the panel and intake hear a question by `IWork.AnsweredAsync` and `TakeAnswerAsync`; after this slice Delivery
  hears one by its request. That is two ways for one job until Lines moves: the next slice on the asking paths, a TASKS
  row.
- The run as the session's `land` act and one `SessionId` (slice 6). `HeavyPlaces` (slice 8).
- A window act that rewrites a declaration; READERWORDS1 (`TASKS.md:46`); the remaining window words (slice 11).
- A verdict reused across runs: the subject allows it, but it needs the check's command in the key.
