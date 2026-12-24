# 179. What was said is recorded once

A colleague has read a dozen files and is asked on twenty times, or a person opens three directions from one long conversation. Each of these starts
[a conversation of its own](92-branches.md) with everything said before. It should be as complete as ever, after a restart and with another maker too, without the
files being written to disk again each time. This serves goals 1, 4, 5, 8, 10 and 11 in [the purpose](../purpose.md). It closes a limit of
[note 172](172-going-on-from-a-long-exchange.md).

## What was wrong

`session.branched@1` held every line it took along as a whole entry: the words, each file that was read, each call with its input. A conversation opened from
one that was itself opened from another wrote all of it again. So the record grew with the square of the exchange. Everyone who read the fact parsed
the whole copy too: the runtime at a restart, the window's list, a task's history. The runtime also held each copy's text separately in memory.

The first telling of each of these lines was already in the record, which never changes a message and never removes one.

## What happens now

A line taken along says which one it is and where the record holds it:

| Field | Means |
|---|---|
| `n` | Its number in this conversation |
| `source` | Its number in the conversation it came from |
| `at.seq` | The fact that wrote it |
| `at.call` | For what an act came to, the fact that proposed the act: its tool and its input |
| `at.words` | For a message the person changed while it waited, the last change |

```json
{ "session": "s3",
  "lines": [ { "n": 2, "source": 2, "at": { "seq": 3 } },
             { "n": 3, "source": 3, "at": { "seq": 7, "call": 6 } } ],
  "shortened": [ { "dropped": [ … ], "after": 41, "summary": { "n": 42, "source": 57, "at": { "seq": 310 } } } ] }
```

`at` is always the first telling. A line that has come through ten conversations still takes one read, or two for an act, and never a walk back through the ten.
Two readings of one file are two facts, so each conversation keeps the version it saw. A later change of the first conversation, room made there or its end
adds facts and leaves these as they are.

## Who reads what

| Reader | Needs | Where it gets it |
|---|---|---|
| Runtime, live and at a restart | Every line whole | The first conversation, which it holds in memory already. The copy shares its text |
| Window, a conversation being shown | Every line whole | The record, one message at a time, only when it is opened |
| Window, the list and a search | Which lines were taken along | The fact alone. A search finds a line in the conversation it was said in |
| Work, a task's history | Who said a line and what they had heard | What it kept of the first conversation |
| A host or a plugin of its own | Its choice | `Whole`, below |

## What it comes to

One colleague asked 24 times. Each question reads four files of 180 lines. The same program ran on both versions.

| | Before | Now |
|---|---|---|
| Written for the copies after 12 questions | 2,768,977 bytes | 17,669 |
| … after 24 | 11,579,427 bytes | 74,629 |
| The record's file | 12,963,840 bytes | 1,445,888 |
| Runtime, all conversations read again | 74 ms, 25.3 MB held | 22 ms, 2.7 MB held |
| Window, its list read again | 104 ms | 24 ms |
| Work, all history read again | 72 ms | 7 ms |
| Search through all of them | 107 ms | 77 ms |
| Showing the 2nd conversation | 2.5 ms | 2.2 ms |
| Showing the 12th | 5.8 ms | 7.9 ms |
| Showing the 24th, 138 lines taken along | 9.0 ms | 16.2 ms |

A line takes about 45 bytes, whatever it says. Showing a long one is the one thing that takes longer, since its lines are read one by one. The record's reader of
one message therefore keeps its statement. Without that the 24th took 31 ms.

## For another host

A fact read from the record has its lines by place. Whoever wants the words gives it a way to read one message:

```csharp
var taken = (SessionFact.Branched)SessionFact.Read(stored.Message);
ContextLine copy = taken.Whole(seq => store.Get(seq)!.Message).Copy!;   // from the record alone
ContextLine same = taken.With(line => first.EntryAt(line.Source)).Copy!; // from a conversation at hand, sharing its text
```

`Session.Fold` takes the fact with its `Copy` and says so where it is missing. `SessionTable.Fold` fills it in.

## Where it is held

| Piece | Has |
|---|---|
| [Facts](../../src/Packages/Daoris.Runtime.Facts/Facts.cs) | `TakenLine`, `TakenRoom` and `Branched` with `Whole` and `With` |
| [Entry](../../src/Daoris.Runtime.Protocol/Driver.cs) | `Recorded`, the places. The fold stamps it on each entry, and it is not written with the entry |
| [Branch](../../src/Daoris.Runtime/Branch.cs) | Writes the places of the lines and of their summaries |
| [SessionTable](../../src/Daoris.Runtime/SessionTable.cs) | Takes the lines from the first conversation |
| [ViewService](../../src/Daoris.Views/ViewService.cs) | Reads the originals for a conversation being shown |
| [Lines](../../src/Daoris.Work/Lines.cs) | Takes over what it kept of the first conversation |

The record's [version is 44](36-microkernel.md#store-compatibility). A home from an earlier build is refused at opening, as after every such change. Purge it or use a fresh one.

## Also corrected

Showing a conversation that took along two or more stretches of work failed with `Sequence contains no elements`. Each stretch was named by the fact it came from,
and here one fact brings them all. A stretch is now named by the line it begins with.

## What was not chosen

- **Naming only the first conversation and the line to stop at.** Whoever shows the 24th would have to read the 23 before it, and which lines were taken along
  would depend on working out again what had stood there.
- **A store of texts by their hash.** It would be a second place for what the record already holds, with its own writing, checking and clearing away.
- **Compressing the copies.** They would still grow with the square, and everyone would still read all of them.
- **Reading all originals in one query.** Showing a conversation is the only use, and it stays well below what a person notices.

## Limits

- Each question still writes one small line for each line before it. A thousand lines come to about 45 KB a question.
- A plugin that watches `session.branched@1` gets places instead of words. It has seen the words in the facts before, or reads them with `Whole`.
- A view built without a way to read the record cannot show a conversation opened from another one.
- The figures are of a scripted exchange on one computer. The times can double from one run to the next. The sizes stay the same.

## Verification

- [Every_direction_has_each_line_as_it_stood](../../tests/Daoris.Runtime.Tests/BranchTests.cs): one file read twice with different contents, a reworded message, a
  direction from the middle and one opened from another, then a restart. Each line is compared with its first, from memory and from the record
  alone. It failed before the change, where the file's text stood in four messages.
- [One_asked_on_again_and_again](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) also rebuilds every copy with its summaries from the record alone.
- [The window's test](../../tests/Daoris.Views.Tests/BranchTests.cs) counts the reads: seven for the conversation being shown, none for a search.

```sh
dotnet test tests/Daoris.Runtime.Tests --filter "FullyQualifiedName~Every_direction_has_each_line" --logger "console;verbosity=detailed"
dotnet test tests/Daoris.Views.Tests --filter "FullyQualifiedName~Views.Tests.BranchTests"
```
