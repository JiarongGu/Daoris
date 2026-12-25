# 227. An earlier home goes on in a new build

A build that keeps something new refuses the home of the one before. So far that meant beginning empty: the conversations, the work half done, the files and
all that was learned stayed with the old build. Now the person can bring them along once, into a new folder, and keep the old one as it is. In their words:
"道衍的旧数据也可以……新建库再导入吧" (Daoris's old data could be brought into a new store as well). This serves goals 5, 6, 8 and 11 in
[the purpose](../purpose.md). It is [D61](../decisions/D61.md): a start still opens the one current shape and nothing else.

## How to do it

Close Daoris. Open the [new desktop](232-desktop-distribution.md) and choose **Import** to bring the work into a
folder beside the earlier one. To choose the destination yourself, use a terminal in the new build's folder.

```powershell
.\daoris-host.exe import "<earlier folder>" "<new folder>"
$env:DAORIS_HOME = "<new folder>"
```

- The new folder must not exist, or be empty, and neither folder may lie in the other.
- The earlier folder is only read. Its `host.lock` stands in it while this runs, so neither Daoris opens it meanwhile, and goes when it ends.
- It ends with what came along, each branch and checkout it made, and by name whatever did not come along whole. The same lines stay in the new folder as `imported.txt`.
- It exits 1 where nothing was imported. What it had made by then is taken back, in the person's repositories too. If the machine stops in the middle, `import.unfinished`
  stays in the new folder, lists what was made outside it and keeps the folder from opening.
- The new folder holds the separate sign-ins of the earlier one. Choose a place that is as private.

It can be tried on a copy of the earlier folder. The record still names the folder the copy was made of, and that is taken for the same home. Checkouts are
registered in the person's real repositories even so, and a trial's are theirs to remove: `git worktree unlock` and `git worktree remove --force` for the path, then
`git branch -D` for the branch, as the last lines name them.

## What becomes of each thing

| In the earlier home | In the new one |
|---|---|
| The record | Written anew in this build's shape, every message under its number |
| Settings, separate sign-ins, plugin data | Copied, and a path into the earlier home now leads to the new one |
| Files given and handed back, conversation folders, installed extensions, the costs of programs | Copied byte for byte |
| A repository Daoris made in the home | Copied whole, without the earlier home's checkouts in its list |
| The checkout of unfinished work | A second checkout, below |
| The room of unfinished work without a repository | Copied, under an id of its own |
| What a reader or a check was given | Left. The next one is given its own |
| Words not sent yet, how the window looks | Copied. The rest of the page's folder is made anew |
| A repository of the person's | Stays where it is |

**Paths.** [Relocation](../../src/Daoris.Host/Relocation.cs) changes the home's path in every spelling a program may have used (either separator, `/d/…`, `/mnt/d/…`, a file
address, escaped in JSON within JSON) and the ids and branches that are new. What stands beside a place, read as its writer meant it, says whose it is. Chinese runs on into a path
without a space (`在D:/…`), and that is still the path. A longer name, the same words inside another path and an id in a copy somebody keeps elsewhere are left alone.
Words given as a file are never rewritten, so such a file can still say the earlier path.

**What the person said.** Whoever was told to clear the old folder was not told to clear the new one. So a line of the person's own words that says something of the earlier
home, or of a branch or checkout there, stays as it was said, also where Work or an agent quotes it whole. A line that is only a path means the thing itself and follows it. In
Settings a path is a setting and follows too, within instructions as well.

**Checkouts.** Two folders cannot share one registration, and two checkouts cannot stand on one branch. So [CheckoutCarrier](../../src/Daoris.Copies/Carrying.cs) has Git add
another, on `<branch>.2` from the same commit, and brings the index, a merge or rebase under way and every file, ignored ones too. The first keeps its branch and its
files. Neither home can move the other's work. A checkout with a repository of WSL lies there, in a folder every home on the machine shares. Its second is made beside
it and that system copies the files, since a share shows neither a link nor who may run a script. The new home clears only the second.

