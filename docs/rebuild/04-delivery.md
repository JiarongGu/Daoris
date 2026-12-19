# Wave 3: unit 4 (Delivery)

> **History (2026-12-19).** The old design of the Delivery loop, replaced when Delivery was rebuilt. Current truth: [note 49](49-layer-5.md#delivery).

Purpose: take one piece of work from its first commit to on the line, Prove, Land, with root asked only what the
risk policy makes theirs, and say at every moment what the run waits on, since when, and until when. Ceiling: 12,000 /
9,000 lines; tests at most 0.7 of production. Builders read this note and `04-delivery-pass.md` (the design pass, a record
of reasons); there is no old code to read.

Settled (the pass's questions, answered 2026-11-30): a reading carries over a clean replay whose change is identical
(same patch id), a resolved replay is read again; a run may land with files nobody committed, told once and saved when the
session returns its copy; a release is a route with its own proof, later; whether root is asked is a condition code evaluates; a later
revert is new work, never an un-landing.

## The steps

| Step | Waits on | Ends with |
|---|---|---|
| Prove | each requirement: the declared checks (a command, or a reading by a role's seat), and the review the policy asks for (root, or a role) | every requirement `pass` for this candidate |
| Land | code | `Landed(witness)`: Copies' proof says the candidate is on the line |

The act begins at the session's first commit (`27-session.md`): `LandAsync` writes `Land(repo, line)` and `Submitted(candidate)`. The session takes its copy
before and returns it at its own exit; Delivery takes and returns none, so there is no Build step (the session is building) and no Return. A red, a refusal or a
timeout in Prove ends the act for that candidate (Red), as does a red of the checks on the merge result or a conflict at Land that its tries and the decision
did not settle; the session's next commit is the next candidate, judged in the same log. The ends are `Landed` (Done), Red and `Stopped`; nothing else is a step.

## The contract

```csharp
public sealed record Candidate(string Commit, string Tree, string Change);   // Change: the patch id against the line
public enum Step { Prove, Land, Red, Done, Stopped }
public enum Outcome { Pass, Red, Refused, TimedOut, Broken }
public sealed record Waiting(Step Step, string On, DateTimeOffset Since, DateTimeOffset? Deadline);

public interface IDelivery
{
    string LineOf(RepoId repo);                                                                  // the declared line, where the session's copy is taken
    Task LandAsync(SessionId session, RepoId repo, string commit, CancellationToken ct);            // the session's commit; the id is the log, the branch and the copy's holder
    Task StopAsync(SessionId session, string reason, CancellationToken ct);                             // a no-op where the session never committed
    Waiting Judge(SessionId session);                                                                    // pure over the landing's facts
    IAsyncEnumerable<LandingFact> Watch(SessionId session, CancellationToken ct);                           // for unit 5: a red's findings
    Task LookAsync(CancellationToken ct);                                                       // acts once at each landing: the start's
    Task<Ran> CheckAsync(SessionId session, RepoId repo, string copyPath, string name, TimeSpan timeout, CancellationToken ct);   // the builder's `run_check`, in the path passed
    IRowSource Rows { get; }                                                                     // kind `landing`
}
```

`CheckAsync` is the builder's `run_check` (`05-lines.md`, *Daoris's own tools*): a check of a command the repository declares, found by name in the declaration at the
main checkout's committed head (as a landing runs it, never the copy's own `daoris.json`), run by the one check runner in the path the session passes (its copy) with its declared
command, once the scheduler admits it (`30-scheduler.md`), ended at the caller's timeout, which covers the run alone (its wait has the check's own bound and the answer says how long it waited); it writes no fact, keeps no
log (a run's row shows a check's newest log as its output) and decides nothing about the run. A check runs through the kernel's one bounded run
(`RunAsync` over the process port), as a builder's script does. An undeclared name is
refused naming the declared ones.

A run is acted on when something wakes it: a submitted candidate (a bus timer due at once), a review's end (the request Work opened for its
question, ended by the answer or its deadline), a bus timer (a broken answer's retry; a block code may get past later, looked at again after 1, 4 and 16
minutes, then every 16), a stop, and the start, whose `LookAsync` judges each open run once. One act per run at a time; a wake while it
acts acts once more after it. An act runs for the unit's life whoever woke it (a caller's token ends only its own wait), and a
cancellation that is not the unit's end is a block like any fault. A run has one wake on the bus at a time, the sooner standing. Where code
is the waited party it acts, or appends why it could not. Nothing waits silently, and no look
awaits a holder.

