# 104 · Going on from what was really done

A writer sends a notice to forty people, and Daoris stops before the answer comes back. The writer [goes on after
that](204-the-same-writer-after-a-restart.md) and finds the act marked in its own conversation. Another one who takes the work over has the request, the
room and the notes. It did not know that the notice may be out, so it could send it again. This note says what the record
proves of an act and who is told. It adds no store: everything here is read from `act.intent@1`, `act.outcome@1` and
`act.cutoff@1`, which the [runtime](41-runtime.md#acts-and-children) writes anyway.

## What the record proves

| The record holds | It proves | The next writer is told |
|---|---|---|
| An outcome `done` | It was carried out | What ran and what came back |
| An outcome `failed` | It began and failed. A part may be done | What failed, and how |
| An outcome `refused`, or a cut-off marked `unstarted` | Nothing of it happened | That it did not happen |
| A cut-off, or an intent alone | Nothing either way | Check for an existing effect before repeating it |

An intent alone leaves the outcome unknown. A receipt tells a replacement what ran. The task decides whether there is a reason to run it again.

A service that takes a door request answers with what it knows:

- `act.done@1`: carried out.
- `runtime.refused@1`: not begun.
- `act.failed@1`: begun, and failed by its own account.
- `act.unknown@1`: handed on, and no answer came. A connector that dies, stops or times out in the middle of a call ends here.

The kernel's own endings follow the same line. It refuses or times out only what nobody took, so those prove that nothing
happened. A request that was withdrawn, or lost the service that had taken it, may have been at work, so its effect is unknown.
Asking again after a restart can itself be denied. That says nothing of the first request, so the effect stays unknown.

A result that cannot be kept, such as a full disk after a tool did its work, does not turn the act into a failure. The
answer says that the work was done and what could not be saved.

An act still waiting for the person's yes when Daoris stops never began. The publication names its act, so the open approval
card shows which one it was, and its cut-off is marked `unstarted`. The agent that goes on may propose it again.

## Who goes on is told

Work folds the acts of a task's writers and their helpers onto the task as `BoardItem.Acts`: one line each, with the
session to look it up in. The full input and result stay in that session. The list is not in `status`, changes no task
version and is rebuilt from the record at each start.

Kept are the acts whose effect the next writer cannot see for itself:

- A plugin's tool or another service's door. Daoris's own doors already leave their mark on the board, and a skill only gives
  its instructions.
- A program the provider ran, and any change outside the task's folder.
- A change of a file inside the folder only while its result is unknown. Otherwise the folder shows it.
- Never a read, a search or a fetch.

`Grounds.Start` gives the account to every new writer, whatever brought it: a failure, a pause, a change, a
reader's findings or a claim by the person. It works the same with or without a repository. Several losses in a row add to
one account. The unknown come first, then the failed, the done and what never happened.

A part that came back without an answer may still have done something. Its lead gets that part's account with the return, and
so does a later writer of the lead. A part that answered speaks for itself.

The result of a door can arrive after its writer is gone. It settles the act where it was recorded. The writer at work is
told at once, in the turn under way, since it could be about to repeat the act. It is told once, also across a restart.

A reader is told none of this. `Grounds.Request`, which it judges by, is unchanged.

## What stays bounded

A start carries at most 2,400 characters for each of the four groups, the newest first, and says when older ones are left out.
What a door did and what is unknown stay on the task. Of the commands a provider ran and saw end, the latest 40 stay.

## What the person sees

A request's story gets a line for each act of a lost writer whose effect is unknown, naming what it was and who did it. When the
record learns the result, the same line says so. In the conversation, an act that never began reads "Not started", and not
"Effect unknown".

## What came from Orca

Read at `3e8ba6e3bf3`, with no code taken. `external-conversation-delivery-receipts.ts` keeps an interrupted delivery as `unknown`
and does not send it again. `attempt-outcome-projection.ts` keeps "ended without proof" apart from "result unknown". Orca keeps
a receipt store for this. Daoris already had the intents and outcomes on its record.

## Limits

- Daoris does not undo or check an outside act. It tells the next agent what is known, and the agent looks.
- A command says nothing of its effect. A finished `git push` and a finished test run are both listed as carried out.
- A plugin's tool that only reads is listed too. Its door does not say that it only reads.
- If the watch has not yet shown the approval card when a session is stopped, an act that never began is recorded as
  unknown. The error is on the safe side.
- When a part has already come back without an answer and one of its acts settles later, the lead's next writer reads the new
  result. The lead at work is not told.
- That the former writer's programs have really ended is [the system layer's](38-hal-service.md) to prove. This note only reads the record.