A task cannot go on in files Git does not know. Where the second checkout of a task that still works in it cannot be made, or its files are gone, nothing is imported: the message names
the task, the place and the reason, and all that was made is taken back. What a task has given back already, and only its clearing was owed, stops nothing. It stays where it is and is
named.

**The maker's own conversation.** A provider's program resumes by a mark of its own, and what it kept there knows the earlier folder. A session whose folder is another one
now begins its next run from the record, as after a change of maker. One that works in a folder of the person's resumes as before.

## Nothing is done twice

To the services this is one more restart. A request that was answered keeps its answer under its key, one that was begun is there to resume, and one that nobody had read is
read. Only the groups change. Which kinds a group reads is fixed for the life of a record, and the build of note 226 reads `act.reassign@1` in Work's group, which is what
refused the earlier record. An imported group is written as having read to the end, with what it had not read given back to it, and with no kinds. Its service says at the
first start what it reads, once. A kind that is new to it begins with what is sent from then on.

The import opens no run on the new record. One that ended before the services were back would let go of all they had begun, so the last word on the copies that were left is
written into the record as that home's own. It says that each is gone and its return over, with what the return had saved. Delivery asks again for a return it had not heard of, and
that would otherwise begin a clearing in the new home.

## What does not come along whole

Each is named with its path:

- a checkout somebody made in a conversation folder of a repository elsewhere, which still lists only the first;
- a link that cannot be made here, and a file of the sign-ins or plugins that names the earlier folder and is no text, or is larger than 64 MB;
- a folder among the copies that no unfinished task works in.

What Daoris knew of the limits of a separate sign-in is learned anew: an account is known by its folder.

## Which homes

[Import.cs](../../src/Core/Daoris.Kernel/Import.cs) says the earliest version it takes, 42, which has the columns of today. The versions differ in what a fact says too, so all
of the record is read as the window reads it before anything is made, and a fact this build cannot read is named. One kind is known: before version 44 a
[direction out of a conversation](179-told-once.md) held whole lines, and a home with one is refused.

So it takes 42 to 47. The person's own homes of version 42, 43 and 44 have the same tables and were imported, and the real build of `0288db8` (version 46) made the home the tests
import.

The next version that changes a column or a fact decides again what it takes. It may take nothing, and then this command says so.

## Not chosen

- **Changing the home in place.** The earlier build could not open it again, and a failure in the middle would cost the only copy.
- **Moving the checkouts.** Git allows it, but then the earlier home has lost them.
- **Reading earlier groups at every start.** Each build would carry the rule for good, for something done once.
- **Sharing a checkout of WSL between the homes.** The new one would clear it when its task ends, and the earlier one still counts on it.
- **Importing the rest when one task's checkout fails.** The home would open with a task that breaks each time it starts.
- **Leaving the paths and telling agents of the new folder.** They would go on in the earlier one as soon as a path they had said before came up.

## Guarded by

[ImportTests](../../tests/Daoris.Extension.Tests/ImportTests.cs) runs the built host over real files and Git: a day left in the middle, its import from the home and from a copy, the
first start, work and conversation to their end in the new home with every file of the earlier one unchanged, and what fails, is refused or is named. Set `DAORIS_EARLIER_HOST`
to the `daoris-host.dll` of an earlier build and that build makes the home. [The kernel's](../../tests/Core/Daoris.Kernel.Tests/ImportTests.cs) hold the groups, the resumed
request and the versions, [RelocationTests](../../tests/Daoris.Host.Tests/RelocationTests.cs) the spellings and
[CarryingTests](../../tests/Daoris.Copies.Windows.Tests/CarryingTests.cs) two checkouts of one task and the return asked again.

[SiteHandoverTests](../../tests/Daoris.Copies.Windows.Tests/SiteHandoverTests.cs) ran the second checkout on WSL. It ran a new script through a link,
kept a dangling link and opened Git there. Editing and withdrawing the second checkout left the first able to run its unchanged script.
The whole host import ran on Windows.
