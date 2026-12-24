# 181. Long files in WSL and on a share

A project can live in a distribution of Linux or on another machine, and so do its build logs. Going back to one line of such a log should cost about what it
costs on a drive here, and be as true. This serves goals 1, 5, 8 and 10 in [the purpose](../purpose.md). [Note 177](177-going-back-to-the-original.md) made one line
of a long file cheap and was measured on a drive. Both other places were left open there.

## What was found

Windows reaches both through the same calls: `//wsl.localhost/…` by the file server of WSL, a letter or a share's name by SMB. No program is started for a read.

**What a stat tells is true in both.** An edit of the same length with its modification time put back moves the change time, whether Windows made it or a program in the
distribution. Another file in the place has another identity. The SMB client keeps what it knows of a file for ten seconds, and a change made on the serving side was
told at once in each of 36 rounds, 12 each for an edit, a longer text and another file. This was tried through this machine's own share, written beside it.

**The price was in opening, not in bytes.** An opening takes 10 to 20 ms there and far less than one here.

| One text of 17.5 MB | Openings before | Now |
| --- | --- | --- |
| A stat | 3 | 1 |
| Reading it whole for its index | 67 | 1 |
| Looking for words | 67 | 1 |
| A line far down | 2 | 1 |

**Two things were not right.**

- A reading was kept once the file had been still for two seconds, by comparing its change time with the clock here. A file has the clock of the system that keeps it.
  Both were about 0.7 s ahead on this day. One that is behind makes a file written just now look still, and a second write within the same tick is then never seen.
- A file saved from the window in parts was held together by its length and modification time. An edit that kept both gave a file made of two versions.

## Who does what now

| Part | Does |
| --- | --- |
| [`SystemFiles.StatAsync`](../../src/Daoris.Hal.Windows/SystemFiles.cs) | Opens the entry once and takes kind, length, times, identity and a folder's real place from that. All of it is about one file, also while another is put there. A link, and what the system does not open to Daoris, is asked for as before |
| [`ILease.OpenReadAsync`](../../src/Daoris.Hal.Calls/Attachments.cs) | Opens a file for several parts. `ReadRangeAsync` is one part through it |
| [`SourceText`](../../src/Packages/Daoris.Passages/SourceText.cs) | Opens the text once for each question and closes it with the answer |
| [`SourceFiles`](../../src/Packages/Daoris.Passages/SourceFiles.cs) | Decides when a reading is kept |
| [Copies](../../src/Daoris.Copies/CopyFiles.cs) | Holds the parts of a saved file together by the change time too |

Nothing above the platform asks where a file is. Every caller of a stat has the shorter one.

## When a reading is kept

A reading tells of a version for good where it began after the tick of the clock that gave the change time. [Note 183](183-many-files-at-once.md#when-a-reading-is-kept)
has the rule. At first a change more than ten minutes ago by the clock here counted as over too. A clock there can be further behind than that, so it no longer does.

## What it costs

One run of the old build between two of the new one, on a text written seconds before, so with the extra readings of the rule as it was then. On a drive here
[they are gone](183-many-files-at-once.md#what-it-costs). Times on the share differ by some tens of
milliseconds from run to run.

| 17.5 MB, 200,000 lines | WSL before | WSL now | Share before | Share now | NTFS before | NTFS now |
| --- | --- | --- | --- | --- | --- | --- |
| One stat | 13 ms | 4 to 12 ms | 28 ms | 11 ms | 0.7 ms | 0.3 to 0.7 ms |
| First page | 547 ms | 330 to 365 ms | 163 ms | 127 to 140 ms | 80 ms | 125 to 132 ms |
| Nine pages on | 267 ms | 122 to 130 ms | 641 ms | 210 to 238 ms | 6 ms | 50 to 53 ms |
| A line far down | 42 ms | 23 to 27 ms | 67 ms | 26 to 34 ms | 10 ms | 12 to 13 ms |
| Looking for words | 466 ms | 147 to 158 ms | 119 ms | 48 to 58 ms | 41 ms | 41 to 43 ms |

On the share the text had just been read once, so Windows had it at hand. The first reading took 0.55 s before and now, which is the network's own. The first page
there is no quicker: two earlier runs of the old build took 102 and 126 ms. On a drive a fresh file costs up to two whole readings more, about 90 ms here, once.

## Use it in another host

Nothing is to be set. [The calls of note 177](177-going-back-to-the-original.md#use-it-in-another-host) are the same for every place. A host that reads several parts of a file
itself opens it once:

```csharp
await using var file = await lease.OpenReadAsync("build.log");
file.Position = from;
var count = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
```

An `ILease` of a host's own that has no `OpenReadAsync` gives the whole file from memory.

## Tests

| Suite | Covers |
| --- | --- |
| [Passages](../../tests/Packages/Daoris.Passages.Tests/SourceFilesTests.cs) | One opening for a whole reading and for each question. A second write in the tick of the first, under a clock that is behind |
| [Copies](../../tests/Daoris.Copies.Tests/CopiesTests.cs) | The same through a real lease, and a save in parts of a file edited between them |
| [The real places](../../tests/Daoris.Hal.Windows.Tests/KeptElsewhereTests.cs) | What a stat tells after an edit with its time put back, by a program there too, and after another file took the place. On a share also [the rest of the files contract](160-repositories-on-a-share.md#use-it-in-another-host) |

The last runs only where the places are named. Each case makes one folder with a random name, in the owner's `_fixtures` or in the folder given, and removes it:

```sh
DAORIS_WSL=1 DAORIS_SHARE=X:/ dotnet test tests/Daoris.Hal.Windows.Tests --filter "FullyQualifiedName~KeptElsewhere"
```

## What was not chosen

- **Reading in the distribution by a program there.** The whole text comes through the file server in about 0.1 s, and a start costs as much.
- **A file kept open between questions.** While a reader has it open there, no program of Windows can put another file in its place.
- **Asking the other system for its clock.** A second way to ask for each kind of server, for what a tenth of a second of watching tells as well.

## Limits

- On a share and in WSL a program of Windows that replaces a file is refused while a part of it is read. That was so before. A program in the distribution is not held up.
- The share was one Windows server. The storage box was not read or written, since deleting there also fills a recycle bin outside the test's folder.
- A listing of a folder tells no change time, as before.
