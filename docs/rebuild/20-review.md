# One rule of separation: a session never checks or reviews its own work (D395)

The owner, 2026-12-03, described Daoris as an organisation, with separation of duties and IAM authorisation, and then reshaped the rule: there is no
lineage and no vendor. The base is one Daoris **session** with its context, behind one interface that can be handed over to another agent; a hand-over keeps
the session. The session belongs to the one doing the work. Separation of duties is just this: neither a check nor a review is ever answered from a session
that made the work. Even the same model in a fresh session reaches its own conclusions.

- A **check** (检查) is of a result: a gate, a declared reader, a holder reading a change (`change.check`).
- A **review** (审查) is of a request: Access's `ask(resolver)` effect on a permission ask, a landing or a quest. The word stays for that alone.

## The rule, in one place (Kernel, `Separation`)

- `Actor.Session` is the Daoris session an actor serves (renamed from `Family`). An actor is minted with a session of its own, or, through `Mint`'s one inherit
  flag, its starter's: a part handed over to another agent, a resume, a part after a restart, and any helper a part starts (the session's agent may start
  sub-agents, senior and junior workers, now or later) keep the session. A checker or a holder starts its own.
- `Separation.Allows(checker, makers)` is true when the checker's session is none of the makers' sessions. It applies on every check and every review; the owner
  is root, never a maker, and bypasses it; an anonymous caller shares no session.
- **The makers of a run** are the actors of its line's parts, hand-overs included (`Answerers`' `makersOfRun`, wired late in Host's `Units.cs`). A run's id is derived
  from its quest's, not its line's, so Lines maps a run to the line that holds it (`Lines.MakersOfRun`). A supervisor question's makers are its line's
  (`Lines.MakersOf`).
- **Where it applies**: where an answer is accepted (`Questions.AnswerAsync`). A holder is started as its own session, so choosing one needs no exclusion.
- **No known makers fails toward the owner.** A check of a run whose makers cannot be read (a gone line, no line yet, unresolvable ids) is asked with no
  checker chosen: it stands vacant, recorded as skipped for separation, and the owner's at its exit. It never means "anyone".

## What is gone

The vendor rule, `Actor.Vendor`, `VendorOf`, the lineage name `Family`, Delivery's built-in exclusion of the builder's family and Set-up's family warnings.
Delivery's readers follow the repository's declared `readers.families` and nothing else. The agent keeps one descriptive attribute, `AgentInfo.Family` (the
name a declaration's reader picks match, drawn in set-up's picker); no rule reads it.

## A Review on a landing is enforced

- The Kernel port `NeedsOwner` is `IAnswerers.Reviewer(...)`, returning `owner`, a role name, or null; a string, so Kernel and Delivery need not see Access.
- Delivery's `Requirements` appends the role; a role named like a declared requirement or gate is folded into it, never added twice. A requirement that is
  neither goes to the role's holder as a check.

## Behaviours (one test each)

1. A check is never answered from a session that made the work; a hand-over part and a helper keep the session, a fresh session of the same model answers.
2. A run's makers are its line's part actors, wired as production wires them (a Host test), and a hand-over keeps the session (a Lines test).
3. A check of a run with no known makers is vacant for separation, never a holder's.
4. An ask of a resolver on `land` (D396) adds its role as a requirement, folded when a declared one has its name.

## Rejected

- **Lineage and vendor as two rules**: one session is the whole idea; a vendor rule would send every check to the owner with the default casting.
- **The predicate in Access**: the decision point knows no other unit's questions, and Delivery and Kernel cannot see it.
- **Folding `IAnswerers` and `ISupervision` into one port in this slice**: they differ in key, in what they return when unsupervised, in re-asking and in telling.
- **A configurable exception to separation of duties**: the owner as the exit covers "no other session ready".
