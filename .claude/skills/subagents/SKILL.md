---
name: subagents
description: Use when you brief or dispatch another agent, or find a worktree a subagent made left behind
---
# Dispatching a subagent

One agent builds one thing a person can see working, end to end, on its own branch and worktree. Never half of one.

## The parent's steps

1. **Look before you brief**: which files change, which existing code to follow, and where Orca or the DeepSeek harness
   already does it.
2. **Name the files a branch in flight holds.** Two pieces of work needing one file go one after the other.
3. **Branch from main's tip.** Before it hands back, the builder rebases on main, never merges, and runs the checks again
   after that last rebase, so the branch goes into main without a merge commit.
4. **Run a few builders at once**, as many as the machine holds. Never brief one to generate load or to time a long run.
5. **Every wait and background run has a deadline**, a loop that ends on its outcome, never `tail -f | grep`. After stopping
   a builder by hand, stop what it left running, and only that.
6. **Read and merge a finished branch soon.** A conflict goes back to its builder.
7. **Choose the model by role.** Work that follows an example already on main goes to the cheaper model. Plans, reviews and a
   pattern's first example go to the stronger one. A builder hands back at about 150 tool calls and a fresh one continues,
   since a long carried context is paid for on every turn.
8. A second opinion from another maker is findings, not verdicts: verify each, then route it.

## The brief carries what the parent just verified, with its commit

```
Task: <the outcome a person sees>, because <why>.
Start from: main at <sha>.
Change: <file>:<lines>; new files go in <folder>.
Reference: <where Orca or the DeepSeek harness does this>.
Do not touch: <files a branch in flight holds>.
Done when: <one line per point of the proof, with its command>.
```

Read a live state again before acting on a stale one.

## A subagent's worktree is never left behind

A harness removes a worktree only when the subagent changed nothing. An edited one, or one from an abnormal end, stays and
nothing looks for it (one drive held about 125 GB of them).

- Its maker removes the worktree with `node tools/worktree-remove.mjs <worktree>` once its work is merged or saved on a
  branch. Never use a forced git command on one with a link into another checkout: git follows the link and empties its target.
- One found left behind is saved first and then removed: a file in it may be the only copy of its work. Say what you
  removed and where the save is.
