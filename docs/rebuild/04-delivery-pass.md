<!-- The delivery design pass of 2026-11-30 (brainstorm workflow-1130), kept as the input to wave 3's Delivery note. A record: read it, don't edit it. -->

# Brainstorm `workflow-1130`

> **History (2026-12-19).** The design pass that preceded the old Delivery note, a record of reasons for a design whose code is not in the solution. Current truth: [note 49](49-layer-5.md#delivery).

> Design, from purpose alone, the smallest delivery workflow for one piece of work in a desktop app where AI coding agents build software for one owner and review each other.
> 
> Purpose: a piece of work (a quest) goes from an agent taking it to its change being on the repository's main line, with the owner asked only what the risk policy makes theirs. On the way: the work is built in its own working copy; it is proved by checks (tests, censuses) and read by a second agent of another model family; it lands only when both pass on the same content; whether it landed is a hard fact code proves (the content is on the line), never an agent's word; afterwards the working copy is saved and returned for reuse; at every moment the run says what it waits on and since when.
> 
> Constraints: a repository configures its own workflow (a framework, not one way for all): some declare an owner's look, a release, or a hosted pull request instead of a direct landing. Runs survive restarts. Checks and reviews may fail, be refused, time out or be slow; a red goes back to the working agent; a fix is re-checked and re-read only for what changed. Several runs share one machine with a few heavy test places.
> 
> What is observed today (the reason for this pass): the workflow has ten nodes in a fixed graph (isolate, work, requests, holds, content, check, opinion, landing, line, tree), each a step the run waits on and the look re-judges. In one day, runs stalled at three of them for hours: a content step held by leftover files nobody would commit; a line step that never saw work landed as a rebased copy (judged by ancestry); a second-opinion step that refused a pass over new commits after a clean re-read, silently, at every look.
> 
> Answer with: the steps a run truly has (what the owner and the agents see) and the facts that are internal to a step instead of steps of their own; the state of a run as a small table, derived from facts rather than stored; how a repository's own variants (an owner's look, a pull request, a release) fit without new step kinds each time; how a red, a refusal, a timeout and a restart are handled so nothing waits silently; what you would deliberately not build; and an estimate of the size against ten nodes. Under 1,500 words.

Packet `sha256:4e08e3b39d5b9d3b1296857d82d35724d4be3e8ba8deebe3ea1d579bfa1c6e61`, the same file in every pass's room.
Ranked by the synthesis: the rank is its claim, and agreement is shown as a count, never as a rank.
One maker answered: this is no cross-maker brainstorm.

Pass `g1`: role brainstorm, choice 1, model claude-fable-5-2, claude-haiku-5-5.

Pass `s1`: role brainstorm, choice 1, model claude-fable-5-2, claude-haiku-5-5.

## 1. Four steps a run has: Build, Prove, Land, Return; everything else is a fact inside one (with what is not built, and the size)

Four steps, each with a waited party and one exit fact: Build (agent, until it submits a commit), Prove (checks and a reader of another family), Land (until code proves the content is on the line), Return (code saves and frees the copy). The other nodes become facts; leftover files sit outside the candidate. About four tenths of ten nodes.

