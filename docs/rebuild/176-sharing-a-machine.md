# 176. One machine, many agents at work

Five colleagues read through a repository while two projects run their checks and a third hands its work to another maker. They share one computer.
What starts now and what waits has to be decided once, from what the machine has left and from what the same work took before. It must come out the
same whether they were started from a window, a terminal or a service without either. This serves goals 1, 4, 5, 8, 10 and 11 in [the purpose](../purpose.md).

[Daoris.Admission.Scheduling](../../src/Packages/Daoris.Admission.Scheduling/Scheduler.cs) decides it for any host. It has no bus, reads no machine,
starts no program and opens no file. The host hands it readings, starts what was granted and says what it cost.

## Who does what

| Part | Holds |
| --- | --- |
| [Scheduler](../../src/Packages/Daoris.Admission.Scheduling/Scheduler.cs) | The queue, the loop, when to look at the machine again, and places by owner |
| [Headroom](../../src/Packages/Daoris.Admission.Scheduling/Headroom.cs) | What fits, who goes first and why somebody waits |
| [Ticket](../../src/Packages/Daoris.Admission.Scheduling/Ticket.cs) | One wait or place, the groups that count against it, and handing it to the session's next ticket |
| [Costs](../../src/Packages/Daoris.Admission.Scheduling/Costs.cs) | What ended work took (`Cost.Of`), what happened between two readings (`LoadSpan`), and the estimate from the last runs |
| [Load](../../src/Daoris.Hal.Calls/Load.cs) in Hal.Calls | A reading of the machine and its groups, as every caller sees it |
| [AdmissionService](../../src/Daoris.Admission/AdmissionService.cs) | The same scheduler on the bus: it answers `admission.ask@1`, reads the load through Hal and keeps the costs in the home |
| [ProgramRunner](../../src/Daoris.Admission/ProgramRunner.cs) | Starting, following and ending one admitted program through Hal |
| [UsageLedger](../../src/Packages/Daoris.Accounts/UsageLedger.cs) in Accounts | Tokens, which are another cost with another payer ([below](#tokens-are-counted-apart)) |

[Note 50](50-admission.md) has the rules of the judge and how Daoris uses it. The silence watch of Runtime asks `LoadSpan` too, so that
"nothing moves here" and "nothing is left here" come from one calculation.

## Use it in another host

Reference `Daoris.Admission.Scheduling`, and `Daoris.Hal.Windows` where the host reads Windows itself.

```csharp
using Daoris.Admission;

var scheduler = new Scheduler(ReadAsync, TimeProvider.System, bound: TimeSpan.FromSeconds(10), store, (session, wait) => Show(session, wait));
var deciding = scheduler.RunAsync();

using var place = scheduler.Ask(new(Demand.ProgramKind, "check", "shop", Session: "s1", Span: TimeSpan.FromMinutes(10)));
await place.FirstLook;                      // place.Wait says what is short, how much is needed and who is ahead
var grant = await place.Granted;            // grant.Bound is its time to run, longer where the machine is short
place.Track(group);                         // from here its real use counts, and only the rest of the estimate is held back
// start it, wait for it and end the group
place.Finished(group);
if (passed && Cost.Of([usage], elapsed) is { } cost) place.Learn("check", cost);

scheduler.Stop();                           // every wait is withdrawn
await deciding;
```

- `ReadAsync` gets the names of the groups at work and returns a `MachineReading`, or null where the host cannot read a machine. Then everything starts.
- `store` keeps one small text ([ICostStore](../../src/Packages/Daoris.Admission.Scheduling/Costs.cs)). Without one the costs last as long as the scheduler.
- A session asks with `Demand.SessionKind` and holds its place while its runs come and go. `NoWait` asks once and never queues.
- `Ask` takes an `owner`. `Leave(owner)` lets go of everything that owner still has, as when its connection ends.
- A host that hands the ticket to somebody else first uses `Prepare`, and `Enter` once it has arrived.
- `InspectAsync` tells the load, every place, what is held back for it and why somebody waits. It decides nothing.

[Machine](../../examples/programs/Daoris.Example.Machine/Program.cs) is such a host in one file. It runs the checks of two projects under real Windows load,
without the bus or a home. Give it a file and the next start knows the costs.

```sh
dotnet run --project examples/programs/Daoris.Example.Machine -- _fixtures/costs.json
```

## What holds in every host

- **One reading for all who came.** The loop applies every ask, release and result that has arrived and then looks once. While something waits it looks again
  each second. Before, ten colleagues who came together cost ten readings, one after the other.
- **A cost belongs to its repository.** Every project has a check called `test`. The estimate is a tenth over the most it took in the last three
  successful runs in this repository. Until it has run here, take what the asker expects, then what work of that name took elsewhere, then a
  starting figure. Before, two projects taught each other: a small one was held back by a large one, and the large one started against too little.
- **A session keeps its place through a change of maker.** The next ticket of a session takes over the place, the turn in the queue and the explanation.
  Its owner keeps the old one until then (`GiveWayTo`). Another session cannot slip in between, and the work under way is not sent to the back. Runtime holds the
  place while the next cast is prepared, goes back to the former one with it, and gives it up when the session has to wait out a limit, stops or ends.
- **A figure read in part is no cost.** `GroupUsage.Partial` says that programs ran where the reading does not reach, as in a WSL distribution. The estimate stays
  held back in full, nothing is learned, and the silence watch says that it does not know instead of calling the programs idle. Before, what the relay on
  Windows took was learned as the cost of the work inside.
- **A place is no permission.** Whoever starts the program asks for that on its own.

The scheduler works in one process and is not a limit between several. In Daoris the host holds the only one, and every window, terminal and service asks it.

## Tokens are counted apart

Memory and processors belong to the computer and are free again when the work ends. Tokens are paid by a login and add up over days and projects.
Neither figure is computed from the other, and an account without allowance never makes room on the machine.

`UsageLedger` counts them for any host. It adds the last totals of each turn once, when the turn ends, under the login that paid, the repository, the role and the
model. What a provider did not tell stays unknown. [Accounts](145-accounts.md#what-the-turns-used) has the call. Which account may take work stays with
[Runtime](44-limits.md).

## Decided

- The package keeps the namespace `Daoris.Admission`. A caller of the service and a host of its own use the same `Demand`, `Ticket` and `Cost`.
- It references Hal.Calls alone. The reading moved there from Hal.Protocol, because who judges a load needs no bus.
- `admission/costs.json` has a repository with each sample. A file of another shape is reported and learned again, because no work may stay out over it.

Open: programs in WSL have no measured use, so their estimates are never corrected from below. Reading the distribution itself belongs to
[Hal.Wsl](139-wsl.md).
