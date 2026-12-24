# 115. What a reply hands over

A person reads an answer, sees which files came with it, checks what changed and goes on. The panel beside the
conversation holds the same things for the whole session. Both used to tell one file twice: once as a document card
and once as a changed path. The steps were told a third time, under an answer whose tool lines already showed them.

## One thing, one row

[bundle](../../src/Daoris.UI/src/outputs/core/gather.ts) decides what counts as one thing.

- A delivered file and the lines changed in it by the same reply are one row. The name opens the file and the line
  count opens the review at that file.
- A changed file nobody delivered has its own row, and opens the review.
- Older versions, and changes from earlier replies, stay under the newest row. Two files that only share a place are
  not versions of each other. The host says so with `series`.
- A change whose files all stand as delivered files is not a second unseen item. The count in the page's head is the
  number of things delivered.

[The row](../../src/Daoris.UI/src/outputs/list/row.tsx) is the same component in the conversation and in the panel.
Under an answer its actions stay visible. In the panel they appear with hover or the keyboard. When room runs out the
folder and the size give way before the name does.

## Under an answer

The files stand below the words and above the line that ends the turn, as wide as the text and the message box. Two or
more changed files get a heading with the total and one review. A reply that delivered nothing shows nothing. The steps
stay with the conversation's own tool lines. The file's menu opens the steps for that reply without repeating an earlier failure after a successful retry.

## What a part brings back

Work handed on from a conversation or a request comes back there with its words and its files. One room can be asked two
things and answer both alike, and a part can bring a file and say nothing. Neither the words nor the place tell whose
answer a line brought, so the line itself says it.

- A result is known by its task and the session that wrote it, as its files already are. Work names every call that carries
  an answer into a conversation. [The views](../../src/Daoris.Views/ViewService.cs) follow that name to the part and put
  both on the line as `returned`. The line in a request's story that tells of a part's return says the same.
- [The page](../../src/Daoris.Page/src/core/handing.ts) lays the words and files of a part to the line with its result, for
  a conversation and for a request. In a request that line is drawn in the hand-over it answers, and the way back leads there.
- A part that was sent on again has another writer. The earlier line stays what it was. The new result stands with the
  hand-over until its own line is here. A part that ended without a result says none.

## The panel

Three groups replace the four filters: what still runs in the background, what was delivered and what was done. Each
folds, and each session remembers which are folded. Steps follow the question that caused them. The latest is open and
the earlier ones are one line each. A long group shows a few rows and unfolds in place. What is running, failed or open
is never among the hidden rows. The first delivered things that can be looked at
[show how they begin](133-looking-through-what-was-made.md).

The list is narrow and an opened result is wide, with a width remembered for each. The reader names the item, its
changes and the question it came from in one heading, and pressing the question returns to the conversation. Moving
among things of one group sits in the foot. Following the newest, floating and tucking away are in one menu.

## Removed

The document card with its drawn miniature under an answer, the separate box of changes, the fold of steps under each answer, the
filters and their counts.

## Evidence

[outputs.test.ts](../../src/Daoris.Page/outputs.test.ts) covers the grouping, a reply without deliveries, the unseen
count, folding, search and the place in the conversation. How it looks at each width is checked in the desktop. Which result a
line brought is held by [the views](../../tests/Daoris.Views.Tests/DirectHandOutTests.cs), by [the host](../../tests/Daoris.Host.Tests/DirectHandOutTests.cs)
through a restart, and on the page by [results.test.ts](../../src/Daoris.Page/results.test.ts).
