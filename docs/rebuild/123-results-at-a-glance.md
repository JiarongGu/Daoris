# 123. Results at a glance

A person opens **Results & files** to answer three questions: what came of this, what changed, and where is it. The
column used to answer them in seven tabs. A file the agent wrote stood in one tab and its change in another, each on two
lines, and Back from a file led to its folder rather than to the list it was opened from.

## One page

[overview](../../src/Daoris.Page/src/core/outputs.ts) joins what the record says was made with what differs in the
folder now. Results shows it in this order, with a thin line between the groups:

1. The result handed back, then what its parts gave back.
2. Files the agent wrote, the first of them showing [how they begin](125-results-worth-a-look.md). The name opens the file. The mark beside it, [how many lines changed](129-which-file-which-change.md) or *New*, opens the change.
3. Changes it reported as a patch, folded when the files above already tell them.
4. Other changes in the folder. The agent never reported writing these, and in a shared folder someone else may have, so
   they are not called its own.
5. What was handed over.
6. Files it only read and what its actions returned, both folded.

A group with nothing in it is not drawn. A folder without a history has no marks and says nothing about it. Any other
reason the changes cannot be read is said under the files. A task's page has its result first, then the same rows.

Results, Files and Changes are tabs. Plan, Context and Terminal are three icons at the end of the same line.

## Reading from a list

`Pane.from` remembers the list something was opened from. The tab stays, Back returns there, and with 720 pixels or more
the list stands beside what is open. The list is hidden, never taken apart, so its place, its open groups and the focus
are still there. A file or a change opened from either also has previous and next.

Whatever is read has [one line](../../src/Daoris.UI/src/outputs/shelf/head.tsx) above it: the way back, the name, its
time and size, and what can be done. Showing it as written, comparing, going back to where it was said, adding to the
message, copying and saving are icons. Saving in another form, starting a task, refreshing and the path are in the menu.
What an act did, or why it could not, is said under that line.

*Show in its folder* opens the listing with the file marked. *Copy path* gives the whole path as this computer writes it.

## The components

`Shelf`, `ShelfSplit`, `ReadingHead` and `ActBar` in [outputs/shelf](../../src/Daoris.UI/src/outputs/shelf) take plain
data and need no conversation. They share [their row](147-one-line-for-an-output.md) and its keyboard rule with the
[outputs panel](115-what-a-reply-hands-over.md): one Tab stop, arrows between rows, Tab again into a row's own buttons. A
row is about 32 pixels. The folder gives way before the name, and the buttons take the place of the time, so the change
mark never moves under the pointer. A list of 14 or more can be searched by name, and folded groups are searched too.

## Not here

- The host has no act that opens the system's file manager or another program at a file.

## When it reads again

The list of changes is read with the page, again when the agent reports writing, and when the person comes back to the
window. There is no timer.

## Evidence

[results.test.ts](../../src/Daoris.Page/results.test.ts) covers the joined list, its order in both languages, the tab a
file keeps, and a task's file beside its result. How it looks at each width is checked in the desktop.
