# 222. Which result is the one to go by

A person asks for a notice, gets it, and changes the time. Until the new notice is back, the old one is still on screen
with a download button. This note says who decides that it is the old one, and how every place says so. It adds to
[results that are kept](101-results-kept.md) and to [words that come later](209-answers-and-later-words.md).

## What happened

A real window run on 25 December 2026, with work that had no repository. The pages were saved as text and pictures at
each step.

| Step | What the window showed |
|---|---|
| Version 1 had passed, then the request changed | The result was gone from the side panel. Nothing led back to it until the next version came |
| Version 3 said two o'clock and was being read by another maker. The person wrote that the time was now half past three | Version 3 stood under *Result* with *Download* and *Open beside*, and nothing about the change |
| The reader was let go and the writer started, both as intended | The timeline said that the reader could not finish checking, as if it had broken down |
| Version 4 came back and passed | Only now was version 3 marked as revised later. Its reading still counted as failed |

The work itself went right. What the window said could have sent somebody out with the wrong time.

## The three things to know

A version can be passed by the next one, or by the request. The page knew the first, because it can see a newer version.
It had no way to know the second, and showed nothing. A guess in the page would have been a second opinion on what
[Work](../../src/Packages/Daoris.Work.Facts/Board.cs) already holds: every change in order, and the last one each version
was written from. So Work says it, once, as `Overtaken`:

| | Another version is on its way | Nobody is at it |
|---|---|---|
| The request moved after this version | *Request changed. The new version is not back yet* | *Request changed. This version is from before* |
| The request is as it was | *Being revised. The new version is not back yet* | nothing: this is the version to go by |

- The order of the record decides, never a time of day. After a restart the same record gives the same answer.
- Changing the request counts, and so does correcting or taking back something said earlier. A correction that ends
  where it began counts for nothing. The line in the next writer's start that calls a draft older than the change now
  asks the same question, so the writer and the person are told the same.
- A version keeps the number it was handed back with. The history, the timeline and the panel read that one number.
- It holds for a result that had passed, for a part's answer and for what a project's writer submitted alike. An approved
  version stays on show while the next one is written.

## A reading that was let go

A reading ends without a verdict in three ways, and they were told as one.

| What ended it | Said | Looks like |
|---|---|---|
| The request changed, or words were added that the reader never had | *stopped this check because the request changed* | at rest |
| Somebody stopped it, or the task was paused | *did not finish checking it* | at rest |
| The program failed or was cut off | the same words, with the reason | a failure |

None of them is a pass, and none leaves a verdict on the version. A verdict given before the change stays with the version
it was given on.

## Where it is said

Each place had its own way to mark an older version. They keep it, and now take the host's word as well as the count.

- **The task's column.** One line above the text gives the number of the version and why it is behind. The buttons are
  the same ones: *Download* becomes *Download earlier version*, and the file saved has the version in its name. Folded, the
  heading still says it.
- **The conversation, its outputs and Results.** `OutputItem.outdated` and `ShelfItem.outdated` take the words. They come
  first in the line, because a narrow line loses its end. Where a newer version is already there, the line says
  *Revised later*, as before.
- **The review card.** Two more states, `superseded` and `stopped`, both without the colour of a failure.
- **What goes on to others.** What a part gave back is told with these words above it. The writer of such a version is not named
  as the one who took the work over.

In a panel of 280 pixels the line fits in one row in Chinese and in two in English.

## What can be used again

The old version can be read, compared, copied and saved. The person can still take it as the result. After a change that
was stopped, that includes a version that had already passed. Home uses the reason in place of the old text. If only
files came back, the newest text is marked as earlier and the files use the number of the actual draft.

When a conversation gives a part another file by name, it can use only answers Work has received. The picker reads
`Answered` from the same fact as Work. Showing a previous answer for comparison does not offer a file the conversation
can no longer name. A part answers the conversation directly and the window says that it had no separate reading.

## What a first team does with a reading

