# 160. Repositories on a network drive

A person keeps projects on another machine or a storage box and works on them through a mapped drive letter. Some programs there use the
letter and some the share's own name. What Daoris says of each project should be as true and nearly as quick as for one on this machine.
This serves goals 1, 8 and 10 in [the purpose](../purpose.md) and goes on from [following lines](155-following-lines.md), which was
measured on a drive, and from [a checkout another system owns](138-chosen-folders-and-conversations.md).

## What was wrong

[Two tests](../../tests/Daoris.Map.Windows.Tests/RepositoriesOnAShareTest.cs) walk the path with the real services, watches, library and Git, in
folders of their own on a mapped SMB share of a Windows machine. One repository is registered by the letter and one, in the reftable format, by the
share's name. Whoever commits or moves a `.git` uses the other name.

| Step | Before | After |
| --- | --- | --- |
| The same folder registered by its other name | Taken as a second repository | Refused, naming the first |
| First look at both, 41 manifests in each | 10.1 s | 5.0 s |
| A commit by the other name | Seen by itself, 0.4 to 0.9 s | The same, 0.2 to 0.3 s |
| Another `.git` put in the place of the first, nothing committed after | Seen by itself, 0.8 s, one new watch | The same, 0.8 s |
| A commit of 41 manifests in that one | 7.2 s | 1.5 s |
| The watched `.git` deleted, another put there | Said to be gone, then found by the next try | The same |
| The old `.git` deleted, and the folder moved once nobody follows it | Both let go of | The same |

The "before" column is one run and the "after" column another, in which both tests ran side by side. A time of one step can differ by some tenths of a second.

Following and letting go were right as they stood. Two things were not.

- **One folder, two names.** Configuration refuses a second registration of a folder, since a task would have two destinations. It compared
  the names, and a letter and a share's name differ.
- **The library's price on a share.** It opens a repository again for each object. That takes under a millisecond on a drive. On the share it
  took 100 to 200 ms, for each of a commit's files.

| Read on the share | Library | Git |
| --- | --- | --- |
| List 41 loose files in 41 folders | 1193 ms | 428 ms |
| The same from a pack | 94 ms | 258 ms |
| 1 file | 143 ms | 174 ms |
| 4 files | 549 ms | 343 ms |
| 8 files | 986 ms | 386 ms |
| 41 files | 8437 ms | 790 ms |

## Who does what now

| Part | Does |
| --- | --- |
| [Configuration](../../src/Daoris.Configuration/Folder.cs) | Knows a registered folder by its identity, read through the lease that reads its `daoris.json` anyway. Only where two are equal does it look at the first folder once more, for its letter can stand for another share by now |
| [RepositoryCalls](../../src/Packages/Daoris.Repositories/RepositoryCalls.cs) | On a share asks Git first for a commit's list of files and for more than three files. Where Git does not run, the library answers as before. On a drive nothing changed |

A share is known by where the folder really leads, so a mapped letter counts as one. The name is asked once for each batch of reads.

## Working on one, and landing

The same walk went on past reading, with the copies here and the repository on the share, by either name: read a candidate, take a working copy, commit
there as an agent does, publish to the line and return the copy. There Windows itself tells Git of another owner, where the ordinary tests only pretend one. All
of it held, and Git still refused a folder nobody chose. So did landings on the share: a line that moves back while one is prepared, a squash, and a person
whose Git writes CRLF. Three things in Hal were wrong, and two in Copies:

| Was wrong | Now |
| --- | --- |
| With Daoris's home on a share and the repository on a drive, no copy could be taken. The [link between drives](139-wsl.md) was tried there. A share that allows less refused it as a denial. One that allows all made a link that its server follows to a drive of its own | A link is made only on a drive of this machine. The copy is then as Windows Git makes it |
| A lock file whose program still ran could be taken over, and two landings run at once. Its time is the server's, and with that clock behind, the program seemed to have begun after its own file. The server looked at was 0.7 s ahead on one day and 2 s on another | The time counts only where this system's clock gave it. Elsewhere a running program with that id keeps the file |
| A folder moved from the letter's name to the share's was refused, with an unknown error | It moves. To another volume it is refused, and the reason says so |
| An edit made as soon as a copy was handed out could stay out of its commit, and Git said that nothing had changed | A copy is handed out 1.1 s after its files are written, and so again after a merge wrote some of them |
| Such an edit was in no save either. The copy went back as unchanged and was deleted with it | Every file is read before the copy goes |

