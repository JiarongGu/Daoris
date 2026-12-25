# 60. Keep several kinds of work going

[Goals 1, 4, 8 and 10](../purpose.md) meet in one question. If the person leaves the machine
with several requests under way, which work will resume, who will do it and what will be
left when they return? [D45](../decisions/D45.md) records the choice.

## Two requests on one machine

A stand-in at the ordinary console asked for a short invitation to a birdwatching walk.
The organising role could choose a four-character meeting phrase containing a bird's name.
It asked for the leader's name. The stand-in answered once, then opened a separate request
to combine two households' shopping lists. Neither project had a repository. Nothing was
to be sent or bought.

The organiser used `note` to mark the leader confirmed and `hand_over` to pass its chosen
phrase to an editor. Only the handover contained that choice. The editor had to reuse it.
As soon as the other maker was working on the invitation, the stand-in quit the host.
The next host opened the same home without another instruction. A pass requires both checked
results, the original phrase, one confirmation, one handover and no further question. A
further opening must show the same results. Check the count and the phrase in the record
separately from the readers' judgements. A reader sees the request and the offered result,
with no access to the writer's private handover.

### Before the change

At `b5bf02d` a first run changed 海棠雀鸣 to 海棠鹭影. The reader questioned the source of the
phrase. A second request explicitly required the handover's wording. 白鹭无声 became 轻步寻雀
and the reader had no independent way to compare them. In both runs the shopping list passed.

For the comparison the person explicitly left the choice of phrase to the team. Its exact
reuse remained the editor's assignment. At 9.2 seconds the stand-in supplied the leader.
The organiser handed on 晨听黄鹂 and the host quit at the change of maker. At 19.1 seconds
the new host recorded the interruption. The list passed at 22.5 seconds. The replacement
organiser marked the leader confirmed again and handed on 海棠白鹭. The observer stopped
waiting after 135 seconds on the second host. There was no finished invitation. The repeated
work was already in the record before the wait.

## The design against the purpose

Independent designs from DeepSeek Flash and GPT-6.3 Astra started in separate empty rooms
with the eleven goals alone. A third agent, Claude Opus 5.5, compared them with the existing
system and the [earlier runs](55-own-work.md). A separate Claude Opus 5.5 proposal from the
same goals arrived outside that comparison. All three called for durable progress, shared
capacity and a way to spot lost work. They differed on when to transfer responsibility.
An elapsed lease or missed signal can draw attention to work. The [runtime](41-runtime.md)
can establish something stronger when a session's run is actually lost at restart. Since
[note 204](204-the-same-writer-after-a-restart.md) the writer then goes on in its own session. The replacements in the runs below came before that.

