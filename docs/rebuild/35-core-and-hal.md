# The core and Hal: design 52's route, slice by slice (D413)

Purpose: the owner, 12-08: the core pulled out on its own, the onion as agreed. The kernel held the system layer beside
the core (processes, Win32 job objects, machine readings, program resolution), so every OS unit's test started real
processes, and nothing stopped platform code coming back. Design 52 re-cuts the core: ports at the funnels every effect
already passes, the platform code in one system layer (Hal) that only the Host composes, and the boundary held by the
build. This note carries the route a slice at a time, the newest first.

## The route (decided 12-08; D413)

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
  reference the system layer, a test project outside the core may. Sessions is core by the route but not yet in the list:
  its tests start the stub agent through the real host (its own rig and Delivery's, which it links) until 1b moves them
  onto the in-memory process; it joins when they start no real process.
- **Tests**: the process contract (`tests/Daoris.Hal.Tests/ProcessContract.cs`) is an abstract class over the port, its
  programs named by what they do; `HeldProcessesTests` is its real side, with what only the real side has (the job's
  usage, the record file, a failed record, the npm shim). The line reader and the peer are tested over in-memory pipes in
  the kernel, the line bound by a table of byte splits.
- **The slow suites off the land** (the owner, 12-08): the test step runs the tests of the units `onChange` lists (Copies,
  Delivery, Map, Plugins, Host, Sessions) only when the branch changes what a project builds from (its folder, its unit,
  the files it links and the projects it references, read from its `.csproj`), through one solution filter; the shared
  test settings, the solution's project list or `--all` runs all (1b: a props file, the banned list and the ceilings
  are judged by the build step and the censuses, not by every suite).

## Left to 1b

`tests/Daoris.Testing` (the one testing project, `testStub` widened to it): an in-memory process host that runs a
program's logic over `Pipe` pairs, the stub agent's logic as one class its executable and the in-memory process share,
the contract's fake side; Drivers' transport tests and Sessions' tests on it (a crash case that needs a real agent keeps
it with a suppression naming why, until slice 3); the process bans in each test project that then starts no process.
Measured against the time account on main before 1a; kept or retired by the trial's criteria (design 52, section 7).
