# 163. One account of a context, for any host

A person hands a long conversation to an agent of another maker. They want to know what that agent will read, whose words those are,
how full its window is and what gave way so that it fits. Whoever made the agent, and whichever program shows it, the answer should be
the same one. This serves goals 4, 5, 6 and 9 in [the purpose](../purpose.md).

[Daoris.Runtime.Context](../../src/Packages/Daoris.Runtime.Context/ContextAccount.cs) gives that answer. It needs the words a driver
speaks and nothing else: no kernel, no record, no runtime.

## Use it

```csharp
using Daoris.Runtime;

// Every report of a run, in its order, as the driver tells it
readings = readings.Open(cast, accountId).Begin();
readings = readings.Take(report);

// What is known of the account: who is signed in, and what the maker listed for them. Leave it out where a host has no accounts
var known = new AccountModels(accountId, accountReport.Catalog);
var size = readings.SizeFor(cast, driver.Describe(), rules.Reserve, known);
var account = new ContextAccount(line, size, card.Seeding, readings, rules, asker: "person");
```

| To know | Ask |
| --- | --- |
| Whose words an entry holds, and why the agent has it | `account.Entries`, each with `Author`, `Via` and `Part` |
| Who measured it | `SizeSource` of an entry. `account.Live` is the maker's count, `account.Fill` Daoris's estimate |
| What fits | `account.Window`, `account.Limit`, `account.CompactAt`, all of the agent in `account.Cast`. `account.WindowSource` says who told it |
| Which model and effort really work | `account.Ran`. None before the maker said so |
| Whether an agent can go on with this | `WindowBudget.Of(size, seeding, rules)` and `Excess(state)` |
| What gives way so that it can | `Plan(state)`, applied with `line.Trim`. `Finish` judges a summary once an agent wrote it |
| What the next agent is told | `HandoverNote.Write(from, text)` |
| What a copy of the conversation begins with | `line.ShortenedIn(numbers, last)`, each applied with `Repeat` ([172](172-going-on-from-a-long-exchange.md)) |
| Which entries a summary stands for | `StandsFor` of an entry |
| Which files the agent needs in its folder to open what was cut short | `line.Originals`. Say that it can with `LooksUp` on the budget ([175](175-files-already-read.md)) |

`ContextLine` is the conversation: its entries, which of them the agent has, which opened a turn and how far it confirmed them.
Every operation returns a new value, so a host can try a handover before it makes one.

[The example](../../examples/Daoris.Example.Context/Program.cs) keeps a conversation without Daoris around it. One agent reads a long
file, and an agent with a window sixty times smaller takes over. It prints the account before, during and after.

```sh
dotnet run --project examples/Daoris.Example.Context
```

## Two numbers that are never made one

- **Counted.** The maker's own number. It is about one agent and one state of the conversation. It ends when another agent opens, when
  the context gets shorter and with a turn that brought no new one. It stays when the program ends, since the conversation is still
  what was counted.
- **Estimated.** One token for four bytes, or what the maker counted for that entry. An act has both: its result can be counted, its
  input is estimated. `SizeSource` says which.

Plans use the larger of the two. A maker that names only the parts has counted at least their sum.
A window's size is what the maker measured on this account, else what it listed for the account, else what the card says
([192](192-model-window.md)). Where nobody told it, nothing is refused and nothing is shortened by
itself.

## Who does what

| Project | Has |
| --- | --- |
| A driver | What its program says about size and count, turned into `Report.Fill`. A maker's peculiarities end there |
| `Daoris.Runtime.Context` | The rules above, for a conversation held in memory |
| `Daoris.Runtime.Facts` | [SessionWindow](../../src/Packages/Daoris.Runtime.Facts/SessionWindow.cs), the `session.window@1` reply: the account, with the runs and changes of the session |
| `Daoris.Runtime` | Which agent comes next, what is still open, when to close a run for a summary, and the facts it writes |
| `Daoris.Views` | The words and order for this window |

A plugin that asks for `session.context@1` reads the answer with `SessionWindow.Read(body)`.

## What had come apart

The same rules stood in the runtime and in the views, some of them several times.

- **A handover mixed two agents.** Until the new program was open, the reply gave the window of the agent that left beside the point where
  the one that comes makes room. That point could lie outside the window. Now the reply is about the agent in `cast`, the
  one that comes from the moment the move is written.
- **The count went with the program.** After a pause the reply no longer had it, though the conversation's own lines did.
- **Parts without a total counted on the page and not in the plan.** An agent could be shown as nearly full and not make room.
- The views declared the reply a second time and decided a second time why an entry is there. Fullness was compared in three places,
  and what is kept for the answer was added or taken away in three.

## Decisions

- **Apart from Runtime.Facts.** Reading events needs the kernel's message and the store under it. Explaining a context does not.
- **No second model of a conversation.** `Session` keeps its own state and hands its entries over as a `ContextLine`. What is open
  is the session's to know. The package gets the numbers of the entries it must leave alone.
- **The account holds no picture of a window.** It has values and their source. Each client finds its own words.
- **Names on the wire are as they were.** `part` and `cast` are new in the reply. Old records replay the same.

## Verification

[The package's tests](../../tests/Packages/Daoris.Runtime.Context.Tests/ContextTests.cs) reference the package alone.
[The handover test](../../tests/Daoris.Runtime.Tests/HandOverTests.cs) asks for the context of a paused conversation and again while the
next agent is opening. Before the change it got no count, and then the old agent's window of 200,000 where 16,000 was coming.

```sh
dotnet test tests/Packages/Daoris.Runtime.Context.Tests
```

## Limits

- The estimate does not know a maker's tokenizer, its own instructions or its tools. Only a count includes those.
- The source of each count now reaches the window beside the model ([note 174](174-entry-counts.md)).
- The page adds the parts of a breakdown by itself, since it reads the count from the conversation's lines.
- The summary request and the handover note are the English ones the agents get.
