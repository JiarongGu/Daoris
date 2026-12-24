# 134. Projects at the left, and the assistant

The list at the left grouped conversations by project, but only once there was one. A project that was registered and not yet
worked in stood nowhere, so nobody could begin there. Work that belongs to no project had no name and no door of its own, and a
new conversation could begin in a folder that was only guessed. The person asked for projects they can always find and for
one general way in, an assistant that belongs to none of them.

## What was compared

| Way | Why it was not taken, or was |
|---|---|
| A second list of projects above the conversations | Two lists to read, and the same project in both |
| A page for each project | One more place to go before the first word |
| The projects are the headings of the one list | Taken. Codex and Claude both do it. Nothing moves, and the plus beside a name begins there |

## The list

- **Every project has a line.** Registered projects come from the `map/` rows the host sends at every place. One without
  conversations is a folded line. Past the first eight, those at rest wait together behind one line ([187](187-session-list.md)). The button beside
  *Projects* opens the same picker as the one under the message box.
  Pick a project, type a new name or choose a folder. A name alone gives the work a workspace when it begins.
- **A name is not a place.** [keyOf](../../src/Daoris.Page/src/core/where.ts) knows a project by its name, a folder by its
  path and a workspace by its name, each apart from the others. Three things called *garden* are three lines, and they are told apart
  in what they are called: `garden`, `Other/garden`, `garden · Workspace`. A folder that is registered is its project.
- **The assistant stands last.** What belongs to no project is listed under it.
- **Work from another project** stays under the receiving project after it answers. Its heading leads back to the
  request. The request keeps the wait and the controls for the entry. Archiving it puts the assigned entries away too.
- **Four ways to group.** The window starts by project. The person can choose time, role or just their own sections.
  Pins, search, what waits and the archive are as they were.

## Where a conversation begins

- **Assistant**, under *New conversation* and in the search, leads to the start with no place. It clears a guessed place and a
  chosen one. The words, the files and whom they are for stay.
- The plus beside a project, a folder or a workspace leads to the start with that place. The question there names it, in the
  same words as the list. From both, one agent can be asked directly or the team can be given a request.
- *New conversation* keeps the place the draft has.

## One request across several projects

The team opening uses Work's [assignments](63-across.md). The person can also select *Assign work* beside an
editable request. Its words go into the form and stay in the draft until the host accepts them. The assignment
can work beside the request in its own room, in another workspace or in an existing or new repository.
An agent needs its role's `split` tool and a matching contact. The contact can name one place, cover one workspace's
repositories or cover [any project](65-origin.md). The same rule applies at each handoff.

The relationship between two pieces of work comes from the request each one answers. Two workspaces can cooperate
again in either direction. Punctuation in their names means nothing. A temporary part need never become a named
project. There is no second task queue or permanent parent relationship between workspaces.

The host sends the row's workspace, repository and room where present and the parent's id in `answers`.
Each place also receives changes to registrations. A conversation on a task uses its project's name even if a
temporary folder was created for the work. The form and the conversation follow the same events. A task that
has given work away shows the outstanding parts by the composer. The replies stay at the handoff in the conversation.
When the two makers look alike, the handoff names the roles. Details keep the maker and model.

## Evidence

[projects.test](../../src/Daoris.Page/projects.test.ts) covers the lines and their names, work from another project, where
each beginning leads, what stays in the draft and what the window shows away from Home.
[where.test](../../src/Daoris.Page/src/core/where.test.ts) covers which place a row belongs to.
[relay.test](../../src/Daoris.Page/relay.test.ts) exercises the form, the link back and the two languages.

With a new local home, a request for a Sunday nature class began without a project. The roles were configured
to delegate the arrangements and then the observation question. No workspace names were supplied. The writer
opened 周日自然课堂, the planner opened 周日自然课堂·水鸟观察 and the guide supplied a question about a bird's bill.
The answer came back through the planner. A reader checked the two-sentence notice. All ran on Claude Opus 5.6
at xhigh. The desktop reopened all three entries and showed the results and the actual handoffs.

In a separate run with two simulated providers the console handed work to a new workspace, a registered
repository, a new repository and a temporary room together. A question came back and the lead answered it.
The person also opened a new repository through an assignment. These are host checks with stand-ins.

A [direct conversation](135-rooms-and-replies.md) can also send out work. Its session is the address for the answer.

## Not done

- A question handed back among several parts can wait for the other replies before the lead resumes.

- Two registered projects cannot share a name, because the host knows them by it.
- The host's search takes a project's name alone. Narrowed to one, it also finds a workspace of the same name.
- A project has no page of its own, and its line cannot be moved or hidden.