On plain work, a reader can ask for changes and say what needs fixing. A newly copied writer now gets the existing
`reviseOnce` setting so the writer can address those findings and a reader can check the revision. A second request for
changes comes back to the person. No existing role is rewritten. An explicit policy wins, even a false value just written
on disk before the settings have been read again. [StarterTests](../../tests/Daoris.Configuration.Tests/StarterTests.cs)
cover both paths. This uses the same return and reading as a role the person configured.

## The goals

Of the eleven in [the purpose](../purpose.md):

| Goal | Here |
|---|---|
| 1. Agents work as a team | A part's answer says so too, when it was asked for again |
| 3. Agents assure the quality | A check that was let go never looks like a pass, and never like a fault in the work |
| 4. Makers complement one another | A reader of another maker who is replaced is not shown as one that failed |
| 6. The person gives the least input | One look tells which version to use. Nobody has to compare times |
| 7. Safety, and everything that is not | Nothing is hidden, locked or confirmed |
| 8. It runs steadily | The state comes from the record, so a restart does not change it |
| 9. An agent can be pulled back | A changed request shows at once on what it changed |
| 10. It fits any project | One rule for work with a repository and without |
| 11. The whole holds together | One number and one reason for a version, wherever it is met |

The starter also serves goal 2, starting work. Goal 5, learning from it, is unchanged.

## Orca

Read in a clone at `3e8ba6e3bf3`, by way of [the index](../entries/orca-index.md). Nothing of it was run and no code was copied.

| Orca | Here |
|---|---|
| `src/main/runtime/orchestration/db/attempt-outcome-projection.ts` works out an attempt's outcome from what was observed. Without an accepted report it is `finished_unverified` or `outcome_unknown`, with a reason, and never a success or a failure | Taken: one place projects the state from facts and gives its reason, and an end without a report is no verdict |
| The same file calls a task's outcome unknown while a sibling attempt is active | Taken in part: a second attempt does put the first one's result in doubt. Here the reason is known, so it is said |
| It treats an observation older than a minute as stale | Not taken. A result does not age. It is behind when the request has moved, which the record's order tells exactly |
| `src/shared/worktree/row-display/worktree-status-rollup.ts` keeps failed, interrupted, unconfirmed and done apart, so a stop does not read as a success | Taken for readings, in the states above |
| Its status hangs on terminals and panes | Not taken. A result here outlives the program that made it |

## Not chosen

- **Work it out in the page**, from the notes in the timeline. Every list and panel would need the same rule, and a page that
  has loaded half a long history would get it wrong.
- **Take the download away until the new version is back.** The person may want the old one, and it is theirs.
- **Mark the old version as failed or withdrawn.** Its reading may have been a pass, and that was true of it.

## Evidence

Each was seen to fail without the repair, for the fault above.

- [RequestTests](../../tests/Daoris.Views.Tests/RequestTests.cs): a change during a reading, after a pass, on a part and in a
  project; a stop after a change; a version its reader sent back; words added; a correction that comes back to where it was.
- [PlainWorkTests](../../tests/Daoris.Host.Tests/PlainWorkTests.cs) runs the case above through the host with scripted agents,
  from the change to the pass of the next version.
- [outputs.test](../../src/Daoris.Page/outputs.test.ts), [results.test](../../src/Daoris.Page/results.test.ts) and
  [team.test](../../src/Daoris.Page/team.test.ts): the words in every place, in both languages, and the names of saved files.
- [The gallery](98-gallery.md) has the moment as a step, `market-changed`. It was looked at in a browser without a window: the
  conversation, the side panel and the outputs, wide and narrow, in both languages.

- In the repaired Windows build, the same real record reopened with the interrupted reading marked as superseded.
  A change from half past three to four kept version 4 under an earlier-version download. A writer running
  `claude-opus-5-6` returned version 5 with the new time and `gpt-6.3-astra` passed it. Both used existing sign-ins.

## Not covered

- That run used changes from the person. The one automatic return from the starter was checked with tests.
- A version handed back with files alone has its number, but the list of versions shows only those with text, as before.
- A reader that starts just after the change was written down, and is stopped at once, reads as stopped and not as let go.
- While the current version is being read, its download stays out of the column, as before. It is in the conversation.
