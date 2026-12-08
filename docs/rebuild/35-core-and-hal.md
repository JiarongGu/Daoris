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
  `IProcesses.Start(spec, owner)` returns an `IProcess` (its output and input as one `IDuplexPipe` from
  System.IO.Pipelines, in the shared framework; its error stream as a `PipeReader`; `Exited`; `Usage`, which a lease
  reads; `EndTreeAsync`; disposing ends the tree), and `LivePrograms()`, which the toolchain's prune reads. The bounded run
  (`ProcessRuns.RunAsync`: each line of both streams to a callback, a line past `MaxLine` said cut, the tree ended at the
  deadline) is written once over `Start`, so every side has it with the same semantics; `Lines` and `ErrorLines` read a
  process unbounded.
- **Lines on a pipe**: `LineReader` replaces the hand-rolled `LineSource`: a Pipelines reader, our bound kept (a line
  past it ends the read at once, its end come or not, and the next read starts after its newline), the byte-order mark
  skipped, `\r`, `\n` and `\r\n` ended. `PipeText.WriteLine` writes UTF-8, no mark, the platform's newline, flushed;
  an IOException once the other side no longer reads.
- **The line peer** takes a pipe, the end it waits for once the output ended (a process's exit code) and a line bound,
  never a process. It stays in the kernel: it references only memory types, and Drivers and Plugins, which may not
  reference Hal, speak it.
- **Hal** (`src/Daoris.Hal`): `Child`, `JobObject`, `HeldProcesses` (the port's real side, its records and the job per
  process), `ProgramResolution` and `WindowsMachine`, moved whole. Only the Host references it: it composes a
  `HeldProcesses` at each folder a unit kept its records in (`agents/held` for the fleet, the installer and the updater,
  `delivery/held`, `setup/held`, `plugins/held`, and `copies/held`, where Copies' two folders became one) and the machine.
  `ProcessLiveness` (whether a recorded pid and start still run) stays in the kernel while `FileStore`'s lock reads it; it
  leaves with the files in slice 5.
- **The callers take the port**: Drivers' transports, fleet, installer and updater; Copies (optional: its local acts start
  nothing; it starts its scripts' `node` by name, which the port resolves on the script's PATH); Delivery and Plugins
  (required; Plugins gives its line bound to its readers); the Host's doctrine command.
- **Held by the build**: `src/Banned.props` brings the platform's banned-API analyzer over the one
  `src/BannedSymbols.txt` (every `Process.Start`, and the `DllImport` and `LibraryImport` attributes), RS0030 an error,
  imported by Kernel, Access, Work, Sessions and Drivers; a planted project proves it (`tools/rebuild/bans.test.ts`). The
  references census reads `core` and `system` in `tools/units.json`: a core unit's projects and test projects never
  reference the system layer, a test project outside the core may. Sessions is core by the route but not yet in the list:
  its tests start the stub agent through the real host (its own rig and Delivery's, which it links) until 1b moves them
  onto the in-memory process; it joins when they start no real process.
- **Tests**: the process contract (`tests/Daoris.Hal.Tests/ProcessContract.cs`) is an abstract class over the port, its
  programs named by what they do; `HeldProcessesTests` is its real side, with what only the real side has (the job's
  usage, a failed record, the npm shim). The line reader and the peer are tested over in-memory pipes in the kernel.
- **The slow suites off the land** (the owner, 12-08): the test step runs the tests of the units `onChange` lists (Copies,
  Delivery, Map, Plugins, Host, Sessions) only when the branch changes them, through one solution filter; `--all` runs all.

## Left to 1b

`tests/Daoris.Testing` (the one testing project, `testStub` widened to it): an in-memory process host that runs a
program's logic over `Pipe` pairs, the stub agent's logic as one class its executable and the in-memory process share,
the contract's fake side; Drivers' transport tests and Sessions' tests on it (a crash case that needs a real agent keeps
it with a suppression naming why, until slice 3); the process bans in each test project that then starts no process.
Measured against the time account on main before 1a; kept or retired by the trial's criteria (design 52, section 7).
