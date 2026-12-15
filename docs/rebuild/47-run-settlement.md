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
One second on Hal's supplied clock covers the whole end across all nesting and rejected starts.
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
Sealing a machine cancels an in-flight start even before the driver's token fires.
Before sending the start, the runtime reserves its exit by consumer and launch name.
The starter alone receives that tree's exit, even after a detach or a cold reseed.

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
Live settlement dispatches all outstanding ends for the run together. Replay does
the same across sessions before recovering facts in parent order. Each name stays
pending until its own successful answer. A transient write failure, recoverable reply
or call timeout retries that name after `Policy.Backoff` within the original lease.
Each call has a `Policy.Ending` bound. A cancellation counts as timeout only when
that bound fires.
One runtime service lease (`TakeLeases.Runtime`) covers the entire replay settlement,
starting before the first end. Its expiry cancels calls in flight and backoff waits,
including waits to commit recovered closes, child returns and verb answers.
Replay then leaves the unmatched openings for another restart. After success, recovery
closes each lost run once, even one that never became resident. Before the first
launch registration, `Stopping` alone establishes that the next run number belongs
to an opening. Recovery settles that number before recording `Stopped`.
Older builds over a purged store are unsupported (D2).

An opening cancelled before residency can leave no driver report. The life keeps
the opening until settlement even in that case. A lost runtime returns unstarted role work through reader detach,
including when the consumer stays for recovery. Only started work retains its renewal.

The required `cause` on `run.closed` records who initiated the end. Only `death`
charges one retry. The `runtime` cause covers stop, shutdown, planned replacement,
cancelled opening, summary closure and other runtime requests. Only the typed `lost`
cause resets the count on recovery. Reason text and exit code remain evidence.
A cut work turn can need a continuation independently of that count.

Until slice 5, shutdown still records a synthetic close after proof. The driver
gets `Policy.Ending` to close gracefully before the runtime asks Hal to end the
groups, including when the driver throws or times out. This follows the order in
[Orca's process teardown](../entries/orca-index.md#processes-supervision-and-shutdown)
using Hal's existing groups. An unproved opening remains available to replay.

## 3. One settlement input

The [owner](../../src/Daoris.Runtime/Life.cs) seals starts and gives disposal
`Policy.Ending` before forcing group cleanup. The bound is armed before disposal
can block. At expiry the sink seals and `run.waiting@1` gives the window “Waiting for
program exit” through the two catalogues. A late successful answer wakes the life.
Elapsed time neither permits replacement nor fails a session.

After every launch has proof, [`Input.Settled`](../../src/Daoris.Runtime/Settlement.cs)
alone writes `run.closed`. It keeps the cause set when cleanup began and any driver
evidence. A later stop cannot change a death. An account move closes the departing
run by request. Its destination can die even before reporting `Ready`.
The close covers every launch of that run and precedes `session.closed` even for a
resident hand-back. A stop with a run records `Stopping` until settlement can write
`run.closed` before `Stopped`. The opening already says whether the run was a summary.

The inbox stays open during cleanup. Messages and outcomes join the fold while
admission, moves, retries, compaction and resume wait. Settlement chooses the next
step from that fold. The [store](../../src/Daoris.Kernel/Store.cs) classifies
only exceptions from its own commit through the kernel handle. SQLite includes busy and locked.
[RecordWrites](../../src/Daoris.Runtime/RecordWrites.cs) retries a rolled-back
write after `Policy.Backoff` within the service lease. The life schedules live
settlement retries in its inbox with the same deadline so it can still fold incoming facts.

The [life](../../src/Daoris.Runtime/Life.cs) keeps blocked verbs, admissions,
retries and proof in one list. A notice keeps its place ahead of proof during
backoff, even on a repeated failure. A permanent refusal of the notice lets
settlement proceed. Retrying a close reuses the proof, including during replay.
A permanent refusal of an end or close leaves any unmatched opening for recovery.
Once the close commits, a failure in the next action reaches the session as
`Input.Failed`.

An unexpected end is a death under [note 41's retry policy](41-runtime.md#failures),
including a continuation that started late and had to be killed. A death in a question
turn spends one retry. An exit caused by withdrawal spends none.

## 4. Answer the stop

The [commit](../../src/Daoris.Runtime/Commit.cs) that starts the verb records
`Stopping` with the original request sequence in `re` and its stable key in
`stopKey`. With no run, `Stopped` carries the link directly. A person's change
of limit policy that stops the session uses the same rule. A stop initiated by
the runtime carries neither field.

Settlement puts `run.closed` before `Stopped`. A helper whose parent ended during
disposal also records its failure and returns its close to the parent. A helper
stopping at a limit carries the failure reason through settlement. Each stop
answers `CarriedOut` once its run and any started children's outcomes are settled.
Only a committed child close supplies a return. A parked helper records a limit
stop directly on `Stopped` and waits for its children just like a resident helper.
Shutdown leaves an accepted stop unanswered for replay, including one still waiting
for a child. A failed refusal cannot give a later verb credit for that stop.

Resending a key during close joins the kernel's original wait. [Replay](../../src/Daoris.Runtime/Replay.cs)
matches the sequence and key while folding the stop, before a later fact can
change the state or policy. It answers the resumed receipt after recovering runs
and returning child outcomes. The kernel keeps the one answer for later resends.

## 5. Shutdown and restart checks

Remove the synthetic shutdown close. Shutdown writes no session fact and leaves all
trees to Hal's drain. A clean application stop and a crash leave the same record.
Crash at every opening and closing boundary and restart twice. Check for one close,
one continuation when eligible and no failure attributed to shutdown.
