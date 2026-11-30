---
name: subagent-worktrees
applies_when: a subagent is asked to work in an isolation worktree, or a worktree a subagent made is found left behind
enforces: a subagent's isolation worktree is saved and given back when its work ends, never left behind; a tool that leases them is used, and where none does the maker removes it
---
<!-- daoris: core/core/knowledge/subagent-worktrees.md @ 0.0.1 — canonical; edit via `daoris upstream` -->

# A subagent's isolation worktree is never left behind

The always-loaded rule is that what you start you stop, a copy of the repository included. This is why it names the
subagent's worktree, which nobody thinks of as a copy they made.

## What happened

A coding harness gives a subagent its own checkout of the repository (a git worktree under the checkout's own tool
folder) so that parallel subagents do not write over each other. It removes one only when the subagent changed nothing.
A subagent that edited a file, or whose run ended abnormally, leaves its worktree where it is, and nothing looks for it
again. Over a few days of heavy use one drive held about 125 GB of them, each a whole working copy with its installed
dependencies and build outputs, and the person cleared them by hand.

## What to do

- **Where the repository's tool leases isolation worktrees** (a few fixed copies a keeper makes and returns, their number
  and size the repository's own configuration), ask for the worktree as the harness does and let the lease end it: the keeper
  saves what the subagent left, then cleans and frees the copy. Never make a second kind of copy beside the leased ones.
- **Where nothing leases them**, the one that makes a worktree removes it once its work has landed or is saved: commit what
  is worth keeping onto a branch, then remove the worktree itself, never only its files.
- **A worktree you find left behind** is saved and then removed, never removed first: a file of the subagent's may be the
  only copy of its work. Say what you removed and where its save is.

## Why a lease and not a sweep

A sweep by age needs a guess at when a worktree is no longer in use, and a wrong guess deletes a subagent's work. A lease
is ended by the subagent's end, which is the one moment its work is known to be over, and it bounds the copies by what the
repository configured, so a hundred subagents use as many worktrees as it has slots and wait their turn for the next.
