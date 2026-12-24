# 177. Going back to the original

A build prints six thousand lines and one of them says what is wrong. Whoever takes the work over is given the beginning of that output, and
should be able to look up the one line without having all of it in front of them. The same holds for a long answer a colleague gave, a file somebody
sent and an entry that made room. This serves goals 1, 5, 8 and 10 in [the purpose](../purpose.md).

## What was wrong

- **An address nobody could open.** A result longer than 16,384 characters is [kept whole](41-runtime.md) and its entry says `[kept] results/…`. An
  entry that made room says `[entry] 12`. A long answer in a handover said that the rest is in a session. No tool took any of these, so the next
  agent ran the command again or went on without.
- **A whole file for every page.** To hold the pages of a file to one version, the window's reader read all of it before each page and again after it,
  and once more for the first to see whether it was text.
- **Git's name for a content lived with the repositories**, though it needs none. So the host had to hand the calculation to the runtime.

## Who does what

| Part | Does |
| --- | --- |
| [Daoris.Passages](../../src/Packages/Daoris.Passages/SourceText.cs), on Hal.Calls alone | Reads a text once for its name, its line index and whether it is text. Then gives a page, some lines, a place inside a long line or the lines that have certain words, each for the part it is in |
| [`SourceFiles`](../../src/Packages/Daoris.Passages/SourceFiles.cs) there | The same for files on a caller's lease, read whole once for each version |
| [`Sources`](../../src/Daoris.Runtime/Sources.cs) in Runtime | Which originals a session may open, and the `read_source` door |
| [Work](../../src/Packages/Daoris.Work.Facts/Evidence.cs) | Names the one entry that holds a cut answer, and gives it to the session with the brief |
| [Copies](../../src/Daoris.Copies/CopyFiles.cs) | Which file of a folder the window may open. It pages through the package |

## What an agent does

`read_source` takes the address as it was given and answers with numbered lines, word for word:

```text
{ "source": "results/34/62.txt", "find": "error qx" }

[results/34/62.txt: the lines of 6000 that have it]
4711	src/Quay.cs(88,14): error QX204: 'Tide' is not a unit
```

`line` and `lines` take a part, 200 lines where nothing is said. `at` goes on inside a line too long for one answer. Each answer says where to read
on. It is at most 12 KiB and its line numbers, so it is never itself cut and kept. `find` looks for words in one line, with A to Z in either case.

The door is a built-in one that every role has, and a role can refuse it like any other. A run is offered it only where its session has something
to go back to when the run opens. An agent that had all of an output itself does not see it.

## What it opens

| Address | Opens |
| --- | --- |
| `12` | That entry of the session's own record. The beginning of an entry leads to the entry |
| `originals/…` | The call input or result the [plain window](175-files-already-read.md) gave the agent the beginning of. The address names its text directly on the record |
| `results/…`, `attachments/…`, with or without `.daoris/` | A file one of the session's own entries names as kept or given, or the text that was taken from it |
| `session:w1/9` | That one entry, where the service that wrote the brief gave it on the record (`Source.Original`) |

Words give nothing. An agent can write any address into a question, a note or an answer, and whoever reads it could otherwise be made to fetch what
neither was given. A message that still waits for its turn, and one the person took back, are not there yet or any more. A reader keeps the door,
for it opens nothing beyond what the reader was given.

A kept result is checked by the name on its record. Where it no longer has that content the agent is told so and gets nothing of it. Where only the
beginning could ever be kept, the answer says that too. Going back is not evidence: it does not appear among what tools gave.

## One version of a file

An edit can leave a file at the same length, and a program can put the modification time back. The system's own change time still moves, so a stat
[tells it now](../../src/Core/Daoris.Hal/Files.cs) (`Changed`, on NTFS, [in WSL, on a share](181-long-files-in-wsl-and-on-a-share.md) and in the test files).
Two writes within one tick of the system's clock carry one time, so a reading is kept only where it began after that tick.
[Note 183](183-many-files-at-once.md#when-a-reading-is-kept) says how that is known, also where the file has another system's clock. A file on a system
that tells no change time is read whole before and after each part as before. No file is read as unchanged on its length and modification time.

A lease in the process tells `Changed`, and the time by the same clock where that is known (`Now`). The recorded reply to `file.stat@1` leaves both out and keeps
its form.

## What it costs

On this machine's NTFS drive, one run, the baseline's reader and the new one one after another on the same file:

| 17.5 MB, 200,000 lines | Before | After |
| --- | --- | --- |
| First page | 125 ms | 53 ms |
| Ten pages on end | 1249 ms, 367 MB read | 60 ms, 18 MB read |
| A line far down | 176 ms, 48 MB read | 1.3 ms, 0.13 MB read |

| 0.86 MB, 10,000 lines | Before | After |
| --- | --- | --- |
| Ten pages on end | 74 ms, 18.7 MB read | 24 ms, 1.5 MB read |
| A line far down | 9.3 ms, 2.4 MB read | 3.0 ms, 0.13 MB read |

For an agent the smaller file is about 214,000 tokens at four bytes each. Finding the line takes about 14 and the five lines around it about 113.

## Use it in another host

Reference `Daoris.Passages`. It brings only Hal.Calls. A host with files gives it a lease and decides itself which path may be read:

```csharp
var sources = new SourceFiles(TimeProvider.System);   // one for the process
var entry = await lease.StatAsync("build.log");
var file = await sources.OpenAsync(lease, "build.log", entry!, ct: ct);   // none where it changed meanwhile
var found = await file!.FindAsync("error", ct: ct);
var around = await file.LinesAsync(found.Lines[0].Line - 5, 11, 12 << 10, ct);
if (await file.HoldsAsync(ct)) Show(around!.Numbered());   // every part was of one version
```

`SourceText.Of(text)` does the same for a text in memory. `TextIndex.ReadAsync` and `SourceText` take any stream that can seek. A service that writes
briefs of its own gives an original with `new Source(kind, from, reference) { Original = RuntimeProtocol.EntryOf(session, entry) }`.

## Tests

| Suite | Covers |
| --- | --- |
| [Passages](../../tests/Packages/Daoris.Passages.Tests/PassageTests.cs) | Parts of a long text, characters over a block's end, words over one, and Git's names |
| [Runtime](../../tests/Daoris.Runtime.Tests/SourceTests.cs) | The next maker finds a line, and the text of a file somebody gave is read by the line. A given entry opens and a named one does not. A changed file is refused |
| [Work](../../tests/Daoris.Work.Tests/ActsTests.cs) | A long answer names its entry in the words and on the record |
| [Copies](../../tests/Daoris.Copies.Tests/CopiesTests.cs) and [the system's files](../../tests/Daoris.Hal.Windows.Tests/SystemFilesTests.cs) | One whole reading for all pages, and an edit with its time put back |

## Limits

- Only UTF-8 without a zero byte counts as text. Anything else is named as such and stays for a tool that knows its format.
- An agent already at work is not offered the door when a message brings it a file or an address. It has the file in its folder, and gets the door with its next run.
- A question's own text that was cut in a handover still names only its session.
- The index is kept in memory, [for some ten thousand files](183-many-files-at-once.md#how-much-is-kept). After a restart the first part reads the whole file once.
- Where a system tells no change time, each part costs two whole readings, as before.
