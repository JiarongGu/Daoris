# 129. Which file, which change, and where you were

[Results](123-results-at-a-glance.md) already put everything a conversation made on one page. A person going through it
still had to open things to learn what the page could have said. A changed file said *Changed*, not how much. Two files
called `calendar.md` looked the same once the folder ran out of room. A change opened from Results led back to the list
but not to the words that caused it. Going to another tab and back folded the list up again, and going back to a long
article started it over.

The installed Claude Desktop was read for how its outputs, changes and file rows behave. What was taken is behaviour:
counts at the end of the row, a second line of words for files of one name, rows that hold still under the pointer,
placeholders in place of a loading line. The components and the data are our own.

## Told on the line

- **How much changed.** The host counts the lines of each changed file in the same `git diff` that lists them, so
  `CopyItem` has `added` and `removed`. The row shows `+12 −3`, the group's heading adds them up, and so does the open
  change. A new file says *New*. A file that is not text, and a folder without a history, have no count.
- **Which of two files.** Where a list holds one name twice, each row shows the shortest end of its folder that tells
  them apart, and that part gives way last. Names that stand alone keep the whole folder, which gives way first.
- **The end of a long name.** A name that does not fit loses its middle. Its last letters and its extension stay.
- **Whose change it is.** Changes lists what this conversation reported writing first and the rest under *Other changes
  in the folder*. An open change that nobody here reported says so. It says nothing while older results are not loaded.

## Followed back

An open file and its open change lead back to the same place in the conversation. Written in one turn, one press goes
there. Written in several, the press lists the turns, newest first, with how often each wrote it. A change opened from
Results has previous and next too, in the order of the page.

## Where you were

`ShelfMemory` is a plain record of one list: the groups that are open and how far, the words looked for, the file last
read, the scroll position, and how far each file was read. [desk.ts](../../src/Daoris.Page/src/organisms/desk.ts) keeps
one for each list of each conversation while the window is open, 40 at most.

- Another tab, page or conversation and back finds the list as it was, and never with another conversation's search.
- A file read before opens where it was left, once enough of it has arrived. Any press or scroll by the person ends the
  waiting. Code opens at the line that was worked on, as before.
- While the mouse is over a list, a file written just then goes below the rows that are there. The list takes its new
  order when the mouse leaves.
- A list that is not here yet shows as many empty rows as it had last time, after a quarter of a second.

## Room

A list unfolds 50 rows at a time. Wide, the counts stand in one column. In the narrow list beside an open file, a row
with a count leaves out its time so the name keeps the room.

## Choices

- The count comes from the host rather than from reading each patch in the window. One command answers for every file,
  and a patch longer than a page would have been counted short.
- `git diff --numstat` leaves out a file that differs only in ways the diff itself does not show, such as line endings
  Git normalises. Opening such a file used to say that nothing differs.
- The memory is not kept across a restart. Files change in between, and the conversation itself is what comes back.

## Not here

- A new file's lines are not counted: Git does not compare what it does not track.
- Putting one file back as it was, and opening it in another program. Both need an act on the host with its permission.
- How far a code file was scrolled inside its own area.

## Evidence

One case in [results.test.ts](../../src/Daoris.Page/results.test.ts) covers the counts, the sum, two files of one name
and the turns a change leads back to. [GitTests](../../tests/Daoris.Copies.Windows.Tests/GitTests.cs) states the host's
count. The sample **结果与文件** in the outputs components has *还在写*, 72 files of one name with one rewritten every
four seconds, for the pointer, the unfolding and the way back. `inspect-artifacts` in the page gallery shows the page.
