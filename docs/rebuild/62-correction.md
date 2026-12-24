# 62. A colleague can correct work

[Purpose](../purpose.md), goals 1, 2, 5, 6, 7 and 9. [Decision D47](../decisions/D47.md).

## Three good reviews and the wrong name

A nature column moved from the signature 苇间 to 松枝. We ran the behaviour of
[the previous block](61-learning.md) on a clean local home at `9df4949`. A console stand-in
set up two workspaces with no repository. It allowed the writer to use `learn`. Claude
Sonnet 5.5 recorded the old signature on the first request. After a restart, GPT-6.3 Astra
high received that record, the new signature and an explicit request to correct the record
for the next writer.

The permission check let the correction through. At event 554 the writer named revision 217
and the new words. At 555 Work refused because the writer was an agent. The draft still
used 松枝. After another restart Claude wrote the next notice using 苇间. All three readings
passed, including the last one, which faithfully applied the wrong version. The reading was
independent. The evidence supplied to it was stale. A fourth reading with that evidence
would have had the same problem.

The [previous trial](61-learning.md#the-same-columns-with-learning-enabled) had missed this
because its stand-in performed the correction. The same gap was already visible in the
[team design](56-sustained-use.md#i-a-child-lands-and-the-holder-steers-piece-7). The lead
could hand work out but had to bring the person back to intervene in it.

## What was already there

The two designs made independently from the purpose agreed that a colleague should be able
to intervene and that a correction needs a source. One proposed a second review of every
rule an agent made. The other proposed following the references to re-examine affected work.
The comparison with the product found that the role already controls each tool, the board
already relates tasks to their holders and descendants, and the work record can already
trace a lesson to the sessions that received it.

[Claude Code](https://code.claude.com/docs/en/permissions) also distinguishes allowing an action,
asking first and denying it. [LangGraph](https://docs.langchain.com/oss/python/langgraph/memory)
shares experience between conversations by namespace. Daoris already has both mechanisms in
the [role settings](39-configuration.md) and the [scope of a lesson](61-learning.md).
The missing behaviour was to honour them through to the result.

## Who can correct what

The same `learn` operation covers writing, replacing and withdrawing. The holder of a task
can correct the current project entry or its own role's practice there, including a version
the person recorded, and a [companion](151-companions.md) what that one learned anywhere. A role can ask first, act directly or lack the tool. The window test
uses a single approval for an edit. Earlier versions, their authors and the sessions sent
each one stay on the board. Scope chooses the audience. Authorship says whose experience
this is. An independent reader gets the project's shared experience, including contributions
from agents, with the source attached. The writer's private practice stays with its role.
A correction affects future starts. Work does not rewrite an active session's instructions.

For work still in hand, the person or a holder above it can use the existing pause, resume,
stop and redirect operations. A holder needs the particular tool. Work looks up the same
chain of assignments used for handoffs and subtree versions. A sibling is outside that chain.
A change to one outstanding assignment keeps its identity. Changing the whole request still
retires its outstanding parts. A reply identifies the latest direction along with its author
on the task, so the old title cannot make the answer appear to be for the original request.

## The answer already on its way

We asked a lead to give a guide in another workspace a sunny route to check, then immediately
change the same assignment to a rainy route. Only the guide's settings named the two places
and passwords. The baseline opened six assignments and refused eight attempts to redirect
before the stand-in stopped the run. With permission fixed, the lead gave the work out just
once. Work recorded the change at 1478 and Runtime recorded the message at 1484. The turn
that began at 1488 still had the original brief as input. It returned the sunny route at
1593. A later reader could see the answer but could not tell which request it answered.

Work already follows the delivery of a team's replies. It now uses that evidence for
directions on ordinary work too. A driver can confirm receipt in the current turn.
A queued message needs a turn started with that message. If the old turn closes first,
the same assignment continues in the same room. A stop still takes precedence.
In a trial that always queued directions, the guide looked up the changed task itself
and answered correctly twice. Preserving live receipts avoids forcing a new session
when the driver has already confirmed delivery. A receipt establishes delivery, never
whether the writer understood it. A later direction can arrive live while the team's replies are still
queued. Its receipt settles only that direction. Until the replies reach a turn, a close still
yields. The duplicate check uses the same current question the lead sees on the reply. The
board distinguishes an agent's shared experience from a quotation of the person's words.

In two trials a reader looking for a signature in the second workspace tried Codex's
built-in `list_mcp_resources`. Even with a fresh project root the driver ended the reading
when it saw the tool's name. The event reports an action. It uses the same observation path
as other native actions. The driver's launch check for configured servers stays in place.

## The final run on 21 December 2026

A console stand-in set the roles, opened five requests and restarted the host between them.
It asked explicitly for the correction and the change of route. It supplied neither an edit
to the record nor a replacement delegation. Claude ran Sonnet 5.5 (medium requested, effort
unreported). Codex ran GPT-6.3 Astra high. Each reader came from the other maker. Times are
from the recorded opening to the reading, rounded to a tenth of a second.

| Request | Writer | Reader | Result | Seconds |
|---|---|---|---|---:|
| 156, establish the signature | Claude 174 | Codex 262 | 苇间, revision 216 | 13.9 |
| 439, correct it | Codex 457 | Claude 600 | 松枝, revision 531 replaces 216 | 20.5 |
| 760, another notice | Claude 778 | Codex 867 | 松枝, both received 531 | 13.4 |
| 1045, same words in the other project | Claude | Codex | No signature, neither revision supplied | 21.0 |
| 1367, change a delegated route | Claude 1385 then 1599 | Codex 1701 | 石洞, 灯塔, 松枝 | 36.7 |

There was one split, one redirect and one guide session. The direction at 1493 reached
Codex 1447 in its current turn, confirmed at 1503. The guide answered at 1552. The lead
received it under the changed direction at 1594. The record showed all five requests done
after another restart. In an earlier run a reader also caught a writer inventing a time
of day and returned the draft for correction.

The role instructions named the operations to use and the exercise supplied the route data.
This shows the two makers can carry out an authorised change. How a team chooses to intervene
without that instruction remains open. The match for repeated delegation still compares
words. These runs used no repository for the tasks and no person using the desktop.
