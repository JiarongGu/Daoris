# The core and Hal: design 52's route, slice by slice (D413)

Purpose: the owner, 12-08: the core pulled out on its own, the onion as agreed. The kernel held the system layer beside
the core (processes, Win32 job objects, machine readings, program resolution), so every OS unit's test started real
processes, and nothing stopped platform code coming back. Design 52 re-cuts the core: ports at the funnels every effect
already passes, the platform code in one system layer (Hal) that only the Host composes, and the boundary held by the
build. This note carries the route a slice at a time, the newest first.

## The route (decided 12-08; D413)

Since D415 (2026-12-09) this route is history: the order of the work is `ROADMAP.md`'s layers, and Hal is designed
again as layer 1 from a purpose brief. The slices below record what was built.

| Ring | Units | May reference |
|---|---|---|
| core | Kernel (nouns, the act, ports, the bus, folds, pure decisions); Access; Work; Sessions; Syscalls (slice 7) | the kernel, and the core below it |
| OS | Drivers; Hal (processes and jobs now; files of the record, the pipe, DPAPI in slice 5) | the kernel |
| shell | Views, Page, Desktop; the Host (the one composition) | the kernel; any |
| programs | Copies, Delivery, Map, Plugins (frozen: only the moves the core slices make) | the kernel and the programs they build on |

Order: the OS core (1a the process port and Hal, 1b the in-memory process, 5 the storage port and pure decisions, 7 one
entrance and one fact per act); then the drivers (6, the driver port); then the plugins on the core's support; then work
sessions, how one starts and ends, not bound to git (slices 4, 8 and 3); then the programs looked at again. Every slice
names what already does a job before adding a piece, deletes what it replaces in the same landing, and tests the outside
on fakes except each boundary's own contract on its real side.

## Slice 1b: the git tests gone, the in-memory process for tests (built)

- **The git tests go first** (the owner, 12-09: "正确的做法是 先删了这些测试 因为不会用这些git测试"): every case of Copies',
  Delivery's and Map's tests that lays a repository or calls git, and the cases of Sessions' and Host's that test the
  builder's delivery flow (submit, nudge, done, landing, tidy, the builder's own git tools) or lay a repository, each named
  in its commit for the programs' redesign. What the programs' tests keep reads no repository: globs and catalogues, the
  landing's judge and rows, the map's readers. The programs' production is untouched.
- **Sessions' World** lays no repository and links no file of Delivery's tests: `FolderCopies` (a slot folder a holder
  keeps, taken again after a restart, perhaps into another slot; its head always the base, so nothing commits or lands)
  and `NoDelivery` stand where the real Copies and Delivery were. The one git the core still reads of a copy is the
  builder kind's commit identity (`CommitIdentity.In`), so a slot is an empty repository made in-process, with no commit
  and no git process: route slice 4 removes that read with the builder's delivery half (moving it behind `ICopies` would
  change the frozen Copies' contract).
- **`tests/Daoris.Testing`**, the one testing project (`testStub` in `tools/units.json`; its lines count in the drivers
  unit's tests, where the stub agent's were): `MemoryProcesses`, the process port's fake side, runs a program's logic on a
  thread of its own over a `Pipe` each way, with the spec's environment and folder, ends what it started with it and at its
  own exit as a job does, measures no usage, and crashes as a host's death ends its jobs; `StubAgent`, the stub agent's
  one logic over a `ProgramIo` (streams, variables, folder, id, starting itself again, exit, waits that end with the
  process), which the project's executable runs over its own console and the in-memory host runs in the test's process;
  `ProcessContract`, run on both sides (`HeldProcessesTests` in Hal's tests, `MemoryProcessesTests` in the kernel's);
  `Scratch`. `Daoris.Drivers.Stub` and the twin scratch folders went. No production code serves the fake.
- **On it**: Drivers' `Harness` runs the stub in memory; `real: true` starts it through Hal for what only a real process
  shows (two stub-run cases on both sides: the executable's console and a cancel that ends the agent's child by its job;
  and the memory a session teaches, read from a job). Sessions' World runs its parts in memory and a restart crashes
  them; no crash case needed a real agent. Sessions' tests reference no Hal: Sessions is in the census's `core` and off
  `onChange`.
