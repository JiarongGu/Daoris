# One rule of separation: a session never checks or reviews its own work (D12)

> **History (2026-12-19).** The old rule of separation between a session and its review, written over code that is not in the solution (D12 stands by its own text). Current truth: [note 49](49-layer-5.md#delivery).

Root, 2026-12-03, described Daoris as an organisation, with separation of duties and IAM authorisation, and then reshaped the rule: there is no
lineage and no vendor. The base is one Daoris **session** with its context, behind one interface that can be handed over to another agent; a hand-over keeps
the session. The session belongs to the one doing the work. Separation of duties is just this: neither a check nor a review is ever answered from a session
that made the work. Even the same model in a fresh session reaches its own conclusions.

- A **check** (检查) is of a result: a declared check (a command, or a role's seat reading the change), a holder reading a change (`change.check`).
- A **review** (审查) is of a request: Access's `ask(resolver)` effect on a permission ask, a landing or a quest. The word stays for that alone.

## The rule, in one place (Kernel, `Separation`)

- `Actor.Session` is the Daoris session an actor serves (renamed from `Family`). An actor is minted with a session of its own, or with the id of the session it serves in its scope: a part handed over to another agent, a resume, a part after a restart, and any helper a part starts (the session's agent may start
  sub-agents, senior and junior workers, now or later) keep the session. A checker or a holder starts its own.
- `Separation.Allows(checker, session)` is true when the checker's session is not the session that made the work. Work applies it to every review; Delivery does not, since it mints each reader as a session of its own and never hands its inquirer an actor, so no reader could share the maker's; root
  is root, never a maker, and bypasses it; an anonymous caller shares no session.
- **The session that made a run's work is the asking session**: a run, a line and a session have one id, and Delivery's asker, a line's builder and its supervisor are
  all minted with it, so `Questions.AnswerAsync` compares the answerer's session with the asker's and no list of makers is kept.
- **Where it applies**: where an answer is accepted (`Questions.AnswerAsync`). A holder is started as its own session, so choosing one needs no exclusion.
- **An asker is the actor its caller minted**: `AskAsync` takes it as given. A decision code could not
  make (root's card) has no holder chosen, and is root’s at its exit.

## What is gone

The vendor rule, `Actor.Vendor`, `VendorOf`, the lineage name `Family`, Delivery's built-in exclusion of the builder's family and Set-up's family warnings.
Delivery's readings follow the seat of the role the repository's declared `role` check names and nothing else. `AgentInfo.Family`, which only the pick and the picker read, is deleted.

## A Review on a landing is enforced

- The Kernel port `NeedsRoot` is `IReviews.Resolver(...)`, returning `root`, a role name, or null; a string, so Kernel and Delivery need not see Access.
- Delivery's `Requirements` appends the role; a role named like a declared check is folded into it, never added twice. A requirement that is
  neither goes to the role's holder as a check.

## Behaviours (one test each)

1. A check is never answered from a session that made the work; a hand-over part and a helper keep the session, a fresh session of the same model answers.
2. A check of a run is asked in the run's session, wired as production wires it (a Host test), and a hand-over keeps the session (a Lines test).
3. A check is never answered from the worker's session, a hand-over and a helper included (a Work test); a reader is a session of its own (a Delivery test: the reader's session is not the maker's).
4. An ask of a resolver on `land` adds its role as a requirement, folded when a declared one has its name.

## Rejected

- **Lineage and vendor as two rules**: one session is the whole idea; a vendor rule would send every check to root with the default casting.
- **The predicate in Access**: the decision point knows no other unit's questions, and Delivery and Kernel cannot see it.
- **Folding `IAnswerers` and `ISupervision` into one port in this slice**: they differ in key, in what they return when unsupervised, in re-asking and in telling.
- **A configurable exception to separation of duties**: root as the exit covers "no other session ready".
