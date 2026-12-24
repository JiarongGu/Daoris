# Reading a conversation

22 December 2026. [Purpose](../purpose.md) 1, 4, 6 and 10.

A person opens a conversation to learn what was said, who said it and what came of it. The record already told that:
Views orders the words, folds each stretch of work into one counted line and closes each turn with one more. The page
still drew every row as a disclosure of record fields, and read fields the wire no longer carries. This gives the
page one reading surface over that record.

## What stands where

| On screen | From the record |
| --- | --- |
| The person's words, to one side, as they typed them | An entry whose `voice` is `person`. Its state shows while it waits, or where it went another way. |
| An agent's words, across the column, as a document | An entry or draft whose `voice` is `agent`. |
| The agent's name | `who` on the first line of its side, and again only where another voice goes on. |
| One line for a stretch of work | `counts`, `delta` and `trouble`. The lines that are not `folded` stand below it while it is closed. |
| One line for an act | Its verb, `did`, `delta` and `state`. Opening it reads the whole act through `inspect`, mode `act`. |
| One line that closes a turn | What really ran, how it ended and how long it took. It opens to its evidence, launch, run and instructions. |
| A line across | Where the words the person has not read begin. |

`who` is new on transcript lines. `SessionRows` keeps the `ModelVoice` each line was told with, so a first report still
names what that voice already said, and a later maker or model never renames it. The page adds no name of its own.

## Reading

- **Following.** At the foot the view follows what grows. Scrolling away holds the place and offers the way back.
  Opening a detail also holds it, because following would carry away what was just opened. Sending brings the new
  words into view. Loading or finding older words never counts as sending.
- **Drafts.** Finished words name their draft in `was` and keep its element, so nothing blinks or moves when it lands.
  Only the last block of a growing text is drawn again.
- **Finding.** Ctrl+F, or the button in the page's head, looks in the lines that are loaded and asks the host for the rest
  through `inspect`, mode `find`. Going to a place loads back to it, opens what holds it and marks the words. Enter goes to
  the one before and Shift+Enter to the one after, and Escape closes the search before anything behind it. The person's
  own questions stand along the right edge of a wide page, which makes that the way back to one.
- **Coming back.** The place keeps the line at the top, how far back it was read, what was opened and what was looked
  for. It holds for this window only.

The list of places is read again when the conversation's own row moves. Nothing polls.

## One renderer for documents

The [document reader](../../src/Packages/Daoris.Documents/src/markdown.ts) reads a reply, a file or the
contents of an extension panel into blocks. The [article components](../../src/Daoris.UI/src/documents/article/article.tsx)
render them, even while an agent is still writing. A reply can keep its author's line breaks. A file can
wrap a paragraph across several lines. The [page](../../src/Daoris.Page/src/atoms/prose.tsx) supplies the
actions for links, pictures, tables and code. Web links open outside. A file can open beside the conversation
at its line. A footnote opens in place. See [the shared reader](143-drivers-and-formats.md).

## Changes

`store.receive` takes the removed ids `CHANGE` now sends. It expected an id with a version, so a row that was gone had
stayed in the page's memory. `DetailRow` and the act fields of `Evidence` are deleted.

The types in `gen/views.ts` were edited by hand to the current C# for the rows this page reads. Generate them again
when the parts are joined.

## Not done

- Code has no syntax colours.
- A list of places holds the latest 200. The count is of all of them.
- While an older part is read in a busy conversation, a new line can still push the oldest loaded one out of the tail.
- Nothing here was compiled, run or looked at in a window yet.
