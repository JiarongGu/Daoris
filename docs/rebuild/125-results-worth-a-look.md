# 125. Results worth a look

When a conversation leaves many files, a list of names makes a person open several to find one. A report, a map and a
table are told apart by how they look, and a script is not. So Results draws the first and keeps a line for the second.
The outputs beside a conversation [do the same](133-looking-through-what-was-made.md).

## What is drawn

The first four files that can be looked at stand in two columns, each over its own name, folder and time. What a card
shows is read from that file: the beginning of an article or a text, the first rows of a table, the whole picture, or
the page itself made small. Everything else is one line below them, in the order it had.

[glances](../../src/Daoris.Page/src/core/files.ts) names the kinds. Code, logs and patches begin much alike. A Word,
Excel, slide or PDF file would have to be fetched whole. Both stay lines and open as before.

- A file that is empty, gone, too large or not what its name says goes back to being a line. No icon stands in for it.
- With no file at all, the words handed back are the card. With files, they are one line above them.
- What was reported as a patch, only read, or answered by a command never becomes a card.

## What it costs

A card reads one page of its file, at most 64 KB of text or a 2 MB picture, once it is in sight and not while something
else is open. It is read again only when the agent writes that file, and the old look stays until the new one arrives.
Files past the fourth card are not read for the list, even when one of the four had nothing to show.

A web page runs no script, and nothing a file names outside itself is fetched.

## Choosing, reading and coming back

A press anywhere on a card opens the file. The line count or *New* on it opens the change. The way back to the conversation
and the rest of the acts appear at its corner.

Beside an open file the cards become lines, so the list stays short while reading. A file has previous and next in the
order of the page, also with Alt and the arrows. Back leads to the line last read, not the one first pressed, and that
line is not folded away again. A task's result files work the same way.

## The components

`ShelfItem.peek` takes the content or a way to load it, and `ShelfGroup.peeks` says how many cards to draw.
`leadingPeeks` gives the order. [peek.tsx](../../src/Daoris.UI/src/outputs/shelf/peek.tsx) knows no host;
[peek.ts](../../src/Daoris.Page/src/organisms/peek.ts) reads through the same request the reader uses.

A card is the same element as its line, so changing between them moves neither the focus nor the scroll position.

## Not here

- Word, Excel, slides and PDF have no small look. The host would have to make one.
- A picture over 2 MB stays a line, because the host refuses to draw it.

## Evidence

One case in [results.test.ts](../../src/Daoris.Page/results.test.ts) covers which files are drawn, which stay lines, the
order of previous and next, and the words alone. The sample **结果与文件** in the outputs components and
`inspect-artifacts` in the page gallery show both layouts.