- **Work.** [The task and its room](49-layer-5.md) survive the old writer. Wait for its
  family to finish before another writer uses the space. A project that uses a checkout
  keeps the checkout and its changes. [Delivery](49-layer-5.md#delivery) still checks
  a submission. The recovery path has a bound and says why it stopped. It cannot establish
  whether an arbitrary outside service completed an operation without a receipt.
- **Capacity.** [Machine admission](50-admission.md) already accounts for memory and processor
  pressure across projects. It can let a smaller request through while another waits and
  protects an older request from indefinite bypass. These estimates guide placement.
  Actual memory consumption can exceed an estimate. The [account policy](44-limits.md)
  deals with a different question, whether the selected login can serve this work.
  Orca's [account switch](https://github.com/stablyai/orca/blob/94436098b37/src/main/providers/accounts/automatic-account-switch.ts)
  also excludes spent accounts. Here the role supplies the alternatives and the existing
  active-session count breaks ties between otherwise eligible choices before configured order.
- **Visibility.** [Views](51-surface.md) follows the last sign of progress in the record.
  After ten minutes of unexplained silence the open watch changes without a new message.
  Ten minutes is an initial display choice. Revisit it if normal responses often trigger it
  or people discover stalled work first. A known wait has its own reason. The usual
  controls remain available. A new sign of progress clears the notice.

A role can hand on work voluntarily as in [the plant exchange](59-handover.md). A capacity
change follows the configured order even when the agent did not request it. Neither gives
a second account the independence of a second maker. If real work shows an outside effect
repeated after loss, require evidence from that integration before resuming it.

## After the change

The same comparison ran again in a new home. The organiser used Claude Sonnet 5.5
(medium requested). Both writing roles used GPT-6.3 Astra high for the work in progress
at shutdown. The cut invitation turn had no model report. Its open session named the
Codex destination. The times below are elapsed since the first request, including time
while other work was happening.

| Seconds | Observation |
|---|---|
| 10.2 | The person named the leader, 小满, and opened the shopping list. |
| 11.7 | The organiser recorded one confirmation. |
| 14.5 | The organiser asked the editor to keep 白鹭同行. |
| 16.2 | The transfer to Codex took effect. The stand-in quit when the editor started work. |
| 20.6 | The reopened host closed both interrupted sessions. |
| 21.0 and 21.1 | Work placed two replacement writers. Neither needed a claim or another brief from the person. |
| 31.4 | GPT-6.3 Astra high returned eight pencils, two bottles of ink and one sketchbook. |
| 32.3 | GPT-6.3 Astra high returned the invitation with 小满 and 白鹭同行. |
| 36.2 and 39.4 | The list and invitation came back after separate Claude Sonnet 5.5 readings. |

The stand-in configured the roles, gave the two requests and one answer and operated
the host. It issued no manual move, retry or Continue. A second reopening showed the
same text and the same writer and reader identifiers. There was one `note` and one
`hand_over`. Both readings passed. The organiser and invitation reader used the same
maker in separate sessions. The reader received the final writer's result and the
effective request. It did not verify the earlier private message. We compared that
message with the returned phrase in the local record.

## Ended by force

On December 26 one piece of work went on through five ends of the host by force, as a crash would end it. It ran on the
Windows package built from `cad8ba4`. No project had a repository. The person asked for a handbook of a winter market and
moved its date once. The coordinator could give work out and nothing more was set. It asked a colleague in the hall's project for the
hall's rules and gave the handbook to a writer. Claude Opus 5.6 was to write three sections and pass the work to Grok 4.6 for the other
three. After each section its writer added one line to a ledger in the same folder. A Claude session that had written none of it read the result.

| Seconds | The host ended while |
|---|---|
| 48.4 | The first writer was between two sections. |
| 80.2 | The work had been passed on and nobody had it yet. |
| 134.8 | The new date had just been accepted, with the second writer in the middle of a turn. |
| 215.5 | The handbook was on its way back to the coordinator. |
| 231.2 | The reader had just begun its first turn. |

The coordinator's last answer ended at 275 seconds. The person was asked nothing. Each of the three pieces of work came back once and the
coordinator was told of each once. The new date reached the second writer 19 seconds after it was sent, with a restart in between. Two
commands that were to add a ledger line were cut off, one from each maker. Both agents were told the effect was unknown, looked at the
files first and found the line there. The ledger ended with six lines in order and no old date was left. The reader's
conversation with Claude had not begun when it was cut, so it opened again from Daoris's own record. No program outlived its host.

Two earlier runs found what this one needed: [a change that never reached the one at
work](../FIX-LOG.md#a-changed-date-never-reached-the-one-who-was-writing) and [an agent that could not go on when it was stopped in its first
seconds](../FIX-LOG.md#an-agent-stopped-in-its-first-seconds-could-not-go-on-after-a-restart).

## What the other checks prove

- A [host test](../../tests/Daoris.Host.Tests/PlainWorkTests.cs) failed when the first
  writer was called again. It now follows the work across two restarts, the second with
  a change to the allowed models. The agent that took the work on keeps it, with the note it was given.
- [Work tests](../../tests/Daoris.Work.Tests/BoardTests.cs) follow a replacement in a
  project checkout through submission, checks and return. They also exercise the
  replacement bound, a stop and an explicit refusal of a manual claim.
- A [controlled clock](../../tests/Daoris.Views.Tests/QuietTests.cs) advances an open
  watch without new messages. The session and task both change. A usage reading cannot
  keep the session looking busy. New output clears the notice on both rows.
- [Runtime tests](../../tests/Daoris.Runtime.Tests/LimitTests.cs) use driver reports
  and a controlled clock for limits. [Admission tests](../../tests/Daoris.Admission.Tests/AdmissionTests.cs)
  control machine load. The live trial used two real accounts with room. It neither
  exhausted a subscription nor forced the machine into memory pressure.

The first trial's interruption was a normal quit. The later one ended the host alone, with Windows still running, and
was driven from the console. A machine that loses power, multi-day use and sharing a particular project's external server or container need their
own evidence. The separate full window run in the [roadmap](../../ROADMAP.md) remains open.
The next responsibility follows the sources of an agent's decisions over time. The
difference between a writer's working choice and a fact a reader can verify matters there.
