# 161. The shared work, for any reader

Someone asks in a conversation when the birds leave, hands the page about it to one project and the fix it needs to
another. Who has each part, what is still out and what came back is one answer. The window shows it, the next writer is
started from it, `record` tells it later, and a plugin may want it too. This serves goals 1, 5, 6 and 8 in
[the purpose](../purpose.md).

[Daoris.Work.Facts](../../src/Packages/Daoris.Work.Facts/Board.cs) reads that answer from the record. Give its board
every fact in order. It starts nothing, asks nobody and keeps no store of its own.

## Use it

```csharp
using Daoris.Work;

var board = new Board();
// Every stored fact whose kind is in Board.Watched, from the first on the record
var (before, task) = board.Take(row);
```

`before` and `task` are the task the fact is about, before it and after it. They are the same where nothing of it changed, and
null where the fact is about no task. `board.Touched` adds the leads above it and whoever waited for it.
A reader that has decoded the session's fact already passes it along: `board.Take(row, said)`.

| To know | Ask |
| --- | --- |
| Who has it, how it stands, its files, draft and landings | `board.Find(id)` |
| What a conversation gave away, and what of it is still out | `board.HandedOutBy(conversation)`, `Board.Awaited(part)` |
| Which conversation the work came from, through any number of projects | `board.ConversationOf(task)`, `board.Root(task)` |
| Its parts, those on its own branch, the leads above it | `board.Walk(task)`, `board.Line(task)`, `board.Lineage(task)` |
| Whom it waits for | `board.StandingOf(task, session)`. The caller says how a session stands |
| What a person can do with it now | `board.Choices(task)`, `board.Actions(task)`, `board.Targets(task)` |
| What the next writer is given | `Grounds.Start(task, board)`, with `Text`, `Files` and `Sources` |
| What its answer reads like to whoever asked | `Grounds.Reply(part, lead)` |

[WorkProtocol](../../src/Packages/Daoris.Work.Facts/Protocol.cs) has the names of the facts. A host changes the work
through the `work.*` doors, as the window and the agents do. Nothing here writes a fact or grants a door.
A service gets the record through [Extension.Services](144-extension-consumers.md).

`Board.Doings` lists the facts about single tool calls. There are many. A reader that shows none of it can leave those out.
Leaving out any other fact makes another board.

## Who does what

| Project | Has |
| --- | --- |
| `Daoris.Delivery.Facts` | The names and shapes of a submission: what was checked, read and landed, and whether a reader's report proves anything |
| `Daoris.Work.Facts` | The board, the correction of what was said, what a session is given and what a task brings back |
| `Daoris.Runtime.Context` | File names and versions in the material that accompanies a brief or question |
| `Daoris.Runtime.Facts` | Session events, [lessons](157-lesson-history.md), kept files and the standing of one session |
| `Daoris.Work` | The rules: whom to start, what to split, when a result counts, what to tell whom, and the history `record` answers with |
| `Daoris.Work.Service` | The doors, the calls to Copies, Runtime and Delivery, and trying again after a restart |

Work.Facts gives its internals to the last two. They plan a change on a copy of the board before it goes on the record.
Work.Facts already uses `NamedFile` in Board and Evidence. The package, reference list and assembly test name Runtime.Context
directly. Relying on the reference through Runtime.Facts hid this dependency when checking the project files. The shared
file format requires only the runtime protocol and reads no file.

## One way in

The service, the window and the history each used to choose by themselves which facts reached the board and by which of six
methods. They had come apart:

- The history never told its board of a conversation's opening. The person sent a table, sent another and took that one back.
  The next one was version 2 on the board and version 3 in `record`.
- Work's board never heard that a conversation [continues another](92-branches.md), so it held the opening words twice where the
  window held them once.
- The window never heard of a reader who joins a check. Only Work knew that reader was at the task.

`Take` now decides this for everyone, by the fact. The six methods are gone, and with them the window's own search for a
task's root and parts.

## Decisions

- **Only reading travels.** Packing Daoris.Work whole would bring checkouts, admission and delivery to a plugin that wants to
  show a list. Two hosts deciding whom to start from the same record would also start two writers.
- **Delivery has its own facts.** The board needs them, and Delivery must not need the board. In one package it would.
- **No general graph of tasks.** The walk over parts is a few lines. What is worth sharing is what the facts mean.
- **The record is as it was.** No name, body or door changed. An old home reads as before, except that the three differences above
  now come out the same everywhere.

## Verification

[The package's tests](../../tests/Packages/Daoris.Work.Facts.Tests/BoardTests.cs) reference the package alone. They follow a
conversation that hands a part out without a project, a project's part on its own branch and one in another project, until the answers
are back. [The correction test](../../tests/Daoris.Work.Tests/CorrectionTests.cs) compares the version of a file in `status`
and `record`. It failed with 2 against 3 before the change. A console program outside the solution also read a conversation's
request and its answer from the packed feed.

```sh
dotnet test tests/Packages/Daoris.Work.Facts.Tests
```

## Limits

- The board is in memory and starts at the first fact. There is no snapshot to begin from.
- It has no lock. One caller feeds it and reads it.
- Whether a session is running, waiting or gone is for the caller to say. Without it `StandingOf` sees the tasks alone.
- The texts of `Grounds` are the English ones the agents get.
