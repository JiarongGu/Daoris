# 59 — Handing work on without going in circles

[The purpose](../purpose.md) gives the person one job here. Say what only they know.
Agents find the other answers, decide when to pass on unfinished work, and check the result.
The trial exercises goals 1, 2, 3, 4, 6, 7 and 9 in one request. [D44](../decisions/D44.md)
records the choice. [Note 58](58-team.md) supplies the team and its separate projects.

## A plant exchange

A stand-in used the ordinary console in an empty home. No repository, files to edit, manual move,
Continue message or person assigning the work. The request was for two sentences to post in a
community group, with the schedule, the writer's own offer and a per-person limit. Send nothing.
The person supplied one answer to the editor.

> 我用薄荷换迷迭香，每人限两盆。

The role could consult the garden project about events or a library about loans. Only the garden
role had the time and place. Its material also named another exhibition on a different day.
The editor's settings made collecting and finishing separate responsibilities. A reply from a
specialist is material for the collector. A handover from that collector identifies the finisher.
Both use the same role. These instructions belong to the example. A different team can let
one agent do both jobs.

On the earlier build the answer reached the first writer at 4.2 seconds. It delegated the
schedule. The next writer opened at 14.5 seconds with the garden reply and without the person's
answer. At 18.2 seconds it asked again. The record already contained both answers.

Three observations changed the trial or the product.

- With handover optional, a writer used both answers and finished the work itself. This showed
  that the answer survived a new session. It gave no evidence of an agent initiating a transfer.
- With an ambiguous distinction between a reply and a transfer, the writer again finished the
  work. Its reader caught the unsupported change from Sunday to *this* Sunday. The role now
  distinguishes the two inputs and asks for facts separately from inferences.
- Another writer stayed in its session. The garden reply was on the board, yet the writer
  was still waiting when the bounded observation stopped. The old route delivered replies
  only at a new start. Work now delivers to a waiting writer as well.

## What actually ran on 2026-12-21

Times are seconds since opening task 166 in the final home. They include overlapping work.
The stand-in configured roles, inspected the accounts, opened the request, answered once,
and separately allowed the writer to record notes in this workspace. It did no editing or forwarding.

| Seconds | Evidence in the local record |
|---|---|
| 0.2–10.4 | Writer 184, Claude Sonnet 5.5, asked about the person's offer and delegated the schedule at 7.4. The garden question contained no personal answer. The person's reply became entry 8. |
| 15.6 | Garden session 247, GPT-6.3 Astra high, returned Sunday, 9 to 11 in the morning, at 海棠廊. Work sent this as entry 11. It started the next turn of 184 without the person. |
| 17.6–19.7 | The writer recorded the materials after one permission answer. Its own `act.hand_over` at 437 carried the facts, the missing calendar date, the remaining two-sentence draft and the instruction to send nothing. |
| 21.4 | `session.moved` at 465 recorded `byAgent`. There was no `session.move` command. The old run closed at 473 before the next opened at 502. The new turn used entry 15 with the handover. |
| 28.0–32.8 | GPT-6.3 Astra high recorded the finished notice without another permission question and handed it back in session 184. It could not pass it back to the earlier model. |
| 32.9–37.2 | Reader 625, a fresh Claude Sonnet 5.5 session, received the request, answer, schedule and draft. It passed the draft. The task returned and reopening showed the same two sentences verbatim. |

> 各位邻居，社区植物交换日活动安排在周日上午9点至11点，请大家在海棠廊集合。我想用薄荷换迷迭香，每人限换两盆。

Reversing the two makers exercised the other route in a fresh home. The first harness
waited for an idle state even after the question appeared. Codex was waiting inside its
turn and the observation timed out. The stand-in then answered when the question was
visible and Send was available. At 11.6 seconds GPT-6.3 Astra high received the only
personal reply. It ended its initial session. The next session, 487, opened at 20.6
seconds with that reply and the garden's answer. Codex called `hand_over` at 32.4
seconds. Claude Sonnet 5.5 finished the notice. A fresh GPT-6.3 Astra high session
checked it and the task returned at 49.3 seconds. Again, one workspace permission
covered both notes and the stand-in never pressed Move.

