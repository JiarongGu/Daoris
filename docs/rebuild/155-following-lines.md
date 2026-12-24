# 155. Many repositories, each followed by itself

A person works on several projects at once. They commit from a linked checkout, register one more repository, or put a fresh clone's
`.git` in the place of a broken one. What Daoris says of every line should be true a moment later, without anyone pressing *Refresh*,
and one project's change should cost the others nothing. This serves goals 1, 8 and 10 in [the purpose](../purpose.md) and goes on
from [the repositories package](146-repositories.md).

## What was wrong

[One test](../../tests/Daoris.Map.Windows.Tests/SeveralRepositoriesTest.cs) walks that path over real repositories: one the library
reads, and one in the reftable format, which only Git reads. It ran once before the change and once after, on the same machine.

| Step | Before | After |
| --- | --- | --- |
| First look at both, 41 manifests in the one Git reads | 44 Git programs, 2387 ms | 4 Git programs, 317 ms |
| A commit made in a linked checkout | Seen by itself | Seen by itself |
| One more repository registered, in another workspace than the one Git reads | 3 watches opened, 2 Git programs | 1 watch, no Git program |
| A commit in a `.git` put in the place of the old one | Never seen (20 s allowed) | Seen by the time the commit returns |

## Who does what

| Part | Holds |
| --- | --- |
| [LineWatches](../../src/Packages/Daoris.Repositories/LineWatches.cs) | Which lines are followed, one watch for each, what can move a branch, the waits after a lost watch, and which `.git` a watch began on |
| [CommitReader](../../src/Packages/Daoris.Repositories/CommitReader.cs) | Reading tips, lists of files and texts, and telling its `Lines` which `.git` each look met |
| [Map](33-map.md) | Which names stand on a line, which workspace to read again, and what a person is told |
| [The Windows watch](../../src/Daoris.Hal.Windows/SystemFiles.cs) | Telling a rescan when a watched folder leaves its name or one comes to it |

Map used to hold the subscriptions, their waits and Git's file names itself, so another host had to write them again.

## Another `.git` at the same place

Windows follows a folder that is renamed by its handle. It goes on telling of the old one and says nothing of the new one. The watch now
also hears of the names in the folder above, and tells a rescan of the whole folder. A reader that only reads by path, as configuration
does, looks again and is right. It does not end the watch: a service that serves on without one would never hear of its folder again.

A rescan does not move the watch. `LineWatches` keeps the identity of the `.git` each watch began on. Every read of a tip looks at that
folder anyway and passes on its identity. If it is another one, a new watch begins at once and the line is looked at again.
This also holds where the system tells nothing, as in a folder of WSL: the next look for any reason puts it right.

## One set, and only what differs

`Follow` takes the whole set. A line in both sets keeps its watch. Map reads again only the workspaces that gained, lost or changed a
repository, since their kinds and candidates are others now. A reading of another workspace goes on to its end.

## Git, where the library cannot

A reftable or SHA-256 repository, a partial clone and one with replaced history are Git's to read. There a question costs a program.

| Question | Programs before | Now |
| --- | --- | --- |
| The tip of a branch | 2 | 1 |
| The branch and the commit of a checkout | 2 | 1, and 2 before the first commit |
| The text of many files | 1 for each | 1 for the lengths and 1 for each 8 MiB. A lone file takes 1 |

A file too long is known by its length and never read. One that is missing, as in a partial clone, is an answer about that file alone.

## Use it in another host

`CommitReader` is built as in [146](146-repositories.md#use-it-in-another-host), from a service's record writes and environment:

```csharp
await using var reader = new CommitReader(writes, handed);      // forward each hal message sent to this handle with reader.Told
await reader.Lines.Follow([("D:/work/app", "main"), ("D:/work/lib", "main")]);
while (await reader.Lines.WaitAsync(ct))
    while (reader.Lines.TryTake(out var move))
        if (move.Lost is null) Show(move.Folder, await reader.TipAsync(move.Folder, move.Branch, ct));
        else ShowStale(move.Folder, move.Lost);
```

Read each line once after `Follow`. From then on every move is told. Call `Release` after each batch of reads.

## Decided, with what was rejected

- **No looking again every so often.** It would cost each idle repository a call in the record, and still be late.
- **A linked checkout is still no repository to register.** Its registrations, saves and landings belong to the main one. The refusal
  now says where the repository is kept, so the person knows which folder to name.
- **The library goes on opening a repository for each file.** That takes under a millisecond on a drive, and a call for many files would add to
  the HAL contract, the lease and its service for it. On a share, where it takes over a hundred, [Git reads them](160-repositories-on-a-share.md).

## Known limits

- A folder above a watched one cannot be renamed on Windows ([the platform](37-platform.md)). Removing the registration lets it go.
- In WSL, or where the folder above is closed to this user, a `.git` put in the place of another is met at the next look, not as it happens.
