# 37: the platform layer, Hal (D22)

Layer 1 ([note 54](54-layers.md#what-is-built)): everything Daoris does with the machine itself. It knows the operating system only: no agent,
rule, provider, version control or kernel. Designed in design 56 from a purpose brief by two designers of different
families, then compared with the old Hal, Orca's process host and the platforms' own libraries.

## Its shape
- `Daoris.Hal` is the contract, in words no system owns, and references nothing. The Hal service and the surface that
  composes it reference it; every other layer asks the service through Hal's protocol (D24).
- `Daoris.Hal.Windows` implements it on Windows. It composes [the programs](148-ending-programs.md), [WSL](139-wsl.md) and Git,
  each a package apart. Linux and macOS will each add one project beside it and change nothing above. The
  [driver assembly](72-drivers.md) selects the platform at startup.
- `Daoris.Testing` holds the stand-ins the layers above test on, and each contract's checks, written once: the
  stand-in's tests and each system's tests derive the same checks, so a stand-in cannot drift from the real thing.
- The logic is apart from the dependency: an implementation's rules (quoting, the environment block, finding a
  program, choosing a runner) are pure and tested by tables; the system calls around them are thin. Tests split the
  same way. `Daoris.Hal.Tests` checks the path value, folders and stand-ins. `Daoris.Hal.Windows.Processes.Tests`
  and `Daoris.Hal.Windows.Tests` check the rules and exercise each contract on Windows. The
  [checks](00-loop-kit.md#toolsrebuild-checksts) select them all for a contract change, and leave `Daoris.Hal.Tests` out
  for a change confined to the Windows implementation.
- .NET's own libraries first; a system call only where they lack one, its reason in this note.

## The parts
- **Files** (`IFiles`, `FilePath`, `IPaths`, `Entry`). A path above the platform is one value in one printed form (`/`
  between names, a root of `C:/`, `//server/share/` or `/`; a NUL, which a system's call reads as the end, and a name
  `.` or `..` refused; a `\` is a character of a name), compared ordinally (D23; names differing in case are two
  values, though one file where a system folds case; the drive letter is made upper case, repeated and trailing `/`
  dropped). For checkout ownership and repository registration, `IPaths.FolderComparer` compares printed folder names ignoring case
  on Windows and matching case in memory. Each system reads and writes its own spelling at its own door
  (`IPaths`: `FromSystem`, `ToSystem`);
  Windows' (`WindowsPaths`) reads a plain path as Windows reads it (either separator, `.` and `..` resolved, a name's
  trailing dots and spaces trimmed) and a verbatim one with only its `.` and `..` resolved, and refuses a path on
  whatever drive is current or climbing above its root; written for a program, a name a program would read as another
  place is refused.
  Entries flag links even in a listing. On Windows a stat gives the volume and file id where available. It opens the entry once and
  takes all it tells from there, since an opening is [the dear part on a share](181-long-files-in-wsl-and-on-a-share.md).
  A file on an NTFS or ReFS volume of this machine has its times from the clock here, and its stat gives that clock's time too (`Now`,
  [note 183](183-many-files-at-once.md)). For a file kept elsewhere there is none.
  Two hard links give the same identity. Listings do not open every file to look up that identity.
  A folder move and an ordinary tree delete check that identity again on each retry.
  When a caller supplies the directory identity for a tree delete, check it on the opened
  root and make one pass. The caller must check the remaining contents before another pass.
  A whole write lands as one step (a temp beside the file, flushed, renamed over it), so a crash leaves the old content
  or the new; the next whole write of a file removes what a dead writer left of it, and only that (a temp's name is the
  file's and 32 hex digits). A reader of Daoris's never blocks a write or a move: on Windows the rename is by handle with POSIX
  semantics, so a reader holding the old file keeps it (a plain replace is refused there), and every reader's handle
  shares reading, writing and deleting. A writer's own temp is safe from another writer's clean-up because that clean-up
  deletes a temp only when it can open it exclusively. The files give Windows every path verbatim (`\\?\`), so no
  trailing dot or space is trimmed and length is no limit; a path under the root `/` is no place there and is refused, as a name holding `:` is (a stream of another file there) or `\` (two names there). A delete
  removes each entry by a handle opened on itself, with POSIX semantics (its name goes at once though a reader that
  shares deletion still holds it, so the folder above can go); a tree goes as Rust's remove_dir_all takes one: each
  folder opened once, its entries listed by its handle and opened relative to it, never by a path looked up again;
  what a folder holds first; read-only entries too (git keeps its objects so) by ignoring the flag rather than clearing
  it, so no file's attributes change, not even one hard-linked from outside; a link (a junction, a symbolic link: a
  name surrogate) goes alone and is never followed, known by its handle, while a reparse folder of another kind (a
  cloud placeholder) is walked. The walk keeps
  its own stack, so no depth exhausts the host's, and opens a folder only to list it, deleting it at the end by its
  own handle opened again, as Rust's does: a folder a program works in is emptied and waits for it, and one whose access
  list refuses its delete is emptied too. The reopen is an open by an empty name relative to the handle, as
  `ReOpenFile` cannot reopen a folder. Each entry under the root is opened with `OBJ_DONT_REPARSE`, asked again without
  it where a system answers invalid parameter (the entry is still opened as itself, so a link is never followed). An
  entry under the root whose delete is already pending answers as a hold (a sharing violation), as another's delete
  waiting on a holder is one, so out of patience it is told `Busy`, not `Denied`. Ordinary deletion runs in whole passes
  while any of the tree remains, as Orca's does. A single read-only file is refused at once. The walk reads its cancel token before
  each entry and, cancelled, throws `OperationCanceledException`, the tree perhaps part gone, as the stand-in reads it at
  its one step, so a caller can stop a long one.
  A move is one step on one volume, and one to
  another volume is refused, as Rust's and Go's renames refuse it (a copy is no one step); a link moves as itself.
  Every refusal is a `FileFault` of one kind (`NotFound`, `Taken`, `Denied`, `Busy`, `NoSpace`, `BadName`, `Other`: said
  in `IFiles`'s summary), the place refused and, where the system gave one, its error inside; Windows reads the kind from
  the error (or from the low word of a .NET exception's `HResult`), and a name it cannot spell is a `BadName`. The contract promises no wait and the platform decides no time: what a
  caller does with `Busy` (give its message back to the kernel with a time) is the caller's (D23); a `Busy` act is
  safe to send again unchanged, though not at once (a whole write leaves the old content, a tree delete goes on where it
  stopped), and a stream `OpenRead` gave fails later as streams do. Windows absorbs what another program's hold refuses
  for a moment (a scanner or an indexer holds what was just written without sharing its deletion, for up to about a
  second) in a whole write's rename, a folder move and a delete without a supplied identity. Ten waits double from 1 ms to 512 ms.
  A whole write or delete can be cancelled during the wait,
  then a sharing hold is told `Busy` and a denial `Denied`.
- **Home.** The [platform](../../src/Core/Daoris.Hal/Platform.cs) resolves one home before the lock.
  Windows uses the supplied folder or `DAORIS_HOME`, defaulting to `Daoris-Rebuild` in local application data.
  Settings, the record and the desktop's state all live there ([note 73](73-ports.md)).
- **Processes** (`IProcesses`, `StartSpec`, `StartResult`, `ITree`, `Exit`): a program and all it starts is a tree in a
  kill-on-close job named at its creation, held by Daoris alone, and dies with its root or with Daoris. A group
  (`IGroup`, `Group`) starts programs in one place supplied by the system (`IGroupPlace`).
  On Windows a program launched in a group belongs to the group's job and its own tree's job.
  [The Windows package](148-ending-programs.md) waits for the tree when its caller disposes it.
  Ending a group ends its programs and keeps their final usage reading.
  The program is found on the given PATH, never in the working folder (a name taken as written, and, unless its
  extension is one of PATHEXT, with each of PATHEXT); the environment is exactly the one given; it inherits exactly its
  three pipe ends. A start can name a [site](102-execution.md), another system on the computer, and is found and run there. `VariableNames` supplies the environment name comparison to [program starts](73-ports.md).
  `RequiredEnvironment` is what the system needs in every program's environment (on Windows `SystemRoot`,
  the Windows folder), offered to the layer that builds an environment and never added to a start; a group answers it as
  the processes it was opened from. Its streams are bytes on asynchronous named pipes open to this user, each holding 64 KiB (with none,
  a program writing one stream while Daoris reads the other waits for ever). Its end is the program's own process's, told by a wait on its handle with its code; as it ends, its job is
  terminated, so what it started ends with it (the end does not wait to see the last one gone, and a reading of the job's
  count right after is not promised; [the tree's disposal waits](148-ending-programs.md#what-each-end-promises)); a
  kill gives a code of Daoris's own, so a kill that lands as a program ends by itself still tells its own end; how a
  tree ended is told from what Daoris did (killed, the ask sent) as libuv, .NET and Go record it. A start
  that fails returns why, an argument or variable that cannot be carried among the reasons. The behaviour stub, one small script language that the stand-in runs in
  memory and `Daoris.Testing.exe` runs as a real program, lets each check read the same against both. Stopping is two
  acts the caller times (D23). On a tree, `RequestStop` asks once and
  `Kill` kills. The caller chooses the grace between them. The ask never throws, ends no
  input (the caller disposes `Input`, which a program reads as its end; a write after is refused as a disposed stream's)
  and changes nothing after the end or a kill, or where no helper is named. A tree is told stopped when it ended after an
  ask went out (on Windows, once the helper started) and without Daoris's kill, its code carried: after, not by it (a
  program that finished as the ask came, or one whose helper failed, is told stopped with its code); killed as before;
  else finished, as a program that ends at its input's end. A stopped program's code is the system's (Windows'
  0xC000013A for one that took no handler, the stand-in's 130). On Windows the ask is Ctrl+Break to group 0 of the tree's own
  hidden console (no process group of its own, which would turn Ctrl+C off for the tree and miss a child with its own
  group). Attaching to a console is process-wide, so a helper sends it: the composing host started again with the
  helper's verb, the root's id and its own (as Chromium starts its helpers; the helper's own arguments only start the
  host, the verb follows them and is the host's first), which frees its console, attaches to the
  root's, refuses one the host itself is on, takes a handler that returns TRUE for the event (a null handler ignores only
  Ctrl+C) and sends it; it exits 0 sent, non-zero otherwise. The host names the helper by its own file's full path: the
  helper starts under its tree's lock, which a kill of that tree waits for. The helper is a tree held by the program's:
  ended in the tree's one end path, the root's natural end included, and disposed before the root's handle is closed, the
  root's id being its own only while that handle is held, so a slow helper never attaches to a reused id's console; an
  ask once the root's handle is signalled starts none. Design 56's spike measured the signal; Fable, given that
  evidence, withdrew its process group and helper executable (a custom build target for twenty lines).

  A start holds the group through registration. Disposal bars starts throughout the group
  from its first attempt. Each attempt terminates the whole place and checks the result, even if all roots
  exited earlier. Ten seconds on the monotonic clock cover the kill, root exits, verification, release
  and [cleanup of rejected starts](38-hal-service.md#6-groups-and-programs). A late success fails the attempt.
  A failed kill or check leaves the place for another attempt. Once verified, the group saves the final reading
  before release. If release throws, the retry finishes release without measuring a possibly closed job.

  On Windows the [grandchild check](47-run-settlement.md) found a gap between zero active
  processes and the last exit signal. The job's port opens a wait handle for each join, checks membership
  in case the id has been reused and releases each handle when it signals, even in a quiet group. After a
  zero count the single reader must pass a marker behind the queued notices. Hal reads the count again
  and requires zero. It checks the handles and detaches the watcher under one lock. A vanished process
  needs no handle. A refused lookup is retried and fails the end if membership or exit remains unknown.
  If Windows drops a grandchild's join notice entirely, only the job count covers that grandchild.
  The count reaches zero only after its last thread exits. Handle rundown can still lag at zero.
  No code of that grandchild can still run.
  Scripts run through a small table of runners per system (on Windows a batch file through `cmd.exe` with its
  own quoting, refusing an argument it cannot carry). The present [group contract](../../src/Core/Daoris.Hal/Processes.cs)
  provides start, measurement and shutdown. The processor and process limits measured in the earlier experiments
  below belonged to the original platform design.
- **Load** (`ILoad`, `MachineLoad`, `DiskSpace`, `Usage`): a fresh reading per call, so nothing samples in the
  background and the asker derives a rate from two readings (`MachineLoad.Busy`; a tree's or group's processors' worth is its
  processor time between two readings over the time its own clock saw pass): the machine's
  memory, its processor time and the busy part of it, and its processors; a folder's volume, all of it and what Daoris
  may still write; a tree's and a group's memory now and at peak (committed memory), processor time and processes
  alive, the peak and the processor time counting what already ended in it (`Measure`), and what it had used once it
  ended. `Partial` says that programs ran where the reading does not reach, so that nobody takes it for the whole. On Windows the machine's reading is `GlobalMemoryStatusEx` and `GetSystemTimes` (kernel time holds idle time,
  so busy is kernel and user less idle; above 64 processors, the reading thread's primary group), its processors
  `GetActiveProcessorCount` over every group, and a folder's volume `GetDiskFreeSpaceExW` by the path as written (a
  share's name read only with the separator after it); a tree's reading is a job's own accounting, a group's its job's,
  which counts all programs in the group, including those that ended. A reading carries no timestamp.
  The kernel supplies the clock and the caller knows when it asked. A folder not there is refused
  as every place is, a `FileFault` of kind `NotFound`.
- **Watching** (`IFiles.Watch`, `IWatch`, `Change`, `Watching`; D23): a folder's whole tree, its changes told as the
  system tells them, never looked for again and again, so a reader that watches and then reads the folder misses
  nothing. A watch tells a path to look at again (`Touched`: made, changed, deleted, or either end of a rename), a folder
  to look at whole again (`Rescan`: one made or moved in, changes lost, or past the caller's bound of changes waiting
  untaken, then the watched folder itself, and what changes after it is told again once the reader has taken it), or its
  end (`Ended`: the folder gone, not found, or its reads refused while it is there; the channel completes after it),
  through a channel with one reader. A whole write's temp is passed over; nothing is folded or timed, and the platform
  keeps no identity of the folder. On Windows drives and shares one `FileSystemWatcher` on the folder as given, its whole tree, its
  buffer the most the system takes (64 KiB, the network's limit); the system's overflow is a loss, and the system
  follows a watched folder renamed or moved away by its handle, so paths go on being told under the name given. A second
  watcher on the names in the folder above tells a rescan when that happens.
  For a [distribution's own folders](137-conversation-and-place.md), Windows can read the files yet refuse a watch.
  The Windows implementation starts a listener there using Python 3 and inotify. It reports into the same channel.
  A mount served by another system needs its own watch on that system's path.
  Disposing lets go of what the system holds and completes the channel (spike-6, design 56's `fable-watch.md`, then
  design 57).
- **Time**: .NET's `TimeProvider`, no interface of our own.

## Slices
1. The contract's projects, files and folders, the files stand-in and checks (built).
2. Start and end of an executable: finding it, the exact environment, byte streams, how it ended, a kill (built; slice 2c, D23: the end is the root's own, told by a wait on its handle, the job terminated with it).
   2b. The script runners (built): one runner a kind, as pure rules (`CommandLines`, `ProgramSearch`) tested by tables
   with no process; an executable runs itself, a batch file runs through `cmd.exe` from the system folder with `cmd`'s
   own quoting (Rust's since CVE-2024-24576: `%` kept from expansion, quotes doubled, a line break refused), proved by
   one real round trip through a batch file. A PowerShell script is a row added the day a program needs one.
3. Groups (built): one `Group` in the contract for every implementation, over the place it starts in; killing it
   ends each program in it and in its inner groups, and it starts on at once; disposing waits for them and refuses
   later starts. A host killed as a crash, or ending while four threads start programs loose and in groups, leaves
   nothing running (the test assembly's own entry is the host).
4. Stopping (built; slice 8, D23: the ask and the kill, no ladder): as above, after a reading of how mature systems stop
   (design 56's `references.md`) and Fable's answers on it; a crashing program ends at once rather than waiting on an error dialog.
5. Load (built): the machine's, a volume's, a tree's and a group's readings, each group a job of its own (design 56's
   `spike-5` measured an emptied job keeping its place, its totals and its starts). 5b. Caps (built): as above, after
   Fable's second look (design 56's `fable-load.md`), the spike measuring how a job's notice fires and arms again, how a
   nested rate shares its parent's, and how a hard rate holds a busy thread. 6. Watching (built, D23): as above, a path, a folder or an end
   through a channel, the folding batch, the folder's identity and the true name gone.

Left out until a layer above needs it: a pseudo-terminal, networking, byte-range locks,
appends and access lists, per-process detail inside a tree, services and autostart, running through a shell.

Known limits of the files, from slice 1's reviews, each with no path in the design as it stands:
- A program outside Daoris that holds a file open without sharing deletes (a virus scanner, an indexer) or maps it as
  an image holds a whole write or a delete of it back: Windows' implementation absorbs it inside the one act, a wait of up
  to about a second, measured (seen 12-09, twice in fifty runs; Git retries an unlink, Orca a tree delete), then the
  refusal is `Busy` (a sharing hold) or `Denied`, a tree perhaps part gone. A denial that will not
  pass but cannot be told from such a hold (an access list that lets Daoris make the temp and not replace the file)
  costs that second too; a whole write over a read-only file or a folder, and a delete of a read-only file, are refused
  at once.
- A file name of more than about 217 characters cannot be written whole (its temp's name would pass 255).
- A temp left of `Report.txt` is cleared by the next write of `Report.txt`, not of `report.txt`.
- The plain replace that a volume without POSIX renames gets (one answering invalid parameter, not supported or invalid
  function, as Git for Windows falls back on: FAT, some network redirectors), the plain delete such a volume gets (an
  entry's read-only flag cleared
  first by its handle, unless the file has another name, which may be outside the tree: then refused, its flag left as
  it was; a flag cleared for a delete that then fails stays cleared), and the
  refusal of a folder Daoris may not read, have no test here: none can be made on this
  machine's volumes.
- A tree's own path is the caller's, as Rust's remove_dir_all trusts its own: a folder above the tree replaced by a link
  redirects the delete, and a folder the walk has opened, moved out of the tree meanwhile, is emptied where it went (of
  what was the tree's, which whoever moved it could delete).
- A folder's names are read whole before any is taken, so a folder of millions costs that memory on each pass.
- A whole write replaces a link at the file rather than following it, and the old file's access list, streams and hard
  links go with it (ReplaceFileW would keep them): Daoris writes its own files.
- A name Windows' own tools cannot open (`CON`, a trailing dot or space) is made as written.
- A folder moved between two drive letters of one volume (`subst`) is refused, as .NET compares the roots first.
- A path deleted, emptied by another and made again within a delete's second of patience is taken as the same entry.
- On Linux and macOS a name may hold `\`, which the value carries; their `IPaths` brings its own spelling when it comes.
  `IPaths.ReportedFile` uses the system's separators for a relative tool path and its folder comparison for an
  absolute one. `FromSystem` takes absolute paths only. On those systems the dead temp sweep cannot tell a live writer by share modes, so it brings a lock or the writer's id in the temp's name, and a
  whole write flushes the folder after its rename, best-effort, as atomicwrites and Orca do.
- A device name such as `nul` passes as a path (`ToSystem` does not look for one).
- A folder move raced into a file between the look and the move may copy across a mount under one drive's root, not
  one step.
- The link-swap test needs developer mode for a symbolic link, and a swapper starved past the walk fails it, the walk being
  correct; the delete's guard is kept on 500 files, which the swap measured within thirty deletions.

Known limits of a watch:
- On Windows a watched folder blocks renaming every folder above it (spike-6, case W5): whoever moves a worktree's parent
  ends its watches first. The stand-in does not imitate it, the contract promising no such refusal: a layer above that
  must meet it tests on Windows.
- A watched folder renamed or moved away is followed by Windows (its handle): paths go on being told under the name it was
  given. On a drive or a share whose folder above can be watched, its leaving and a folder that comes to the name are each a
  rescan. A reader that means the folder at the name compares its identity and watches again ([lines](155-following-lines.md)).
  The stand-in and a distribution's own folders tell nothing of it.
- A watch costs a handle and 64 KiB of the system's memory that is never paged.
- A system overflow and a bound passed are told alike, as a rescan of the watched folder. A read the system refuses while
  the folder is still there ends the watch with the refusal: the reader watches again and looks at everything.
- A name in a whole write's temp form (`.{name}.{32 hex digits}.tmp`) is Daoris's own, a folder's as a file's: it is never
  told.
- A folder given through a link is watched where the link leads: the link renamed or removed leaves the watch on what
  it pointed at, until that is deleted (moved, it is followed as above).
- A change made and undone before the reader takes it is still told: the reader looks and finds it as it was.
- A folder readable but not listable is watched as not found (the system's watcher reports the failed open so).

Known limits of the processes, from slice 2's reviews:
- A start elsewhere in the host that inherits every handle (`Process.Start`) during one of Daoris's starts can take a
  new program's pipe end and hold its output open after it ended. Daoris starts its programs through the platform only.
- A program that starts a child with CREATE_BREAKAWAY_FROM_JOB fails: no job grants breakaway, so nothing leaves its tree.
- The environment is exactly the one given: Windows adds no SystemRoot (libuv and Go do), without which a program
  cannot reach the network; `RequiredEnvironment` offers it, and the layer that builds an environment adds it.
- A Windows GUI executable has no initial console. Skip its interrupt helper and grace period.
  The ask reaches what is on the root's console: a member that left it (node `detached`, DETACHED_PROCESS,
  CREATE_NEW_CONSOLE, FreeConsole) never hears it, nor does any member when the root itself left it; only the kill ends
  them. A process that attached itself to a tree's hidden console gets its events, having chosen to. A helper that fails
  reads as a program ignoring the ask, with no trace until the record's readers (layer 2). A composing host routes the
  verb on its entry's first line, before any lock, log, settings or window; a helper named by a bare name searches the
  path under the tree's lock. The helper's end before the root's handle closes, a hung helper ended at the program's end,
  the host's own console refused and no helper named are code, with no check of their own.
- A program that ends by itself with Daoris's kill code just as Daoris kills its tree is told killed.
- A start refused for a quota the system spent elsewhere is `System` with no process cap around it, `AtCap` under one.
- `cmd.exe` drops an environment past its limit (a command line past its own is refused, `Unrepresentable`): a batch
  launcher then cannot find its tools.
- A wait registration failing after a start can leave a tree to its job's close. If Windows refuses job
  termination at root exit, Hal closes the tree's kill-on-close job. A tree's disposal reports a refused
  kill or an overdue exit, of the root or of what it started, and can be retried. A tree keeps a failed last reading for `Measure`.
- A tree's end is its program's own: what it started is being ended then, not yet gone, so a reading at the end
  may still count a descendant being ended and its memory; a group's process cap may count it
  too, and refuse a start just after. A program stuck in a driver's wait that cannot be cut short holds its own end.
- An ended program's memory is not all gone at once: Windows keeps a remainder of each (up to about a MiB, more under load), charged
  to its jobs, while the output it wrote is open to read, and lets it go soon after its tree is disposed. A program's
  console host counts among a tree's processes.
- On a machine with more than 64 logical processors, the machine's processor time and its busy share are those of the
  reading thread's primary processor group (`GetSystemTimes`); its processor count is every group's.
- A processor share is the system's hard rate, which lets a burst shorter than about a second run at full speed and
  holds what runs longer (half a processor held a busy thread to 0.53 of one over a second, let it 0.93 over 0.4 s). Its
  real-system test therefore asserts only what tells the hold from its failure: over a second of the program's own
  processor time a held half processor measures from 0.5 up to about 0.7, so it is at most 0.85 (unheld, 1.0), and a
  group inside one whose share around changed is at least 0.2 (rated against the old share it would get about 0.06, on
  four processors or more); load only lowers a measure.
- A process cap's own notice is the system's, which Windows does not promise to deliver: no check waits for it. A memory
  notice is weighed against the memory held when Daoris takes it from the port, so a spike let go before then is passed
  over, the notice armed again.
- A process cap counts programs and not their console hosts, which a reading counts (caps of two and three took two and
  three programs, read as four and six processes). A start in a group refused for a quota the system spent elsewhere is
  told as at a cap too.
- A notice from caps just replaced, queued before they were, is told only if the group still holds more than the notice
  set now; a process cap's from just before may be told as the new caps'.
- A job's memory now and at peak is read with `JobObjectMemoryUsageInformation`, a class the system answers and the SDK
  lists only as reserved; were a later Windows to refuse it, a reading would fail rather than guess.
- Starts in one group run one at a time. Ending the group waits for a start in progress in it.
- Daoris ends what it started, and only that (owner 12-09: what an agent deliberately puts outside Daoris "就不在daoris
  的周期内 这个得让使用者自己去决定怎么关闭"): what a program has a service of the system start for it (a scheduled
  task, a service, a COM server) is in none of Daoris's jobs, and the other programs on a console a tree's program joins
  are none of Daoris's to signal; whoever started them decides how they end. The ask goes to the root's console only
  and never to one the host is on (a root with no console of its own may attach to its parent's, the host's); a root
  that moved itself onto another program's console takes the ask there, an event it could have sent itself.
- Another program of this user connecting to a new pipe in the instant before Daoris does makes that start fail; it
  reaches no data.
- A command line is at most 32,766 characters on Windows, 8,190 for a batch file (cmd.exe's own line); a longer input
  goes through the program's input.
- A batch file runs through cmd.exe, which sets ComSpec and PROMPT for what it runs when they were not given, cannot
  stand in a shared (UNC) folder, and reads a script's name with its `%` expanded: such a folder or name is refused.
  Its `%*` hands each argument on unchanged to a program it starts; its own `%~1` sees quotes doubled.
