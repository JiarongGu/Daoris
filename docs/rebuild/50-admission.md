# 50. Measured admission (D16, D36, layer 5 slice 4)

[Admission](../../src/Daoris.Admission/AdmissionService.cs) is a layer 2 charter member.
[Wiring](../../src/Daoris.Host/Wiring.cs) declares it once. The host starts it after
Hal and before recovery. The kernel judges the request and each Hal call. A grant
does not give permission to start a program.

## One door

Send `admission.ask@1` through `AdmissionService.AskAsync` with the family
(`session` or `program`), cost key, repository, session and optional first estimate
and span. The request's deadline is for taking it. The reply carries a live
[ticket](../../src/Daoris.Admission/Ticket.cs) beside it. The caller can keep doing
other work while awaiting `Granted`. Each program check will use its own key and
minutes. Its time to run starts at the grant.

The ticket holds the demand, the estimate fixed at grant and the live group names.
Dispose withdraws a wait or releases a place. The service also releases a consumer's
tickets when that consumer ends. A restart loses all tickets. Owners ask again from
their own records.

## Session tickets

The [runtime](41-runtime.md#following-one-session) asks on a prepared start or
resume. It names the repository, falling back to workspace for an unscoped start,
and uses the provider as cost key. Recovery after restart asks again in record order using
the recorded assignment, including a queued session's, or the role if no provider
is known yet. If preparation resolves a different provider the runtime releases
the old ticket and asks under that provider's key, losing its age. A parked reader
tries with `NoWait` for role work. A miss returns the work without ever entering
or displaying a wait. Direct work can wait. Cancellation of a queued ticket's
`Granted` posts a failure to the life still holding it.

The life keeps its place through a cold fallback or compaction. In-place recovery
also keeps the session's place. Admission still measures the crashed run's live
groups until recovery ends them. Only a well-settled run teaches.

## What fits

[Headroom](../../src/Daoris.Admission/Headroom.cs) looks on each ask and on release
if anyone waits. One in-memory timer wakes at the earlier of the next one-second
beat and the first patience span due. Later traffic cannot postpone it.
Each look makes one [Hal call](38-hal-service.md#6-groups-and-programs).
Hal reads the named groups first, then the machine. An allocation made between
the two reads can lower free memory before it earns credit. Reading the machine
first could spend those bytes twice.

`LookAsync` fetches the reading and applies the grants and waits from
`Judge(reading, tickets, now)`. The judge is pure. It takes no further readings
and uses the same instant for every ask.

1. Machine free is available physical bytes and idle processors. Divide the change
   in idle time (total less busy) by the change in total processor time and multiply
   by processor count. Initially use the count. Keep the last rates until the
   counters advance.
2. For each ticket subtract `max(0, estimate − measured live usage)` in each
   dimension. Sum the live groups' current bytes. For processors divide their
   processor-time deltas by the same total-time delta and multiply by the
   processor count. A new group starts at zero. Processor charges use the average
   rate over that interval, not the peak. A new interval alone never clears a
   charge. The unmeasured part stays reserved until usage covers it or the
   ticket is released. An idle session reserves its estimate, so admission errs
   towards fewer sessions.
3. Every ask has patience. A program uses its span. A session uses the 30 seconds
   in `Demand`, also the fallback for an unbudgeted program. This gives small work
   thirty ordinary beats to pass while bounding how long new arrivals can delay
   a session. At expiry a waiting session blocks every later ask, even a first
   program or one past its own span, until the session goes or withdraws. The
   machine can sit partly idle behind this barrier.
4. Within that prefix an ask fits if both measures cover its estimate. With none
   of its own family held it can go squeezed. A session larger than the machine
   therefore runs only when no session holds. A program past its span also goes
   squeezed if short. With too few idle processors multiply its run bound by
   need over idle, capped at three times, including zero idle.
5. Among eligible asks choose the repository holding the fewest grants across both
   families, then the session holding the fewest, then the oldest ask (D16 point 4).
   Charge that grant and choose again, lifting a granted barrier immediately.

A waiting ticket reports the first short measure, available and needed amounts,
holders and earlier waiters in that order. Behind a barrier the figures describe
the blocking session's shortfall. The order can change on the next look.
These details live only with the wait. The host passes changes to the window's
`ViewService.Room`. Both session headings translate the wait and show session ids
ahead, available and needed MiB or processors. A delayed history watch can join a
wait already in progress. A new stream starts with no old readings.

## What survives

[RunMachine](../../src/Daoris.Runtime/RunMachine.cs) tracks each group as it opens.
It sums its own run's final peaks and processor times from `group.end@1` and
measures wall time from first open through last group end on the host clock.
`Input.Settled` carries those totals. After the settlement commits,
[Commit](../../src/Daoris.Runtime/Commit.cs) alone teaches the peak sum and
processor seconds per wall second under the provider that ran. A successful
compaction teaches its own provider even while the work ticket stays held.
Skip failures, unexpected deaths, lost runs, incomplete readings, zero elapsed
time and empty runs. Later writes take no part in the measured time.

[Costs](../../src/Daoris.Admission/Costs.cs) keeps only the last three successful
samples per family and key in `admission/costs.json` under the home. The first ask
opens a Hal write lease for the read and subsequent whole-file replacements.
This keeps the file out of the host startup deadline. Estimate each dimension separately at
110 percent of its largest sample, rounding bytes up. For a new key use the
caller's estimate or a starting estimate of 512 MiB and half a processor for a
session, 1 GiB and one processor for a program. There is no user setting.

The service catches faults each turn and runs until its handle ends. A failed cost
write is reported. The sample stays in memory for the next estimate and write.
A load fault skips the look, with waiters kept and the beat armed. Only a done
without a reading (no platform port) admits everyone.

The kernel has no unstored call. While something waits it still records one empty
`proc.load@1` request and one empty done per successful beat. Group names and
readings travel beside them and stay out of the record. Admission writes no queue,
grant facts or timer records. Older builds over a purged store are unsupported.
