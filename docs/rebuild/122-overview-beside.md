# 122. The overview beside a page

A person who opens a conversation wants to know where it works, what it serves, what it has made and who else is on it.
Those answers were behind one button and seven tabs. A task did have a column of its own, but each part of it was a box
with its own frame and heading. An ordinary conversation had nothing at all.

Now one narrow column answers for both. It holds flat groups with a thin line between them. A row is one line of 32
pixels, and pressing it opens the whole of what it names.

## What stands there

[Overview](../../src/Daoris.Page/src/organisms/overview.tsx) starts in this order. The conversation and its side
column share one read of the results, materials and plan for the same screen. A refusal ends that read unless a
result list changed between pages. [Arranging the overview](124-arranging-the-overview.md) describes what can move.

| Group | Rows | Known from |
| --- | --- | --- |
| Environment | Project or folder, branch, changes, the system it runs on, the model, terminal | The session's row and its request, the task for a branch, the record of its last run and the accounts |
| Task | The task with what was asked, and its result | The task it works on |
| Progress | The steps the agent said it would take | Its plan |
| Results | [The same lines](147-one-line-for-an-output.md) as in Results & files, in the same order. The first four, then the rest in place | What the record says it and its parts made |
| Given to others | What the task or the conversation handed out and [what it asked](169-following-a-question.md): [who has each, where it stands and what it waits for](149-following-what-you-gave-away.md), with *step in* at the end of the line. It is called *Parts* while nothing was asked | Its children, their sessions and the questions between sessions |
| Who is on it | Everyone else on the same work who has no line above, with *step in* at the end of the line | The task's sessions |
| Handed over | Files from the person, as they are listed under Results & files | The first request and later messages |
| Context | Room used, role, instruction files, lessons | The [context page](../../src/Daoris.Page/src/organisms/context.tsx), which each row opens |
| Tools | What failed to load first, then plugins, connections and skills | The program's own report when it opened, and the role's settings today |
| Related | Conversations it came from and those that left it, and those that asked something here | Branches, hand-overs and questions |
| System extensions | The panels they show here | The extensions |

A group with nothing to say is not drawn, and an unknown is never filled in. An ordinary conversation has no branch in the
record, so none is shown.

### Where it works

The [environment](../../src/Daoris.Page/src/organisms/place.tsx) is that of the conversation on screen. One reading of the
place serves it, the line under the box and the task's page. With several agents on the same work, the heading names the
role whose place it is.

- **Each thing once.** A copy made for a task goes by its project's name, since its own is only a number. A folder of the
  person's own keeps its name. A registered project and its folder are one line. A reader's line says that it only reads.
- **The system** is the one its last run was opened on, as the record has it. Before there is a run, the account's setting
  answers, and the line says that it is a setting. When the account has moved since, the line says where the next run
  opens. When the system cannot be opened, the reason stands there. A conversation that is over and whose run is not on
  the page claims none.
- **A computer with one system** is named in the environment alone. The box, the team and the way the work passed name a
  system only once an agent is away from this one, and then each agent has its own.
- **Details** stand behind one button in the heading: the whole path, and in one sentence what becomes of the files. They
  stay open from one page to the next.
- **Every line leads on**: the folder to its files, the branch to the changes, the system to the account, the model to the
  context, a room to its roles. At the end of the project's line stands a start of new work in the same place.

A task's environment lists each system its agents are on with the roles there, and a system leads to the conversation on it.
Under the [box where work starts](110-where-work-starts.md), a chosen agent that runs on another system says so.

A task's page has [its own column](../../src/Daoris.Page/src/organisms/task-desk.tsx) in the same groups. How the task stands
and what can be done with it come first. Below are what holds it up, its result, the parts, the team and how the work passed
between them, the checks, the request and the record.

## How it behaves

- **It comes out by itself** where the list, the page and the column all have room. In a narrower window it waits until it
  is asked for. Putting it away keeps it away.
- **Its width is its own.** [arrange](../../src/Daoris.Page/src/core/desk.ts) keeps one width for the overview and another
  for reading. Making room for a file does not widen the overview.
- **It gives way and comes back.** Opening a file or a result takes the column. Closing that brings the overview back,
  unless the person had put the overview away.
- **Folds are remembered** with the list's folds, for every conversation and after a restart. A folded group still says its
  count or its main fact. Alt with a press folds or opens them all.
- **Keys.** Up, Down, Home and End walk the headings and rows. Tab reaches the buttons at the end of a row. The marked
  conversation in the team is the one on screen.
- **Nothing is asked on a timer.** The plan and the results are read again when the agent reports something new, the files
  when someone says something more, and the tools when the settings change.

## The component

`ContextRail`, `RailSection`, `RailRows`, `RailRow` and `RailFacts` are in [context/rail](../../src/Daoris.UI/src/context/rail/rail.tsx).
The lines of results and files are `ShelfRows` from the outputs.
They take plain data and know nothing of Daoris. The host may keep the folds or leave them to the component. The catalogue
shows them under *侧栏*, and [API.md](../../src/Daoris.UI/src/context/API.md) lists their properties.

The work map is gone, and the frames around the team, the parts, the checks and the result went with it. The way a task
passed between agents is now rows in order, where it used to be a separate track.

## Not here

- The branch and the changed lines of an ordinary conversation. The host reports a branch for a task alone.
- The system of another agent whose program has been let go. Its line in the list does not carry the last run, so the
  team leaves it out. Its own page has it.
- Whether a tool connection works right now. The report is from when the program last opened, and the context page says so.
- Switching a tool or an instruction file on or off from the row. The row leads to the place where that is done.
- `ConversationDetails` in the library still draws the older cards for its own examples. The desktop does not use it.

## Evidence

[overview.test.ts](../../src/Daoris.Page/overview.test.ts) opens an ordinary conversation in both languages and finds its
folder, files, context, team and related conversations, no group for results that do not exist, and the folder's name after
the group is folded. [desk.test.ts](../../src/Daoris.Page/desk.test.ts) states the two widths and what each page offers.
It also hands one task from an agent on Windows to one in WSL and reads the environment of each, before there is a run, after
the account has moved, after the end, for a reader, and with one system. How it looks at each width and theme is checked in
the desktop.
