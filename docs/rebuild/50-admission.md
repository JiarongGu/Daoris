# 50. Measured admission (D16, D36, layer 5 slice 4)

[Admission](../../src/Daoris.Admission/AdmissionService.cs) is a layer 2 charter member.
[Wiring](../../src/Daoris.Host/Wiring.cs) declares it once. The host starts it after
Hal and before recovery. The kernel judges the request and each Hal call. A grant
does not give permission to start a program.

The queue, the judge, the ticket and the costs are [a package of their own](176-sharing-a-machine.md) that any host
can use. The service brings it the bus: asks, a reading through Hal, a file in the home and the end of a consumer.

## One door

Send `admission.ask@1` through `AdmissionService.AskAsync` with the family
(`session` or `program`), cost key, repository, session and optional first estimate
and span. The request's deadline is for taking it. Admission answers the take with
a queued [ticket](../../src/Packages/Daoris.Admission.Scheduling/Ticket.cs) before any Hal call.
If the answer fails, the taker retires the ticket and gives the take back at once.
If shutdown closes the queue before the ticket reaches it, the taker retires it.
One loop applies the arrivals, releases, samples and beats posted since its last look, in their order, and then
looks once for all of them. The taker keeps answering meanwhile. A caller can await `FirstLook` for the initial decision or
load fault, or keep doing other work while awaiting `Granted`. Each [program check](49-layer-5.md#delivery)
uses its declared name as cost key, the task repository and the builder session.
Its run bound starts at the grant and uses the adjusted minutes.

[ProgramRunner](../../src/Daoris.Admission/ProgramRunner.cs) owns that lifecycle for Delivery,
Plugins, Runtime's [account programs](51-surface.md#accounts-and-roles-slice-3) and
[session commands](51-surface.md#commands-machine-and-usage-slice-8).
It takes the ticket, tracks one Hal group, correlates the exit with the tree
and reports measured costs. A timeout still needs one group end. Retries stop at grant
expiry so the ticket and reply can be released. Delivery records the proof before cleanup
and recovers outstanding groups from its record. Plugins validates its JSON reply before
reporting success. Runtime forwards account and terminal program exits from its direct reader and acknowledges
them there. The runner receives Hal exit notices directly for Delivery and Plugins. It acknowledges
each exit before waking Delivery's writer and wakes Plugins' worker before acknowledging.

The ticket holds the demand, the estimate fixed at grant and the live group names.
Grant and withdrawal compete for the same pending ticket. If disposal wins,
`Granted` is cancelled. If the grant wins, disposal releases the place and the
grant stands. The service releases a consumer's tickets when that consumer ends.
A restart loses all tickets. Owners ask again from their own records.

## Session tickets

The [runtime](41-runtime.md#following-one-session) asks on a prepared start or
resume. It names the repository, falling back to workspace for an unscoped start,
and uses the provider as cost key. Recovery after restart asks again in record order using
the recorded assignment, including a queued session's, or the role if no provider
is known yet. Recovery waits only for tickets. If the first load reading takes more than a beat,
the life [continues waiting on the same ticket](210-a-moment-of-trouble.md) while handling requests.
If another provider goes on with the session, by a move or because preparation resolved
a different one, the runtime asks under that provider's key and lets the new ticket
[take over](176-sharing-a-machine.md#what-holds-in-every-host) the place, the position in the queue and its age.
A session that has to wait out a limit instead gives its place up. A parked reader
tries with `NoWait` for role work. A miss at the first look returns the work
without keeping or displaying a wait. Direct work can wait. Cancellation of a
queued ticket's `Granted` posts a failure to the life still holding it.

The life keeps its place through a cold fallback or compaction. In-place recovery
transfers the ticket to the replacement life. Admission still measures the crashed
run's live groups until recovery ends them. If the ticket is still queued after
preparation, the replacement listens for the grant in its own inbox.

## What fits

[Headroom](../../src/Packages/Daoris.Admission.Scheduling/Headroom.cs) looks after asks and releases
if anyone waits. What arrived together shares a look. One in-memory timer wakes at the earlier of the next one-second
beat and the first patience span due. Later looks cannot postpone it. A span
crossed while publishing the judgement calls for another look immediately.
Each look makes one [load call](38-hal-service.md#6-groups-and-programs).
Hal reads the named groups first, then the machine. An allocation made between
the two reads can lower free memory before it earns credit. Reading the machine
first could spend those bytes twice.

A group gets credit for committed bytes while the machine reports
available physical memory. A holder that commits memory without touching it can
therefore let another ask in early. We accept that risk.

`LookAsync` fetches the reading and applies the grants and waits from
`Judge(reading, tickets, now)`. The judge is pure. It takes no further readings
and uses the same instant for every ask.

An open Machine view asks the same judge loop for a sample even with no waiters.
Use its rate baseline, reservation calculation and latest wait explanations. Include the
held and queued demands and Hal's trees. Inspection issues no grants and changes no waits.
Each inspection adds one load call, independent of the queue's beat.

1. Machine free is available physical bytes and idle processors. Divide the change
   in idle time (total less busy) by the change in total processor time and multiply
   by processor count. Initially use the count. Keep one baseline for the machine
   and all groups from the same Hal call. Advance it only when Hal's sample times
   are at least one beat apart and total processor time has advanced. Closer looks
   reuse the previous rates and refresh the memory figures.
   We accept that the first look after a long quiet averages idle over the whole
   gap and can admit one ask early, with the next beat correcting the estimate.
2. For each ticket subtract `max(0, estimate − measured live usage)` in each
   dimension. Sum the live groups' current committed bytes. For processors use
   the same pair of readings as machine idle. Divide the groups' processor-time
   deltas by the same total-time delta and multiply by the processor count.
   A new group starts at zero. Processor credit is the average over that interval
   of at least one beat. A new interval alone never clears a charge.
   The unmeasured part stays reserved until usage covers it or the ticket is
   released. An idle session reserves its full estimate.
3. Every ask has patience. A program uses its span. A session uses the 30 seconds
   in `Demand`, also the fallback for an unbudgeted program. Smaller sessions can
   pass for thirty ordinary beats. Once a session's patience expires, later sessions
   must wait for it to go or withdraw. Programs remain eligible throughout.
4. An eligible ask fits if both measures cover its estimate. With none
   of its own family held it can go squeezed. A session larger than the machine
   therefore runs only when no session holds. A program past its span also goes
   squeezed if short. Where only unbudgeted programs hold places, it need wait at most 30 seconds.
   With too few idle processors multiply its run bound by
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

[Delivery](../../src/Daoris.Delivery/Programs.cs) tracks the program's Hal group from
opening to settlement. After recording the outcome and ending the group, teach the
peak bytes and processor seconds per elapsed second only on a pass with a complete
final reading. Measure from group open through group end, excluding the result write.
The ticket wait and proof copy preparation are outside the sample.

[RunMachine](../../src/Daoris.Runtime/RunMachine.cs) tracks each group as it opens.
It sums its own run's final peaks and processor times from `group.end@1` and
measures wall time on the host clock from the first successful group open through
the end of `SettleAsync`, including time spent collecting all group end replies.
`Cost.Of` turns them into the cost that `Input.Settled` carries. After the settlement commits,
[Commit](../../src/Daoris.Runtime/Commit.cs) alone teaches it under the provider that ran. A successful
compaction teaches its own provider even while the work ticket stays held.
Skip failures, unexpected deaths, lost runs, zero elapsed time, empty runs and readings that are missing or
cover [only part](176-sharing-a-machine.md#what-holds-in-every-host) of the programs. Without a place there is no ticket to teach, so the run
still settles and contributes no sample. The settlement commit and later writes
take no part in the measured time.

[Costs](../../src/Packages/Daoris.Admission.Scheduling/Costs.cs) keeps only the last three successful
samples per family, key and repository. [CostFile](../../src/Daoris.Admission/CostFile.cs) has them in
`admission/costs.json` under the home. On the first arrival it opens a Hal write lease and
reads the file before the first look at the load. The lease covers subsequent whole-file replacements. This keeps the file
out of the host recovery deadline. [A failed open or read](210-a-moment-of-trouble.md) leaves admission running
on estimates. A later arrival tries the file again and folds in the intervening samples before writing.
A file that opens but cannot be understood is reported and learned again.
Estimate each dimension separately at 110 percent of its largest sample from this repository, rounding bytes up.
For work new to the repository use the caller's estimate, then the last samples of that key elsewhere, then a starting estimate of 512 MiB and half a processor for a
session, 1 GiB and one processor for a program. There is no user setting.

The service catches faults each turn and runs until its handle ends. A failed cost
write is reported. The sample stays in memory for the next estimate and write.
A failed load keeps waiters and preserves upcoming spans. A span already due
at the fault waits for the next beat or earlier look. Only a done without a reading (no platform
port) admits everyone.

The kernel has no unstored call. While something waits it still records one empty
`proc.load@1` request and one empty done per successful beat. Group names and
readings travel beside them and stay out of the record. Admission writes no queue,
grant facts or timer records. Older builds over a purged store are unsupported.
