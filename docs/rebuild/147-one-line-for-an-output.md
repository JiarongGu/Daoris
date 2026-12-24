# 147. One line for an output

A person sees the same file in several places: in the reply that made it, in the panel beside the conversation, under
**Results & files**, in the overview, and beside the task it came back to. Each of these had a line of its own. They
disagreed about what there was, what it was called, how large it was and where pressing it led. This serves goals 1, 4
and 10 in [the purpose](../purpose.md).

## What disagreed

| | Overview | Results & files |
| --- | --- | --- |
| Pressing a file | Opened under Files. Back led to its folder, with no way to the line it came from | Opened beside the results, with that way and with previous and next |
| Files a part handed back | Missing | Listed |
| A patch | Among the files, saying `@@ -2,3 +2,3 @@` | After the files |
| 48,213 bytes | *47 kB* | *47.1 KB* in the reply and the outputs panel |

A task's own column drew the files of its result as buttons, with the whole path as the name. In the conversation the
same files stood in the opposite order, above the words they came with.

## One reading, one set of lines

- [overview](../../src/Daoris.Page/src/core/outputs.ts) is the only place that sorts what the record says was made. The
  outputs panel, the parts a conversation can hand on and every list read it.
- [listed.ts](../../src/Daoris.Page/src/organisms/listed.ts) makes the lines: a file, a change, something kept in the
  record, a file handed over, a file of a result, and what the parts gave back. A line holds its name, where it is, how
  much changed, the way back to where it was said, and what opens. `cameOf` puts them in groups for the results page.
  `glance` is those groups in one list, for the overview.
- So the overview counts what the results page and the button above the conversation count. A patch comes last, because
  it tells the same files again, and names its turn.
- What only Daoris knows stays in the page: the panes, the folder's own path, and the visit to a line or to a part. The
  components get plain data.

## The component

[Line](../../src/Daoris.UI/src/outputs/parts/line.tsx) is the row that `OutputRow` and `Shelf` both draw.
[ShelfRows](../../src/Daoris.UI/src/outputs/shelf/rows.tsx) puts such rows into a column that has its own headings, such as
a `RailSection`. It adds no heading, card or search field. `ShelfItem.bytes` is a number, and its words are made in one place.

## On one edge

In a narrow column the eye follows the left edge of the words. A rail's row starts them at 36 pixels: 8 of space, a mark
of 20, 8 of space. These now start there too: the rows of `ShelfRows`, *n more* under them, empty rows while a list
loads, what went wrong under a row, and the words of a fold in the page. *Show all* under a long text starts where the
text does.

## Not here

- What the parts said is listed both here and with the parts. Here it opens to be read. There it leads to the part's task.
- Other changes in the folder are not in the overview. The conversation did not report them.

## Evidence

[results.test.ts](../../src/Daoris.Page/results.test.ts) opens every line of the overview and the line of the same name in the
results, and compares the pane, the way back and the order. It draws a task's files in both places and compares their
order with the conversation's. [outputs.test.ts](../../src/Daoris.Page/outputs.test.ts) draws one file in the outputs
panel, in a shelf and in `ShelfRows`, and compares the rows. Each was seen to fail first. In the page gallery `session` and
`task-result` have a [check](../../src/Daoris.Page/src/gallery/interactions.ts) that runs in the browser. It measures where the
words of every line begin and walks to the outputs with the arrow keys. It fails when either rule is taken out. Both were
looked at without a window, wide and narrow, light and dark.
