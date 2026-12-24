# 92. Going on from a line in a conversation of its own

A person often wants a second direction, another agent, or a different wording, and still wants the first conversation as it
was. From any line of the person's or an agent's words they can open a new conversation. The first one goes on, or ends,
without it.

| Part | Where |
|---|---|
| The start: `from`, `at` and `instead` on `session.start@1` | [Branch](../../src/Daoris.Runtime/Branch.cs) |
| What it took along | `session.branched@1`, folded in [Session](../../src/Daoris.Runtime/Session.cs) |
| Both ends, and each line's original | `From`, `Branches` and `Source` on [Row](../../src/Daoris.Views/Row.cs) |
| The box, the directions and the ended conversation | [conversation](../../src/Daoris.Page/src/assistant/room.tsx) and [composer](../../src/Daoris.Page/src/assistant/box.tsx) over [branches](../../src/Daoris.Page/src/core/branches.ts) |

## What comes along

The new conversation starts with its own copy of the lines up to that one: the original brief, the person's
words with their files, the agents' words, and each act with its result. The record names where each was first told and
[does not write it again](179-told-once.md). A restart brings back the same lines, whatever the first one did since. Lines
the first one trimmed or summarised come along whole. The runtime's own prompts, and words still waiting for a turn, do
not. Instructions are the role's as they are today. The window is seeded as for a [hand-over](59-handover.md), so any
maker can take it on.

Saying a message another way leaves that message and everything after it behind. The original wording stays where it was.

A start with `from` and `alone` takes none of this. It keeps only the way back, for [somebody the person goes on with](167-taking-somebody-along.md)
in a conversation of their own.

## The folder

Conversations opened from one another may write in one folder at the same time. The person chose it, and a provider's own
program would allow it. An unrelated conversation is still refused. A task's copy belongs to Work, so from a task's
conversation the person picks a folder. In another folder the new conversation leaves the first one's project behind, and
takes the project registered there if there is one ([110](110-where-work-starts.md)).

## A longer one than fits

Lines that do not fit the chosen model's window are [shortened](41-runtime.md#compaction) before the first run. The record keeps them whole.
Room that had been made by the line the new one starts from is [not made again](172-going-on-from-a-long-exchange.md).
The start fails with the reason only where that frees too little.

An agent that [asks a colleague more](168-asking-on.md) opens one the same way, beside itself.

## Not done here

Work done in both directions of one folder is not merged or kept apart.
