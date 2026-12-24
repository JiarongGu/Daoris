# 182. Many files at once

Someone drops the 48 photos of a site visit on the box, or the 480 records of a season, and asks which of them disagree. Everything they
picked should go along, and the box should still look like a box. This note is about the desktop: from the pick, through the draft, to the message in the
conversation. [Note 103](103-materials.md) says what a file is and where an agent finds it, [note 178](178-batches-of-files.md) how a batch is told to it. This
serves goals 1, 4, 5, 8 and 10 in [the purpose](../purpose.md).

## What was wrong

- A draft held its files by name, and a file took the place of another with its name. 480 records from 40 folders, twelve names in all, left 12 in the box. Nothing said so.
- All files of a pick were read at the same moment. 48 photos were 48 decoded pictures in memory together.
- Every picture of a message, and every one of a conversation that was opened, was held whole as text in the page to show a thumbnail of it.
- Each text of up to 64 KiB went as words, however many there were. A batch of short texts was put whole into the message, for every agent that ever hears it.
- A message with 480 files was 2,022 pixels of cards. An open box drew them all.

## Names

A message has one file to a name. The host refuses a batch with two of one, and a task takes a second file of a name it has for that file's
[next version](103-materials.md#through-the-work). So the page gives the second one a name of its own when it is picked: `report.docx`, `report (2).docx`,
`report (3).docx`. The content is untouched, and the name can be read in the box, in the message and by the agent.

- Two files with the same content both stay. "Which of these are the same?" is a fair question about a batch, and only the person knows whether it is asked.
- The numbers follow the order of the pick, whichever file is read first.
- A file that could not be added keeps its name until it is read again or let go. Picked again, it is known by being the same file, or by its name if it
  was saved in between. Another file of that name gets the next number and leaves the failed one in sight.
- Files that come back into a box, from a message taken back, are compared. The same content under the same name is there once. Other content is numbered.
- On a task, the first file of a name is still its next version, and the card says so.

## Reading

| | |
|---|---|
| At once | Four files, whatever box they are for. A free place goes to the pick with the fewest left, so one file added during a batch of 480 does not wait for it |
| Shown | What has been read joins the draft every 100 ms, and at once when the pick is done. Each time draws the box and writes the draft down |
| Taken away | A file that is removed is not read any further, and what was read of it is dropped, also when a file of that name is picked again meanwhile |
| Failed | It stays, first in line, with its name and why. *Retry* reads one or all of them again under the names they had. After a restart they are asked for by name |
| Sending | Waits until all are read. It never sends the part that is there |

**Texts.** 64 KiB is now the room for all texts of a message together, a long paste included. A pick that fits goes as words, so one short note still costs no tool
call. One that does not fit goes as files, all of it, and the agent opens what it needs. Which of them it has read does not hang on their order.

## Pictures

A thumbnail is asked for when its place comes into sight. The page reads the original, draws a square of 160 pixels, keeps that and lets the original go. Two are made
at a time. The original is read again when somebody opens the picture. This holds for the box, for messages and for the story of a task.

## Showing them

Up to seven files in the box, and six in a message, look as they did. Beyond that:

- The box shows six cards and one line below: how many there are, their size, how many failed, and *show more*, *retry* and *remove all*. While reading, it says how many are done.
- A message shows five cards and a sixth place that says how many more there are, how many in all and their size.
- Opened, either is a list seven lines high that draws only the lines in sight. The arrows walk it, Delete takes a file out of the box, Enter opens it.
- Find in the conversation still looks through every name. Going to a file that is folded away opens the list at its line.

It is one list for both ([files.tsx](../../src/Daoris.UI/src/conversation/parts/files.tsx)), on the kit's own `List`. The files of a task, which stand on lines
already, show six and fold the rest.

## Measurement

The same script on both versions: the real page in headless Edge at 1280 × 860, against the preview's stand-in for the host.

| 48 photos, 19 MB, eight share a name | Before | Now |
|---|---:|---:|
| In the box | 40 | 48 |
| Pictures decoded at once | 48 | 6 |
| Until all are added | 4,041 ms | 4,173 ms |
| Image data in the page after adding, characters | 4,739,336 | 41,698 |
| … after sending | 23,748,316 | 34,863 |
| JS heap after sending, collected | 63 MB | 48 MB |
| Height of the files in the message | 703 px | 94 px, 250 px opened |

| 480 texts of 2 KB, 160 names | Before | Now |
|---|---:|---:|
| In the box | 160 | 480 |
| Put into the message as words, characters | 116,160 | 0 |
| Draft on disk, characters | 121,281 | 52,533 |
| Until all are added | 65 ms | 469 ms |
| Height of the files in the message | 2,022 px | 94 px |

A letter typed with 480 files in the box took 16 ms before and now. A single file was there after 25 ms, in a box 48 pixels higher. Heap after adding the photos was
43 MB before and 46 MB now. The heap does not count decoded pictures, which is why they are counted on their own. The photos were 0.4 MB each. Larger ones were not measured.

Texts take longer because each is now kept as a file. In return an agent is told their names and reads what it opens. How often a model then opens
all 480 depends on the question and was not measured.

## Not chosen

- **A limit on the number of files.** The person would have to cut the batch, and would not know which half the answer needs.
- **Asking what to do with each duplicate name.** With 320 of them that is a second job. The number is visible, and a file can be taken out again.
- **The folder in the name.** A pick or a drop in a web view does not say which folder a file came from.
- **Dropping equal content.** See above. On disk it is already kept once for each name.
- **As many texts as words as fit, the rest as files.** Then the answer hangs on which came first.

## Limits

- A dropped folder is not unpacked, as before.
- If `report.docx` could not be added and a different `report.docx` from another folder is picked next, it is taken for the first one. A web view does not
  tell the two apart.
- A file that is retried goes to the end of the line. One that changed on disk since it was picked has to be picked again.
- A file added to a task's form and one of that name in its box can still meet when both are sent. The host refuses them by name and both stay.
- A file is whole in memory while it is read, at most four at once.

## Checks

| Test | Shows |
|---|---|
| [`materials.test.ts`](../../src/Daoris.Page/src/core/materials.test.ts) | 480 files from 40 folders all stay under names of their own, four read at once, one picked meanwhile does not wait, failed ones are retried and none is replaced by another file, texts as words or as files, files brought back. On the version before, 12 of the 480 were left |
| [`batch.test.ts`](../../src/Daoris.Page/batch.test.ts) | A box and a message with 480 files: how many cards, failed ones first, all counted |
| [`window.test.ts`](../../src/Daoris.Page/window.test.ts) | Same names in the opening of a task, and what is sent |

Opening the lists, retrying, removing by key and going to the 300th of 480 files by *Find* were tried in the browser with the script above. In the desktop with its real host, the draft held all 480 files with 12 distinct base names. At 875 by 725 the composer showed six and counted the remaining 474.
The draft was cleared without sending. [Note 178](178-batches-of-files.md) follows separate batches of 48 and 480 files all the way to a model.
