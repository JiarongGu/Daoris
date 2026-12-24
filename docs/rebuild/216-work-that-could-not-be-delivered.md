# 216. Work that could not be delivered

A person opens a request on a repository. Its checks fail on every attempt, or the main line refuses the
change. The person should find it in the list with the reason, look into it when they like, and send it on
from where it stands. Serves goals 3, 6 and 8 of [the purpose](../purpose.md), and carries out what
[note 56](56-sustained-use.md) decided for the review limit.

## What went wrong

Reproduced on the trial build, each by a test that failed before the change:

| What happened | What the person saw |
|---|---|
| The last attempt at a check failed | Delivery answered `abandoned`. Work returned the checkout and ended the request, which cannot be sent on after that |
| Delivery answered `blocked` or `stale` | The request went back to `ready` and the list said “Not started” |
| The person claimed it again with no new words | The old attempts still counted, so one more failure stopped it again |
| A pause came while it was checked, then a resume | Nobody went on with it. Only a part handed out by a lead did |
| The person stopped its writer | “Not started” |

## What stands now

**Delivery never gives work up.** At the last attempt it answers `blocked`, whether a check failed, work was left
outside the branch or the landing did not go through. Tries bound what goes on by itself. An outcome other
than `fix` leaves the task with someone, so whatever they send on starts at the first attempt. A check a stop or
pause interrupted counts neither way.

*Rejected:* starting the count again only for a failed check, told apart by the `checks` attribute. Two of the
four ways to reach the limit carry none, and the person who sends those on would meet the same early stop.

**The request is the person's, as a merge that needs them already was.** A blocked or stale request takes the board's
`person` status. That status already keeps the checkout, offers claim, redirect, pause, stop and abandon, shows
Delivery's reason on the page and names it as the cause of the person's step-in. A part still goes back to its lead with the reason.

*Rejected:* leaving it `ready` and reading the delivery outcome beside it. The list, the page, the count of step-ins
and the standing given to agents would each need the exception. While it is `person`, a request cannot be split or
wait on another. A redirect sends it to a writer who can do both.

**Delivery's words open with the reason.** The list shows their first line (“Could not be delivered: unit did not pass in 3
attempts.”). The commit, the attempt and the output follow, on the page and in the next writer's start.

**A resume always has someone go on.** A pause during a check marks the request as a pause during writing does, with or
without a lead, for a repository or for plain work. The writer starts in the same place with the draft and anything the
check had found as the pause came. A landing that beats the pause finishes the request, and nothing is left to resume.

**A stopped request reads as stopped** and leaves the list of what needs the person. It can still be claimed or redirected.

A request handed back up its own chain word for word was refused already. The test that says so by name, with the
advice the agent gets, is back.

## Not done

The writer starts again after an interrupted check even when only the check is missing. Submitting the same commit
again would save that session. It needs a claim of its own for every task a single resume reaches, and the
rule for parts would have to change with it.
