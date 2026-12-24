# 114. Reading a reply

A person comes to a conversation to read an answer. In the window of [112](112-window-layout.md) one reply told the same
things several times: the work above the answer, its failed step in red although it had been done again and passed, a line
that the turn was over, and under it the files with the same steps and the same count of lines. The answer was the
smallest part of what stood there.

## One place for each thing

| What | Where it is told |
|---|---|
| Who speaks | Above the first words of an agent, and again after someone else has spoken, a transfer of the conversation or a new day. Sending out a part and compacting the conversation leave the same speaker in charge |
| What was done | One line above the answer. A lone named tool keeps its name. Only successful changes count as files changed |
| Who took over | An accepted transfer or returned answer folds to one line. Only work still under way has a running clock |
| What the reader found | A pass with no findings folds to the reader and verdict. An objection stays in sight |
| What failed | Under that line, while nothing put it right. The same act done again and done well leaves it in the count of retries and inside the fold |
| How many lines changed | With the file. Before the reply lists its files, that is [under the work](128-work-inside-a-reply.md) |
| What can be done with an answer and how long it took | One line at the end of the turn, under the files |
| What really ran | On that line, [where it differs from the turn before](132-reading-back.md). Elsewhere under the pointer |
| What was given to the agent from elsewhere | In [a frame of its own](132-reading-back.md), with who sent it and as what |
| Which question a late reply answers | On [a line over it](132-reading-back.md) with a press to that question, and a press back where the first answer ended. Nothing, where nobody can tell |
| The step in hand | The last line of the conversation. The strip over the box takes it over once the reader has gone up, or has chosen a part of the record |

A turn that failed or was stopped keeps a line to itself with its reason. A thought that its maker does not share no
longer cuts a stretch of work in two. It is mentioned only of a turn that is over and shows nothing else.

## Where it is decided

- [story](../../src/Daoris.UI/src/conversation/core/story.ts) lays the entries out: who is named, which stretch folds, and
  which answer a turn ends with. Every entry still has a row of its own, so finding, the arrows and the way back to a line
  work as before. Only the acts of the answer are drawn in the row of the turn.
- [WorkLine](../../src/Daoris.UI/src/conversation/tool-card.tsx) is the one line for work, whether it stands for a few calls or
  for the whole way to an answer. Opened from there, a single stretch lists its calls at once.
- [settled](../../src/Daoris.Page/src/assistant/lines.ts) keeps the files of a reply out of the flow while it is written.
  They would move down with every word. What has changed so far stands [under the work](128-work-inside-a-reply.md). The [column beside it](90-results-desk.md) has them from the start.

## Reading while it is written

The acts of an answer appear under its last words, and the end of the turn takes them over at the same height. A thought
or a step that ends changes its words and not its place, because no mark stands before them that would have to go.
Following, holding a line still and folding after the next question are those of
[the flow](../../src/Daoris.UI/src/conversation/README.md).

A step that is open stays open when the next one begins. It is not taken into the line for several steps, nor into the
line for several readings of the same kind, while it is being read.

## Going away and coming back

A person looks at another conversation while an answer is written, and comes back to the line they left:

- **The line wins over what is new.** Something unread used to take the reader to its beginning, away from the middle of
  an answer. Now it waits below. The way down says how much there is. Only a reader who was at the end opens at the mark.
- **What was open is open.** Steps, thoughts and the way to an answer are as they were left. The way to an answer that
  has ended meanwhile is one line by then, and opens for the reader who was in the middle of it. The line is held while
  what a step returned is read again.
- **The line is there.** The host sends the latest lines only. The room asks it to reach back to the line that was left,
  however many have come since.
- **At the end is at the end.** Where all that is new fits the view, the reader goes along with what comes next, and it
  counts as seen.

[useReadingPlace](../../src/Daoris.UI/src/conversation/core/memory.ts) notes the line and what is open, and
[the flow](../../src/Daoris.UI/src/conversation/flow.tsx) goes back there by the same means that hold any line. The last
twenty places read are [kept for the next window](206-going-on-tomorrow.md) too.

## Type

Prose is 15 pixels on a line of 1.75, with wider steps between paragraphs, list items and headings, and at most 44
characters across. Tables, code and changes take the whole column. Everything about the work is a size smaller and grey.
The title and where the work stands share one thin line and take two only where it is narrow.

## Evidence

[reading.test](../../src/Daoris.Page/reading.test.ts) draws the components and the page's own mapping. The `history` state of
[the gallery's checks](../../src/Daoris.Page/src/gallery/interactions.ts) goes up, down, away and back in a browser, with a
step open, and `stream` sees that a word draws nothing else again. How it looks in the real window is for the desktop run.