In both directions the independent reading was from another family than the finisher.
In the first example the collector was also
Claude. Claude reported the model, without effort. Its requested effort was medium.
The Codex driver reported both model and effort. This is evidence for this particular division
of work. It does not establish the separate desktop development run in the roadmap.

In a second workspace the same role needed permission for each of two note calls. The stand-in
answered once per call, granting each just once. The reader of task 818 refused to certify the
entries from the writer's assertion alone. Work now confirms a writer's actual entries in order
when their entire text already appears in the request or draft. Repeating the probe on task 1076
gave two new asks, 1138 and 1152, and a checked result. That probe used Claude Sonnet 5.5 for
both sessions and disclosed the fallback. A receipt confirms the entry, not the truth of its contents.

## Where responsibility changes

The [Agents SDK handoff](https://openai.github.io/openai-agents-python/handoffs/) passes control and
can filter the history a recipient sees. Orca's
[handoff context](https://github.com/stablyai/orca/blob/94436098b37/src/shared/native-chat/transcript/agent-session-handoff-context.ts)
preserves context when changing conversations. Here the existing session record already identifies
the request, who spoke, the tools and the turn. A second copy of the conversation would need its
own rules for corrections and restarts.

- A question for a specialist uses `split`. Its answer belongs to the requesting task. Work
  carries an ordinary reply from the person only on the task that session holds. The board,
  a task-filtered history, later writers and the independent reader use that same record.
  A service message never becomes an answer from the person.
- The last reply wakes a lead that has yielded. If the lead still holds the work, one offer
  carries all the answers. Only a turn started on that offer can finish that batch in place.
  A hand-back already in flight still yields. The operation key, input entry and delegation
  sequence let [Work](49-layer-5.md) make the same distinction after restart.
- To pass on the work itself, declare the tool `hand_over` of kind `act.hand_over@1`, allow it
  for the role and give the role's cast a `next` list. The trial used Claude followed by Codex
  with Claude also listed as a possible return. The [runtime](41-runtime.md) chooses an unused
  provider and resolved model, ignoring account changes. The receiver keeps the conversation,
  the role's permissions and the caller's note, and is told [what is still out](171-taking-over.md).
  A failed choice tells the sender to finish.
  One accepted transfer per sender prevents that failure from triggering another transfer.
- The [window](51-surface.md) distinguishes an agent's handover, a person's intervention and a
  [limit](44-limits.md) switch. The latter two have separate reasons for choosing a cast.
  The person can take over selection while a conversation waits for them.

The runtime tests exercise a return attempt and an unavailable account. A state transition
test checks that an interrupted or stopping turn cannot make the requested handover.
They also exercise a helper handing off before it returns, a handover too large for a candidate,
a driver with mid-turn steering and a person switching a parked conversation after restart.
Work tests exercise an unchanged request sent back up the chain, duplicates in one list,
a paused or answered request sent again, a changed request, another destination and
reopening between an offer and its turn. These checks use exact wording and destination.
A new instruction can justify a fresh question. Different wording can still express the same
question. The run demonstrates that the necessary answers reached the agents, without a claim
to detect every paraphrase or every loop across unrelated sessions.

## Direct settings and the two drivers

The local Claude Code help (bundled 2.1.330) exposes model, effort, permission mode and setting
sources. The [Claude driver](42-claude-driver.md) supplies the selected model and effort, uses
manual permission responses, clears inherited setting sources and supplies Daoris tools through
its own MCP configuration. Direct interactive use can load the person's other setting sources.
The local Codex CLI (0.177.4) exposes model, profile, sandbox and approval selection.
The [Codex driver](45-codex-driver.md) passes the role's model and effort to the app server,
requests the read-only sandbox and supplies dynamic tools and its approval policy. Neither
driver inherits an arbitrary interactive tool set. Both executed the same authorised note
action here. This comparison covers the configured role and that action. Parity for all
direct settings, especially native file operations, remains unproved.