## Facts and the judge

Each run has a fact log (the kernel's `FactLog`, `landings/<session id>.jsonl`): `Land(repo, line)`, `Submitted(candidate)`, `Requested(requirement, request,
commit)` (the bus request that is the check or the review: its answerer, deadline, outcome, findings and tier are the request's and its reply's), `LeftoversTold(paths)`, `Landed(witness)`,
`Stopped(reason)`. The judge is one pure function of the facts, the repository's declaration and the clock; nothing about
a run is stored except its facts. `Since` comes from the fact that began the wait and never resets at a look.

## Requirements

The repository's `daoris.json` declares them; a variant is configuration, never a new step.

```json
{
  "checks": [
    { "name": "checks", "run": "node tools/rebuild-checks.ts", "minutes": 15 },
    { "name": "reader", "role": "reader", "minutes": 20 }
  ],
  "delivery": {
    "line": "main", "push": true,
    "generated": ["*.lock", "docs/index/**"]
  }
}
```

`generated` lists globs of generated paths, git's rules: a pattern with no `/` (a trailing one aside) names a path at any depth, one with a `/` in front or
in the middle is anchored at the root, a trailing `/` names a folder and matches what is inside it, `*` stops at `/`, `**` does not and `**/` may be empty
(`**/x` names a top-level `x` too); case is ignored on Windows. They are compiled once when the declaration is read, and an invalid pattern (empty, a
backslash, a negation, a character class) is refused there with its words. At a merge they take the line's copy when both the line and the task changed them since their merge base (a path only one side changed keeps that side's, note 49): they never conflict, neither the landing
proof nor the proof of the merge result sees them differ, and a generated file the candidate adds that the line lacks is dropped.

- **Checks**: one list, two forms. Exactly one of `run` and `role` is set on each, or the declaration is refused (`DeclarationRefused`). A file in the old form (`gates`,
  `delivery.readers`) is refused with a sentence naming `daoris apply` and the set-up: a run there is blocked and lands nothing, and either of the two rewrites the file once. A `run` check runs as a process in the run's copy (through the kernel's process port, Hal's held processes), each admitted by the scheduler from what the machine reads (every command check asks; `heavy` is no longer read) and each with its deadline, which begins at the grant and is stretched, at most three times, where the check was granted short of idle processors. A verdict is keyed by the candidate's tree and the check's name, so a
  candidate with the same tree reuses it. A red's findings are the last lines of its output, kept in the run's folder, each line as a row may show it (the copy's root relative, the home `~`:
  `CopyPaths.Scrubbed`, its roots read once a check). A red on a check the candidate's own `daoris.json` declares otherwise says so (`Red.Moved`), on the candidate as on
  the merge result: the check runs as the line declares it all the same. A check's row says it ran in a proof copy of its own, never the builder's.
- **The reading** (a `role` check): the agent of the seat the role is cast to (`ISeats`: agent, account, model and effort, read afresh at each ask; nobody seated: nothing is asked, and the check goes to root), never an agent of a session that made the work, asked through `IInquirer`, started in the copy with a read-only answer to
  every permission ask, given the change against the line and the repository's brief; its last message begins `PASS` or
  `RED` and the rest are findings. A review of the change (the reader, or the role or root the policy asks) is keyed by the candidate's change, a clean replay keeps it; which requirement is a review is an attribute set where the requirements are made (`Need.Review`: a `role` check, or the one the policy adds), never read from its name.
- **Root**: a requirement only when the policy (Access, asked through unit 6) classes the landing (`land` at the repository's place, with
  the change's paths) as `root`; it is asked through unit 6. The condition lives in the home's policy (`policy.json`, Access), never in this
  tracked file, so a branch cannot loosen it. The starting rule puts a landing that changes (or renames away)
  `daoris.json` or `daoris.lock` to root, because the next landing runs on the declaration read from the line's head; root may
  change or delete it, and adds what else they want guarded (checks run in the candidate's own copy, as a CI runs a pull request's code, and the reading
  takes `AGENTS.md` from the line, so a check's script or the brief is theirs to name). A record with no such row asks root for nothing.

Five outcomes, each with its next party: `Pass` → the next requirement; `Red` → the act ends for that candidate, with the findings (unit 5 tells the
builder); `Refused` and `TimedOut` → root's card at once (no other answerer is tried; yes passes the check, no (the card's, or the console's refusal) is a red, and a timeout stops the run); `Broken` → asked again
after 1, 4 and 16 minutes, then root's. Every check is one bus request of kind `check` that Delivery opens and ends, its subject `<repo>/<name>@<tree or change>`; a review is one Work opens and ends, its question behind. After a restart, a check still open is ended `Broken` (one the bus ended at its term counts so too), and a reply written before the kill is read again with nothing more written: there is no receipt. A review is about one candidate (its subject the run and the commit): a new candidate's is its own, and the run ends the requests of the one it superseded (and of a run that ended) as withdrawn, which withdraws a review's question where it is still unanswered, so an answer
about one candidate never passes the next and none is left open.

## Land

Landing on a line is one at a time: the scheduler's key `land.<repo>.<line>`, one holder, first asked first served. Code merges the candidate into the
line through Copies (new members: `MergeToLineAsync` makes a merge commit, or fast-forwards when the line is an ancestor;
`PushAsync` runs the network git when the declaration says `push`), then asks Copies' proof. `Landed` is written once,
with the first line commit seen (a sticky witness) and the line's tip before it landed (`Before`: the tip its merge was proved on, or the one a route was
last asked at; none where the candidate was found landed with nothing asked), which what the landing brought is read from.

A line that moved since the checks ran is proved again as merged: where merging the candidate into the line makes a tree other than
the candidate's (`MergeResultAsync`), each declared command check runs on that tree in a copy of its own (`prove/<run>`, held `<run>:merge`),
its pass kept as `merge:<check>` by the merge tree. A red there is a `Red` to the session and nothing lands; a check that gives no
answer is looked at again at the run's recheck. Two changes each green alone never land untested together.
The merge lands only at the tip it was proved at (`MergeToLineAsync` with `onTip`): where the line moved in between, by a commit from outside
Delivery, the merge refuses as moved and the run goes back to the re-proof, so no tree lands that no check saw. One stop source covers a run’s whole act, Prove and Land: a stop ends the gates on a merge result as it ends the others, and
the run is looked at once more, for a stop or a new candidate, right before the line is written.

A proof of `Unknown` with conflict paths is never landed: the act ends as a `Red` naming the paths and the line's tip,
so the builder rebases and submits again. After two such reds in a row (an attempt that ended any other way starts the count again; it is folded from the run’s facts, so a restart keeps it) the way out is spent. The land lease is let go and the run is `Blocked` on `conflict` with the paths, and the decision is asked through
unit 6 (`IReviews.AskAsync`, with its words for what yes and no do): the line’s `supervisor`, through the work unit’s question with its deadline;
where nobody supervises, the question waits vacant and its exit reaches the `root`, the final exit. The question is a bus request the run waits on (`Deciding` names it), never a look: its end wakes the run.
A yes is one more `Red` to the session (the next conflict asks again); anything else is a `Stopped` with the conflict and the answer as its reason,
and the copy returns. Either fact names the request (the question's) and reads its end, which a restart finds again: no receipt is written, so a kill loses
nothing. An `Unknown` with no paths (a read git could not make) waits as `git`. The session returns its own copy, and Copies saves what it holds; files nobody committed were told
once at Prove and are kept by the save.

A repository may land through a plugin's route instead (`delivery.route`, `<plugin>/<route>`, `15-bus.md`): no merge of Delivery's own and no land key.
At each act the line is first brought up to `origin`'s (`FetchLineAsync`, fast-forward only, so a pull request merged on its host reaches the line here;
a line that diverged is never moved and is a `git` block that says so), then Copies' proof is read; then the run's branch is pushed where `push` is
declared and the route is asked through `IRoutes` to perform under the key `<run>/<commit>`, told the push remote's address that Copies reads with its
user-info left out (`RemoteAsync`; none, or a path on this machine, is a `git` block that says so, nothing pushed or performed): a `Routed` fact
records the perform as intended before it is sent, and again with the bus request that carries it, each with the line's tip it was asked at. The run waits on `route`: each request's end wakes
it, and until Copies finds the candidate on the line its recheck looks again (1, 4, 16 minutes, then every 16, once a round however many blocks the
round writes). A pass (the perform's, or a state's that it stands open or merged) is told, and each recheck asks the key's state (`route.state@1`)
again; a merge it names is a hint. A perform that did nothing (red) is told, then performed again at the recheck; any other perform that did not pass
(refused, broken, timed out, or no request recorded: a host that died before the answer among them) is reconciled by asking the key's state at once;
a state that says nothing was done is told and performed again at the next recheck, never at once, so a route that keeps refusing is asked once a
recheck; an uncertain state (broken, timed out: a plugin that cannot read it, its sign-in refused or its host unreachable, answers broken) is told and
asked again at the recheck, never taken as abandoned. A state refused (what was done was abandoned: a pull request closed unmerged) ends the wait: the
run is blocked on `abandoned` with the route's words, and the line's supervisor decides as for a spent conflict (`Deciding` names the route's words;
root at the question's exit): a yes sends the builder back to revise and submit again, a new candidate the route performs anew; anything else
stops the run with the route's words. While the decision waits, the recheck still reads the line, so a change merged by hand lands the run and
withdraws the question. `Landed` is written on Copies' proof alone, never on the route's word.

## Rows

Kind `landing`, one per open landing and one per landing finished in the last day: Title `delivery.landing.title` ("Landing · attempt {attempt}"), Detail `delivery.landing.commit`; State Working
(Prove, Land under way), Waiting (a requirement's answer or its line's key, with its place), NeedsYou (an root
requirement, a spent conflict or an abandoned route, each a decision), Done, Failed (stopped); `WaitsOn`, `Since`, `Deadline` from the judge; acts `stop` (confirm) while a candidate is in hand
(Prove, Land): root’s stop sends it back to the session as a `Red` (`stopped`), ending what proves or lands it and withdrawing what it asked (a red clears the open
ask); only the line's stop ends a landing (`StopAsync`). The last look before the line is written (`Standing`) and the merge's checks both find such a red and land
nothing. A landing stopped with nothing delivered is Off, not Failed. Children: one
row per requirement (kind `requirement`), each with its outcome and evidence (which agent and tier read it, which check
ran, and when), and each names its session by `Subject`; the requirement a check runs for offers `stop` (the landing's). Beside them stand what works for the landing, as actors the
session's Agents pane lists: a row of kind `process` for the check that runs now and one of kind `reader` for the agent that reads (the tier that ran once it has answered); and, for
each requirement a command check answered, a row of kind `output` (a `well` of the last forty lines of the output the landing keeps, as its child). Words in `src/Daoris.Delivery/Words.json`.

## Behaviours to prove (tests first, through the contract, with the stub agent and scratch repositories)

1. A submitted candidate with no requirements lands, is proved on the line and lands; the landing's row ends Done, and the session returns its own copy.
2. A red check ends the act for that candidate with the check's findings; a new commit runs the checks again; a candidate with the
   same tree reuses the verdict.
3. A reading's `RED` returns findings; a refusal goes to root, whose refusal stops it.
4. A clean replay on a moved line keeps the reading; a changed patch is read again.
5. A conflict on landing goes back to the builder with the paths and asks no root; once two rebases in a row are spent the supervisor (root at its
   question's exit) is asked with what yes and no do: a yes gives another try, a no stops the run; nothing lands. A line that moved gets its merge proved again, and a red there does not land. A generated
   file that differs neither blocks nor conflicts.
6. A restart in Prove closes the open ask as broken and asks again; a restart in Land ends with one landing and one
   witness.
7. Two runs on one line land one at a time; each waiting row shows its place.

## Slices

1. The fact log per run, the judge, the rows, the declaration's reading, Land and Return with Copies' two new members
   (`MergeToLineAsync`, `PushAsync`), with `LandAsync` as the only way a candidate arrives: behaviours 1, 5, 6 (land), 7.
2. Prove (landed): the checks, a reading through the seat and `IInquirer`, the five outcomes and their next parties: behaviours 2, 3, 4,
   6 (prove). Prove works in a copy of its own at the candidate (`prove/<run>`), never the builder's; the reader starts in
   Agents' read mode. Unit 6 stands behind the `IReviews` port (the role's holder, and whether root is asked): its
   default answers nobody and never asks root, until unit 6 implements it.

M1 needs units 5 and 6 beside it: unit 6 turns an ask into a quest and answers who holds a role; unit 5 starts the
builder on the run's copy, submits its commit, and carries a red's findings back to it.
