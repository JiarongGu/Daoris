# The whole-product pass at M1 (2026-12-01, read at a70f7cd)

> **History (2026-12-19).** The whole-product review at milestone M1, a dated record of a product whose code is not in the solution. Current truth: `ROADMAP.md`.

Census: 21,853 lines. Pilot to M1 took about 17 wall hours and 45 commits.

## 1. What M1 proves, and what it does not

Proved: the spine's shape holds. Fact logs with pure judges carry a run from ask to Done, landing is proved by content,
a crash in Prove lands once, and six units fit in about 6,800 production lines.

Not proved. Each line below stops a real owner:

1. **No real agent in the loop.** Every test drives the stub. The one `Real` smoke is skipped unless
   `DAORIS_REAL_AGENTS=1`, and answers "ok", no build. Usage shapes, `authMethods`, config ids, the quiet bound and all
   of the third kind's words are guesses (`02-agents.md`, "not recorded").
2. **Nothing hosts it.** No process composes the units, calls `LookAsync` on a timer or holds the pipe. The only
   composition is `tests/Daoris.Sessions.Tests/Support.cs`.
3. **The risk judge does not reach a builder's acts.** `Line.cs:91` answers every permission ask `AllowForRun`; the
   judge classes landings only. Model, effort and connectors are passed empty, so no tier is chosen and a builder cannot
   ask a question.
4. **No role holder runner.** A role question times out up to the final exit, so everything unanswered falls on the
   owner: the opposite of "owner, not manager".
5. **No owner door.** No window, and no command that asks, answers, or sets up a repository or an account.
6. **No install.** No home, publish, swap or update.
7. **No knowledge unit, no shared host.** A crashed host's prove copy is not reclaimed (board, 05:30Z).
8. **The brief is stale.** `AGENTS.md` still names `npm run quick`, `tools/merge-branch.mjs` and `src/Daoris.Web`;
   `docs/areas/` holds only its README. Sessions on this repository at M2 would be briefed falsely.

## 2. Ceilings recomputed

The old ceilings were set from old sizes at about one line for seven; the measure is one for thirty to one for a
hundred. A ceiling eight to twelve times the measure guards nothing: the 1.5-times stop rule cannot fire. New rule: a
finished unit gets about twice its measure; a unit with open slices gets measure plus the slices at the observed rate
(a slice is 300 to 600 production lines), times 1.5. Tests stay at 0.7 of production.

| Unit | Now | Open | New ceiling |
|---|---|---|---|
| Kernel | 751 | pipe, grows by need | 2,000 / 1,400 |
| Agents | 1,647 | recorded real words, conversation carry | 3,500 / 2,800 |
| Copies | 1,241 | orphan reclaim | 2,500 / 1,750 |
| Delivery | 1,029 | pull request and release routes | 3,000 / 2,100 |
| Lines | 1,228 | carry, parking, permissions, connectors | 3,000 / 2,100 |
| Work | 877 | holder runner | 2,500 / 1,750 |
| Exchange (new, from Work) | 0 | the shared host | 2,500 / 1,750 |
| Knowledge | 0 | all | 3,000 / 2,100 |
| Host (new, from Shell) | 0 | composition, looks, pipe, owner commands | 1,500 / 1,000 |
| Shell and install | 0 | window process, home, publish, swap | 4,000 / 2,500 |
| Views | 0 | the fold of row sources | 2,000 / 1,400 |
| Page | 0 | six places, the component set | 12,000 / 4,000 |
| CLI | 5,945 | CANONPRUNE1 only | 6,500 / 3,500 |
| Tools | 221 | publish, window driver | 1,500 / 800 |

Total about 47,500 / 29,000 against 125,000 / 75,000. Agents' tests get 0.8, since the stub counts there. Shell and
Page are the least certain: nothing is measured, and Windows process and web-view quirks do not shrink like domain
code. Recompute both after their first slice.

Boundaries that look wrong:

