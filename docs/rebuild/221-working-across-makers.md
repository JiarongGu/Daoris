# 221. Work across makers and file systems

## One change through the window

On build `290d90a` the desktop staffed a task, ran the project's checks, sent the work to
a different maker for review and landed the reviewed change. A script operated the real
window on a separate Windows desktop. It loaded the shipped page over loopback in the
desktop's development mode so the script could operate the controls. The home was new.
The accounts were already signed in and the project and roles were registered in settings
before launch. This covers the work between sign-in and delivery in [S1](../../ROADMAP.md#s1-the-loop-passes-once-for-real).
It leaves the person's first sign-in, their run and the fresh install for that step.

The test project was a local Git repository with its own `main`. It held a function that
added up minutes, a failing test for grouping them by project and a declaration with a
command check, one wide reading and a manual land. The land command compared the checked
candidate, tree, original head and destination with Git before fast-forwarding a clean
checkout. This was a project choice. Work without a repository still needs none of it.

1. From the project's new conversation, the script chose the team and sent one request.
   It asked for totals per project in descending order with ties in first-seen order,
   keeping zeroes, leaving the input and the old function alone and testing a name
   that also names a property of JavaScript objects.
2. Task 279 ran the builder on `claude-opus-5-6` (requested effort `xhigh`). It implemented
   the function and added the case for `__proto__` on its own copy. The command passed.
   The reader on `gpt-6.3-astra` (requested effort `medium`) reviewed the implementation
   and tests and returned a pass. No one had to relay the change or repeat the request.
3. The script requested and confirmed landing in the window. Delivery reused both results.
   The second display of the passing checks involved no second reading. The window showed
   the work landed. Git on the project confirmed the move from `b810339` to `9e2b0b5`,
   the exact commit made on the copy. The tests passed on the destination, and only
   the main checkout and branch remained.
4. After a restart the window showed the same two sessions and their results. It also
   called the very same candidate obsolete. Confirming a manual land records a new
   sequence number with the hold lifted. Checks and history now compare the commit,
   tree and destination head to decide whether to show that warning. The two records
   and the checks each needs are unchanged.

The builder's earlier message said it had committed without merging. That message is a
record of the builder's turn. The later outcome of the task tells whether the change landed.

## What the trial exposed

We first registered the project by writing a Windows path to the settings file. Settings
published it with backslashes and the branch watch could not open the Git folder.
Choosing a folder in the window already converted its name. The run above used that
spelling. The same [platform conversion](39-configuration.md) now applies at both
settings entry points. The file keeps the person's text. A backslash is still a name
character on a system where it has that meaning.

A failure in the companion test came from the first eight characters of a randomly
generated identifier. A string of digits could be an array index, which JavaScript lists
before the rest of an object's keys. Both ways of adding a companion now use the
whole identifier. The test starts it with eight digits and checks the order after a lost
response and a retry.

When Work cannot complete a call, the [record of the retry](56-sustained-use.md)
now carries the time Work chose. The same time schedules the timer and accompanies
the reason on the board. Keeping the pending calls distinct means that a successful
reply from one helper cannot clear the retry for another. A card can still show the
scheduled time while the attempt is in progress. A lead whose parts cannot be staffed
receives the reason once, including across recovery.

## From Windows into WSL

The host opened an ACP session in a folder on a Windows drive and in one in the
distribution's own file system. A test program in WSL exercised a permitted command
and a refused command. The program needed to answer the request to set the current
model, even when it already matched. The real manufacturer accounts were used for the
window run above. The WSL boundary used that test program.

The real file, watch and copy cases ran with `DAORIS_WSL` set. We also ran a handover
against both names for the distribution. A Windows commit and a Linux commit reached
the original checkout, with its draft untouched. The executable bit and symbolic link
survived. [Note 154](154-wsl-files.md) records the warning that Git on Windows gives
for the link.

## Through a mapped drive

We ran the [share cases](160-repositories-on-a-share.md) against real storage.
Registering a folder by letter and by its network name found one project. Replacing
the Git folder left the new one watched. Windows moved a deep directory between
these names without copying it, and refused a move across volumes.

A junction kept on a server could send a checkout to a drive of the server's own.
Windows now checks where both ends resolve before making one. Without one, the
existing checkout path used by Windows Git still works. The holder of a closed
lock file also has to be judged by the right clock. The server's date cannot tell
us that a local process started too late to be the holder. On a local drive even
a coarse time is useful for recognizing a reused process id.

On both shares we also made an edit of the same length immediately after taking
a copy. Before the fix, Git missed 14 of 24 edits. The index on the server had
a later date and Git treated files written within the same second as unchanged.
A follow-up on one share saw all 12 edits. Copies now counts the time spent
verifying the checkout toward the delay on these devices. A fresh edit on one
share and the merge case on the other passed with that adjustment.
This covers the initial handover and the handover after a merge. It cannot change
how a third party uses Git later.

On return, an apparently clean copy on these devices could lose a last edit.
We committed a change, made another of the same length and put back its timestamp.
On both shares the old save contained only the committed text. Reusing the
private index to read the files directly preserved the last edit on both.
