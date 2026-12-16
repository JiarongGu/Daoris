# 50. Measured admission (D16, layer 5 slice 4)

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

Dispose withdraws a wait or releases a place without learning. Complete releases
a successful run. The service also releases a consumer's tickets when that consumer
ends. A restart loses all tickets. Owners ask again from their own records.

## Session tickets

The [runtime](41-runtime.md#following-one-session) asks on a prepared start or
resume. It names the repository, falling back to workspace for an unscoped start,
and uses the provider as cost key. Recovery asks again in record order using
the recorded assignment, including a queued session's, or the role if no provider
is known yet. If preparation resolves a different provider the runtime releases
the old ticket and asks under that provider's key. A parked reader returns
role work if it cannot get a grant immediately. Direct work can wait.

The life keeps its ticket through a cold fallback or compaction. A stop,
hand-back or park can teach the cost once the run has opened and settled.
Failures, unexpected deaths and lost lives release without a sample.

## What fits

[Headroom](../../src/Daoris.Admission/Headroom.cs) looks at each ask and release.
While work waits, one in-memory timer looks again each second. There is no timer per
request. The [Hal calls](38-hal-service.md#6-groups-and-programs) give the numbers.

1. Start with available physical bytes. For each holder subtract only the positive
   difference between its estimated peak and what its live groups already use.
2. Take the difference of two cumulative processor readings. Divide idle time
   (total less busy) by total time and multiply by processor count. Initially use
   the count. Charge grants against that reading until processor time advances,
   even across several asks. A machine without a reading admits work.
3. An ask fits if both measures cover its cost. With none of its own family held,
   it goes even if neither does. A program that has waited its span also goes.
   The grant says when work is squeezed. With too few idle processors multiply
   its run bound by need over idle, capped at three times, including zero idle.
4. Among fits choose the repository holding the fewest grants across both families,
   then the session holding the fewest, then the oldest ask. Charge that grant and
   choose again. A large request cannot block a smaller one that fits.

A waiting ticket reports the first short measure, available and needed amounts,
holders and earlier waiters in that order. The order can change on the next look.
These details live only with the wait. The host passes changes to the window's
`ViewService.Room`. Both session headings translate the wait and show session ids
ahead, available and needed MiB or processors. A delayed history watch can join a
wait already in progress. A new stream starts with no old readings.

## What survives

Track a Hal group as it opens. Supply its final usage from `group.end@1` at
settlement. For work with several launch groups add their peaks and processor times.
Divide processor seconds by wall seconds from the first group opening through
the last group end on the host clock. Later settlement writes take no part in the
measurement. Skip incomplete readings, zero elapsed time and empty runs.

[Costs](../../src/Daoris.Admission/Costs.cs) keeps only the last three successful
samples per family and key in `admission/costs.json` under the home. The first ask
opens a Hal write lease for the read and subsequent whole-file replacements.
This keeps the file out of the host startup deadline. Estimate each dimension separately at
110 percent of its largest sample, rounding bytes up. For a new key use the
caller's estimate or a starting estimate of 512 MiB and half a processor for a
session, 1 GiB and one processor for a program. There is no user setting.

The kernel keeps its ordinary calls and answers. Admission writes no queue,
grant facts or timer records. Older builds over a purged store are unsupported.