- **Unit 8 holds two things.** The headless host (compose, look, pipe, owner's commands) is needed by every later step
  and has no window in it; shell and install are the Windows program. Split them; the host comes first.
- **Unit 9 holds two languages under one ceiling.** Split Views (.NET) from Page (TypeScript) in `tools/units.json`.
- **The shared host is not Work.** It is a network process with its own trust rule. Its own unit, wave 5.
- **Work references Delivery and Copies** (`Answerers.cs`, `Contracts.cs`). Authority should stand on the kernel alone;
  the ports it implements belong in the kernel, as `Outcome` already moved. Check and fix before the runner is built.
- **Asking an agent a question exists once, in `DeliveryReader`.** The holder runner would be its twin. Build one
  mechanism (a read-mode run with a deadline, a verdict from the last message); the reader becomes its first caller.
- `Line.cs` is 530 of Lines' 1,228 lines. Split by trigger before slice 3 adds to it.

## 3. Waves 4 and 5 replanned

M2 as written ("the installed app is the new one") can be met by a window nobody can work through. M2 should mean: on
a real repository, the owner signs an account in, asks in their own words, a real Claude builds, a real reader of
another family reads, the gates run, it lands, and the owner saw and answered everything through the window. A
headless milestone comes first, so the real-agent risk is met before any page is drawn.

**Wave 4a, to M1.5 (headless, real):**

1. Host slice 1: one process, composition, the look timer, crash recovery at start, a store lock.
2. Owner commands on the CLI door, as presses over the pipe: set up a repository, add and sign in an account, ask,
   answer, list rows. Rows printed as text are the views service's first consumer.
3. Agents slice 5: the real smoke widened to a real build on a scratch repository; record the guessed shapes; pass
   model and effort from casting.
4. Lines slice 3: permission asks through Work's judge; a connector so a builder can ask.
5. Work slice 3: the holder runner over the shared read-run mechanism.

M1.5: a real ask on this repository lands through the product, headless. From here the product can build itself, which
is the cheapest test of everything after.

**Wave 4b, to M2:**

6. Views: fold the six sources, snapshot then changes, presses.
7. Shell slice 1: the window process, home, publish and swap; then the page shell.
8. Page, in the order of the earlier design's trial: Home with the decision card; the session panel (a line and its
   parts); Company's accounts, with sign-in; the ask composer, one repository only. Nothing else.
9. The brief and area documents rewritten for the new tree.

**Wave 5:** Knowledge (the connector, search, proposals; decide first whether Lyntai serves it whole); the remaining
places; Delivery's pull request and release routes; Lines' carry and parking; Exchange; CANONPRUNE1; tools finished.

Knowledge stays after M2: the brief already carries the repository's documents. The pull request route moves up only
if the first real repository cannot be pushed to directly.

## 4. The process

Keep: a note per slice with its harvest, Sonnet builders in worktrees, the land tool (20 to 240 seconds a verdict).

Change:

- **Two reviews on every slice, not only at cut-over.** They found blockers every time. Split them by lens: one reads
  the contract's safety (what loosens, what is unproved, what a crash leaves); one reads the tests against the note's
  behaviours. Another family at each cut-over.
- **Test-first, enforced by shape.** The builder commits the tests alone first; the land tool refuses a slice branch
  whose first commit touches production, and the hand-back quotes the failing run.
- **Flakes.** A test that fails once and passes on rerun is quarantined that day, with a row. A census counts
  `Task.Delay` and `Thread.Sleep` in tests (five files today) and only falls; process-starting tests run serially.
- **Three open units** held: the contract churn rule never fired. Keep three, one builder a unit.
- **Stop rules** are re-based on each note's own estimate in lines, since ceilings no longer trip them.
- **Tokens per slice were not recorded.** The roadmap asks for tokens by model at each cut-over; `units.json` holds
  line totals only, and the only figures are the old product's (9 to 35 million a quest). Record builder, fix round
  and review tokens from the next slice.

## 5. Not planned for

- **The first real run will break things the stub hides**: permission storms, long turns, a real limit in the middle
  of a turn, an agent that commits nothing. Budget a slice after M1.5 to fix what it finds, sized by it.
- **Setting up a repository** (the declaration, gates, casting, the risk record) has no design and no owner. It is the
  first thing the owner does at M2.
- **The home's shape is now a contract.** After M2 the "no compatibility" rule (D2) meets real records: say when it
  ends.
- **Updating a running host** with a line in the middle of a turn: restart recovery is proved for a crash, not a swap.
- **Machine limits** for heavy runs are a fixed lease count again; the measured reserve went with the old admission.
- **Speed is itself a risk**: 17 hours of design decisions made by one steward, unseen by the owner. Show the owner
  M1.5 working before building the page.
