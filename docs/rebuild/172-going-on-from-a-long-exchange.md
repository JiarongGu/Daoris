# 172. Going on from a long exchange

One companion asks another about a building, reads the answer, and asks on. By the fifth question the one asked has read plans, written
notes and had its context shortened once. The sixth question should cost about as much as the fifth, and the answer should still rest on
what was read. This serves goals 1, 4, 5, 6 and 8 in [the purpose](../purpose.md) and goes on from [asking the same one more](168-asking-on.md).

## What was wrong

Each further question opens a session on [a copy of the lines](92-branches.md). The copy took every line whole and left behind the room that
had been made. So the whole past came back each time, was too long again, and a model had to sum it up again. Every summary read more
than the one before. Once the past was longer than one summary could read, the question failed, and so did every question after it:
`the window needs 201464 tokens, past the limit of 195904`.

The same happened when the person [opened a conversation](92-branches.md) from the last line of a long one.

## What happens now

A copy begins with the room that had been made by its last line. The lines themselves are still whole in the record.

| | Before | Now |
|---|---|---|
| Further questions answered, of 8 | 6, then none | 8 |
| Summaries written | 6 | 2 |
| Tokens read to write them | 1,140,894 | 351,422 |
| Tokens the working agent was opened with | 556,411 for 7 openings | 590,904 for 9 |
| Both together, for each further question answered | 282,884 | 117,791 |

These come from real sessions of the runtime with a scripted agent, in a window of 200,000. The first question takes 150,000 tokens of notes.
Each one after it takes a file of 12,000, notes of 40,000 and a short answer. The summary is 1,000. The openings include the first
question's own.

What stays in place beside a summary, in a quarter of the room at most:

- **Each question in the asker's own words.** A colleague works for whoever asks it, so those words are kept as the person's are.
- **The answer to each**, and above all the last one, since the next question is about it.

The agent is told to look again at the source where a summary or a shortened result leaves out what its answer rests on.

## From an earlier line

Room counts only where it was made by the line the copy ends with. Whoever goes back to an earlier line gets [what stood there](127-compacting-by-hand.md):
whole, if nothing had been shortened by then. So a summary never tells of something said after that line, such as the words the person is
about to say another way.

## Where it is held

| Piece | Has |
|---|---|
| [ContextLine](../../src/Packages/Daoris.Runtime.Context/ContextLine.cs) | `Shortened`, all the room made in a conversation. `ShortenedIn` gives it in the numbers of a copy, and `Repeat` makes it there |
| [ContextAccount](../../src/Packages/Daoris.Runtime.Context/ContextAccount.cs) | `StandsFor` on a summary: the entries it took the place of |
| `ContextState.Directing` | Whose words stay beside the person's |
| [Branch](../../src/Daoris.Runtime/Branch.cs) | Writes it as `shortened` in `session.branched@1`, so a restart comes to the same window |

A host without Daoris around it copies a conversation the same way:

```csharp
// numbers: each entry taken along, by its number there and its number in the copy
var copy = line.ShortenedIn(numbers, last).Aggregate(whole, (at, made) => at.Repeat(made));
```

`session.branched@1` has a new field. No older record is read for it, so use a fresh home.

## What was not chosen

- **Copying the summary alone and leaving the lines behind.** The copy would depend on the first conversation, and nobody could read in it what the
  summary stands for.
- **A limit on how many questions or how much past goes along.** The window's own threshold decides, as in any conversation.
- **Keeping the last two turns whole when room is made for a question.** Measured with the package alone over the same eight questions: one more summary,
  and the openings came to 809,529 tokens instead of 589,588. The last answer in its own words is kept instead.

## Limits

- An exchange with much reading and few words cost more to open after this change, 1,023,642 tokens instead of 664,647 over twelve questions. [Files already
  read](175-files-already-read.md) now give way before the window is full, and the same twelve come to 450,108.
- Every question still sends the window to the model again. The maker's own memory of the exchange is not picked up.
- Each question adds a small line to the record for each line before it. The words themselves are [recorded once](179-told-once.md).
- Opening a summary shows the [entry ranges it covers](174-entry-counts.md). It does not date the original compression.
- The figures are of a scripted agent. No signed-in model has been asked on this long.

## Verification

[One_asked_on_again_and_again](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) asks nine times and prints the figures. It failed before the change. It also
reads the record again and compares the windows. [The package's test](../../tests/Packages/Daoris.Runtime.Context.Tests/ContextTests.cs) copies a line, a copy of it,
and two earlier points.

```sh
dotnet test tests/Daoris.Runtime.Tests --filter "FullyQualifiedName~One_asked_on_again" --logger "console;verbosity=detailed"
```
