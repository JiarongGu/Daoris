# One review: separation of duties in one place, and a Review on a landing enforced (D395)

The owner, 2026-12-03, described Daoris as an organisation, separation of duties and IAM authorisation. Separation of
duties here is maker-checker. The sweep audits (`local/scratch/sweep/*.md`) and Fable's review of the first draft found
two different "families", each coded in its own place, and gaps.

**Lineage.** `Actor.Family` is the actor's own id, or the id of the actor that started it (`Kernel/Actors.cs:65`). A
hand-over part inherits it (`Line.cs:211-212`); a holder is minted fresh (`HolderRunner.cs:87`). Work refuses an answer
from the asker's or a maker's lineage (`Questions.cs:262-269`). This says: never check your own work.

**Vendor.** The maker of the model behind the agent: anthropic or openai.
- `Delivery.cs:37-40` maps it by agent id, and `DeliveryProve.cs:140-145` keeps readers of the cast builder's vendor out.
  A hand-over is not seen.
- Set-up warns on its own copy (`Setup.cs:164-176`) and reads `Families.Of` (`SetupRows.cs:268`).
- This rule says: a review comes from another maker of model (AGENTS.md rule 7: "from different families where two are
  ready").

**A `Review` statement on `daoris:line.land` is not enforced.** `NeedsOwner` asks only "owner or not".

## The rule, in one place (Kernel, beside `SameFamily`)

- **The vendor is an attribute of the agent.** `AgentInfo` gains `Vendor`, which each adapter states: Claude Code
  anthropic, Codex openai, the OpenAI-compatible kind its endpoint's. An actor minted for an agent carries it beside
  `Agent` (`Actors.cs:8,11`). A plugin or job has no agent, so it has no vendor and is never excluded by vendor.
  `Families.Of` is deleted, and set-up reads the vendor from the agents.
- **The makers of a run** are the actors of its line's parts (the agents of its `PartOpened` facts), hand-overs included.
  The host wires `Places.MakersOfRun` with a late-bound closure, as `Units.cs:64` does, since Places is built before
  Lines. Makers stay actor ids, and their vendors are read from them.
- **One predicate, `Separation.Allows(checker, makers, review)`:**
  - never the same lineage as a maker (today's `SameFamily`), on every check;
  - and, when `review` is true, never the same vendor as a maker.
- **A review** is a check of a run's change: a declared reader, the holder answering a `change.review` question, and the
  holder answering a Review requirement (below). A supervisor's other questions are not reviews: a builder's say, a
  transient retry, a failed open, a route conflict. They keep the lineage rule only. With the default all-Claude casting
  they would otherwise all go to the owner.
- **The exclusion is applied where a checker is chosen**: Delivery's readers, and the walk that picks a holder
  (`Questions.cs:124`). It is applied again where an answer is accepted (`Questions.cs:268`). A question with no
  allowed checker is vacant, and so the owner's, never left to time out.
- **The owner is root and never a maker.** The owner's answer passes, as today.
- **Accepted consequence.** A run handed over from Claude to Codex has both vendors as makers. Its reviews then have no
  allowed reader and go to the owner.

## A Review on a landing is enforced

- The Kernel port `NeedsOwner` becomes `Reviewer(...)`. It returns "owner", a role name, or null for allow; it is a
  string, so Kernel and Delivery need not see Access.
- `Requirements` (`Delivery.cs:345`) appends the role. A requirement that is neither a gate nor a reader already goes to
  the role's holder (`DeliveryProve.cs:100`), now with the review rule.
- A reviewer role named like a declared requirement or gate is folded into it, never added twice.
- The stubs (`Answerers.cs:12` `NobodyAnswers`, the test fake at `Delivery.Tests/Support.cs:379`) follow.

The declaration's readers stay the repository's workflow, declared in `daoris.json`; they are not policy.

## Behaviours (one test each)

1. A Codex-built line's readers are never Codex's vendor; a Claude reader is chosen.
2. A line handed over from Claude to Codex has both vendors among its makers: no reader is allowed, and the reading goes
   to the owner, vacant at once rather than timed out.
3. A `change.review` holder of the makers' vendor is never picked, and its answer would be refused. A supervisor answering
   a builder's say is not excluded by vendor.
4. A `Review supervisor` statement on `daoris:line.land` adds a supervisor requirement to the landing it matches,
   answered under the review rule.
5. Set-up warns, from the agents' vendors, when the draft's readers can only be the builder's vendor.

## Rejected

- **The vendor rule on every supervisor question.** With the default casting, every say would go to the owner.
- **The predicate in Access.** The PDP knows no other unit's questions, and Delivery and Kernel cannot see it.
- **Folding `IAnswerers` and `ISupervision` into one port in this slice.** They differ in key, in what they return when
  unsupervised, in re-asking and in telling. That is a slice of its own, if ever.
- **A configurable exception to separation of duties.** The owner as the exit covers "no other vendor ready".

## Documents to change in the same commit

`18-policy.md:40` and `:174`; `04-delivery.md:95`; `16-setup.md` (the warning); `11-actors.md` (the actor's vendor);
`02-agents.md` (`AgentInfo.Vendor`).
