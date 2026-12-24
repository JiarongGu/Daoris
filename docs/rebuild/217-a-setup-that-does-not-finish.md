# 217. A set-up that does not finish

A project can declare what a new checkout needs before anyone works in it, `npm ci` say. When that failed, the person read why. When it hung, or named a
program this computer does not have, they did not. This serves goals 6, 8 and 9 in [the purpose](../purpose.md).

## What happened

| The set-up | Before | Now |
|---|---|---|
| exits with a failure | its command and the last 40 lines, at the second refusal | the same, with both pipes always among the lines |
| runs past the time of its request | *The operation was canceled*, at the sixth refusal, close to an hour later | its command, how long it ran and the last it said, at the second |
| cannot start as it is declared | the fault without the command, at the sixth | its command and the fault, at the second |
| cannot start for a reason that may pass | the fault without the command, at the sixth | its command and the fault, still at the sixth |
| says a very great deal | all of it held in memory | 16 KiB of each pipe held |

A set-up has what is left of nine minutes, nine tenths of the lease of its request, once Git has made the checkout.

[GitPrograms.DeclaredAsync](../../src/Packages/Daoris.Repositories/GitPrograms.cs) gives the first three as a `DeclaredFailure`, and Copies refuses with the code `setup`.
The [rule of refusals](49-layer-5.md#copies) is unchanged. A set-up that fails on a proof goes back to the writer, and now so does one that hangs there.

## The end of the output

`ProgramPipes` takes the bytes of either pipe as they come. A caller that keeps some of them has them also when the program is stopped, so no second way to
run a program was needed. [OutputEnd](../../src/Packages/Daoris.Repositories/OutputEnd.cs) keeps the end of one pipe.

The last 40 lines used to come from the output followed by the errors. Forty warnings hid the output, where `dotnet` says what went wrong. Each pipe now has
half of the lines, and what the other leaves. A line that a program wrote over, as a progress bar does, is told as a terminal leaves it.

## The answer comes before the clearing

A checkout that failed was cleared before its caller was answered. After a time-out one minute of the request's lease is left. Clearing a half-filled
`node_modules` can take longer, and then the lease lapsed and the reason was lost. Copies now answers first, as it already did for a return. A crash in
between loses nothing: the reservation is on record, and the next opening clears it.

A request that arrives during a clearing waits in the [Inbox](../../src/Daoris.Copies/Inbox.cs), and its lease ran meanwhile. It is renewed when its turn
comes. Without that, the second attempt could lose its reason the way the first did.

## Withdrawn is not failed

A task that is stopped during the set-up withdraws its request. The program and its children end, the checkout, its branch and its registration are
cleared, and nothing is held against the command. Only the limit of time counts as a failure, so it comes to `DeclaredAsync` beside the token that has both.

A stop can also come while a program is still starting. Its pipes were then let go before anyone had read them, and the caller heard of a disposed object or
a closed reader where it should have heard of the stop. [ProgramCalls](../../src/Daoris.Hal.Protocol/ProgramCalls.cs) now reports a stopped call as stopped,
for every Git as well. A Git that outlasts its request is told of as out of time. It is still tried six times, as other faults of Git are.

## Not chosen

- **A limit on the output** (`Most`). A set-up that says a lot and succeeds would fail.
- **A longer time, or one the project sets.** Nobody has asked for it. The message says how long it ran, which is what a person needs to decide.
- **Giving up at the first time-out.** The second attempt often finds the downloads of the first.

## Guarded by

In [CopiesTests](../../tests/Daoris.Copies.Tests/CopiesTests.cs), beginning at `A_setup_past_its_time_names_its_command`: the time-out, the missing program, the
withdrawal, the answer before the clearing and the request that waited. [SetupTests](../../tests/Daoris.Copies.Windows.Tests/SetupTests.cs) ends a real batch
file whose child holds a file of the checkout open, by the limit and by a withdrawal. [RepositoryTests](../../tests/Packages/Daoris.Repositories.Tests/RepositoryTests.cs)
has the end of the output and the stop during a start.

A distribution of WSL uses the same path. It was not run for this note.
