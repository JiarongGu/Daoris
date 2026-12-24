# 206. Going on tomorrow

The window closes in the evening and opens again the next morning. By then a colleague has taken one piece of work over, a part has come
back, and two things the person was writing were never sent. They want to go on where they stopped and to know who has what. This serves
goals 1, 4, 5, 6 and 8 in [the purpose](../purpose.md).

## What was wrong

| What the person met | Why |
|---|---|
| The conversation opened again, at its last line. The middle of a long one, where they had been reading, was gone | The line a place was [left at](114-reading-a-reply.md) lasted as long as the window |
| Work they were writing out to others was gone after a restart, with who should do each part | Only a box for words kept its draft. A form ended with the window |
| From a part back to the conversation that handed it out: that opened at its last line too | The host knew which line had brought the result and which it went out by, and told the page neither |
| Words left in a part, in a new direction or in the form beside the page were told nowhere else | The list marked only words in the box of its own entry, and a project could fold over them |
| An ended conversation offered only *Continue in a new chat*, though a colleague had the work or had handed it in | Nothing on that page said who |

The fourth and the fifth cost the most. The same request is written twice, or the same work is done twice.

## What it is

- **The window opens where it was closed**, at the same line of the same conversation, with what was folded open still open. So do the
  other places read lately, when the person goes to them. Whoever was at the last line opens at the last line.
- **Work that is being written out stays**, with its parts, who should do each, whether they go one after another, and what it was begun
  with. Once it goes out, the words and files it was begun with leave the box they came from, as they do without a restart.
- **A part leads back to the very line**: the one that brought its result. While it is out, that is the card it stands in. After it went
  out again, the old result is no longer the place to go.
- **What was not sent is told once, over the box**, for the whole piece of work: *Unsent words in "Ask about the loans" · 1 more*, with the
  words and one button that goes there. Then it names the next. In the list the pencil stands on the nearest entry, and neither a
  long group nor a project at rest hides it.
- **An ended conversation says who has the work now**, or who handed in its result, and the first button goes there. Continuing in a new
  chat stays as the lesser one. *Related* names the same conversation.

Nothing here adds a page, a list or a setting. Where nothing was left, nothing is said.

## The pieces

| Piece | What it does |
|---|---|
| [lately](../../src/Daoris.Page/src/core/lately.ts) | Keeps the last twenty places on this computer, each with the line it was read at. What does not read is left out, one place at a time |
| [Store](../../src/Daoris.Page/src/core/store.ts) | `leave` notes the line and `resume` asks the host for the last place, reaching back to that line |
| [useReadingPlace](../../src/Daoris.UI/src/conversation/core/memory.ts) | `onRest` tells where the reader stopped: after 0.4 s without moving, on leaving, and when the window closes |
| [drafts](../../src/Daoris.Page/src/core/drafts.ts) | Keeps the form that hands work on. Every other form still ends with the window |
| [unsent](../../src/Daoris.Page/src/core/unsent.ts) | The one answer to what waits unsent, for the list and for the line over the box |
| [successor](../../src/Daoris.Page/src/core/team.ts) | Who holds the task a conversation worked on, or wrote its result. A helper or a reader never had the work and has none |
| [Row.HandedAt](../../src/Daoris.Views/Row.cs) | The line a part went out by and the one that brought its result. [Story](../../src/Daoris.Views/Story.cs) fills it for a part of a task, [Requests](../../src/Daoris.Views/Requests.cs) for what a conversation handed out |

A line is kept by its name in the record and by how far below the top it stood. The names of the blocks on the page change with what
stands around them, so they would not find it again.

## Rejected

- **Keeping the line in the host.** It belongs to a screen and its reader, as the folds of the list do. The host keeps which place was last.
- **Opening every conversation at the first thing that is new.** [The line wins over what is new](114-reading-a-reply.md), and the way down
  says how much there is.
- **A list of drafts.** It would be one more place to look. The words belong to a piece of work, and are found there.
- **Asking before the window closes.** Everything is kept, so there is nothing to decide.
- **Guessing who went on from the times.** Two conversations on one task need not have followed each other. Without a holder or a result
  nobody is named.

## Evidence

[lately.test](../../src/Daoris.Page/src/core/lately.test.ts), [drafts.test](../../src/Daoris.Page/src/core/drafts.test.ts),
[team.test](../../src/Daoris.Page/team.test.ts) and [sessions.test](../../src/Daoris.Page/sessions.test.ts) cover what is kept, who went on
and which entry carries the pencil. [DirectHandOutTests](../../tests/Daoris.Views.Tests/DirectHandOutTests.cs) follows a part out, back and
out again, and reads the same record afresh as a restarted host does. All of them were seen to fail first.

The gallery states `return-line`, `return-taken` and `return-unsent` are the morning after, with sample words, in a wide and a narrow
window. [Their checks](../../src/Daoris.Page/src/gallery/interactions.ts) open 88 lines at the 31st, read on, go to the colleague who took
over, and go from one unsent draft to the next. The check of `handed-out` goes back from a part to its result and from another to its card.

## Not done

- The [desktop run](208-a-report-after-restart.md) covers the draft and reading position. The other examples here use the gallery and scripted agents.
- It holds for this computer. Another one opens the same record at the last line.
- The arrows for back and forward begin anew with each window, and so does what stood beside a page.
- In a window of another width the lines wrap differently, so the line is right and what stands around it may have moved.
- What a conversation handed out itself has no line of its own there. Its way back is the card, after the last thing said before it.
- A conversation that belongs to no task changes hands [in place](171-taking-over.md), so it needs no such line.
