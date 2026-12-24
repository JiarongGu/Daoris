# 210. A moment of trouble

A person has a long conversation open. The disk is busy for a second, a shared folder is asleep, or the
site an agent works in has not come up. None of that says anything about the conversation. It should wait,
try again, or stop where it is with the reason, and go on from there. What the person has said or allowed
should count once. This serves goals 6, 7 and 8 of [the purpose](../purpose.md).

Five places treated such a moment as the end, or let it hold up everybody else.

## A conversation that has worked is never ended by a fault

A failed call, a failed write or a run that could not open used to end the session for good. The same
reason found while preparing it only stopped it. Now one rule covers both, in
[the machine](../../src/Daoris.Runtime/Machine.cs) (`Broken`, `Kept`) and
[settlement](../../src/Daoris.Runtime/Settlement.cs) (`Lost`). A conversation in which an agent has worked
stops with the reason and can be resumed.

- A turn cut by the fault is owed. The resume continues it, with the notes on what was cut off.
- An act that may have run is reported as unknown and not repeated. Words that may have been heard stay
  unconfirmed and are not said again.
- A run that keeps dying past its retries, with no other cast to take the work, stops the same way.
- The verb in hand is answered. A stop counts as carried out. Anything else is refused with the reason.

These still fail: a session in which no agent ever worked, a helper, a session that holds a folder lease, and
an agent that acted beyond its permission. The first has nothing to go on from. Whoever asked for the helper
or holds the lease hears of the failure and gives the work out again.

A session waiting for its place no longer fails when nobody could look at the machine in time. After one
[beat](../../src/Packages/Daoris.Admission.Scheduling/Scheduler.cs) it is queued and hears its verbs. The
same ticket wakes it.

## Unread costs keep nothing from starting

The scheduler withdrew every ticket that came while its costs file could not be opened. Costs only
improve an estimate. Work now starts from the estimates there are, and each later arrival tries the file
again. What is learned meanwhile is kept in memory. Once the file opens, it joins what was there before
and is saved with it. Nothing is written over a file that has not been read.

## A person answers a permission card once

A first attempt to post the card can roll back before the window sees it. Configuration now retries that
write while the ask is live. If it cannot hand the answer to the editor, it stops renewing the take.
A withdrawn message waiting behind a slow start also leaves the start in place for later messages.

A renewal writes nothing itself, but it fails with the batch it shares. One such failure ended the wait
behind a card. The card stayed on the screen, and the answer to it did nothing.
[Configuration](../../src/Daoris.Configuration/ConfigurationService.cs) and
[the window](../../src/Daoris.Configuration/WindowAsks.cs) now use the kernel's shared renewal, which tries
again while the lease lasts. Configuration holds its take until the answer is committed, also while the
answer waits behind another edit. If the take is lost all the same, the card is withdrawn. The answer and
its grant are one commit, tried again together.

A press that meets a busy record still tells the person so and leaves the card open. That was right before.

## A slow start holds up nobody else

A start waits for its folder, and the request loop waited with it. Stop, Interrupt and Say for every
session stood behind it. A start now runs [beside the loop](../../src/Daoris.Runtime/RuntimeService.cs)
(`InOrderAsync`), through the same helper that already kept copies out of it.

Some requests still follow a start, in the order they were sent: whatever is asked of the session it
opens, another start naming the same folder, and words in a chat somebody is joining. At most two starts
read a folder somebody named at a time, because Hal serves four acts on folders at once and the sessions at
work need the others. When the runtime closes, a start that is still waiting goes back and the next process opens it.

A conversation without a project waits for none of this. Two sleeping shares used to hold up the third
start, whichever it was. The folder of its own lies in Daoris's home, so the runtime makes it and looks at it
through [a lease it holds](../../src/Daoris.Runtime/RuntimeService.cs) (`conversations`), as it does with
results. That takes none of Hal's places. Its agent then needs programs, and those waited in the same four
places as folders. [Hal](../../src/Daoris.Hal.Service/HalService.cs) also handles the leases used to read costs at the first start. Each has a group of its own
(`hal.folders`, `hal.leases`, `hal.programs`), each with the limit its opener gives. The groups have new names, because
the kernel keeps what a group reads for as long as its name.

## No time limit in the terminal

A command typed in the terminal ended after ten minutes, or an hour with its permission. A server or a
watcher is as good a command as a build. The [terminal](../../src/Daoris.Runtime/TerminalCommand.cs) now
asks for a place without a run budget. The command ends by itself, with the person's Stop, with its
session, or with the host. Checks, plugins and account programs keep their budgets.

Such a program may never make room. Where only programs of this kind are held, another one waits 30 seconds,
the patience a session has, and not its whole span.

## Evidence

Every row was seen to fail on the tree as it was, with the same test.

| Behaviour | Tests |
|---|---|
| A fault stops a conversation and a resume goes on | [`RecoveryTests`](../../tests/Daoris.Runtime.Tests/RecoveryTests.cs): `A_fault_under_a_conversation_with_history…`, `Repeated_deaths_stop…`, `A_stalled_first_look_queues…` |
| Work starts without its costs, and they join later | [`SchedulerTests`](../../tests/Packages/Daoris.Admission.Scheduling.Tests/SchedulerTests.cs): `Work_starts_while_the_costs_cannot_be_read…`. [`AdmissionTests`](../../tests/Daoris.Admission.Tests/AdmissionTests.cs): `A_costs_file_that_cannot_be_opened…` |
| One failed write costs neither card nor answer | [`AskTests`](../../tests/Daoris.Configuration.Tests/AskTests.cs): `One_write_that_fails…`, `A_failed_grant_commit…` |
| A late folder holds up nobody, and no process | `RecoveryTests`: `A_start_whose_folder_answers_late…`, `A_start_still_waiting_for_its_folder…` |
| Folders that never answer hold up no conversation without a project | `RecoveryTests`: `Folders_that_never_answer…`. [`HalServiceTests`](../../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs): `Folders_that_never_answer…` |
| A server in the terminal outlives three hours | [`SiteTests`](../../tests/Daoris.Runtime.Tests/SiteTests.cs): `A_server_started_in_the_terminal…`. `SchedulerTests`: `Work_waits_its_own_span_only…` |

All of this ran on the stand-ins, with a clock the tests set. No real share, site or provider was used.

## What is left

- A stopped session with a door still open is prepared at a restart to settle that door. If that
  preparation fails, the session cannot be resumed until the next restart.
- A brand-new session still fails when its first opening meets a fault. The person has to send it again.
- Hal's four places for folders are shared by everything on the machine. Two folders that never answer take two
  of them, and a third start that names a folder waits for one of the two, even where its own would answer.
- A program that is started in such a folder, or at a site that has to come up, holds one of the four places for
  programs. Four of them at once still hold up everybody's.
- Admission reads its costs file with the first arrival, through a lease. File operations cannot hold up that lease. When all lease and watch places are held,
  each arrival waits for that read up to its bound, and then starts from the estimates.
- A role that is not set up yet gets its starter through the settings editor. Where that waits for the folder of
  a registered project, the first conversation of all waits with it.