- **Held by the build**: the test projects that start no process import `Banned.props` (the kernel's, Access', Work's,
  Views', Sessions' and the programs' Copies, Delivery and Map); Sessions' keep one start under a suppression that names
  why (a junction, which no .NET call makes).
- **The stray stubs** (seen 12-08 and 12-09, their test hosts gone): a usage read the fleet starts on its own after a turn
  or a sign-in, under way as its test host ended. A child was made suspended and joined to its job after; a host that
  ended between the two left it suspended in no job. `Child.StartIn` now names the job at the creation
  (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), proved by a host the test assembly runs and lets end while it starts processes.
- **The checks** (owner 12-09): the test step's selection runs every suite only for the shared test settings or the
  solution's project list (a props file, the banned list and the ceilings are judged by the build and the censuses).
- **The trial** (design 52, section 7) against the time account on main before 1a (`0fb6772`, every suite at once): the
  test step 552.7 s to 61.6 s; Sessions 478.2 s to 55.9 s (238 cases to 200), Drivers 362.7 s to 51.9 s (380 to 383); alone,
  Sessions' remaining 200 cases took 85 s with the stub as a process and 27 s in memory, Drivers' 54 s and about 20 s.
  The contract green on both sides in each run; the core's production needs no suppression; production beyond the moves
  changed by 8 lines (Hal's job named at the creation). Kept.

## Slice 1a: the process port and the system layer (built)

- **The port** (`src/Daoris.Kernel/Processes.cs`, beside `ProcessSpec`), shaped from what the callers read today:
  `IProcesses.Start(spec, owner)` returns an `IProcess` (its input as a `PipeWriter` from System.IO.Pipelines, in the
  shared framework; its output and its error stream each as lines, an `IAsyncEnumerable<string>` the side reads with one
  reader for the process's life, bounded by the spec's `MaxLine`, so no second reader of a stream can lose what the
  first held and a later enumeration goes on where the last stopped; `Exited`, known the moment it exits; `Usage`, which
  a lease reads; `EndTreeAsync`, which also waits for what follows the exit; disposing ends the tree), and
  `LivePrograms()`, which the toolchain's prune reads. The bounded run
  (`ProcessRuns.RunAsync`: each line of both streams to a callback, a line past `MaxLine` said cut, the tree ended at the
  deadline) is written once over `Start`, so every side has it with the same semantics.
- **Lines on a pipe**: `LineReader` replaces the hand-rolled `LineSource`: it takes what the pipe holds at each read whole
  and decodes it with one UTF-8 decoder for the pipe's life, so a character is one however its bytes were split and
  nothing is rescanned; our bound kept (a line past it ends the read at once, its end come or not, and the next read
  starts after its newline); lines read and not handed out stay for the next enumeration; the byte-order mark skipped,
  `\r`, `\n` and `\r\n` ended. `PipeText.WriteLineAsync` writes UTF-8, no mark, the platform's newline, awaited without a
  thread; an IOException once the other side no longer reads.
- **The line peer** takes the lines the other side writes, the pipe it reads and the end it waits for once the output
  ended (a process's exit code), never a process. Its writes go out one at a time through an async gate, a caller's
  cancellation ending its wait and never a write begun. Once the output ends it waits for the exit up to a grace on the
  units' clock, so its owed replies fail naming the exit code, or at the grace where the program runs on. A transport's
  stop waits on its agent (its interrupt written, or answered) no longer than its own grace on the run's clock, and the
  process is then ended. It stays in the kernel this slice: Drivers and Plugins, which may not reference Hal, speak it. It is a
  transport, not the core's vocabulary (the core names no protocol): with `LineReader` and `PipeText` it leaves the
  kernel in route slice 6 (the driver port), for a place in the OS ring both Drivers and Plugins may reference.
- **Hal** (`src/Daoris.Hal`): `Child`, `JobObject`, `HeldProcesses` (the port's real side, its records and the job per
  process), `ProgramResolution` and `WindowsMachine`, moved whole. Only the Host references it: it composes a
  `HeldProcesses` at each folder a unit kept its records in (`agents/held` for the fleet, the installer and the updater,
  `delivery/held`, `setup/held`, `plugins/held`, and `copies/held`, where Copies' two folders became one) and the machine.
  A child's input is an in-memory `Pipe` a pump on a thread of its own copies to its anonymous pipe, which has no
  asynchronous write: only that thread waits on a child that does not read, never a writer's or a pool thread. The pipe
  pauses its writer at its own threshold, 64 KiB: a write below it completes at once with no thread to wait for (a
  threshold of one byte made every write wait for a pool thread to resume it, which a loaded machine starves), and a
  writer feels a child's stall once that much more than the child's own pipe holds is unread, which is acceptable: the
  plugins' outbox bound (frames queued unread) or their write bound past it still ends a plugin that stopped reading,
  as their deaf-plugin case shows. `ProcessLiveness` (whether a recorded pid and start still run) stays in the
  kernel while `FileStore`'s lock reads it; it leaves with the files in slice 5. Off Windows the Host gives `Unmeasured`
  the processor count: the kernel reads no machine.
- **The callers take the port**: Drivers' transports, fleet, installer and updater; Copies (optional: its local acts start
  nothing; it starts its scripts' `node` by name, which the port resolves on the script's PATH); Delivery and Plugins
  (required); the Host's doctrine command.
- **Held by the build**: `src/Banned.props` brings the platform's banned-API analyzer over the one
  `src/BannedSymbols.txt` (every `Process.Start`; the `DllImport` and `LibraryImport` attributes, `NativeLibrary` and
  `Marshal.GetDelegateForFunctionPointer`, the native doors), RS0030 an error,
  imported by Kernel, Access, Work, Sessions and Drivers; a planted project proves it (`tools/rebuild/bans.test.ts`). The
  references census reads `core` and `system` in `tools/units.json`: a core unit's projects and test projects never
  reference the system layer, a test project outside the core may. Sessions is core by the route and joined the list in 1b
  (above), once its tests ran the stub agent in memory; until then they started it through the real host.
- **Tests**: the process contract (`ProcessContract`, in Hal's tests until 1b moved it to the testing project) is an abstract class over the port, its
  programs named by what they do; `HeldProcessesTests` is its real side, with what only the real side has (the job's
  usage, the record file, a failed record, the npm shim). The line reader and the peer are tested over in-memory pipes in
  the kernel, the line bound by a table of byte splits.
- **The slow suites off the land** (the owner, 12-08): the test step runs the tests of the units `onChange` lists (Copies,
  Delivery, Map, Plugins, Host, and Sessions until 1b) only when the branch changes what a project builds from (its folder, its unit,
  the files it links and the projects it references, read from its `.csproj`), through one solution filter; the shared
  test settings, the solution's project list or `--all` runs all (1b: a props file, the banned list and the ceilings
  are judged by the build step and the censuses, not by every suite).
