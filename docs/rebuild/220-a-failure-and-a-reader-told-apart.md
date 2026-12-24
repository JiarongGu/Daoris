# 220. A failed check runs again, and a reader's end says why

A check that went red once answered for every later submission of the same commit. A reader ended for asking for a tool it was not given was
reported as one that “did not exit cleanly”. Both spent a task's attempts and hid what had happened. This serves goals 3, 6 and 8 in
[the purpose](../purpose.md) and closes items 18 and 28 of [note 55](55-own-work.md#the-build-list-placed).

## A failure belongs to its submission

In task 11240 the checks ran once and went red. Two writers could not reproduce it and handed back the same commit. Each was shown the first run's
output again, and the task reached its limit on one run.

Delivery keeps [what ran](../../src/Daoris.Delivery/DeliveryService.cs) as evidence for later submissions of the task. What it keeps now depends on
who judged:

| Result | The same commit handed back |
|---|---|
| a program passed | carried, with no copy and no run |
| a program failed | run again on a fresh copy |
| a reader passed it or asked for a fix | carried, under the [conditions of note 49](49-layer-5.md#role-requirements-slice-9-built) |

A program can fail by chance or because of the machine. A reader's findings are a judgement of that very patch, and asking for them again would pay
a second time for the same answer.

A restart during a submission repeats nothing that finished. The submission's own result answers there, whether it passed or failed.
Every submission still counts as an attempt, so the declared `tries` bound the reruns.

*Rejected:* keeping passes alone, for programs and readers alike. It is the smaller change, but each writer that hands back the same commit would then
start the readers again.

*Rejected:* counting an attempt only when something ran, as an older line did. Each attempt now runs what failed, so the count is
already one of runs. Where only a reader's findings stand, the attempts must still end.

## What ended a reader comes first

A reader ended mid-turn is always cut and never exits cleanly. [The judgement of its report](../../src/Packages/Daoris.Delivery.Facts/Facts.cs)
looked at that before the reason that had come with it. The reason now goes first. A report that carries one was never accepted, so nothing passes
that did not pass before.

The reason also says what was asked for:

| Maker | Before | Now |
|---|---|---|
| Claude | broken launch | A read-only session asked for Bash, which it does not have. |
| Codex | Unexpected approval in a read-only thread. | Unexpected approval in a read-only thread: item/commandExecution/requestApproval. |

A tool of a server is named `server/tool`, as the window names it. Every other broken launch of Claude keeps its two words.

## Not done

- A reader is not told at its start which tools it has. The older line did that. The record now shows which tools are asked for, so whether it is
  worth the words can be read there.
- A reader that saw a failed program in its brief may have asked for a fix because of it. Its findings stand on the same commit even when the program
  passes the next time. Note 49 already leaves the outcomes shown to a reader out of what its verdict depends on.
- Nothing here was run with a real account.
