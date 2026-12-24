# 154. Working files that stay whole between Windows and WSL

A project can live in the Linux beside Windows. An agent there runs its scripts, follows its links, hands the checkout back, and the next
agent starts from what was saved. This serves goals 1, 8 and 10 in [the purpose](../purpose.md). [Note 139](139-wsl.md) made the
checkout's own link readable from both systems. This one is about the files in it, and about taking the checkout away again.

**The system that keeps a folder's files is the one that works on them.** A folder among a distribution's own files is worked on there. A
folder on a Windows drive is worked on by Windows, also when the agent in it runs in WSL. No setting chooses, and no distribution is named.

## What went wrong

Measured with one repository made by Git in WSL, holding a script and four links.

| Through the share, by Windows | What an agent in WSL had |
| --- | --- |
| Git wrote the checkout | `./bin/run.sh`: `Permission denied`. Every link was a text file. Git there reported all five as changed, so an `add` would have saved the damage |
| Git told to make links | It stopped at the first, `Function not implemented`, and left no checkout |
| The repository's own `./bin/setup.sh` | `NotRunnable`: no checkout could be taken at all |
| A checkout was deleted | Links were not followed, but a link that leads nowhere and a folder closed to writing stayed, so its cleanup never ended |
| Git's first `status` of 2,000 files | 32.8 s, against 0.19 s in the distribution |

On a drive the scripts ran, but Git there reported each link as changed.

## Who does what now

| Part | Does |
| --- | --- |
| [`WslSites.DeleteAsync`](../../src/Packages/Daoris.Hal.Wsl/WslSites.Deleting.cs) | Deletes a folder there in one start. The folder is known by its inode, which the share tells Windows as the file index. No link is followed, and a mount below stays |
| [`SystemFiles.DeleteAsync`](../../src/Daoris.Hal.Windows/SystemFiles.cs) | Sends a tree delete there when a distribution serves the folder. Its callers and the bus message are unchanged |
| [`Checkout`](../../src/Packages/Daoris.Repositories/Checkout.cs) | Runs its Git where the files are: status, index, snapshot, diff, moving the files along |
| `GitPrograms.DeclaredAsync` | Runs the declared `copies.setup` there |
| [Delivery](../../src/Daoris.Delivery/Programs.cs) | Runs checks, the landing command and the local publication there |
| [`CopySettings`](../../src/Daoris.Copies/CopySettings.cs) | On a drive, tells both Gits the same about links |

References, history and the registration stay with this system's Git and library. Their answers are the same from either side. So a
checkout is added here with `--no-checkout`, gets its relative link, and Git there writes the files. That is one more start for each
checkout. For `copies.carry`, one `check-ignore` reads the whole list of candidate paths separated by NULs. After the share transfers
the contents, one managed shell in the distribution restores execute access to the owner's scripts before setup runs.

A program there gets what its owner's login shell names, by [the list a site is read with](102-execution.md#what-hal-does): the search path
without the folders of Windows, the home, and [where their tools are](211-programs-as-in-direct-use.md#where-the-persons-tools-are). It gets nothing of Windows' own environment. Git of Daoris's own still reads none of the person's global
settings, with one exception: the `filter.*` ones, read once. Git for Windows has LFS set up for the whole system, and in Linux a person sets
it up for themselves.

## Use it in another host

```csharp
var platform = new WindowsPlatform();
// Git for checked-out files goes where they are kept. Without the last argument all of it runs here.
var git = new GitPrograms(programs, nativeSite: platform.Paths.NativeSite);
var changed = await new Checkout(git, "//wsl.localhost/Garden/people/me/work").StatusAsync(Untracked.Files, ct);

// Through the platform or the bus, as for any folder. The identity is the one a stat gave before.
await platform.Files.DeleteAsync(folder, tree: true, ct, identity);
```

`CopiesService.OpenAsync` and `DeliveryService.OpenAsync` take the same `nativeSite`. `ProgramCalls.RunAsync` and
`ProgramRunner.EnvironmentAsync` take a `site`. A host with only the WSL package calls `WslSites.DeleteAsync(processes.Start, site, there, folder, number, ct)`.

## Evidence

[`SiteHandoverTests`](../../tests/Daoris.Copies.Windows.Tests/SiteHandoverTests.cs) runs the services against the default distribution, in one
folder of its own under `/var/tmp` that also stands for the owner's home. It checks that a carried script with a space and non-ASCII
characters in its name runs, that the ordinary file beside it stays non-executable, and that the declared setup runs. It runs the tracked script
directly and through links, and finds nothing changed. An agent there then leaves a new script, links inside and out, and a closed folder
that holds a second name for a file outside. The save has them as `100755` and `120000`. The checkout and its registration are gone, the file
outside and a program Daoris did not end are still there, and the save, published into the project's own checkout, runs. Before
the change it failed at the take. `A_link_on_a_drive_is_the_same_to_both_and_stays_a_link_in_what_either_saves` holds the drive.

```sh
DAORIS_WSL=site-handover dotnet test tests/Daoris.Copies.Windows.Tests --filter "FullyQualifiedName~SiteHandover|FullyQualifiedName~A_link_on_a_drive"
```

Seen on 2026-12-24 with WSL 2, Ubuntu and Git 2.43 there, and Git 2.53 for Windows. Delivery at a site is held with stand-ins, and the
publication's own command was run for real.

## What was not chosen

- **Mending bits and links after Windows wrote them.** Each later status, save and merge would lose them again, at the speed of the share.
- **All of Git there.** The registration would name paths this system cannot open, and reading a branch in process would become a start.
- **Windows' Git where the distribution has none.** Its checkouts look whole and do not run. The take is refused before anything is made
  and says to install Git there. The next take looks again.
- **A file server or a helper that stays in the distribution.** One start for each act was enough.

## Limits

- On a drive a link is a file with the target's name in it, for both systems, unless Git for Windows was set up to make links or the
  repository's own configuration says otherwise.
- A distribution whose owner mounts drives with `metadata` and a mask can show scripts Windows wrote as not executable. This was not tried.
- A program of Windows cannot open a link in a distribution's own folder. Git of Windows sees untouched links as unchanged in `status` and
  keeps them in a commit, and says `Function not implemented` for each beside its answer. `diff-files` reports an error for each. An account
  that runs in WSL suits such a project better.
- A project kept in a distribution now has its checks and landing command run there. A program of Windows has to be named by its whole path.
- Files from `copies.carry` keep the owner's ability to run them. Other mode bits still follow the new copy's defaults.
- The repository's `post-checkout` hook is told the same commit twice, where `git worktree add` gives zeros for the first.
- What another user owns there, as after `sudo` or from a container, stays. The return says which file, and is tried again at the next start.
- LFS there was held with stand-ins only. After `git lfs install`, restart Daoris.
