# 133. Looking through what was made

The outputs beside a conversation and **Results & files** in the column beside the page show the same files.
[125](125-results-worth-a-look.md) and [129](129-which-file-which-change.md) had made the column good to look through.
The outputs, which is where a person who only chats ends up, had stayed behind:

- **A page or a drawing opened as its source.** The outputs had a second, simpler reader of their own. It had no way to
  see the page, to compare or to begin a task from a file, and a Word file could not be read at all.
- **Every thing was a name.** A long name lost its end, and with it the kind of file. Its line went on with *Document*,
  which the icon had said, and with *3 earlier* and three buttons that took the room the name needed.
- **Opening an old conversation called everything new.** Its files arrive a moment after its words, so each of them
  counted as something that had just come.
- **Previous and next counted steps.** *1 / 9* was one report and eight commands.

The installed Claude Desktop was read for how its outputs are previewed, paged and scrolled. Only behaviour was taken.

## One reader

[Delivered](../../src/Daoris.Page/src/organisms/delivered.tsx) puts the column's own reader into the outputs. A file is
laid out for its kind, with the same things to do: as written, compare, add to the message, copy, save, export, begin a
task. Words that stand in no folder get the same reader without the acts that need a file.

- How a file is being read there is its own. Turning to the source, or going on to a file it names, leaves the column as it was.
- [ReaderSlot](../../src/Daoris.UI/src/outputs/reader/slot.ts) lets what is being read put its buttons beside the name
  above it. There is one row of buttons, and none stands there twice. A narrow panel keeps fewer of them outside the menu.
- A picture and a drawing can be brought closer, turned and moved, in the outputs and in the column.
- A table, a page and a long document take the height there is and scroll inside it. A Word file used to end at the
  bottom of the panel with the rest out of reach.

Steps and changes still show what they returned. A reported patch that names no file is shown as it was written. It used
to say that there was no output.

## The list

- The first things that can be looked at are cards, as in Results. `onPeek` gives their look, and what is already at
  hand needs none. Beside an open thing they are lines again. Left and right go through the cards, up and down through the rows of them.
- A line says its name, where it stands and when. The kind is told only where neither the folder nor the icon tells it.
  Earlier versions are a small count. The buttons stand where the time was, under the pointer.
- A name keeps its end however narrow the list. The words after it give way completely before it loses a letter.
- Until everything is here the list shows empty rows, and nothing in it counts as new. `waiting` says so.

## Going through

Previous and next stay among what is alike: what was handed over, what changed, what runs in the background, the steps.
The count is of those. The foot says how much is shown, and where the whole of it is, only when it is not all there.

A change of one file has no list of files beside it. With several, a narrow panel shows the change and opens the list
over it when asked, and choosing a file puts the list away. The two columns of line numbers in a comparison no longer
run into each other inside a conversation, where another rule for box sizes had taken their gap.

## Not here

- A page runs no script. The window's own policy forbids it, in the outputs as in the column.
- Opening a file in another program, and a small look at Word, Excel, slides and PDF. Both need the host.

## Evidence

[outputs.test.ts](../../src/Daoris.Page/outputs.test.ts) has four cases: the cards and the names, the counts and the
foot, a list that is not all here, and a change of one file and of two.
[results.test.ts](../../src/Daoris.Page/results.test.ts) has one for the reader in both places and the patch without a
name. Each was seen to fail first. `inspect-artifacts` in the page gallery has long Chinese names, a picture, a sheet of
forty rows and a real Word file. The outputs components show the cards under **收尾**. Both were looked at in a browser
without a window, wide and narrow, light and dark. In the assembled desktop a table in a saved conversation opened
the checklist beside the reply. The reader paged to the guide and back to the checklist. At 830 CSS pixels the
document still fit the window.
