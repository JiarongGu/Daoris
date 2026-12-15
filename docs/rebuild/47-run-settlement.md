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
answers done and bars the name for Hal's lifetime, one entry per launch. This lets
recovery settle a launch even if its open never reached Hal. Starting with an empty
table after Hal dies relies on its death killing everything it started.

On Windows the [grandchild check](../../tests/Daoris.Hal.Windows.Tests/SystemProcessesTests.cs)
caught two early answers in seven runs. The grandchild's handle was still unsignalled
even with zero active processes in the group's last reading. In seven runs after
the fix the handle had signalled and the count was zero at every answer.
One second covers the whole end across all nesting and rejected starts.
At the bound Hal answers failed, never done. This keeps the bounded
verification in [Orca's teardown](../entries/orca-index.md#processes-supervision-and-shutdown)
and uses the job Hal already holds in place of a process snapshot or a second kill path.

## 2. One owner and one way to start

The session's life owns a logical run from before the driver opens through settlement.
It gives the driver a run-scoped `IMachine`. Its sole start path waits for the previous
run to settle even if the machine requests an early start. It registers each launch
before dispatch and refuses further launches as soon as closing begins.

Before asking Hal to open a fresh group, commit `run.opening` with the run, attempt
and the exact launch name the caller will give Hal.
A refused warm opening settles that launch before reseeding cold in a new group under
the same run number. A move or park already records its destination, so closing needs
no `run.closing` fact.

Ship recovery with this fact. For each unmatched opening, a runtime restarting under
the same Hal asks to end its group first. After an application restart the previous
Hal's successful drain or death covers those launches. Recovery then settles the
lost run once as `lost`, even if it never became resident. A failed drain alone
cannot release a session.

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
