# 150. What the person said, for whoever comes next

The person tells one agent something in passing: *the north bank, half past seven*. Later they change it: *the other side, same
time*. Months on another maker's agent is asked to write a reminder "as we arranged". It has one word to go by. This serves goals
4, 6, 9 and 11 in [the purpose](../purpose.md) and goes on from [recall](67-recall.md) and [learning](61-learning.md).

## What was missing

A task keeps every word the person says on it, with the question it answered, and `record` finds them. A conversation opened
directly has no task. Its words were on the record and the person could [search them](91-history.md), but no agent could. Only
what someone had recorded as a [lesson](61-learning.md#a-conversation-without-a-task) went on. The same search by the same
words answered with an empty page, which reads as *it was never said*.

## What holds now

[Said](../../src/Daoris.Work/Said.cs) reads those words from the session's own facts, as the
[history](49-layer-5.md#reading-the-record) is folded. Nothing is stored for it. Each is an entry of the place the conversation
is in, with its session, time, seat and files, and what it answered. The words said to a helper or a colleague of the
conversation are part of it.

1. `{"about":"north bank"}` finds the words, whichever maker's agent asks, in its own project alone.
2. `{"session":"…"}` reads that conversation from the newest back: what was said, handed out and learned there. The change
   above holds none of the words searched for, and is read before what it changed.

| `state` | What the person did |
|---|---|
| `said` | Nothing on record changed these words themselves. A later entry can still decide otherwise. |
| `replaced` | Changed them while they waited. No agent had been given them. `endedBy` names the entry with the new words. |
| `withdrawn` | Took them back while they waited |
| `reworded` | Said them another way in [a conversation opened from there](92-branches.md), which `endedBy` names. The first one stays as it was. |

Whether a later sentence overrules an earlier one is for the reader to judge from both. Daoris only claims what the person did
to the words themselves. What must hold from now on is still a lesson, with its own state.

### On a task

What the person says to a task's writer is a note of that task. A message that still waits for the writer can be changed or taken back,
also once that writer has been stopped, and the task used to keep the first words: the next writer, the reader and the window all
went on from what no agent had been told. [Heard](../../src/Packages/Daoris.Work.Facts/Heard.cs) now reads the notes and files from the same facts
as they stand. A task and a direct conversation both use it.

- Changed words stand in the place of the first ones, with the question they answered and the files that came with them.
- Words taken back are gone from the task, with their files. A file is the version before again, and a later version keeps its
  number. If they answered a question, the next words answer it.
- The next writer, the reader and a part that has yet to start are given the words as they stand. So are the files and quotations
  a direct conversation hands on or [learns](61-learning.md) from.
- The window tells the change in the line where the words first stood, and says that words were taken back.
- `record` keeps the first words, with the `replaced` or `withdrawn` of the table above.

### A correction while someone is working

When a person changes a meeting place in a stopped conversation, another writer may already
have the original address. [Corrections](../../src/Packages/Daoris.Work.Facts/Corrections.cs) follows the
same entry through the task, the parts that received it, and the answers used by later work.
A writer still reading the original queue reads the corrected entry there. Others who worked
from the old version get the change with the earlier wording marked. A replacement file goes
to those given its predecessor. An earlier copy may still exist in their folders.

Work uses the position of the facts that went into a start or an offer. A change between
preparing that message and committing it still needs to reach its recipient. Changes to
one entry before the next offer are folded together. If the original stands again, there
is nothing to tell. An answer already used carries a warning. A reading in progress gives
way to a rewrite. Work leaves a finished task or a decision already before the person alone.

A fast writer can answer and hear back before Work records the claim. Runtime's request
already identifies its task. The board uses that link for the conversation while the task
is being staffed. The reply breaks a run of consecutive restart losses even in that order.
The accepted claim still determines who holds the task.

[Correction tests](../../tests/Daoris.Work.Tests/CorrectionTests.cs) exercise these cases with
an active writer, helpers, an answer on its way back and a restart. [Board tests](../../tests/Daoris.Work.Tests/BoardTests.cs)
put the same reply on each side of the claim.

### Places

Work with no repository and no workspace shares one unnamed place. An entry from a folder the person chose names that `folder`, so
two folders of one name can be told apart. A project of the same name in another workspace is not reached at all.

## Not here

- What an agent said and the person never replied to is not an entry. It is in the person's own search.
- What the person says to a helper of a task's writer is on neither.

## Evidence

[SaidTests](../../tests/Daoris.Host.Tests/SaidTests.cs) in the host takes the handover through two scripted makers, a restart and a
workspace where the same was asked, with no repository. [SaidTests](../../tests/Daoris.Work.Tests/SaidTests.cs) at the board
holds each state, the places and the reader, and was seen to fail first. So were its cases for a task, a waiting part and a direct
conversation, and the one for the window in [RequestTests](../../tests/Daoris.Views.Tests/RequestTests.cs).
