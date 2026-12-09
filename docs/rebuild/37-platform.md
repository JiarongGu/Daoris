# 37: the platform layer, Hal (D416)

Layer 1 of `ROADMAP.md`: everything Daoris does with the machine itself. It knows the operating system only: no agent,
rule, provider, version control or kernel. Designed in design 56 from a purpose brief by two designers of different
families, then compared with the old Hal, Orca's process host and the platforms' own libraries.

## Its shape
- `Daoris.Hal` is the contract, in words no system owns, and references nothing. The layers above (services, drivers,
  programs) reference it.
- `Daoris.Hal.Windows` implements it on Windows and references only the contract; Linux and macOS will each add one
  project beside it and change nothing above. Only the surface composes an implementation (the census's `system`).
- `Daoris.Testing` holds the stand-ins the layers above test on, and each contract's checks, written once: the
  stand-in's tests and each system's tests derive the same checks, so a stand-in cannot drift from the real thing.
- The logic is apart from the dependency: an implementation's rules (quoting, the environment block, finding a
  program, choosing a runner) are pure and tested by tables; the system calls around them are thin. Tests split the
  same way: `Daoris.Hal.Tests` (the path value, the folders, the stand-ins held to each contract) runs on every landing
  in under a second; `Daoris.Hal.Windows.Tests` (the rules' tables and the contract's checks on the real system) runs
  when the branch changes what it builds from (`onChange`), and goes as deep as it needs.
- .NET's own libraries first; a system call only where they lack one, and the reason beside it.

