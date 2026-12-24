# 168. Asking the same one more

An agent asks a colleague about a notice, reads the answer and has one more question. The colleague has read the plans by then. Asking
somebody new means telling everything again, and they would read the plans again too. This serves goals 1, 2, 4, 6 and 8 in
[the purpose](../purpose.md) and goes on from [asking a colleague](118-asking-a-colleague.md) and [usual companions](156-usual-companions.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| `ask` with a role or a companion | Every question brought in somebody who knew nothing of the one before |
| `ask` with the session that had answered | A colleague ends with its answer. The asker was told it could answer nothing more |
| An answer from somebody already on duty | It did not say who had given it |
| [A copy of a conversation's lines](92-branches.md) | Only the person could open one, and one longer than the window was refused |

## How an agent asks

Nothing new is called. `ask` returns the question's id at once, and the answer arrives as the agent's next message:

```text
Answer to 57 (for more, ask session "57")
It holds, by two bolts.
```

| To | Call |
|---|---|
| Ask a role | `ask {"role": "reviewer", "text": "Does the shelf in plan.md hold 40 kg?"}` |
| Ask someone in particular | `ask {"role": "reviewer", "companion": "c-2", "text": "…"}` |
| Ask the same one more | `ask {"session": "57", "text": "And in the wind?"}` |
| Give it a file to look at | `materials` beside any of these, [by its name](180-files-between-colleagues.md) |
| Have a view that owes nothing to the first | `ask` by role or companion again |

`session` stands alone, without `role` or `companion`. `session:57`, as agents see one another's words signed, works as well. The agent
decides which of these it needs. Its tool says what each gives, and the runtime never picks one for it.

## What the one asked has

It is the same companion in the same role, with its own instructions and what it has learned. Before the new question it has all that was said
and done between the two: the questions, what it looked at with the results, and its answers. It is told to go on from there and to look
again where something may have changed or where what it has left is too short to answer from.

- **Any answer will do.** An agent that names the first of three answers goes on after the third. What was said between the two is never lost by naming
  an old number.
- **A long exchange makes room.** Lines that no longer fit are [shortened](41-runtime.md#compaction) before the first run, as in any conversation.
  [That holds for every later question](172-going-on-from-a-long-exchange.md), and the questions stay in the asker's words.
- **The next writer can go on as well.** What it is [handed](121-sources-in-a-handover.md) names the colleague's session beside the answer. It goes on
  from the answer it names. Two askers do not hear each other's later questions.
- **Another maker can take it up.** The lines are the record's, so the role's settings decide who runs it, today as at first.

## When it is not possible

It is said at once, with what to do instead, and nobody waits:

| | |
|---|---|
| It is still on a question | Ask once that answer is there, or ask the role for someone else now |
| The asker's role may no longer ask that role | As for any question by role, with whom it can ask |
| The companion was taken out of the settings | Who there is |
| Whoever is asked waits for the asker | Ask that session where only it can say, or answer with what there is |
| It would be asking itself, earlier | What was said there stands above |
| The person's conversation, a task's writer, a helper or a reader has ended | It can answer nothing more |
| It was stopped | It answers nothing until the person goes on with it |

Someone on duty who answered a question for their role is named in the answer too. They are still there, so the next question goes to the same
conversation and waits its turn, [also over a restart](205-between-conversations.md).

A question that failed to start says nothing about the colleague. The next one goes on from the last who worked.

## How it works

A colleague still ends with its answer. Nothing stays open between two questions: no program, no place among the running ones, no wait to
come back from. The next question starts a session with [its own copy of the lines](92-branches.md). `Requested` names where they come
from in `origin`, beside the asker as `parent`, and `session.branched@1` names [each line of the copy](179-told-once.md). So a restart, a stop of the asker, a limit and a move to
another maker are what they are for every colleague, and a page can lead from each question back to the one before.

The door's reply fixes which colleague and up to which line. That one has ended, so writing the start later, after a restart too, copies the same lines.

## What was not chosen

- **Keeping the colleague open.** It would hold a consumer and the asker's folder for a question that may never come, and the asker could never
  be done with it.
- **Opening the ended session again.** Its end is what the asker, the task's evidence and the page were told.
- **Going on by itself where the same companion is asked twice.** An independent second view would silently stop being one.
- **A name for the thread.** The agent would have to keep another id beside the one that is in the answer.

## What it does not do yet

- Each question sends what stands of the exchange to the model again. The provider's own memory of the first one is not picked up.
- Two questions to the same colleague in one breath can both go on from the same answer. Each answer names its own session.
- A colleague works in the asker's folder. A question for another workspace reaches its role and its settings there. Work in another repository's
  own copy is [a part](135-rooms-and-replies.md) and not a question.
- A helper that has ended cannot be asked on. Start one with the rest.

## What happened in a conversation

In a trial with Claude Opus 5.6 (xhigh), a studio asked a gallery which hall a group with strollers could use.
Only the gallery had the room descriptions. The host closed just as the answer arrived and the studio finished its reply
after restart. On another restart it asked only how late “that hall” stayed open and how many it held. The gallery
answered 18:40 and 27, the figures in its own record. In the earlier build the colleague had to ask which hall.

The studio then looked up the changed [duties](170-who-works-where.md). When the person asked about the entrance without
naming a contact, the studio consulted the newly assigned guide, who knew the route. The two questions for the first
guide were linked by their session origin and the third was separate. The contact choice was the agent's in this run.

The window keeps the actual session and the line where each new question arrived. While the answer is waiting for
the agent's next turn it shows work in progress. A folder that belongs to the original conversation stays a conversation
folder for those it called in, too. The role can belong to a different workspace.

## Where it is held

[Question](../../src/Daoris.Runtime/Question.cs) decides who goes on from what, [Branch](../../src/Daoris.Runtime/Branch.cs) copies the lines and
[the tool's own words](../../src/Daoris.Configuration/BuiltIn.json) tell an agent.
[The runtime tests](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) hold the second and third question, a restart between, a fresh one, the next
writer, a long exchange and each refusal. [The host test](../../tests/Daoris.Host.Tests/RegularsTests.cs) has an agent go on with a companion by
nothing but the first line of the answer. Its agents are scripted: it proves what each was given, not when a model would ask on.
