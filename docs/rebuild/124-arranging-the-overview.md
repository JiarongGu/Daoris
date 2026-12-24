# 124. Arranging the overview

The [overview](122-overview-beside.md) put its groups in one order for everyone. Someone who reads results first had to
pass the environment and the task each time, and someone who never looks at the tools could only fold them.

Now the person can put the groups in their own order and put away the ones they do not use. It works beside an ordinary
conversation and beside a task.

## What the person does

| To | Mouse | Keys |
| --- | --- | --- |
| Move a group | Drag its heading. A line shows where it will stand | Alt with Up or Down on the heading |
| Move or hide it without either | The menu that appears beside the heading | Tab from the heading, then Enter |
| Give up a drag | | Esc |
| Bring a group back | The button at the foot of the column | Tab to it, then Enter |

The button at the foot says how many groups are hidden here, or that the order was changed. It lists the hidden groups by
name and can put everything back to the usual order. Where nothing was changed, there is no button. After each move the
focus is on the group that moved, and after hiding it is on the next one. Both are read out.

A press on a heading still folds it. Six pixels of movement make it a drag. A finger on a heading scrolls the column, so
on a touch screen the menu moves a group.

## What cannot go missing

- What can be done with a task, its form and the questions it asks stand above the groups and are not part of this.
- A group with something waiting in it says so with `needed`. It cannot be hidden then, and one hidden earlier shows
  until the matter is settled. These are what holds a task up, a colleague that waits for the person, a result that waits
  for them, and checks that hold or have failed.
- The record at the end of a task has no heading. It stays last and cannot be hidden.
- A hidden group stays in the page out of sight, so words half written in it are still there.

## What is remembered

[Look](../../src/Daoris.Page/src/core/store.ts) keeps `rails` beside the folds, on this computer and through a restart. A
conversation and a task each have their own order and hidden groups, because they hold different ones. The folds are still
shared.

The order is a list of group ids. A group the list does not name follows the one it usually follows, so a group added
later has a place. A group that has nothing to say on this page keeps its place in the list.

## The component

`ContextRail` takes `arrangement` and `onArrangementChange`, and without the second it is as before.
[arrange.tsx](../../src/Daoris.UI/src/context/rail/arrange.tsx) holds the order, the drag, the menu and the foot. Some
groups decide for themselves whether to be drawn, so the host names each place with `RailSlot`.

The library's other reordering, `useReorder` in forms, needs a handle of its own and rows of like height. Here the heading
is the handle, a press on it also folds, and a group can be ten times as tall as the next.

A task's team and the way it passed between agents were one part with two headings. They are now `People` and `Relay`, so
each can be moved alone.

## Not here

- Moving a row from one group to another, or hiding one row.
- An order for one conversation alone. The person's habit holds for all of them.
- The column does not scroll by itself while the pointer rests at its edge. It brings each landing place into view as the
  pointer moves.

## Evidence

[overview.test.ts](../../src/Daoris.Page/overview.test.ts) arranges a conversation, starts again from what was kept, and
finds the order, the hidden group, that group back when a colleague waits, and a task untouched. The drag, the keys and
the focus need a real window and are checked in the desktop. The catalogue shows it under *侧栏*, in
*ContextRail arrangement*.
