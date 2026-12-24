# 81. What the checks need not repeat

[The purpose](../purpose.md) has agents assure the quality of a change (goal 3) while many pieces of work share one
machine (goal 8). In this repository a change meets the checks at least three times: its builder runs them, Delivery
proves the commit in a copy of its own and the land judges it once more. One receipt for the whole run covered this
only while nothing moved. A corrected comment, a new commit on `main` or an edited tool threw away every result, and a
red step hid whatever stood behind it. How the tools are used is in [the loop kit](00-loop-kit.md#toolsrebuild-checksts).

## A verdict belongs to what it read

[The runner](../../tools/rebuild-checks.ts) splits its work into suites: one project's build, one project's tests, the
page's tests, one tool's test file or one check of the whole tree. It already knew what each project is made from,
because that is how it chose what to run. The same list now makes the key of the suite's receipt, so reuse rests on
everything the selection looks at. The four suites that start real programs are chosen by less than they read. Their
receipts still cover all of it.

[The receipt](../../tools/receipt.ts) keeps what the one receipt a tree guaranteed. The same tree under the same tools
has nothing left to run. A changed runner, Node, tool or private name still forces the runs it could affect. A land still
reuses the run of the builder or the proof. Three things follow from keeping it by content:

- A commit, a rebase or another branch with the same files is no change. When `main` moves, the branch repeats the
  suites that read both changes, and the checks of the whole tree.
- A worktree with uncommitted files can keep its results, since their content is in the key.
- One red suite costs its neighbours nothing. The run goes on past it, names every failure and leaves the next run only
  those. A red build stops just the test hosts and the doctrine check that would start from it.

Runs still take turns on one lock. A run that waited plans again once it has the lock, so two runs of one tree do the
work once. A run with nothing to do waits for no one.

A proof stands apart. A builder's checkout can hold ignored files that no commit carries, so a detached copy accepts only
what another detached copy proved. The land accepts either's.

## What was done twice

- **The page's type check** ran in the desktop's build and again as a step. The build keeps it. Its inputs were compared
  by time alone, so removing a page file left the old page standing and the check unasked. The
  [desktop project](../../src/Daoris.Desktop/Daoris.Desktop.csproj) now also writes down the names of its inputs, as the
  SDK does for C# sources.
- **The page's layers** were read by a step and by the last case of
  [their own test](../../src/Daoris.Page/check-layers.test.ts). The test keeps them.
- **Every command** started a second Node process to hold its deadline. [The timer](../../tools/timed.mjs) now runs in the
  caller, still ends the whole process tree and still answers when a server left behind holds the output open.
- **The land** asked Git for the same facts before and after the checks. Commits do not change, so
  [it](../../tools/land.ts) reads them once and afterwards asks only where both branches stand.

## Where the tests meet real programs

Git, the SDK and process trees are what these tools touch, and a test uses the real one only where its behaviour is the
question. The [runner's tests](../../tools/rebuild/checks.test.ts) and the [land's](../../tools/rebuild/land.test.ts) use
real repositories, copied from one that Git made, and answer for the builds and suites. One case asks the SDK to read a
solution filter. One runs both tools as programs and counts the work. The
[lean output's tests](../../tools/rebuild/lean-bin.test.mjs) ask all their questions of one MSBuild process instead of
starting the SDK for each.

## A worktree in use again

Delivery and Work set up a copy each time they make one, and a builder's slot is set up again for each slice.
[The setup](../../tools/worktree-setup.mjs) used to restore the whole solution every time and never looked at packages
already there. It now compares npm's own record of what is installed with the page's lock. Packages that match stay as
they are. Packages that do not are brought to the lock in place, so what still fits is kept. A linked folder is never
installed into. The restore is skipped while the solution, its projects and their shared files hold what they held at
the setup's last restore here and every project still has its assets file. The hash stands in the tree's ignored
`obj/restored`. A build restores for itself, so a package cleared from the machine's cache comes back there.

## After a correction

The declared proof now runs `node tools/rebuild-checks.ts`. A correction reruns the suites it reaches and any
suite still missing a green result from a detached proof. The first proof remains independent of the builder.
An explicit `--recheck` asks for a fresh run of everything selected.

The `tools` unit grew with the suites' keys and the setup's comparison. Both extend the file that already did the job.
Its numbers in [units.json](../../tools/units.json) are the measured ones.

No build or test had run on the merged tree when this was written (2026-12-22), only the two tools' `--plan`.
