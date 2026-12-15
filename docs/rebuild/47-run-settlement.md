# 47: run settlement (D33)

Design 68 comes after window slice 1 and before slices 2–7. The window's fold, offered
verbs and host shutdown will depend on these rules. [Note 37](37-platform.md#the-parts)
owns trees and groups, [note 38](38-hal-service.md#6-groups-and-programs) their names,
ordering and drain, and [note 41](41-runtime.md#following-one-session) sessions, attempts,
runs and turns. These changes take effect in the slices below.

## 0–1. What Hal proves

A launch is over when `group.end@1` answers done for its group. This also covers a
withdrawn start with no `proc.ended@1`. See [note 37](37-platform.md#the-parts) for
verification, retry and start refusal, and [note 38](38-hal-service.md#6-groups-and-programs)
for ordering and ownership of the name.

The caller uses the launch's name for `group.open@1`. An end on an unknown name
answers done and bars the name for Hal's lifetime. Each Hal keeps one bar entry per
distinct ended name, including names it never opened. Repeated ends share the entry.
Recovery can settle a launch even if its open never reached Hal. Starting with an empty
table after Hal dies relies on its death killing everything it started.

On Windows the [grandchild check](../../tests/Daoris.Hal.Windows.Tests/SystemProcessesTests.cs)
caught two early answers in seven runs. The grandchild's handle was still unsignalled
even with zero active processes in the group's last reading. In seven runs after
the fix the handle had signalled and the count was zero at every answer.
If Windows drops a grandchild's join notice entirely, the job count alone covers it.
Zero requires its last thread to have exited. Handle rundown may lag, but none of
the grandchild's code can still be running.
One second covers the whole end across all nesting and rejected starts.
At the bound Hal answers failed, never done. This keeps the bounded
verification in [Orca's teardown](../entries/orca-index.md#processes-supervision-and-shutdown)
and uses the job Hal already holds in place of a process snapshot or a second kill path.

## 2. One owner and one way to start

The session's [life](../../src/Daoris.Runtime/Life.cs) owns a logical run from before
the driver opens through settlement. Even an early `Do.Open` waits for the previous
run to settle. Claude and Codex both start through `StreamRun` and the run's
[`IMachine`](../../src/Daoris.Runtime/RunMachine.cs). This follows Orca's
[single spawn path](../entries/orca-index.md#processes-supervision-and-shutdown).
The life orders registration with close in its inbox. Closing bars further starts,
including from a retained machine or after an end reported inside the driver's open.

Before asking Hal to open a fresh group the life commits `run.opening@1` with the
session, run, attempt and exact launch name. Only then may the driver machine open
the group and start in it. Withdrawing either call leaves the name with the life.
A refused warm opening settles its launches before the life gives a cold opening
a fresh machine under the same run number. A move or park already records its
destination, so closing needs no `run.closing` fact.

`run.closed` matches all openings of that run. [Replay](../../src/Daoris.Runtime/Replay.cs)
asks Hal to end each unmatched launch since the kernel's last `kernel.opened`,
including a refused warm launch whose end may already have succeeded. Earlier launches
are covered by the previous Hal's successful drain or death on application restart.
Recovery then closes the run once as `lost`, even if it never became resident.
A lost run costs no retry. A failed end keeps the name pending. The runtime retries
at `Policy.Backoff`. If replay runs out of its service lease it leaves the opening
for another restart. Older builds over a purged store are unsupported (D2).

Until slice 3 the life waits for group proof alongside the existing exit checks.
An opening cancelled before residency can leave no driver report. The life closes
that recorded opening after proof and before letting another run take its place.

## 3. One settlement input

When all launches are settled, the owner sends the machine one settlement input.
Only that input writes `run.closed`, exactly once. While closing, queue admission,
moves, retries, compaction and resume. On settlement decide what comes next from
the current fold, including anything that arrived during the wait.

At `Policy.Ending` force cleanup, seal the report sink and show “Waiting for program
exit” in the window (English and Chinese catalogues before window slice 2). Re-ask
the group end at `Policy.Backoff`. A late answer wakes the life. Elapsed time neither
opens the start path nor fails the session.

Charge retries by who asked for the end. Stop, shutdown, planned replacement and
summary closure spend none. Neither does `lost`. An unexpected end is a death under
[note 41's retry policy](41-runtime.md#failures), including a continuation that
started late and had to be killed with a confirmed exit.

Remove `Machine.Reopenable`, `Step.CheckExit`, `PendingClose`, `Input.CloseFailed`,
the unconfirmed-opening paths in `StreamRun` and `Streams`, and the fold's inference
of a retry from run numbers.

## 4. Answer the stop

Commit the stop with its verb and store the stable request key in the stop fact.
Answer `CarriedOut` after settlement. A replay matches the original request sequence
even if a later fact changed the session state. During closing it waits for the same
settlement.

## 5. Shutdown and restart checks

Remove the synthetic shutdown close. Shutdown writes no session fact and leaves all
trees to Hal's drain. A clean application stop and a crash leave the same record.
Crash at every opening and closing boundary and restart twice. Check for one close,
one continuation when eligible and no failure attributed to shutdown.
