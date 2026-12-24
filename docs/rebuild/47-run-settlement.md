# 47: run settlement (D33)

The window's fold, offered verbs and host shutdown depend on these rules (design 68). [Note 37](37-platform.md#the-parts)
owns trees and groups, [note 38](38-hal-service.md#6-groups-and-programs) their names,
ordering and drain, and [note 41](41-runtime.md#following-one-session) sessions, attempts,
runs and turns.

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

On Windows the [grandchild check](../../tests/Packages/Daoris.Hal.Windows.Processes.Tests/SystemProcessesTests.cs)
caught two early answers in seven runs. The grandchild's handle was still unsignalled
even with zero active processes in the group's last reading. In seven runs after
the fix the handle had signalled and the count was zero at every answer.
If Windows drops a grandchild's join notice entirely, the job count alone covers it.
Zero requires its last thread to have exited. Handle rundown may lag, but none of
the grandchild's code can still be running.
Ten seconds on Hal's supplied clock cover the whole end, including [cleanup of rejected starts](148-ending-programs.md).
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
asks Hal to end each unmatched launch since the kernel opened,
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
launch registration, either `Stopping` or `run.waiting` establishes that the next run number belongs
to an opening. Recovery closes that number and clears the exit notice, including after withdrawal.
See the [store policy](36-microkernel.md#store-compatibility).

An opening cancelled before residency can leave no driver report. The life keeps
the opening until settlement even in that case. When a life ends, its reader
stops taking messages and gives unstarted role work back, even when the
consumer stays for recovery. Only started work retains its renewal.

The required `runtimeReason` on `run.closed` identifies a reason the runtime supplied.
The required `cause` records who initiated the end. Only `death`
charges one retry. The `runtime` cause covers stop, planned replacement,
cancelled opening, summary closure and other runtime requests. Only the typed `lost`
cause resets the count on recovery. Reason text and exit code remain evidence.
A cut work turn can need a continuation independently of that count.

## 3. One settlement input

The [owner](../../src/Daoris.Runtime/Life.cs) seals starts and gives disposal
`Policy.Ending` before forcing group cleanup. The bound is armed before disposal
can block. A throwing disposal still leads to group cleanup. At expiry the sink seals
and `run.waiting@1` gives the window “Waiting for
program exit” through the two catalogues. A late successful answer wakes the life.
Elapsed time neither permits replacement nor fails a session. Only settlement releases
the place or admits a replacement. Late reports cannot reach that replacement.

After every launch has proof, [`Input.Settled`](../../src/Daoris.Runtime/Settlement.cs)
alone writes `run.closed`. It keeps the cause set when cleanup began and any driver
evidence. A later stop cannot change a death. An account move closes the departing
run by request. Its live count remains evidence of that run alone, even while
the destination awaits admission. The destination can die even before reporting `Ready`.
The close covers every launch of that run and precedes `session.closed` even for a
resident hand-back. A stop with a run records `Stopping` until settlement can write
`run.closed` before `Stopped`. The opening already says whether the run was a summary.
The settlement input also carries in memory [what the run cost](176-sharing-a-machine.md), if it was measured whole.
Only after commit can a clean run [teach admission](50-admission.md#what-survives)
under the provider in its opening, including a summary's own provider.

The inbox stays open during cleanup. Messages and outcomes join the fold while
admission, moves, retries, compaction and resume wait. Settlement chooses the next
step from that fold. A recorded result already bars Say. Before the sink seals,
the [stdout drain](45-codex-driver.md#steering) can still supply receipts for
[mid-turn offers](41-runtime.md#mid-turn-offers).

The [store](../../src/Core/Daoris.Kernel/Store.cs) classifies
only exceptions from its own commit through the kernel handle. SQLite includes busy and locked.
[RecordWrites](../../src/Core/Daoris.Kernel/RecordWrites.cs) retries a rolled-back
write after `Policy.Backoff` within the runtime lease. The runtime chooses the deadline and which
replies can repeat. The kernel's own retry interval governs its timer. The life schedules live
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
Only a committed child close supplies a return. If the parent cannot commit that
return, recovery reads the close again and settles the outcome before answering.
A parked helper records a limit
stop directly on `Stopped` and waits for its children just like a resident helper.
Shutdown leaves an accepted stop unanswered for replay, including one still waiting
for a child. A failed refusal cannot give a later verb credit for that stop.

Resending a key during close joins the kernel's original wait. At kernel open,
[the runtime](../../src/Daoris.Runtime/RuntimeService.cs) resumes and renews its group's
held requests before driver registration, Hal, settings or results can spend their lease.
The same opening position separates
launches covered by the old Hal from those still needing proof. Replay matches each
request to the sequence and key saved by the fold. A later state or
policy change leaves the link intact. It answers the resumed receipt after recovering runs
and returning child outcomes. The kernel keeps the one answer for later resends.

## 5. Shutdown and restart checks

Shutdown writes no session fact. A clean application stop and a crash leave the
same session record. The runtime seals starts and cancels calls and reads. Hal
drains the trees. [Orca's bounded teardown](../entries/orca-index.md#processes-supervision-and-shutdown)
applies to individual run replacement. At application exit a second tree owner
would race Hal. The [window's quit order](46-thin-window.md#opening-and-quitting)
preserves renewal until kernel shutdown.

If one life ends with work outstanding, the [supervisor](../../src/Daoris.Runtime/RuntimeService.cs)
cancels its calls, seals its machine and swaps inboxes before waiting for a read or return.
[Recovery](../../src/Daoris.Runtime/Replay.cs) takes the whole table at open and just
that session after a loss. One deadline covers group proof, recovered facts, child
returns and answers. Parents recover first. Queue promotions and messages between parents
and children pass through the inbox swap gate. Recovery reads parent state and child closes from the table for
posts that reached the old inbox. The replacement accepts posts throughout recovery
and begins work after it.

The replacement keeps the consumer and started work with its renewal, including
a direct question committed as the read was cancelled. A second offer keeps its receipt
and renewal through give-back. Unstarted role work goes back.

**Direct recovery.** At restart [Replay](../../src/Daoris.Runtime/Replay.cs) groups direct
holds by the **taker's recorded session**. The subject can name something unrelated.
[DirectReads](../../src/Daoris.Runtime/DirectReads.cs) skips the question already entered
and any start at or before the admission position of the last `Stopped`, even after Resume.
Reclaim and renew the rest in [start order](40-bus.md#cost) before delivering them one at
a time. Giving back and taking again moves work behind intervening starts. Resuming a
receipt retains its place. See [the restart cases](../../tests/Daoris.Runtime.Tests/QuestionTests.cs).


Outstanding consumer lookups and unaccepted verbs reach the new inbox in order.
A held verb brings its original receipt and renewal.
Only a restart needs to resume one. The folded sequence and key identify a
committed stop even if its helper has since failed. The answer waits for any
remaining child returns. A refusal that exhausted its write attempts gets no
second submission from the life. Shutdown gives a queued verb's refusal its own
write lease. It can retry a rolled-back write until the receipt ends or the lease expires.

A stop behind a limit change lets the recovering helper finish opening so the
change can use its cast. A stop withdrawn before acceptance can have cancelled a
helper opening, a question resume or a summary lookup. The same life retries the
interrupted preparation without spending a recovery. Ordinary reads wait for the
opening to commit so a pending direct question keeps its place through both resumes.

All sessions share one in-place recovery per runtime lease. The lease begins
when the supervisor installs a replacement. Even after it expires, the same
session must have recorded a new fact since recovery before it can recover again.
If recovery fails or a loss exceeds either limit, `RunAsync` faults with
`RuntimeService.RestartRequired`, naming the session and preserving the cause.

Files an agent hands back are copied [beside the read loop](../../src/Daoris.Runtime/HandIn.cs). If the answer cannot be
recorded within the runtime lease, the take ends with its renewal and the request is offered again, to this runtime or to
the next. Neither that nor a request group that could not be left in time hides `RestartRequired` or turns a quit into a fault.

The [crash matrix](../../tests/Daoris.Runtime.Tests/LaunchTests.cs) loses the kernel
or one life at the same opening and closing boundaries. It also loses a life
to an exception writing the close. [Verb tests](../../tests/Daoris.Runtime.Tests/VerbTests.cs)
cover write lease expiry while closing. The matrix runs recovery and
restarts again. Each run closes once, eligible turns continue once, and each
accepted stop has one answer after its program ends. Losing the runtime or
one life causes no failure and spends no retry.