Daoris keeps its own locks open while it holds them, which no clock changes. The second concerns a tool that writes the file and closes it, as
[this repository's landing tool](../../tools/receipt.ts) does.

The last two come from two clocks. The files of a copy are dated here, and its index lies in the repository, so the share dates it. Git takes a file of the same
length and the same second for unchanged, unless the index is no younger than the file. With the share's clock 2 s ahead the index always was younger. Of 24 edits
of equal length made at once, the 14 in the second the files were written in were all missed, and the 10 after it were all seen. After the change 12 of 12 were
seen. The save asked the same Git what had changed. It now compares the files themselves, which took 1.0 s instead of 0.3 s for 2000 files of 8 KB. Where one
clock dates both, as with everything on drives here, nothing is waited for or read again.

## Use it in another host

There is nothing to set. `CommitReader.FilesAsync` and `TextsAsync` choose by themselves, and `RepositoryCalls.FilesAsync` and `BlobsAsync` do so for a service
that asks for itself:

```csharp
var files = await repositories.FilesAsync("X:/team/app", commit, most: 1 << 19, ct);
await repositories.BlobsAsync("X:/team/app", files!.Select(f => f.Id), 4 << 20, (id, content, why) => Show(id, content, why), ct);
```

To run the tests, name a folder you can write on a mapped letter, and one on another drive than this tree's. Each test makes
[one new folder](../../tests/Daoris.Hal.Windows.Tests/TestPlace.cs) with a random name there, removes it at the end and
fails if it is still there. They read nothing else on the share and touch no connection, mapping or setting of the machine:

```sh
export DAORIS_SHARE=X:/ DAORIS_DRIVE=E:/somewhere
dotnet test tests/Daoris.Hal.Windows.Tests --filter "FullyQualifiedName~KeptElsewhere"
dotnet test tests/Daoris.Map.Windows.Tests --filter "FullyQualifiedName~OnAShare"
dotnet test tests/Daoris.Copies.Windows.Tests --filter "FullyQualifiedName~OwnershipTests|FullyQualifiedName~DrivesTests"
dotnet test tests/Daoris.Land.Windows.Tests --filter "FullyQualifiedName~On_a_share"
```

The first holds a share to the whole files contract by both names, but for [one check](181-long-files-in-wsl-and-on-a-share.md#limits): a file is not replaced
while it is read. A test whose place is not named is reported as skipped.

A run that is ended from outside leaves its `daoris-test-` folder there.

## What was not chosen

- **Comparing where two names lead.** A letter and its share would match, and one server under its name and its address would not. The identity
  matched for a letter, a share's name and the name in capitals, on both servers looked at.
- **One call through Hal for many files.** An open repository keeps its packs mapped, and a person could not repack on the share meanwhile.
  Git already reads many at once and is asked nothing new.
- **Git for everything on a share.** A tip or a single file is quicker from the library.
- **Another look every so often.** The share told every change it was asked about.

## Limits

- After a watch ends, the next try comes 5 seconds later and the wait doubles up to a minute, on a share as elsewhere. The project says so
  meanwhile. A `.git` that is deleted and comes back ends the watch; one put in its place does not.
- The connection itself was not cut, since that would have cut the person's other work on it. The end of a watch was made by deleting its folder.
- Watching and writing were run on a Windows server. On a storage box only the identity and the opening of a watch were looked at, because deleting there
  also fills a recycle bin outside the test's folder.
- An agent that stages a file and, within the second it wrote it in, writes the same number of bytes again has the second text left out by its own Git, while
  the share's clock is ahead. The commit and what lands lack it, and nothing says so. The save has it, unless a merge has written that file since.
- Two clocks are known by a server's name in the path. Linux names a mounted share as any folder, so there nothing is waited for.
- A tool on another machine that writes a lock on the share and closes it is not seen here: its process id means nothing on this one. Daoris's own locks
  stay open, so they hold between machines too.
- A batch file, as npm is on Windows, does not start in a folder named by the share's name: `cmd.exe` would run it in the Windows folder. By the letter it does.
- Two servers cloned from one disk image can give two folders the same identity. The second is then refused although it is another folder.
- Two registrations of one folder, made before this, become one at the next start: the first by file name stays, and the other says why it does not.
- Work names the registered folder in a task. A person who types the other name when opening one is told which name is registered.
