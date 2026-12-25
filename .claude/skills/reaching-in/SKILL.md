---
name: reaching-in
description: Use when you have written into another repository, are about to, or are repairing one you already touched
---
# Reaching into another repository

Ownership is local. What another repository needs is a request, never an edit: the knowledge behind a rule there, and
what was tried and rejected, live with that repository, and an outside edit skips its review. Say what is needed and
why, with the evidence, not the change you would make. A change spanning two repositories is two changes and a request.
Writing across anyway is the owner's explicit call, never an agent's judgement. Initializing a repository with no owner
yet is setup, until it has anything of its own.

## What went wrong once

An agent appended one marked, uncommitted section to a sibling's backlog, meaning it as a polite request. Correcting it
went worse than the mistake:

1. A script meant to cut one section cut 171 lines, because it assumed the section ran to the end of the file.
2. Restoring that file from its last commit discarded an unstaged edit the sibling's own session was about to commit.

Three writes, one piece of work lost, each step well meant and worse than the one before. The agent had checked the
sibling's tree was clean and relied on that an hour later. A tree-state observation is a fact about a moment; where
anyone else works it is stale at once.

## What to do

- **Never write into another repository.** Publish the request, as an issue or a message to its owner. The
  repositories under `refs/` are others' too: what Daoris needs of them stays in this one, or goes to their makers.
- **Already written? Stop and report it**: what you touched and where. Do not undo it; the owner can, with context you
  lack, and losing their work while tidying is the realistic outcome.
- **Never revert a file you do not own.** Reverting to the last commit silently discards the uncommitted work the file
  carried, and you cannot see what that was.
- **"It was clean when I looked" has expired.** Re-check immediately before acting, and prefer not acting.
- **Assume concurrency.** Another session is probably working in the repository you are about to touch.

## The general form

A tool that enforces a rule is the likeliest thing to break it, because its builder is thinking about the mechanism and
not the principle. When you build enforcement, check it against itself first, and prefer a check that makes the
violation impossible to one that describes it.
