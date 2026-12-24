# 90. The desk beside a conversation

Work ends in something a person reads: an article, a table, a picture, a change
to some code. The desk is where they read it, set it beside an earlier version,
take it away and go back to where it was said. It serves a folder of notes as
well as a repository.

## What is on it

| Part | Holds |
|---|---|
| Results | What was handed back, the files written with what changed in them, and the [files](103-materials.md) that came with the words said to the agent. What was only read, and what actions answered, wait in folds. A task shows its result in every draft, the [files of its newest version](101-results-kept.md), what its parts gave back and what it was given. |
| Files, Changes | The folder as it is now, and what differs from where the work began. |
| Plan, Context, Terminal | The steps reported, what the agent works from, and the programs started here. |

How these are laid out is in [Results at a glance](123-results-at-a-glance.md).

One [reader](../../src/Daoris.Page/src/molecules/reader.tsx) shows them all.
The name of a file decides how it is laid out. Any text can also be read as it
was written, which is how it opens when something points at a line of it.

## Versions

Two texts are compared [in the window](../../src/Daoris.UI/src/developer/core/diff.ts)
and shown by the same diff as a change from Git, with the words that changed
marked inside a reworded sentence. What there is to compare depends on where the
text comes from:

- A draft, a hand-back or a material is on the record, so every version is there. One that the request has moved past
  [says so](222-current-result.md), also before a newer one is back.
- A file in a task's copy can be set beside the commit the work began from.
- Any other file can be set beside what this window has read of it before. That
  is kept in memory, six readings to a file, and goes when the window closes.

## Taking and going back

Copy, save, add to the message being written, or start a task with it. Each reads
the whole text first, under one stamp, however much of it is on show. A file that
changed on the way is refused rather than sewn together. A file of any format
and size can be saved: its bytes come in parts of 3 MiB, held to one version by
the file, its length and when it was last written. All of it goes through the
lease and path checks that [Copies](49-layer-5.md#copies) already makes.

Every output carries the row of the line that made it, computed in
[PaneView](../../src/Daoris.Views/PaneView.cs). Going back loads that line with
its place however far up it is, opens the fold around it and gives it focus. A
desk that covers the conversation steps aside.

## Office documents

The window reads them itself from their bytes. No other program is started and
nothing leaves the computer.

| Read | As |
|---|---|
| docx, odt, rtf, epub, eml, ipynb | Words with headings, lists, tables, pictures, notes, comments and tracked changes, as far as the format has them |
| xlsx, ods | Sheets with values as their cells show them, formulas in the tip, merged cells |
| pptx, odp, pdf | Pages with everything in its place, and the words in reading order |

Each reader turns bytes into one [paper](../../src/Packages/Daoris.Documents/src/paper.ts).
Showing, copying, giving to an agent as Markdown and saving in another form are
written once against that. A new format is a function and a line in
[formats](../../src/Packages/Daoris.Documents/src/formats.ts). What a reader
could not show is named above the document. An older binary format (doc, xls,
ppt) can be saved, or the agent asked for a readable copy; the request is put in
the message box and the person sends it.

Articles and tables can be saved as Word, Excel, a web page, Markdown or CSV.
A PDF is drawn with this computer's fonts, so its letters may differ in shape.
Clipping and gradients are not drawn, and a PDF with a password is not opened.

## When it reads again

The conversation's page row carries `outputs`, which moves when the record gains
an output or a plan. The desk rereads the list then, and the open file only when
the agent wrote that file. Coming back to the window rereads too. There is no
timer. A program that changes a file without the agent reporting it shows on
return to the window or on Refresh.

## Evidence

The [page tests](../../src/Daoris.Page/src/core/desk.test.ts) cover comparison,
reading a whole file under one stamp, drafts, tables and links. The
[document tests](../../src/Packages/Daoris.Documents/src/documents.test.ts)
write and read back Word and Excel files and read a PDF and a slide. The
[inspection tests](../../tests/Daoris.Views.Tests/InspectionTests.cs) follow an
output to its line, count the versions of a material and watch the page row move.
