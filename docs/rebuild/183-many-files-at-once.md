# 183. Reusing indexes across hundreds of files

A piece of work that spans several projects goes back and forth between hundreds of files. Each question about one should cost the part it asks for, however many
others were asked about in between, and never be answered from a version that is gone. This serves goals 1, 4, 5, 8, 10 and 11 in [the purpose](../purpose.md).
[Note 177](177-going-back-to-the-original.md) made a part of one file cheap. [Note 181](181-long-files-in-wsl-and-on-a-share.md) did so for files kept elsewhere.

## What was wrong

- **Everything was forgotten at the 257th file.** The indexes were counted, and one file too many cleared them all. Whoever went through 480 files in turn found none.
- **A new file was read whole up to three times.** For ten minutes after a write a reading had to wait until this process had known the version for 100 ms. That was
  asked of files on a drive here too, though their times come from the clock at hand.
- **Ten minutes were no proof.** A change that long ago by the clock here counted as over. A distribution's clock can be an hour behind after the computer slept. There
  a file written just now looked old, and a second write within the same tick was not seen, then or later.
- **A file saved in parts had the same gap.** A write within the tick of the one before left a file made of both.

## Who does what now

| Part | Does |
| --- | --- |
| [`Entry.Now`](../../src/Core/Daoris.Hal/Files.cs) | The time, by the clock that gave the file its change time, as the stat was told. None where that clock is another system's |
| [`SystemFiles`](../../src/Daoris.Hal.Windows/SystemFiles.cs) | Knows from the opened file whether this system keeps it: NTFS or ReFS on a device that is not remote. It costs no further opening |
| [`SourceFiles`](../../src/Packages/Daoris.Passages/SourceFiles.cs) | Decides when a reading stands, and waits where that is cheaper than reading again |
| [`Readings`](../../src/Packages/Daoris.Passages/Readings.cs) | Keeps the last version of each file within a bound of memory |
| [Copies](../../src/Daoris.Copies/CopyFiles.cs) | Asks `SettleAsync` before it takes a part of a file to be saved |

## When a reading is kept

Two writes within one tick of a system's clock carry one change time. So a reading stands for a version where it began after that tick. Either tells that it is over:

- **The clock that gave the time.** Where the stat has `Now`, the change is 100 ms before it. Any later write then gets another time, whatever that clock says to others.
- **This process.** It saw the version 100 ms ago, by a clock that only counts on.

Windows and Linux tick at least every 16 ms. A time in whole seconds comes from a volume that keeps no more, and there it is two seconds. The clock here is never
held against a time another system gave.

Until a reading stands, the file is read whole again to say that the parts are of one version. That is mostly two more readings, so of a long file the rest of the
tick is waited out first and it is read once. Long is where two readings over a network, at about 100 MB in a second, take longer than the wait: 5 MB for 100 ms.
That number weighs time against time. What is taken for unchanged does not depend on it.

While one caller reads a file whole, others who ask for the same version wait and share what it found. Where that one is cancelled or fails, the next reads.

## How much is kept

A kept reading is a name, a few numbers and eight bytes for each 64 KiB of text: about 1 KiB for a source file and 3 KiB for a log of 17.5 MB. All together take at most
16 MiB for each `SourceFiles`, which is more than ten thousand files. Past that the one asked for longest ago goes. A new version takes the place of the one before.

## What it costs

On this machine's NTFS drive, the baseline and then the new build, one run each of the same program:

| | Before | Now |
| --- | --- | --- |
| 17.5 MB written 0.3 s ago, first page | 64 ms, 35.0 MB read | 29 ms, 17.5 MB read |
| Nine pages on | 85 ms, 53.0 MB read | 3.4 ms, 0.6 MB read |
| 480 files of 99 KB in turn, first round | 422 ms, 129 MB read | 232 ms, 81 MB read |
| Second round | 436 ms, 129 MB read | 72 ms, 33 MB read |
| Third round | 347 ms, 129 MB read | 92 ms, 33 MB read |
| 1000 stats | 29 ms | 26 ms |

What the later rounds still read are the parts themselves: five lines take the 64 KiB they are in.

The same drive was then shown as if its clock were an hour behind, and a file was written twice within a tick, 40 times. Before, all 40 second writes were taken for the
first text, also when the file was opened again. Now none was. With nothing written the file was not opened again, and where only its time was set it had the same
content under its new version.

Both WSL and a mapped Windows share passed the change and replacement tests again. Timings here cover the local drive only. By the rule, an old file there is now read whole twice, or more often where questions about it fall within the first
100 ms, and was read once before. From 5 MB on it is read once, 100 ms later. This is the price of not trusting two clocks to agree, and it is paid once for each
version while its reading is kept.

## Use it in another host

[The calls of note 177](177-going-back-to-the-original.md#use-it-in-another-host) are the same. A host that wants another bound of memory gives it:

```csharp
var sources = new SourceFiles(TimeProvider.System, most: 4 << 20);
```

One that copies a file in parts, without its index, holds the parts together so:

```csharp
var entry = (await lease.StatAsync(path))!;                     // before each part
if (FileVersion.Of(entry) != first) return Changed();
await sources.SettleAsync(lease, path, entry, ct);              // from here on a write shows
var count = await lease.ReadRangeAsync(path, offset, buffer, ct);
if (await lease.StatAsync(path) is not { } now || FileVersion.Of(now) != first) return Changed();
```

A platform of its own gives `Entry.Now` only where one clock gives both times. Without it everything is right and a new file is read more often.

## Tests

| Suite | Covers |
| --- | --- |
| [Passages](../../tests/Packages/Daoris.Passages.Tests/SourceFilesTests.cs) | 480 files in turn. Which one makes room. Two who ask at once. A new file by its own clock. A clock that is behind by seconds and by an hour. A long file elsewhere |
| [Copies](../../tests/Daoris.Copies.Tests/CopiesTests.cs) | A file written twice in one tick, saved in parts |
| [The system's files](../../tests/Daoris.Hal.Windows.Tests/SystemFilesTests.cs) and [the real places](../../tests/Daoris.Hal.Windows.Tests/KeptElsewhereTests.cs) | `Now` beside the change time on a drive here, and none elsewhere |

## What was not chosen

- **The journal number of NTFS (USN) as the version.** A program that keeps a file open and writes it again gets no new number until it closes the file. Its change time
  moves with each write.
- **The latest time seen on a volume as its clock.** One file with a time in the future, as a wrong clock once gave it, would make every other look old for good.
- **Asking the other system for its clock**, for the reason in [note 181](181-long-files-in-wsl-and-on-a-share.md#what-was-not-chosen).
- **An index kept on disk.** Reading 480 files anew after a restart took a quarter of a second here. A stored index would need a form, a place and a clean-up of its own.

## Limits

- A write through mapped memory moves neither the change time nor the journal number: 20 s after one, both were as before. A reading made earlier stays in use until the
  file changes in another way. No rule built on a stat can see this, the earlier ones neither.
- A program that sets the change time itself, which Windows lets it, can hide an edit in the same way.
- FAT and exFAT, and a drive that a program stands in for, give no `Now` here. Their files follow the second rule, or are read each time where there is no change time.
- A file that is being written on and on has a new version at each look and is read whole for each.
- The WSL and share tests cover the two file systems in [note 181](181-long-files-in-wsl-and-on-a-share.md). Other servers can report changes differently.
