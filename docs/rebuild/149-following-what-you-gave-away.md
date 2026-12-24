# 149. Following what you gave away

A person gives four things to four places: two rooms, a project and nobody in particular. What they want to know next is who
has each one, what it is stuck on now, and what came back. The host knew all of it. The page told it in three places that did
not agree. This serves goals 1, 6, 8 and 10 in [the purpose](../purpose.md), and goes on from
[following work](136-following-work.md) and [one line for an output](147-one-line-for-an-output.md).

## What disagreed

One conversation without a project, with one part back, one that asks, one at a usage limit and one that was given up:

| | In the conversation | Over the box | Beside it |
| --- | --- | --- | --- |
| At a limit until 00:30 | A spinner and a running clock, no *until* | A clock, no *until* | Twice, in different words. *Until* in one of them. No mark, since the fold stood in its place |
| Given up | *Not handed over*, without why | An empty ring, counted as back | *Dropped*, not counted as back |
| Back | 1 | *2 of 4* | *1 of 4* |
| The question | Led to the part | Led to the part | Could be answered there |

A conversation on a task had a second, poorer list of the same parts.

## One account

- [accountOf](../../src/Daoris.Page/src/core/handing.ts) says how a part stands, who has it, what it waits for and until when.
  For one that ended without a result it also has what its agent said last. The line in the conversation, the bar over the box
  and the column beside it all read it, and [markOf](../../src/Daoris.Page/src/molecules/people.ts) gives each state one mark.
- `tally` is the one count: *1 of 4 back · 1 without a result*, and *2 still out* for questions.
- Nothing here is judged again. The host's row says the state and the reason. The page only tells apart a part nobody has yet
  and one that ended without a result.

## The bar

What waits for the person stands first, however deep the part is. Its button opens the answer beside the conversation with the
keyboard on it, and the conversation stays. A permission or a decision that has no card there opens the part, as before.

Otherwise the bar gives the count. While nothing moves it also names what holds everything up: the first part that is not merely
waiting for another one. A part at work further down counts as moving. The bar goes once nothing is out, since a part that is
stopped [goes back to whoever handed it out](../../src/Daoris.Work/Team.cs) without an answer and nobody waits for it.

## The column

Each part has one line: its mark, its name and place, since when it stands so or until when, and below that who has it and why
it waits. What came back begins on a third line, and so do the last words of an agent that brought nothing. The person steps
in with whoever has the part from that same line. A part that was given up goes on when it is opened and written to.

What the agents asked one another stands [in the same list](169-following-a-question.md). So **Who is on it** lists only those who
work on what is open and were not brought in for an answer. Everyone, with the parts they are on, is behind the people in
the heading. **What holds it up** on a task speaks of that task alone. The parts come right after the results.

A part with parts of its own keeps its mark. The line under it counts them, and pressing that line folds them. This is
`disclosure` of [RailRow](../../src/Daoris.UI/src/context/rail/rail.tsx). A hand-over has the state `waiting` for work that
someone has and that stands still. It shows a clock and no running time.

## Not here

- The list at the left still marks a part that ended by where it came from. It tells where work is, not how it went.

## Evidence

The gallery state `handed-out` is the conversation above. [Its check](../../src/Daoris.Page/src/gallery/interactions.ts) answers
from the bar, compares the marks and counts of the three places, folds a part, opens one and comes back, in a wide and a narrow
window. [relay.test.ts](../../src/Daoris.Page/relay.test.ts) and [team.test.ts](../../src/Daoris.Page/team.test.ts) hold the
rules, and were seen to fail first.
