# 187. The list at the left, empty and full

Someone opens Daoris for the first time, and the column at the left should not look unfinished. Months later the same column holds fourteen projects and
150 conversations, and should still answer three questions at once: what needs me, where was I, and where is that other thing. This serves goals 1, 6 and 8 in
[the purpose](../purpose.md). It goes on from [note 116](116-finding-a-conversation.md) and [note 134](134-projects-at-the-left.md).

## What was wrong

- **An empty list had all its tools.** A boxed search field, a button to arrange and two lines of explanation stood over nothing, under the window's own search
  icon.
- **Three rows came before the first project.** The field, the counts and the word *Projects* each took a row, in a list of three conversations too.
- **Every project was shown alike.** One untouched for a month took as much room as today's. Dozens of folded ones stood one under the other, and what belongs to
  no project came after all of them.

## What was compared

Codex keeps its projects as folders in one list, with a word over them, small buttons beside the word and a new conversation under the pointer. Claude's
desktop has one quiet heading over the recent sessions, with the filter beside it, and shows a row's acts only under the pointer. Both keep an empty list almost
blank. This was taken as behaviour, from knowing the two programs. They were not opened side by side for this note.

| Way | Why it was not taken, or was |
| --- | --- |
| Keep the field and hide it only while the list is empty | The box comes back with the first conversation, when there is still nothing to look for |
| Leave searching to the window's panel (Ctrl+K) | The panel closes on the first choice. The list keeps what it found while the person goes through it |
| Put the search in the menu that arranges the list | Two presses for the most common act on a long list |
| A button that turns the line into the field | Taken. It is one press, as before, and nothing under it moves |

## One line over the list

The [list](../../src/Daoris.UI/src/conversation/conversation-list.tsx) has one line over it. At the left is the word for what comes first: *Projects*, or
*Conversations* where pins or sections stand before the projects or the list is told another way. At the right is what can be done with the whole. Each part is there once
it has something to work on:

| In the list | The line and what is under it |
| --- | --- |
| Nothing | *Projects*, and one line that makes or opens the first |
| Projects alone | The button for another project moves beside the word |
| A conversation | Arranging the list |
| More than eight conversations and projects | The search, and the counts of what waits, goes on or was not read |

Up to eight, the marks beside the titles say what the counts would. Conversations that were put away count as well, because the search finds them.

The search itself is the one from before: titles, projects and rooms here, and through the host everything on record. `/` opens it from the list at any size,
and so does Up from the first line where the button is shown. Escape first clears the words and then closes the field, and the focus goes back to the button. Leaving
it empty closes it too. With words in it, it stays while the person opens one result after another.

## Many projects

- **At rest, behind one line.** The first eight projects always have their own line. Of the others, those that are folded and at rest wait behind *5 more projects*.
  At rest means nothing in it moved for two weeks, or nothing is in it. One that waits, runs, has something unread or words that were not sent, holds the open conversation or was opened by hand keeps its line.
  So does the project where the box on Home is about to begin work, or a project just made would vanish from the list.
- **Room by what moves.** Where more than three projects are under way, each shows what moved today and yesterday, three at the least and six at the most. One
  opened by hand shows six. This does not depend on what is folded, so folding one project never changes another.
- **No line for one.** Where a single conversation would be left out it is shown, since the line that offers it takes the same room.
- **No project at all.** Conversations then stand under the assistant, thirty before the cut. No other heading follows that has to be reached.

## What stays

The groupings, rooms, pins, sections, carrying with the pointer, choosing several, the archive with its undo, the acts under the pointer and the menus are as
they were. What the host and this computer keep of the list has not changed.

## Measured

The window itself in a headless Edge at 1280 × 860, with sample conversations, before and after:

| | Before | Now |
| --- | --- | --- |
| Three conversations and two projects: from the top of the column to the middle of the first project's line | 361 px | 286 px |
| 14 projects, 147 conversations: height of the list | 2,399 px | 2,211 px |
| The same: headings, conversations drawn | 18, 47 | 13, 39 |

Where something is pinned, the first project starts only 4 px higher, because the word over the projects then has a row of its own.

## Evidence

[sessions.test](../../src/Daoris.Page/sessions.test.ts) covers what the line holds at each size, which projects wait and which never do, and how many conversations each
shows. [projects.test](../../src/Daoris.Page/projects.test.ts) covers the project where work is about to begin. Opening the search, typing, going to a project, Escape
and leaving it were done with real pointer and key events in the headless window. The desktop was not run.

## Not done

- The window's own search icon is still above the list's on a long list. It belongs to the shell.
- A project cannot be pinned or moved by hand. The one that moved last comes first.
