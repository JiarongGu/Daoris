# 146. Asking a repository, and keeping a room

A person can hand over a letter, a folder of pictures or a repository. Only the last one has anything to do with Git.
This note says who speaks Git, who starts it and who decides about a checkout. It serves goals 8, 10 and 11 in
[the purpose](../purpose.md).

## Who does what

| Part | Holds |
| --- | --- |
| [Daoris.Hal.Git](../../src/Packages/Daoris.Hal.Git/GitRepositories.cs), below Hal | LibGit2Sharp: which repositories it can read faithfully, and reading and adding objects there |
| [ProgramCalls](../../src/Daoris.Hal.Protocol/ProgramCalls.cs) in Hal.Protocol | Running any program from its start to its proven end for a service, with both pipes read and what it says bounded |
| [Daoris.Repositories](../../src/Packages/Daoris.Repositories/Daoris.Repositories.csproj) | Everything Daoris says to Git and reads from it. The library is asked first, except [for many objects on a share](160-repositories-on-a-share.md) |
| [Daoris.Copies](../../src/Daoris.Copies/CopiesService.cs) | Rooms, reservations, the budget, what a return must save and what may be deleted, and the rules of a landing |
| [Map](33-map.md) and [Delivery](49-layer-5.md#land-after-all-pass) | They ask the package. Map no longer needs Copies |

The desktop's Git commands live in this package. The standalone doctrine command still runs `git ls-files`
for its own checks. The package's types follow what is asked for:

- `RepositoryCalls`: references, history and objects. It uses the lease Hal opens. Git answers instead where Hal opens none,
  and where a call fails there for a reason of the library's own. A refusal by Hal stays a refusal.
- `Checkout`: the files in a folder and its index. They go through the repository's filters, so Git reads them.
- `RepositoryChanges`: references, registrations and merges, which have locks, logs, hooks and merge drivers of the person's.
- `CommitReader`: the commits of main checkouts for a service that only reads. Its `Lines` [follow the branches](155-following-lines.md) and
  tell which may have moved.
- `GitRoot`: telling one Git process which folder was chosen. Git's name for a content needs no repository and is in [Passages](177-going-back-to-the-original.md).

`GitPrograms` starts every Git through Hal, with the same variables and the same refusal of an incomplete scan.

## A room is a folder

A room for plain work has [an identity and nothing else](49-layer-5.md#plain-work). The window opens a conversation's files by
the lease of its folder, and that path asked every folder for its commit. So a file being written in a room could not be
opened: the answer was that it had changed, and a computer without Git could not have asked at all. Now the folder's identity
is checked before and after the read, no program is started, and a request for changes says there is nothing to compare with.

`Folders` in Copies makes, finds, moves aside and deletes a place by its identity. `Registration` holds what binds a checkout
to its repository, read as files. A room never reaches the second.

## Use it in another host

Reference `Daoris.Repositories`, and attach a platform with `Daoris.Hal.Service` as in [140](140-packages.md). A service gives the
package its record writes and its way of reading the next message sent to it alone, since a handle has one reader:

```csharp
var programs = new ProgramCalls(writes, async until =>
{
    var read = (await handle.ReadAsync(until))!;
    await handle.Acknowledge(read.Receipt);
    return read.Message.Message;
});
var repositories = new RepositoryCalls(new GitPrograms(programs));
var (branch, commit) = await repositories.AskAsync(folder, r => r.HeadAsync(ct), ct);
repositories.Release();
```

Git asks Hal for the environment and takes what the system needs and the search path. A program the repository declares takes
[all of it](211-programs-as-in-direct-use.md), read anew for each. Give `nativeSite` too where the machine has [other systems](154-wsl-files.md):
`Checkout` then runs Git where the files are kept. A service that serves other requests meanwhile keeps
what arrives for later, as the [Inbox](../../src/Daoris.Copies/Inbox.cs) of Copies does. Call `Release` after each piece of
work: the person can convert a repository at any time, and whether it is read in process is asked again.

## Two ways to one answer

A caller cannot tell which of the two answered, so they have to agree. Git was asked for the branch by its short name.
Reading showed two places where that parts from the library: before a first commit it fails, and beside a tag of the same name
it says `heads/main`. The second would have refused a checkout as switched. Git is now asked for the reference itself, and
[a test over real repositories](../../tests/Daoris.Copies.Windows.Tests/LibraryTests.cs) holds both to one answer.

## Decided, with what was rejected

- **Git's command line above Hal, the library below it.** Moving the fallback into `Daoris.Hal.Git` would hide program starts
  from the bus, where they are judged and recorded, and a platform without the library would have no Git at all.
- **A package of its own.** Merged into `Daoris.Hal.Git` it would bring the kernel to callers that need only the HAL contracts.
  Left in Copies, Map had to reference reservations, budgets and landings to read a commit.
- **No interface over Git.** There is one Git. `IRepositoryLease` already stands where the two ways differ.
- **Copies does not reference LibGit2Sharp.** What it may open is Hal's to judge.
- **The saves, the registration's checks and the merge rules stay in Copies.** They decide what a person may lose. A caller
  that reads repositories has no use for them.
