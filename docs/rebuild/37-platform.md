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
  in a few seconds; `Daoris.Hal.Windows.Tests` (the rules' tables and the contract's checks on the real system) runs
  when the branch changes what it builds from (`onChange`), and goes as deep as it needs.
- .NET's own libraries first; a system call only where they lack one, and the reason beside it.

## The parts
- **Files** (`IFiles`, `FilePath`, `IPaths`, `Entry`). A path above the platform is one value in one printed form (`/`
  between names, a root of `C:/`, `//server/share/` or `/`; a NUL, which a system's call reads as the end, and a name
  `.` or `..` refused; a `\` is a character of a name), compared ordinally (D417). Each system reads and writes its own
  spelling at its own door (`IPaths`: `FromSystem`, `ToSystem`); Windows' (`WindowsPaths`) reads a plain path as Windows
  reads it (either separator, `.` and `..` resolved, a name's trailing dots and spaces trimmed) and a verbatim one as
  written, and refuses a path on whatever drive is current; written for a program, a name a program would read as
  another place is refused. The files' true name says whether two spellings are one file.
  A whole write lands as one step (a temp beside the file, flushed, renamed over it), so a crash leaves the old content
  or the new; the next whole write of a file removes what a dead writer left of it, and only that (a temp's name is the
  file's and 32 hex digits). A reader of Daoris's never blocks a write or a move: on Windows the rename is by handle with POSIX
  semantics, so a reader holding the old file keeps it (a plain replace is refused there), and every reader's handle
  shares reading, writing and deleting. A writer's own temp is safe from another writer's clean-up because that clean-up
  deletes a temp only when it can open it exclusively. The files give Windows every path verbatim (`\\?\`), so no
  trailing dot or space is trimmed and length is no limit; a path under the root `/` is no place there and is refused, as a name holding `:` is (a stream of another file there) or `\` (two names there). A delete
  removes each entry by a handle opened on itself, with POSIX semantics; a tree goes as Rust's remove_dir_all takes one
  since CVE-2022-21658: each folder opened once, its entries listed by its handle and opened relative to it, never by a
  path looked up again, so a folder swapped for a link mid-walk leads nowhere outside; what a folder holds first;
  read-only entries too (git keeps its objects so) by ignoring the flag rather than clearing it, so no file's
  attributes change, not even one hard-linked from outside; a link (a junction, a symbolic link: a name surrogate) goes
  alone, judged on its handle, while a reparse folder of another kind (a cloud placeholder) is walked. The walk keeps
  its own stack, so no depth exhausts the host's, and opens a folder only to list it, deleting it at the end by its
  own handle opened again, as Rust's does: a folder a program works in is emptied and waits for it, and one whose access
  list refuses its delete is emptied too. It runs in whole passes while any of the tree remains, as Orca's does;
  a single read-only file is refused at once. A move is one step on one volume, and one to
  another volume is refused, as Rust's and Go's renames refuse it (a copy is no one step); a link moves as itself.
  A whole write may land only where nothing is (`CreateWholeAsync`), so of writers racing to one place one lands; a turn
  (`HoldAsync`) is a place held among every program of the user and let go with its holder (on Windows a file opened
  sharing nothing and gone when closed), another's waited out about a second, as a whole write waits out a hold.
- **Folders** (`Folders`): config, state, cache, logs and run, where each system expects an application's files, or all
  under one home (`DAORIS_HOME`). Sealed values live in state, which never roams.
- **Processes** (`IProcesses`, `StartSpec`, `StartResult`, `ITree`, `Exit`): a program and all it starts is a tree in a
  kill-on-close job named at its creation, held by Daoris alone, and dies with its root or with Daoris. A group
  (`IGroup`, `Group`) is programs that share a fate: it stands on a place the system gives it (`IGroupPlace`), inside
  its outer group's, so each group knows and counts every program started inside it; its kill ends each of them, and its end ends each group inside it. On
  Windows its place is a job of its own nested in its outer group's and never ended, since a job that is ending takes no
  new process until it has ended: a program is made in each job around it, outermost first, its tree's last.
  The program is found on the given PATH, never in the working folder (a name taken as written, and, unless its
  extension is one of PATHEXT, with each of PATHEXT); the environment is exactly the one given; it inherits exactly its
  three pipe ends. Its streams are bytes on asynchronous named pipes open to this user, each holding 64 KiB (with none,
  a program writing one stream while Daoris reads the other waits for ever). Its end is told once the job reports no
  process left, through the job's completion port (one thread for every job), so nothing it started still runs; a
  kill gives a code of Daoris's own, so a kill that lands as a program ends by itself still tells its own end; how a
  tree ended is told from what Daoris did (killed, asked to stop) as libuv, .NET and Go record it. A start
  that fails returns why, an argument or variable that cannot be carried among the reasons. The behaviour stub, one small script language that the stand-in runs in
  memory and `Daoris.Testing.exe` runs as a real program, lets each check read the same against both. A stop is staged,
  one way for every implementation (`Stopping`, as Orca, Kubernetes and systemd stage theirs): the input ends, since
  the agent tools end cleanly there and a signal with it would cut them short; a quarter of the grace later, at most a
  second, the polite signal; at the grace, the kill. Each step is taken once, a second stop joins the first, and once
  the input ends a write to it is refused. On Windows the signal is Ctrl+Break to every process on the tree's own
  hidden console (group 0, no process group of its own, which would turn Ctrl+C off for the tree), sent once and only
  when the system says every process on that console is in the tree's job, the helper being lent a handle that can only
  ask: Daoris signals nothing it did not start, as the helper finds the console, and a child started meanwhile is still
  the tree's. Attaching to a console is
  process-wide, so a helper sends it: the composing host started again with the helper's verb (as Chromium starts its
  helpers), one at a time, a courtesy that never delays the kill. A group's stop asks all its trees together under one
  grace. Scripts run through a small table of runners per system (on Windows a batch file through `cmd.exe` with its
  own quoting, refusing an argument it cannot carry). A group holds its programs to the caps a layer above gives it
  (`Caps`, `IGroup.Cap`; the platform has none of its own), each told once until it is set to another value
  (`Reached`; a handler is told apart, and one that throws ends nothing), and
  none ends anything (owner 12-09: a memory cap tells and slows, "其实直接杀死显得不合理"): a memory notice tells and
  holds nothing back; a memory ceiling refuses an allocation past it, given only where asked for; a processor share holds
  its programs to so many processors' worth; a process cap refuses a start past it (`StartFailure.AtCap`). Slowing a group
  that passed its notice is the layer above's act, through its share, which tells the notice nothing again. A group
  inside another is held to the tighter of
  its own and each around it. On Windows they are the group's job's limits: the notice its notification limit (the one
  the system promises to tell, armed again by reading the violation), the ceiling and the process cap its hard limits,
  the share its hard rate, of the machine or of the rate around it.
- **Load** (`ILoad`, `MachineLoad`, `DiskSpace`, `Usage`): a fresh reading per call, so nothing samples in the
  background and the asker derives a rate from two readings (`Usage.Processors`, `MachineLoad.Busy`): the machine's
  memory, its processor time and the busy part of it, and its processors; a folder's volume, all of it and what Daoris
  may still write; a tree's and a group's memory now and at peak (committed memory), processor time and processes
  alive, each counting what already ended in it (`Measure`), and what it had used once it ended. On Windows a reading
  is a job's own accounting, a group's its job's, which counts its nested groups' too.
- **Watching** (`IFiles.Watch`, `IWatch`, `WatchBatch`, `Watching`): a folder's whole tree, its changes told as the
  system tells them, never looked for again and again, so a reader that watches and then reads the folder misses
  nothing. Each change is reduced to its path (a rename is both its places; a folder's path stands for all it holds, as
  one moved in comes alone); a whole write's temp and what the caller skips are passed over. The reader pulls batches,
  each as soon as something is pending: a path waiting untaken is told once however often it changed, so a fast reader
  sees each change and a slow one sees them folded, and the platform holds no time of its own (Orca's 75/100 ms cadence
  is a reader's choice). More paths pending than the caller's bound, or a system overflow, is told as lost, and the reader
  looks at everything again; the folder deleted or moved away ends the watch as gone and lets go of it first; a skip that
  throws, or a read the system refuses, ends it with its fault, for the reader to meet. On Windows two `FileSystemWatcher`s on the folder's true name
  (its case, its long name, its links followed): the tree, and the folder names beside it, watched first, since a watch
  of a folder tells nothing of its own rename. The folder is known by its identity (volume and file index), so the watch
  ends only when its path names another folder or none, and a look at it the system refuses ends it with the refusal
  (Fable's second look, design 56's `fable-watch.md`; the spike
  `spike-6`).
- **Sealing** (`Sealing`, `IKeeper`, `Keeper`, `ISystemSlot`, `Kept`, `SealResult`, `OpenResult`): one Daoris envelope
  on every system, as Chromium's `os_crypt` and ASP.NET's data protection make theirs: a mark, a version, the key's id,
  a random nonce, and the value in AES-256-GCM with its tag, the version, the key's id and the purpose (whole text, as
  UTF-8) bound in; a key's id is its own SHA-256's first 16 bytes, so a key and its id cannot part. A sealing tells why
  nothing was sealed (the key unavailable now, or no keeper on this system: never a key of Daoris's own to fall back
  to); an opening is the value, not ours (no mark, a version this build does not read, another key's id: entered again),
  damaged (altered, cut short, or opened for another purpose, which the tag cannot tell apart: entered again, and a
  fault) or unavailable (wait, ask nothing, overwrite nothing). The key is kept two ways at once in one keyring, either
  of which opens it, as LUKS keeps its key slots and BitLocker its protectors (owner 12-10: "DPAPI 不应该作为唯一路径 这只是
  windows的"): the system's protection for this user (DPAPI on Windows, the Keychain on macOS, the Secret Service on
  Linux), which opens it unattended, and a recovery code the owner keeps on paper (eight groups of four characters and a
  check group, a typo caught before any key is tried; HKDF-SHA256 with a salt, the key in AES-256-GCM, the key id and
  the slot's kind bound in). The keyring is made the first time the key is asked for, with both ways, its code given
  once for the layer above to show and have confirmed; keepers asking at once get one keyring. Each answer names the
  code the keyring holds by its id, so the layer above, keeping which id the owner confirmed, asks for a new code
  wherever the one held never reached the owner (the keyring made by a seal or by another process, a crash, two new
  codes at once). Asking never changes a keyring that is there: one the system will not open, or one not whole, is
  refused (`Kept.Refused`, with the hash of its bytes and whether waiting can help), since a refusal is no proof of loss
  (a domain user off the network opens it again once the domain is in reach). The owner's code opens it
  (`RecoverAsync`), and the system's way is made again, so no value is sealed again (where the system cannot make it
  again in this logon, the key opens for that keeper's life); a new code takes the old one's place
  (`NewRecoveryCodeAsync`); and, every way lost, starting over is the owner's act (`ReplaceAsync`, given the hash the
  owner was shown): a copy of only those bytes is set aside, then the new keyring written in their place, never in place
  of a keyring that opened at its last look; no copy is overwritten and nothing deleted, and each answer names what was
  set aside until the owner removes it. A keyring's making and changes take turns, on a lock file that goes with its
  holder; reading takes none. A sealing holds no key and asks on each act, so a key recovered or replaced in another run
  is followed at once. Above the platform: what the owner is shown and when it is asked again (the platform has no
  timer), whether a secret may be sealed before the code is confirmed, the record of the owner's consent, a fault told
  once a hash. One keeper (`Keeper`) keeps the keyring on every system, over the files and the system's slot
  (`ISystemSlot`), as a group stands on its place, in one file in a folder the layer above gives (this machine's, never
  roaming); a system gives only its slot (on Windows the key as a DPAPI blob for this user, `Dpapi`), and the stand-in a
  slot in memory (`MemorySlot`), so the layers above test on the keeper every system runs (Fable's looks, design 56's
  `fable-seal.md`, `fable-seal-2.md`, `fable-keeper.md`, `fable-keeper-2.md`, `fable-keeper-3.md`, Sol's design beside
  them, `comparison-keeper.md`; the spike `spike-7`; the reviews). Who may open a value is the vault's and the gate's,
  above.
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
4. Stopping (built): staged as above, after a reading of how mature systems stop (design 56's `references.md`) and
   Fable's answer on it; a crashing program ends at once rather than waiting on an error dialog.
5. Load (built): the machine's, a volume's, a tree's and a group's readings, each group a job of its own (design 56's
   `spike-5` measured an emptied job keeping its place, its totals and its starts). 5b. Caps (built): as above, after
   Fable's second look (design 56's `fable-load.md`), the spike measuring how a job's notice fires and arms again, how a
   nested rate shares its parent's, and how a hard rate holds a busy thread. 6. Watching (built): as above, the folding
   without a clock Fable's second look agreed to; the spike measured how a deleted, renamed or flooded folder is told.
   7. Sealing (built): as above, the envelope tested then over a keeper in memory and the Windows keeper against the
   system; the spike measured what DPAPI answers a blob it will not open and how creators racing to one name fare. The
   Host's DPAPI call left with it. 7b. The keyring (built): the key kept by the system and by a recovery code, designed
   again from a purpose brief by Fable and Sol after the owner's words, simplified at the owner's word ("简化一点就好": no
   passphrase and no key file until a system needs them, which come as new slot kinds). 7c. The keeper written once
   (built): the layer's whole reviews found the stand-in drifted from the Windows keeper, so its logic moved into the
   contract over the files and a system slot, held to checks the stand-in and Windows both run; a refused keyring is set
   aside as a copy in the keyring's turn rather than moved by the handle that read it, a move no other system has
   (Fable's third look); a new code waits until the system's slot opens to the very key.

Left out until a layer above needs it: a pseudo-terminal, a lesser user or sandbox for agents, networking, byte-range locks,
appends and access lists, per-process detail inside a tree, services and autostart, running through a shell.

Known limits of the files, from slice 1's reviews, each with no path in the design as it stands:
- A program outside Daoris that holds a file open without sharing deletes (a virus scanner, an indexer) or maps it as
  an image holds a whole write or a delete of it back: each waits it out for about a second (seen 12-09, twice in fifty
  runs; Git retries an unlink, Orca a tree delete), then is refused, a tree perhaps part gone. A denial that will not
  pass but cannot be told from such a hold (an access list that lets Daoris make the temp and not replace the file)
  costs that second too; a whole write over a read-only file or a folder, and a delete of a read-only file, are refused
  at once.
- A file name of more than about 217 characters cannot be written whole (its temp's name would pass 255).
- A temp left of `Report.txt` is cleared by the next write of `Report.txt`, not of `report.txt`.
- The plain replace that a volume without POSIX renames gets (one answering invalid parameter, not supported or invalid
  function, as Git for Windows falls back on), the plain delete such a volume gets (an entry's read-only flag cleared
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
  A relative path in a system's spelling (a tool's output, say) is split by the layer that reads it: `IPaths` reads
  absolute paths only. There the dead
  temp sweep cannot tell a live writer by share modes, so it brings a lock or the writer's id in the temp's name, and a
  whole write flushes the folder after its rename, best-effort, as atomicwrites and Orca do.

Known limits of a watch:
- On Windows a watched folder blocks renaming every folder above it (spike-6, case W5): whoever moves a worktree's parent
  ends its watches first. The stand-in does not imitate it, the contract promising no such refusal: a layer above that
  must meet it tests on Windows.
- A watch costs a handle and 64 KiB of the system's memory that is never paged, and one more handle for the folder names
  beside it; a folder at a volume's root has no such names to watch, and cannot be renamed anyway.
- A system overflow and a bound passed are told alike, as lost; the reader looks at everything either way. A read the
  system refuses while the folder is still there (its notices lost to it) ends the watch with the refusal: the reader
  watches again and looks at everything.
- A name in a whole write's temp form (`.{name}.{32 hex digits}.tmp`) is Daoris's own, a folder's as a file's: it is never
  told.
- A folder given through a link is watched where the link leads: the link renamed or removed leaves the watch on what
  it pointed at, until that is moved or deleted.
- A change made and undone before the reader takes it is still told: the reader looks and finds it as it was.

Known limits of the processes, from slice 2's reviews:
- A start elsewhere in the host that inherits every handle (`Process.Start`) during one of Daoris's starts can take a
  new program's pipe end and hold its output open after it ended, or the stop's helper's handle to a tree's job and keep
  that tree past a crash of the host until the program that start made ends or lets the handle go. Daoris starts its programs through the platform only.
- The job's "no process left" notice is the system's, which it does not promise to deliver under a flooded port; the
  end is also told when the job reads empty as the program ends, which Daoris looks at once. A descendant still ending
  then, and the job's notice dropped, leaves the end, and so the tree's and its group's disposal, untold for good though
  nothing runs: a caller that cannot wait bounds its own wait.
- A program that starts a child with CREATE_BREAKAWAY_FROM_JOB fails: no job grants breakaway, so nothing leaves its tree.
- The environment is exactly the one given: Windows adds no SystemRoot (libuv and Go do), without which a program
  cannot reach the network; the layer that builds an environment gives it.
- The stop's signal reaches the programs on a console only the tree shares: one detached, or on a console of its own
  or another's, gets only the kill at the grace, as does a tree with more than 1,024 processes on its console. A program
  that joins the tree's console between the helper's look and its signal gets the signal too, and may end: it goes to
  the whole console, the tree having no process group of its own (a group would miss what the tree starts in groups of
  its own). The helper's five-second bound, counted from the ask, cannot cut its start short, so a start that stalls (a
  lookup on a network path out of reach) holds the signal, and a tree's disposal, until the start returns; the kill
  still comes at the grace.
- A program that ends by itself with Daoris's kill code just as Daoris kills its tree is told killed.
- A tree's end, and so a group's disposal, waits for the system to end what was killed: a program stuck in a driver's
  wait that cannot be cut short holds it, and a caller that cannot wait bounds it.
- An ended program's memory is not all gone at once: Windows keeps a remainder of each (tens to hundreds of KiB), charged
  to its jobs, while the output it wrote is open to read, and lets it go soon after its tree is disposed. A program's
  console host counts among a tree's processes.
- On a machine with more than 64 logical processors, the machine's processor time and its busy share are those of the
  reading thread's primary processor group (`GetSystemTimes`); its processor count is every group's.
- A processor share is the system's hard rate, which lets a burst shorter than about a second run at full speed and
  holds what runs longer (half a processor held a busy thread to 0.53 of one over a second, let it 0.93 over 0.4 s).
- A memory ceiling's own notice is the system's, which Windows does not promise to deliver; a notice at the ceiling's
  value never fires, since the ceiling stops the memory first: a caller that must know sets a notice below it. A memory
  notice is weighed against the memory held when Daoris takes it from the port, so a spike let go before then is passed
  over, the notice armed again.
- A process cap counts programs and not their console hosts, which a reading counts (caps of two and three took two and
  three programs, read as four and six processes). A start in a group refused for a quota the system spent elsewhere is
  told as at a cap too.
- A notice from caps just replaced, queued before they were, is told only if the group still holds more than the notice
  set now; a ceiling's or a process cap's from just before may be told as the new caps'.
- A job's memory now and at peak is read with `JobObjectMemoryUsageInformation`, a class the system answers and the SDK
  lists only as reserved; were a later Windows to refuse it, a reading would fail rather than guess.
- A start holds its group and each group around it: starts under one outermost group run one at a time, and a group's
  kill and disposal wait for a start in progress in it or inside it.
- Daoris ends what it started, and only that (owner 12-09: what an agent deliberately puts outside Daoris "就不在daoris
  的周期内 这个得让使用者自己去决定怎么关闭"): what a program has a service of the system start for it (a scheduled
  task, a service, a COM server) is in none of Daoris's jobs, and the other programs on a console a tree's program joins
  are none of Daoris's to signal; their owner decides how they end.
- Another program of this user connecting to a new pipe in the instant before Daoris does makes that start fail; it
  reaches no data.
- A command line is at most 32,766 characters on Windows, 8,190 for a batch file (cmd.exe's own line); a longer input
  goes through the program's input.
- A batch file runs through cmd.exe, which sets ComSpec and PROMPT for what it runs when they were not given, cannot
  stand in a shared (UNC) folder, and reads a script's name with its `%` expanded: such a folder or name is refused.
  Its `%*` hands each argument on unchanged to a program it starts; its own `%~1` sees quotes doubled.

Known limits of sealing:
- Any program of this user can open the key, and with it every value: the boundary DPAPI, the Keychain and the Secret
  Service all have. One key makes that one step rather than one a value; a keeper holds the key it last opened in memory
  while its file is unchanged.
- A replace decides on the keeper's last look at the refused key: one that opens again in the instant after goes aside
  as the owner chose, whole. A value another run seals with the old key in that instant reads as not ours after, as
  every value sealed with it does. What is set aside is a copy the replace writes: the bytes the owner was shown, not
  the file's times; a replace cut short and asked again leaves two.
- Random nonces are safe for about 2^32 values a key; Daoris seals far fewer.
- DPAPI's key for a user with a roaming profile travels with the profile: a keyring copied to another of that user's
  machines opens there. The folder the key lives in never roams, so only a copy made on purpose does.
- A new keyring's file is flushed before its rename, the rename itself is not: a power loss in that moment can leave only
  its temp, which the next whole write of the keyring removes, and a value sealed with it in that moment reads as not ours.
- The recovery code opens the key wherever the keyring goes: whoever finds the paper and the file together has every
  value, as with every recovery code kept on paper. A new code makes the old one open this keyring no more, but a copy
  of the keyring made before (a backup) still opens with the old code, since the key never changes.
- A keyring put in place by hand while Daoris changes it may be written over: the owner changes the folder by hand with
  Daoris stopped. A file at the keyring's place is read whole, however large.
- A keyring set aside is restored by the owner (the file renamed to `keyring`). A value sealed with its key reads as not
  ours meanwhile; nothing tries the keyrings set aside or re-seals it.
- While the system refuses the key and the code is not given, nothing new can be sealed: the owner gives the code, waits,
  or starts over and enters every value again.
- No way but the system's opens the key unattended, so a machine whose system keeps nothing (a Linux without a keyring)
  waits for the passphrase or key file of a later slice.
