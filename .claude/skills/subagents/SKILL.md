---
name: subagents
description: you brief or dispatch another agent, or find a worktree a subagent made left behind
---
# Dispatching a subagent

A feature is built by a scout (reads, builds nothing, returns the brief's lines) and a builder (builds it on its own
branch and worktree, end to end). The unit is a feature a person can see working, never half of one.

## The parent's steps

1. **Orient with a scout**, every row, a design row most of all. For a judgement row ask another maker for a
   pre-mortem beside it, verify its findings, and put them in the brief.
2. **Reserve the decision number** if the work needs one: the next above main and every open branch's.
3. **Name the files a branch in flight holds.** Two features needing one file go one after the other.
4. **Branch from main's tip.** The builder rebases on main at the start and again before it hands back, never merges,
   and reruns its touched tests after that last rebase. A rebased branch keeps its history in order (the tests before
   the change) and every commit as the builder wrote it; a merge adds a commit with a default message that lacks the
   trailers the builder's commits carry.
5. **Run a few builders at once**, as many as the machine holds. Never brief one to generate load or to time a long run.
6. **Every wait and background run has a deadline**, a loop that ends on its outcome, never `tail -f | grep`. A builder
   stopped by hand never shut its own build servers down: stop what it left, and only that.
7. **Land a finished branch the same hour**, the declared way, after the two reviews. A conflict goes back to its builder.
8. **Choose the model by role.** A chunk that follows an exemplar already on main goes to the cheaper model; plans,
   reviews, a pattern's first exemplar and calls that need judgement go to the stronger. A builder hands back at about
   150 tool calls and a fresh one continues, since a long carried context is paid for on every turn. Measure each batch
   from the transcripts and move the line where one model's chunks come back with more reds or rework.
9. A second opinion from another family is findings, not verdicts: verify each, then route it.

## The brief carries state the parent just verified, with its commit

```
Task: <the outcome a person sees>, because <why>.
Area: <the document, or the contract: document, section>.
Start from: main at <sha>.
Change: <file>:<lines> <symbol>; a new unit goes in <folder>.
Mirror: <file>:<lines>.
Tests: <file>; filter: <command>.
Do not touch: <files a branch in flight holds>.
Decision: D<n> reserved, or none.
Done when: <one line per point of the proof>.
```

A brief says how to set up the worktree once, so the builder never links into the main checkout. Read a live state again
before acting on a stale one.

## A subagent's isolation worktree is never left behind

A harness removes a worktree only when the subagent changed nothing; an edited one, or one from an abnormal end, stays
and nothing looks for it (one drive held about 125 GB of them).

- Where the repository's tool leases isolation worktrees, ask for one as the harness does and let the lease end it.
- Where nothing leases them, the maker removes the worktree itself, never only its files, once its work has landed or is
  saved on a branch.
- One found left behind is saved first and then removed: a file in it may be the only copy of its work. Say what you
  removed and where the save is. Never remove a worktree with a link into another checkout by a forced command: git
  follows the link and empties its target.