Why here (the synthesis's words): Answers the most of what was asked: the steps, the facts internal to them, what is not built and the size; it removes the leftover-files stall by making the candidate the submitted commit. First on the answer alone; it loses every tie-break (large, partly reversible, runs in flight must finish under it). Two cautions: Prove and Land wait on several possible parties, so 'one waited party' holds per row, not per step; the four-tenths figure counts concepts, with no code seen.
Flagged hard to reverse (Daoris, from the fields)
Flagged hard to reverse (the synthesis: Runs started under four steps must finish under them, and the removed nodes (content, line, tree) are where today's waits are recorded; going back means re-creating those waits for runs in flight.)
Named by 1 maker:
- P1, by `claude-code-acp` (maker Anthropic, pass `g1`): Four steps: Build, Prove, Land, Return. Isolation, requests, holds, content, each check, the second reading and the line test are facts inside a step, never waits of their own. — effort large, risk medium, reversible partly, confidence high
- P8, by `claude-code-acp` (maker Anthropic, pass `g1`): Not built, and the size: 4 steps, 5 rows, 1 requirement type, 5 outcomes, 2 routes, 1 proof, 1 judge; roughly four tenths of the ten-node surface. — effort small, risk low, reversible yes, confidence medium

## 2. Five outcomes per ask, each with a fixed next party and a deadline; a restart re-derives from the log

Every ask ends as pass, red, refused, timed out or broken. A red returns findings to the working agent. A refusal carries a reason, is re-asked of another answerer once, then goes to the owner; a timeout likewise. Broken is retried with pauses. After a restart, asks with no live holder are closed and re-asked.

Why here (the synthesis's words): Answers the failure-handling ask in full and names the party after every outcome, which is what the silent second-opinion refusal lacked. Fully reversible, low risk, and it can be added to the present graph without the four steps. Below the steps only because it covers one asked item, not four. Weak point: it leans on a second reader of another family being available; where none is, the owner is asked more often than the risk policy intends.
Named by 1 maker:
- P6, by `claude-code-acp` (maker Anthropic, pass `g1`): Every ask ends in one of five outcomes (pass, red, refused, timed out, broken), each with a fixed next party; every wait has a deadline; a restart re-derives from the log. — effort medium, risk low, reversible yes, confidence high

## 3. No stored state: an append-only fact log per run and one pure judge giving the row (state, waits on, since, deadline, next act)

Code appends facts (taken, submitted, asked, answered, landing witness, saved, returned, stopped). A pure judge over facts, repository and clock gives one of five rows, each naming who is waited on and since which fact. A look never resets 'since'. When code is the waited party, the look acts or appends why it could not.

Why here (the synthesis's words): Answers the state-table ask exactly, and its one rule (code acts or records why not) ends silent waits at every look. Equal to the outcomes group on how well it answers its part; it comes after because it is only partly reversible and of medium risk: once the stored status goes, every run depends on the log being complete. It can run beside the stored status first, as a comparison, which lowers that risk.
Flagged hard to reverse (Daoris, from the fields)
Flagged hard to reverse (the synthesis: After stored status is removed, bringing it back needs a one-time write from the last derived row for every run in flight, and any fact the log missed is then lost for good.)
Named by 1 maker:
- P3, by `claude-code-acp` (maker Anthropic, pass `g1`): No stored state. An append-only fact log per run, and one pure judge(facts, repository, clock) giving the row: state, waits on, since, deadline, next act. — effort medium, risk medium, reversible partly, confidence high

## 4. Landed is one proof by content (merging the candidate into the line's tip changes nothing), with a sticky witness; Return follows from the proof

Landing is proved by content: an in-memory merge of the candidate into the line's tip equals the tip's tree, whatever the form it arrived in. The first line commit seen is a sticky witness. The proof runs before any landing act and after every restart. Return is code only: snapshot the whole copy, clean it, put it back.

Why here (the synthesis's words): The purpose names this hard fact, and it removes the line stall on a rebased copy outright; it also covers saving and returning the copy. Small, reversible, and usable in the present graph. Placed above the variants group because that group depends on this proof and leaves a release under-specified. Below the first three because it is a fact inside a step, not one of the six asked items.
Flagged risky (the synthesis: The merge test says 'not landed' when the line has since changed the same lines (the merge conflicts or differs) and no look saw the tip in between; with a host merge this would repeat today's line stall. An empty or already-present change proves trivially. The saved copy limits the cost of a false yes, not of a false no.)
Named by 1 maker:
- P5, by `claude-code-acp` (maker Anthropic, pass `g1`): Landed is one proof by content: merging the candidate into the target line's tip changes nothing. Never ancestry, never an agent's word. Return follows from the proof alone. — effort small, risk medium, reversible yes, confidence high

## 5. Repository variants are rows: one requirement type (who answers, on what, by when, under which risk condition) and one landing route with target lines

A requirement names an answerer (check, agent of another family, owner, host), a key (tree or change), a deadline and a risk-policy condition. An owner's look is a requirement present only when the policy makes the change theirs. The route is direct or pull request; a release is a second target. A new variant is configuration.

Why here (the synthesis's words): Answers the variants ask with one requirement type, two routes and one proof, and keeps the four steps the same in every repository. Reversible, medium effort. Lower than the landing proof because it rests on it and on two unverified points: that code can decide the risk policy from the change alone, and that a release is only content on a second line (a tag, an artifact or a publication is not covered by the content proof).
Flagged risky (the synthesis: Whether the owner is asked becomes a condition code evaluates on the change; a condition written too narrowly lets a change that was the owner's land unasked, and no step would show the omission.)
Named by 1 maker:
- P4, by `claude-code-acp` (maker Anthropic, pass `g1`): A repository's variants are rows, not step kinds: a list of requirements (who answers, on what, by when, under which risk condition) and one landing route with its target lines. — effort medium, risk medium, reversible yes, confidence medium

## 6. One identity for 'same content': a candidate is a change id plus a tree id; checks answer for the tree, the reader for the change

Code computes the candidate's identity: a tree id (the whole content) and a change id (the diff against the line, stable under a clean replay). Check verdicts are keyed by a hash of declared inputs, readings by the change id. After a fix, unchanged checks keep their verdict and the reader gets only the difference.

Why here (the synthesis's words): Answers 'both pass on the same content' and 're-checked and re-read only for what changed' with one rule, and removes the stall where a pass would not attach to new commits. Low because of risk, not relevance: a wrong identity lets unread content land, a pass over a whole change rests on reading only a difference, and it assumes a change identity that survives a replay, which nothing in the packet confirms. Reversible, medium effort.
Flagged risky (Daoris, from the fields)
Flagged risky (the synthesis: The identity function decides what counts as read. An error in it, or a replay judged clean that is not, lands content no reader saw, and nothing downstream would notice.)
Named by 1 maker:
- P2, by `claude-code-acp` (maker Anthropic, pass `g1`): 'Same content' has one identity computed by code: a candidate is a change id plus a tree id. Checks answer for the tree, the reader for the change; a verdict names what it covers. — effort medium, risk high, reversible yes, confidence medium

## 7. Heavy test places and each line's landing as leases in one machine-wide queue, with queue place shown and verdicts shared by input hash

A heavy check asks for a lease (holder, since, limit, heartbeat); a dead holder loses it at a missed heartbeat. First come, first served, with checks re-asked during Land first. A waiting run shows its queue place and since. Runs needing the same check on the same inputs share one run of it. One landing at a time per line.

Why here (the synthesis's words): Answers a constraint (several runs, few heavy test places), not one of the six asked items, so it is last despite low risk and full reversibility. Its part for the question is small: waiting for a place is shown as a queue position with a since, which tells slow from stuck. Shared verdicts depend on the input hashes of the identity group. Priority for landing re-checks can starve ordinary checks on a busy line unless it has a limit.
Named by 1 maker:
- P7, by `claude-code-acp` (maker Anthropic, pass `g1`): Heavy test places and each line's landing are leases in one machine-wide queue (holder, since, limit, heartbeat). A waiting run shows its queue place; verdicts are shared by input hash. — effort medium, risk low, reversible yes, confidence medium

## What the passes would need that the packet lacks

- What the risk policy may read (paths, size, kind of change) and who sets it; this fixes when the owner is asked.
- Whether a reading may carry over a clean replay on a moved line, or the owner wants a re-read then.
- Whether checks can declare their inputs; without it every fix re-runs every check.
- What 'release' means per repository (a line, a tag, an outside artifact), and what a host reports back for a pull request.

## The comparison

The comparison reader's claim, never a decision: each question below is the owner's, and its answer is recorded as one.

**Route:** Evolve what exists, in a fixed order: first correct the three facts inside the present graph (landed proved by content, the candidate as the submitted commit, every ask ending in an outcome with a next party), then run the derived judge beside the stored status, and collapse ten nodes into four steps only once the two agree. Rebuild no part ahead of that evidence.

The three stalls of the day each trace to a wrong fact, not to the count of nodes: ancestry instead of content, leftover files inside the candidate, a pass tied to commits with no party named after a refusal. The fixes for those (groups 4 and 2, and part of 6) are small or medium and reversible; the four steps are large and partly reversible, and most of their gain comes from those same facts. A pure judge can be compared with the stored status on live runs before anything depends on it, which a rebuild cannot offer. No prior art is in the packet and the question asks about no repository, so adoption has nothing to stand on here; a host's own merge queue is the one place it could apply. Limits of this claim: no code was seen; the eight proposals read as parts of one design, not rivals, so the ranking orders parts of it; the size estimate is a count of concepts.

**What would flip it:**

- Rebuild the graph: after the three fact fixes are in, runs still wait more than an hour at isolate, requests, holds or tree in a week of normal use. Check the per-node wait times of that week.
- Rebuild the judge: writing the pure judge beside the present code shows the ten nodes each store their own status and re-judge it at a look, so a shadow judge would duplicate most node logic. Check by counting where status is written.
- Adopt from prior art for identity: a candidate replayed cleanly on a moved line gets a different change id under the version control in use. Check by replaying ten past candidates and comparing ids.
- Adopt the host's queue for Prove and Land: most repositories declare a hosted pull request and their host offers required checks and a merge queue. Check by counting declared routes across repositories.
- Rebuild rather than evolve: a 30-day record of stalls shows them spread across most of the ten nodes, not concentrated at content, line and opinion. Check the stall record by node.
- Another proof form for landing: replaying the content proof on past landings disagrees with the known outcome in any case (for example a squash followed by an edit of the same lines). Check against the last 50 landed runs.

**The trial,** written before it starts: on The line step only: replace the ancestry test with the proof by content and a sticky witness, in the present ten-node graph, for direct landings and one repository that lands by rebased copy or squash., against Over the 14 days before: runs that reached the line step; how many waited there over an hour with their content already on the line; time from content on the line to the run recording landed; landings by form (merge, rebased copy, squash, by hand); copies returned whose work was not on the line (expected none)..

Kept if:

- Every landing by rebased copy or squash in the trial is recorded as landed at the first look after it reached the line.
- No run waits at the line step more than one look interval while its content is on the line.
- Replayed on the last 50 landed runs, the proof agrees with the known outcome in all of them.
- No copy is returned whose work is not on the line.
- A restart forced in the middle of a landing ends with one landing and one witness.

Retired if:

- Any copy returned on a proof that was false, even once.
- More than 1 in 20 trial landings judged not landed while the content was on the line (for example after a later edit of the same lines).
- The proof takes longer than a look can afford on the largest repository.
- Empty or already-present candidates occur and cannot be excluded before the proof.

**The owner's questions:**

- `Q1` Does a reader's pass stay valid when the same change is replayed cleanly on a moved line? Yes: The reading is keyed by a change id and carries over; only checks are re-asked after a replay. No: Every replay is re-read; identity can be the tree alone, simpler and safer, with more reader load and slower landings on a busy line. Where to look: The risk policy, and the second-opinion step's present rule on re-reads.
- `Q2` May a run land while files nobody committed remain in its working copy? Yes: The candidate is the submitted commit only; leftovers are told to the agent once and saved with the copy at Return. No: Leftovers stay a wait, and need a named party and a deadline so they cannot hold a run silently. Where to look: The runs held at the content step today, and what their leftover files were.
- `Q3` Is a release more than content arriving on a second line (a tag, an artifact, a publication)? Yes: A release needs its own proof and an adapter; 'a second target proved by the same function' is not enough. No: One proof serves every route and a release is configuration only. Where to look: The repositories that declare a release, and what their release does.
- `Q4` Can the risk policy be decided by code from the change alone (paths, size, kind)? Yes: The owner is asked only by a condition code evaluates; no agent judges whether to ask. No: Some changes need a judgment about risk, which becomes a requirement someone answers, with its own outcomes and deadline. Where to look: The risk policy's text, case by case.
- `Q5` After a second refusal or a spent timeout, should the owner be asked, or should the run stop and return its copy? Yes: The owner is the last party of every escalation, reached through three doors only. No: Spent escalations stop the run; the owner sees a stopped run instead of a question. Where to look: How often asks were refused or timed out in recent runs, and the owner's tolerance for being asked.
- `Q6` May runs in flight finish under the ten-node graph while new runs start under the new one? Yes: The change of steps needs no conversion and can be undone for new runs at any time. No: A one-time conversion of runs in flight is needed, which makes the change harder to undo. Where to look: The number and age of runs in flight.
- `Q7` Will repositories declare which checks are heavy and what inputs each check reads? Yes: Partial re-checks and shared verdicts work; heavy places are leased only by the checks that need them. No: Every check is keyed by the whole tree and re-runs after any fix; queues for heavy places are longer. Where to look: The repositories' workflow configurations and their check durations.
- `Q8` Once landed, is a later revert on the line new work, not an un-landing of the run? Yes: The witness is sticky and Return is final. No: Landed must be proved continuously for some period, and Return waits on it. Where to look: Past reverts on the main line and what was done about the runs they undid.

## Passes

- `g1` generate on `claude-code-acp` (maker Anthropic, account acct-56015909): answered
- `s1` synthesize on `claude-code-acp` (maker Anthropic, account acct-56015909): answered
