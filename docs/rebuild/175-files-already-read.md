# 175. Files already read

A companion has read thirty files for the person and written three. A colleague asks it on, or another maker's agent takes over, or the person opens a
conversation from its last line. Each of these starts a program that knows nothing, and it used to be given every one of those files again. It should
begin with what the next words are likely about, and still be able to open any other file exactly as it was read. This serves goals 1, 4, 5, 8, 10
and 11 in [the purpose](../purpose.md) and goes on from [a long exchange](172-going-on-from-a-long-exchange.md).

## What was wrong

- **Room was made only when the window was nearly full.** Until then every question paid for every file before it. A larger window made that dearer.
- **Then all of it went at once**, the file behind the last answer too, which is the one the next question is about.
- **What was cut could not be opened.** The agent read `[entry] 3` or `[kept] results/57/12.txt`. Neither is a place it can reach. A result longer
  than the record holds (16,384 characters) was out of reach the same way.
- **What an agent wrote was never cut.** The text of a written file stands in the call, and only results were shortened.

## What happens now

When a program has to read everything from the start:

| Part of the past | What it is given |
|---|---|
| Words of the person, of whoever asks, and of the agent | As before, whole |
| Files read and written in the last turn that did either | Whole, the newest first, in a quarter of a full window at most. The same text stands once |
| Older ones | The first 256 characters and the place of the whole. A call keeps its shape, so it still says which file was written |
| Short results | Whole. Opening a file for a few lines costs more than the lines |

When the role offers [read_source](177-going-back-to-the-original.md) without asking and the driver takes a plain window,
the address goes straight to that tool. The record has the original call and result, or points at the longer output kept
under Daoris's home. No second copy has to be put in the session's folder. For example, the agent can ask for one line
of the text at `[cut short, read_source] originals/3fa9c1d2e4b50716.txt`.

With a native window, or without that tool, the place is a file in the agent's own folder:

```text
[result 1/4/read-7 done]
     1	# Which beds are dry
     2	…
[cut short, whole in .daoris/originals/3fa9c1d2e4b50716.txt]
```

For a fresh opening the runtime puts it there before the first turn, from the record. So it is the text as it was read, also when the file has changed since, came from a page
that is gone, or was the output of a command. An agent opens that copy with what it reads files with. The name comes from the text, so ten questions about
one file leave one copy. A result the record holds only in part is placed from Daoris's home, under `.daoris/results`.

`retain` in the settings still says how many turns stay whole where the same conversation goes on. A copy of a conversation keeps one.

The rest of the time nothing changes. A maker that goes on from its own memory of the conversation is left to it, since starting it again would cost more
than it saves. A role that may not read files, or has to ask each time, is given everything whole until the window is full. When it is full,
[the steps are the same](41-runtime.md#compaction), and now they cut long calls too and say where the whole is. A summary is asked to name the
files it rests on. Those are placed as well, in whichever folder the conversation goes on.

## What it comes to

Tokens the openings were given, by Daoris's estimate, in a window of 200,000. The first two are the exchanges of note 172. In the third, twelve questions each
have three new files of this repository read, one read again, and one written. The older figures for much reading are those note 172 gave. The sentence that now says
where the whole is adds less than 800 to them.

| | Before 172 | 172 | Now |
|---|---|---|---|
| Much read: 12 questions, a file of 24,000 for each | 664,647 | 1,023,642 | 450,108 |
| … the newest file whole at | 6 of 12 | 11 | 12 |
| Real files: 12 questions | 636,136 | 636,136 | 141,849 |
| … the largest opening | 94,248 | 94,248 | 16,311 |
| Much said: 8 questions, summaries included | fails at the seventh | 941,190 | 929,270 |

If every question opened two of the older originals again, the real files would come to 34,247 more. With files of 24,000 it would be 504,042 more, which is
then about what 172 cost.

One turn over forty files, taken over by another maker, opens with 40,172 instead of 60,763 in a window of 200,000, and with 26,995 in one of 128,000. In a window
of a million a quarter holds all forty, so they stay.

## For another host

[The package](163-context-package.md) decides what gives way and names the files. A host says that its agent can open them, and writes them:

```csharp
var budget = WindowBudget.Of(size, seeding, rules)! with { Anew = true, LooksUp = true };
foreach (var trim in budget.Plan(state).Trims) state = state with { Line = state.Line.Trim(trim.Dropped, trim.Head) };
foreach (var original in state.Line.Originals) Write(folder, original.Place, original.Text);
```

`Text` is none for a result the host itself kept under `Path`. [The example](../../examples/Daoris.Example.Context/Program.cs) does this for a handover.

## Where it is held

| Piece | Has |
|---|---|
| [WindowBudget](../../src/Packages/Daoris.Runtime.Context/WindowBudget.cs) | `LooksUp`, and which acts are behind the last answer |
| [Heads](../../src/Packages/Daoris.Runtime.Context/Heads.cs) | How a result and a call are cut, and the note that says where the whole is |
| [ContextLine](../../src/Packages/Daoris.Runtime.Context/ContextLine.cs) | `Originals` for a host that places files, `ToPlace` for one that also reads from the record |
| [Compaction](../../src/Daoris.Runtime/Compaction.cs) | Whether the next program starts from nothing and may read files |
| [Placing](../../src/Daoris.Runtime/Placing.cs) | Puts them beside [the files the person gave](103-materials.md) |

No fact has a new field. What gave way is written as `context.trimmed@1` with the step `heads`, as before, and the texts are worked out from the record.

## What was not chosen

- **Keeping the newest files up to a quarter of the window, whatever turn they are from.** Measured on the real files: about 409,000 instead of 142,000. The cost follows
  the size of the window and not the question.
- **A tool that returns an entry of the record.** Each maker's agent would need it offered and learned, and every one can read a file already.
- **Telling the agent to read the source again.** It can have changed, and a web page or a command's output may not come back the same.
- **Copies of the originals in Daoris's home.** The record has them.

## Limits

- Words are not cut. An exchange of much writing still ends in summaries.
- The figures are of scripted agents and an estimate of four bytes to a token. How often a signed-in model opens an original, and whether it answers from a
  beginning where it should not, has not been seen yet.
- A program that turns its mark away at opening is started from nothing with the whole window, as before.
- Files placed in a folder the person chose stay there after the conversation, as [other files do](103-materials.md). They can be deleted.
- `retain` counts turns. One very long turn is cut by the quarter alone.

## Verification

- [One_asked_on_over_many_files](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) asks twelve times, then opens every older plan and note where the window says
  it is. Its first form failed before the change: the newest plan was cut and none of the others could be opened.
- [The_next_maker_has_the_newest_files](../../tests/Daoris.Runtime.Tests/HandOverTests.cs): the same maker goes on from its mark, the next one gets the places, and a role that
  may not read gets everything.
- [The package's tests](../../tests/Packages/Daoris.Runtime.Context.Tests/ContextTests.cs) hold which acts give way and how a call is cut.

```sh
dotnet test tests/Daoris.Runtime.Tests --filter "FullyQualifiedName~One_asked_on_over_many_files" --logger "console;verbosity=detailed"
dotnet test tests/Packages/Daoris.Runtime.Context.Tests
```
