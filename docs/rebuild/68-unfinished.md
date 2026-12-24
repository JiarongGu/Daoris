# 68. One answer for the printer

A spring postcard has its first line. The person wants a print-ready second
line bearing a four-character signature they will choose themselves. Writing
the card, pointing out what is missing and choosing the name are three
different jobs. Which one did the person give the team?

[Purpose](../purpose.md) goals 2, 3, 4, 6 and 8 meet here. The team should do
everything it can on its own, leave the decision with the person and finish
the original request once the person answers. A person can be away longer
than a desktop stays open.

## Where the question went

In [the gallery](67-recall.md), a reader once accepted a request for more
material in place of a volunteer's slip. The material was already in that
project. Consulting its record solved that case. The postcard's signature
really is missing.

On 22 December 2026 at `506c147`, the stand-in opened task 146 in an ordinary
workspace through the Host console. The writer in session 164 asked for the
signature. Its message was on record at 226. Its turn ended at 229 and the
session waited for the person at 230. The stand-in closed the Host before
answering.

On reopening, Runtime recorded the lost run and ended the leased session
at 268–269. Work replaced the writer. Session 287 asked again. The stand-in
answered once and reader 418 passed the exact card. Counting the one answer
alone would have missed both the repeated question and the extra writer turn.

## What to keep

DeepSeek Flash and Claude Opus 5.5 each received the purpose alone in a
separate room. Both put responsibility for resuming with the team. Flash
proposed a heartbeat and escalation in stages. Opus proposed recording each
blockage and checking for progress independently. A GPT-6 comparison with
the working system found that Work already owns the assignment, its returns
from colleagues and the person's directions. Runtime already records what
the agent said and whether the turn ended. In Orca at `94436098b37`,
`bot-unanswered-question-note.ts` carries an unanswered question forward and
`codex-async-question-title-hold.ts` preserves its visibility during other
activity. Here the same conversation can show the original words.

Silence while someone chooses a name tells us nothing about a stuck agent.
A timer, a second list of blocked jobs and a compulsory chain of people to
consult would all create work during that silence. [D53](../decisions/D53.md)
keeps the question with the conversation. If the person needed to answer
after the task itself had ended, we would have to revisit that choice.

## The task keeps its place

[Copies](../../src/Daoris.Copies/CopiesService.cs) keeps a task's room or
checkout until Work gives it back. The board keeps the writer's claim.
[Runtime](41-runtime.md) can therefore retire the lost run without failing
a writer whose turn finished and who has nothing in flight. It replays the
session and its folder reservation. An answer uses the ordinary Send action.
Work already carries what the person said into the independent reading.

This is a wait for input. The next message can also be a batch of replies
from colleagues. [Work](49-layer-5.md) still knows who owes the answers and
sends them to the current holder. Recovery has no reason to interpret the
writer's text or attribute it to a person. A writer in the middle of a turn,
or waiting for a helper, another agent or an account, [goes on as well](204-the-same-writer-after-a-restart.md).
A session that only reads ends. A stop still ends access. A stale start still fails.

The ordinary writer's brief explains how to ask in the conversation when
only the person can help. The reader checks whether the requested work
was delivered. This is a judgement about the request. A writer can still
submit a poor result and a reader can still make a mistake.

## Two requests with the same template

In a fresh test home the stand-in configured a Claude writer with one
revision available and a Codex reader. Both had access to project history.
All the runs below used Claude Sonnet 5.5 (medium requested, effort
unreported) and GPT-6.3 Astra high. The console supplied a short template
and the request. Nobody chose an agent, repeated the request or relaunched
the work by hand.

On task 146 the writer asked for the four characters. The stand-in quit
and reopened the Host twice before replying. Both times the same words
were visible in session 164. The record shows one completed turn before
the answer, at 217. Both restarts (221 and 272) preceded the one reply
at 322. The same writer completed its second turn at 369. Reader 398
checked the answer, formatting and text and passed the card on the first
reading, 23.3 seconds after the reply. From opening to delivery including
both restarts took 32.5 seconds.

> 春天把一封信交给了风。\
> ——枝头听雨

Task 601 in another workspace asked for the missing details and the reasons
only. Writer 619 identified the absent name but also speculated about
illustrations and dimensions. Reader 732 asked for those assumptions to
be removed. Writer 861 kept the missing signature and explained the format.
Reader 952 passed the revision. This took 53.5 seconds, with no question to
the person and no need to supply a name.

## Who owes the next message?

A review found three ways a writer could appear idle while still owing
work. A failed or overflowing turn can end in the same state as a question.
Losing a run can leave a mid-turn message unconfirmed. A question sent to
another agent can still be open. Regression cases reproduced all three.
The existing replacement path handles these interruptions. In particular
it carries the person's words from the task to the replacement.

We also reopened [the bird club](66-materials.md) while the station was
reading the tide table. The original lead waited, took the station's reply
and delivered the right notice. Its session showed **Waiting for you**
while its task already named the station as the party responsible.
The session list now takes that information from the board. It shows
**Waiting for the team** under Active. A pending question to another
agent also belongs there. A permission decision still has its own card.

In one follow-up run the lead handed back early and a replacement finished
the notice. To exercise the live wait, the stand-in set the lead's role
to end its turn and keep the conversation open until the station replied.
On task 151, session 169 showed the team wait on both sides of a restart.
The station's interrupted session 232 gave way to 355. Its reply went to
169. Reader 577 passed the 08:45 notice for 石帆渡. One delegation, no
person's reply, 32.8 seconds including the restart. The lead used Claude
Sonnet 5.5 and the station and reader used GPT-6.3 Astra high.

The console recorded a 67 ms gap between the board clearing the wait and
the session starting. A regression test caught a premature request for
the person's attention in that interval. The team indication now covers
the handoff until the session moves.