## The parts
- **Files** (`IFiles`, `FilePath`, `Entry`). A path is one spelling on every system (`/` between names, a root of
  `C:/`, `//server/share/` or `/`), compared ordinally; the files' true name says whether two spellings are one file.
  A whole write lands as one step (a temp beside the file, flushed, renamed over it), so a crash leaves the old content
  or the new; the next whole write of a file removes what a dead writer left of it, and only that (a temp's name is the
  file's and 32 hex digits). A reader of Daoris's never blocks a write or a move: on Windows the rename is by handle with POSIX
  semantics, so a reader holding the old file keeps it (a plain replace is refused there), and every handle shares
  reading, writing and deleting. A writer's own temp is safe from another writer's clean-up because that clean-up
  deletes a temp only when it can open it exclusively. Windows gets every path verbatim (`\\?\`), so no trailing dot
  or space is trimmed and length is no limit; a path under the root `/` is no place there and is refused. A tree delete
  takes read-only entries too (git keeps its objects so); a single read-only file is refused.
- **Folders** (`Folders`): config, state, cache, logs and run, where each system expects an application's files, or all
  under one home (`DAORIS_HOME`). Sealed values live in state, which never roams.
- **Processes** (`IProcesses`, `StartSpec`, `StartResult`, `ITree`, `Exit`): a program and all it starts is a tree in a
  kill-on-close job named at its creation, held by Daoris alone, and dies with its root or with Daoris. A group
  (`IGroup`, `Group`) is programs that share a fate: it starts in the place around it, the machine's or its outer
  group, so each group knows every program started inside it; its kill ends each of them, and it holds no job, since a
  job that is ending takes no new process until it has ended (a group's job comes with its caps, never ended).
  The program is found on the given PATH, never in the working folder (a name taken as written, and, unless its
  extension is one of PATHEXT, with each of PATHEXT); the environment is exactly the one given; it inherits exactly its
  three pipe ends. Its streams are bytes on asynchronous named pipes open to this user, each holding 64 KiB (with none,
  a program writing one stream while Daoris reads the other waits for ever). Its end is told once the job reports no
  process left, through the job's completion port (one thread for every job), so nothing it started still runs; a
  kill gives a code of Daoris's own, so a kill that lands as a program ends by itself still tells its own end. A start
  that fails returns why, an argument or variable that cannot be carried among the reasons. The behaviour stub, one small script language that the stand-in runs in
  memory and `Daoris.Testing.exe` runs as a real program, lets each check read the same against both. Stopping closes the
  input, sends Ctrl+Break to the tree's group from a small helper process, waits a grace on the clock, then ends the
  job. Scripts run through a small table of runners per system (on Windows a batch file through `cmd.exe` with its
  own quoting, refusing an argument it cannot carry). A cap on a group's memory ends its tree with that cause.
- **Load** (to come): a fresh reading per call of the machine and of each tree or group, with cumulative sums, so the
  asker derives rates from two readings and nothing samples in the background.
- **Watching** (to come): a folder's changes as they happen, reduced to "this path changed" and "events were lost".
- **Sealing** (to come): one Daoris envelope on every system (AES-GCM, versioned, its purpose bound in); each system
  only keeps the small key (DPAPI on Windows, the Keychain on macOS, the Secret Service on Linux), as Chromium's
  `os_crypt` does. Who may open a value is the vault's and the gate's, above.
- **Time**: .NET's `TimeProvider`, no interface of our own.

## Slices
1. The contract's projects, files and folders, the files stand-in and checks (built).
2. Start and end of an executable: finding it, the exact environment, byte streams, how it ended, a kill (built).
   2b. The script runners (built): one runner a kind, as pure rules (`CommandLines`, `ProgramSearch`) tested by tables
   with no process; an executable runs itself, a batch file runs through `cmd.exe` from the system folder with `cmd`'s
   own quoting (Rust's since CVE-2024-24576: `%` kept from expansion, quotes doubled, a line break refused), proved by
   one real round trip through a batch file. A PowerShell script is a row added the day a program needs one.
3. Groups (built): one `Group` in the contract for every implementation, over the place it starts in; killing it
   ends each program in it and in its inner groups, and it starts on at once; disposing waits for them and refuses
   later starts. A host killed as a crash, or ending while four threads start programs loose and in groups, leaves
   nothing running (the test assembly's own entry is the host).
4. Stopping: the Ctrl+Break helper (proved possible from a windowless desktop by design 56's spike), the grace, the kill.
5. Load and caps. 6. Watching. 7. Sealing.

Left out until a layer above needs it: a pseudo-terminal, a lesser user or sandbox for agents, networking, file locks,
appends and access lists, per-process detail inside a tree, services and autostart, running through a shell.

Known limits of the files, from slice 1's reviews, each with no path in the design as it stands:
- A program outside Daoris that holds a file open without sharing deletes (a virus scanner, an indexer) or maps it as
  an image holds a whole write over it back: the write waits it out for about a second (seen 12-09, twice in fifty
  runs), then is refused. A denial that will not pass but cannot be told from such a hold (an access list that lets
  Daoris make the temp and not replace the file) costs that second too; a read-only file or a folder is refused at once.
- A file name of more than about 217 characters cannot be written whole (its temp's name would pass 255).
- A temp left of `Report.txt` is cleared by the next write of `Report.txt`, not of `report.txt`.
- The plain replace that a volume without POSIX renames gets, and the refusal of a folder Daoris may not read, have no
  test here: neither can be made on this machine's volumes.
- On Linux and macOS a name may hold `\`; their implementation brings its own parsing when it comes.

Known limits of the processes, from slice 2's reviews:
- A start elsewhere in the host that inherits every handle (`Process.Start`) during one of Daoris's starts can take a
  new program's pipe end and hold its output open after it ended. Daoris starts its programs through the platform only.
- The job's "no process left" notice is the system's, which it does not promise to deliver under a flooded port; the
  end is also told when the job reads empty as the program ends.
- A program that ends by itself with Daoris's kill code (0xDA0510FF) is told as killed.
- A tree's end, and so a group's disposal, waits for the system to end what was killed: a program stuck in a driver's
  wait that cannot be cut short holds it, and a caller that cannot wait bounds it.
- A start holds its group and each group around it: starts under one outermost group run one at a time, and a group's
  kill and disposal wait for a start in progress in it or inside it.
- What a program has a service of the system start for it (a scheduled task, a service, a COM server) is in none of
  Daoris's jobs.
- Another program of this user connecting to a new pipe in the instant before Daoris does makes that start fail; it
  reaches no data.
- A command line is at most 32,766 characters on Windows, 8,190 for a batch file (cmd.exe's own line); a longer input
  goes through the program's input.
- A batch file runs through cmd.exe, which sets ComSpec and PROMPT for what it runs when they were not given, cannot
  stand in a shared (UNC) folder, and reads a script's name with its `%` expanded: such a folder or name is refused.
  Its `%*` hands each argument on unchanged to a program it starts; its own `%~1` sees quotes doubled.
