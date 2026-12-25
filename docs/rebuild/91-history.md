# 91. Finding past work and going back to it

After some months a person remembers a phrase, not a title. The phrase was said in a conversation nobody has opened
since, under a task with another name. The list used to match titles and last words only, and away from Home it did not
even hold a task's request or result. A match led to the top of a conversation, never to the line.

## One list, one search

The sidebar is [the list](../../src/Daoris.Page/src/assistant/sessions.tsx): pinned, the sections the person named, what
needs them, what is in progress, then the rest by when it last moved, and the archive. How it is grouped is kept with the
record, so every window agrees. What was folded stays so while the window is open. With several projects in the list each
entry names its own.

A conversation has one time, and the list, Home, the search and what waits for the person all go by it (`Dates` in
[Navigation](../../src/Daoris.Views/Navigation.cs)). While an agent is at work everything it does moves that time. At rest only
news does, which is also what makes an entry unread, and words that come or change. Opening Daoris, the end of a program that was
left idle and a late reading of usage are none of these. A turn that was cut is news, and so is all that follows as it goes on.

The search in the line over the list ([187](187-session-list.md)) looks in its titles and, through the same search, in everything on record. The panel does that
over any place, opened by Ctrl+K or by the title strip. With no words the panel shows where the person was last, their projects and the first commands. Choosing a project
keeps the search inside it, and Backspace in the empty field leaves it. A title that holds the words comes first.

| Part | Where |
|---|---|
| What the window already lists: titles, projects, commands | `seek` in [navigation](../../src/Daoris.Page/src/core/navigation.ts), over the same `find` that groups the list |
| Every line on record | `Recall` in [ViewService](../../src/Daoris.Views/ViewService.cs), with the passages of [Found](../../src/Daoris.Views/Found.cs) |
| Asking for it | the press `find` on `sessions`, read page by page by [recall](../../src/Daoris.Page/src/core/recall.ts) |
| Going to the line | `store.open` with a line, then [found](../../src/Daoris.Page/src/core/found.ts) |

## Reading the record

No index is kept. The first page holds the tasks, whose stories are already folded in memory, and the newest
conversations. Each further page reads older ones from the record, folds them as an open would, and drops them. A page
ends after 20 places or 20,000 facts. The search goes on by itself until it has 20 places, then waits for the person.

A page goes on from the position a conversation began at. That never changes, so work that moves on between two pages
neither hides a conversation nor shows it twice. One that starts after the first page belongs to the next search.

Only the last words typed are asked for, after the page being read is back. The record never serves two searches of one
window at once, and there is no timer.

A line matches when it holds every word, in any order and either case. The words a runtime sends a model are left out, and
so is the brief a task's conversations were given, which the task's own story tells once. Each place brings its three
latest lines, what was said before what a line only opens to.

## Going there and back

The line is read however far back it stands. It comes into view with the folds around it open, takes the focus and stays
marked until the reader moves on. A line folded into a stretch of work is found by the stretch.

Every visit is a stop for Back and Forward, and so is every line gone to within one place. Going back returns to the line
the reader left, a conversation to its saved position and a task to where it was scrolled.

## Not done here

Search within one open conversation keeps its own door, [Ctrl+F](94-reading.md#reading). Where it finds nothing it hands
its words to the panel. A page that has started is not cancelled on the host: the
next words wait for it. Checks, landings and settings history are not lines of a story and are not searched.
