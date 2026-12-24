# 38: the Hal service (D24)

**Corrected (2026-12-19).** No agent's act is asked of Hal: its askers are Daoris's own services, and a maker's program acts for
itself inside the tree Hal started it in, known through its driver (D24). The first of the three rules (Its shape) and the busy
agent-hour of rows (The cost) describe a load that does not occur.

Layer 2 ([note 54](54-layers.md#what-is-built)) begins with the joint between the kernel and the platform: how every layer above reaches the
machine, through Hal as a service on the bus. Designed in design 58 from a purpose brief by two designers of
different families, the stronger asked once more with the evidence it lacked (the platform's tree walk and the
kernel's verbs).

## Its shape
- **One holder.** A consumer whose handle the surface attaches holds the platform: the Hal service. At its start it
  declares and joins two taking groups (note 40): `hal`, its acts (`file.*`, `group.*`, `proc.*`, `lease.*`,
  `watch.*`), and `hal.ends`, the kernel's broadcasts of consumers' ends, so an end never waits behind a long act. Every
  other layer asks through its own handle, a broadcast of Hal's kinds, so the gate judges the asker's whole chain before
  the service sees anything; the service carries the act out, checking only that what it names is valid.
- **Three rules.** An agent's act is always asked, one request each, reads included, so the gate judges each path, one
  inside a repository too. A change is always asked: write, folder, move, delete, start, stop, kill, save a service's
  whole writes and folders under its write lease. A service's own looks and writes (configuration's own files, its
  store) go through a lease, judged and recorded once at its open, its uses not recorded, ended by its holder, its
  holder's end or Daoris's stop (section 8).
- **Bytes are not acts.** A file's large content and a program's three streams travel as an attachment: a live object
  the kernel hands to the reader that takes its message, never writes, and disposes if its message ends before that
  reader takes it.
  Small reads come back inline. A program's start is the judged act; its bytes flow at their own pace.
- **Events** are messages from the service about the consumer the ask's `tell` names, or its asker: a program's end, a
  cap reached, a lease's or a watch's end. A watch is its own act, not a lease's use: its flood stays the platform's channel, handed beside its
  reply, a rescan its recovery.
- **Time is the kernel's.** Busy is an answer, "not before T", and the caller sends again as a timer. An act's
  deadline is the time by which the service must take it (D26): once taken, the act runs to its answer, the service
  renewing its take's lease on the kernel's clock (section 5). Its asker's withdrawal or end reaches the act through
  the kernel telling its taker; the service turns that into the platform's cancel.
- **A restart** begins with the kernel's note `kernel.opened` in the record. It tells a taken act interrupted and
  never hands it out again; the caller settles it by looking (a write's hash, a move's two ends). A start is never
  started again by the joint: the runtime decides. An act asked and not yet taken ends with its asker, whom the open
  ends with every consumer of the last run (D26), and never runs. Groups, trees, leases, watches and attachments are
  gone (section 9).

## Projects
- `Daoris.Hal.Protocol`, Hal's protocol (the message kinds, the calls, and what a reply brings beside it), references the kernel only;
  callers reference it and nothing else of Hal, as callers of `fuchsia.io`, Minix's `vfsif.h` or an AIDL interface
  depend on the definition alone.
- `Daoris.Hal.Service`, the Hal service, references the kernel, the platform's contract and the protocol; only the
  surface composes it, so only it is handed the platform.
- `Daoris.Hal` itself stays the platform's contract, knowing no kernel (D22); the service's tests are their own
  project, since a test project references only what its unit may.

## The cost
The rows and commits of each act are a test's (section 9). An act answered, a stat or a whole write, is six rows (the
ask and its decision, the take, the answer and its decision, the request's end) in three commits (the ask, Hal's read
that takes it, the acknowledgement with its answer): the answer is its caller's call's, so nothing of it is read or
written again (D26). A start and its end, a lease's life and a watch's life are each eight rows in four commits.
After the act come the event and its decision. The reader takes and acknowledges that event in memory.
A consumer's end is four rows (the verb, the
kernel's broadcast, and their decisions) in three commits up to Hal's acknowledgement of the broadcast: its take from
`hal.ends` and that acknowledgement write a row of the group's table of takes and no message; renewing a lease writes
nothing. A file's content and a program's bytes are never among them, though a start's environment is, in its act.
Two numbers were measured once, on 2026-12-12, and no test pins them. A row is about 107 bytes on disk: a temporary
case ran 1,000 stats of short paths through the service on a file, and the file's length once the record closed, over
the rows written, gave it; a longer path makes the rows that name it longer. A mix of 100 stats, 10 writes and a start,
eight at once, took 47 to 51 commits in six runs. One at a time takes 334.
Scheduling determines how many share a commit. A busy agent-hour (18,000 reads, each an act answered as a stat is, 1,800 writes, 180
starts) is then 120,240 rows, about 13 MB, in at most 60,120 commits. Five busy sessions write about 65 MB an hour before
retention. The record's period segments and the retention service (record readers, this layer) bound it.

## Slices
1. The kernel tells a taker its request ended without its answer.
2. The kernel's attachments.
3. The Hal service and its protocol: a stat, a whole write, a move, a delete, faults, busy as "not before".
4. The kernel's call: a request sent and its answer, or the kernel's word on it, awaited and matched by the kernel
   (seL4's `Call`, Zircon's `zx_channel_call`); a take hands its reader the request's cancel and its attachment.
5. The platform's delete takes a cancel token; the tree delete goes through the service, which carries out many acts
   at once, in order per path, how many its opener's to give (configuration will seed it).
6. Groups and starts, streams as attachments, the end and cap events, and each end reaching the programs.
7. Removed 2026-12-12 with what the system layers held beyond permissions (D24's note).
8. A service's own leases, and the watch, each its own act, handed beside its reply and reached by each end.
9. Restart checks, and the row budget measured (built: the service's last slice).

## 1. A taker told
A request taken and then ended without its answer (by its asker's withdrawal, or with its asker's end) is told to its
taker, `kernel.ended` about the consumer that took it, which the request records (D26), the notice's `Re` the request.
Its deadline no longer ends it once taken (D26), so a taker is never told `kernel.timed_out`. Before, a long act (a
tree delete, a start) ran on for no one. A taker that ended is told nothing; an asker that took its own request is told
as any other, its take a wait apart from its call (slice 4). A request not yet taken has no taker to tell, and no read
takes it once it ended.

## 2. Attachments
A handle sends a message with an attachment beside it (`Handle.SendAsync(message, attachment)`): a live object (a
stream, say), which the kernel keeps in memory only. It is given to the reader that takes the message, and to no
watching group's read, once the kernel's record holds the take (`Read.Attachment`), and an answer's
(`Handle.Acknowledge`'s) goes to its caller with the answer (slice 4). Its message has exactly one possible reader, the
consumer it is about or the one taking group that reads its kind (note 40), else the send is refused, and again at its
admission where it was held or scheduled; work for a group with no members waits with it for the group's next member. A
take the record refused leaves it the kernel's, and a take
given back returns it to the kernel for the next. Only a send that writes a message keeps one (a resend with a key
already used brings none). The kernel disposes one whose message ends first (refused, reaching no reader, a request
ended untaken, its reader ended)
and every one it holds when it stops, and goes on when one fails as it closes; a restart has none, so a reader whose
take brings none where its kind needs one refuses it. Unix sends a descriptor over a socket the same way (`SCM_RIGHTS`):
the right travels, never the bytes.

## 3. The Hal service and its protocol
- **Projects.** `src/Daoris.Hal.Protocol` references the kernel only; `src/Daoris.Hal.Service` references the kernel,
  the platform's contract and the protocol; `tests/Daoris.Hal.Service.Tests` runs the service over the platform's
  stand-ins and the kernel on an in-memory record with the fake clock. Two units hold the split: `hal-protocol` (the
  kernel) and `hal-service` (the kernel, the platform, the protocol), the tests under the service.
- **The acts.** Each is a request with a deadline, a broadcast of Hal's kinds that its group `hal` reads:
  `file.stat@1`, `file.write@1`, `file.folder@1`, `file.move@1`, `file.link@1`, `file.delete@1` (a file or an empty folder, or with
  `recursive`, a folder and all it holds). The subject and the attribute `path` are the path. A move or folder link adds `target`, a
  tree delete `recursive` as the text `true` (absent is false). A tree delete may supply the directory's
  `identity` from stat for one pass only. A replacement is refused as `Taken`. After a hold the caller
  must check the contents again before requesting another pass. The gate reads the attributes, and the service acts on the
  attributes alone, never on a body: it
  parses each path and acts on the parsed form, and refuses `BadName` one that does not parse or an attribute of
  another kind.
  A write's content is its attachment (a `Stream`); a write without one is refused `Other`.
- **The answers.** The service acknowledges its take with the answer, naming no one, and the kernel makes the answer
  about the asker, `re` the request:
  `hal.done@1` (a stat's entry in the body, its kind, length, time, link flag and a folder's resolved path and identity where available,
  an empty body where nothing is), or `hal.fault@1` with the attribute `fault` (the platform's kind: NotFound,
  Taken, Denied, Busy, NoSpace, BadName, Other; a start's besides, section 6) and a one-line reason as its text. A kind
  the service does not know is answered `Other`. One act's failure is its own; the service goes on.
- **Busy** is that fault: the caller sends the act again as a timer (`Due`) at the time it chooses; the service and
  the platform decide no time. A timer the gate refuses when it fires, or one no one reads, is told to its sender as
  refused (the kernel's rule for any timer, and for a held message released to no reader).
- **The service** reads what its groups read in read order, through its handle, and carries out several acts at once
  (section 5): each read takes its act (the take hands it the act's attachment and a token that fires for each cause
  `Read.Ended` names, which bounds a whole write, its content's copy included, and a delete); it acts, then acknowledges
  the take with its answer. It carries out only its take of a request (`Read.Request`): anything else it reads, a
  watching group's read of an act among them, it only acknowledges.
- **The calls** (`HalClient`) are each one call of the caller's own handle (`Handle.CallAsync`, slice 4) and return its
  outcome: done (with what the answer carries: a stat's entry, or section 6's), the service's fault, or what the kernel
  said first (refused by the gate or its ask, or read by no group; timed out, ended, interrupted). The kernel gives the
  service's answer to its
  call, so a caller needs no loop; a call's token withdraws the act. An answer it
  cannot read (another kind, a body that does not parse) ends its call `Other`. A call cut by a restart ends
  `Interrupted` as its run's kernel stops; its act, taken, is interrupted, and one not yet taken ends with its caller
  at the next open and never runs (section 9). Paths cross as text: the protocol does not reference the platform.

## 4. The kernel's call
A handle's call is matched by the kernel (design 59), as seL4's `Call`, Zircon's `zx_channel_call` and QNX's reply to a
`rcvid` match theirs: registered at the send's step, and given the answer or the kernel's word about its caller as
that is written, which no read then takes; the loop completes it once the batch is in the record (`36-microkernel.md`).
A send refused at once (denied, read by no one, a key already used) completes at once. A request's take (a read,
`Handle.ReadAsync`) hands its reader the attachment and a token that fires for each cause `Read.Ended` names; the
reader's own answer ends it without firing. A caller's cancel steps the caller's own `kernel.withdraw`, which its rules
must allow (the charter's or configuration's to give), or the call goes on, to its answer once taken, else to its
deadline; carried out, the call ends `kernel.ended` and the taker's token fires, so an asker that took its own request
has its act stopped too. The record gains nothing, and the call costs no commit of its own (section 9); a crash leaves
the answer in the record, read by no one: its caller ended with the run.

## 5. Many acts at once
The service carries out at most a number of acts at once that its opener gives (configuration will seed it; below one
is refused), as a server sets how many calls it serves (QNX's thread pool, Binder's 15 threads, Windows RPC's
`MaxCalls`): it is its group's limit (note 40), so the kernel hands it no more takes than that, and it keeps no count of
its own. Order is kept per place, as Binder keeps it per object and QNX per attribute structure: two acts overlap where
a path of one is the other's or under it (a move's source and target both count, compared as the platform's path
values), or a name of one is the other's or under it (section 6), and an act starts only once every earlier act it
overlaps has finished, so acts on other paths run side by side. A request is taken as it is read, so its deadline no
longer runs while it waits its turn, and from its read to its answer the service renews its take's lease at half its
groups' lease length, which its opener gives (`HalService.OpenAsync`), on the kernel's clock, which its opener gives it
beside the handle, each renewal once the last is in and one the record refused with its batch asked again at once: a
lease that lapsed would interrupt it. One whose request ended while it waited (its
token fired) never runs: its take is only acknowledged. A tree delete
is the platform's own walk (D24's second rejection), which reads the take's token before each entry, so a request's
end stops it between entries, the tree perhaps part gone. An act waiting on an earlier one holds its place: acts queued
behind a long one on their path can fill every place, and the rest wait. One act's failure is its own; when its reads
end, the service waits for the acts in flight, then ends all it holds (sections 6 and 8).

## 6. Groups and programs
- **Names and order.** The caller supplies the full group name. A top-level name has one component.
  A nested name appends a slash and exactly one component to its immediate parent, as in
  `session/launch`. Components are nonempty. A leading `~` belongs to Hal in every component.
  Hal names a tree, lease or watch with `~` and its request's sequence number. A grouped tree
  carries the group's name too, as in `session/launch/~5140`. A caller can use `5140` even when
  an ungrouped start is about to claim `~5140`.
  Section 5 orders acts whose names coincide or one lies under the other. An open reaches both its new
  name and its parent, a start its group or its generated tree name when ungrouped. An end therefore waits for an earlier open or start through
  acceptance or rejection of its answer. A program's act never overlaps a file's.
- **The acts**, each a request with a deadline that Hal's group `hal` reads, whose subject is the name it acts on (`hal`
  where it acts in the machine's place, a start's its program); an attribute of another kind than the act reads is
  refused `BadName`.
  `tell`, a consumer's id, makes an act's events about the consumer the asker names, which a rule reading `msg.tell` on
  the ask limits:
  - `group.open@1` requires `group`. A malformed name or a mismatch with `in` answers `BadName`.
    A held or barred group name answers `Taken`.
    Optional attributes are `in` (the parent, absent for the machine's place), `tell`, `memory_notice`,
    `processors` and `processes`. Done carries `{group, caps}`, the caps as the platform holds them.
  - `group.cap@1`: `group` and the three caps, the whole set replacing the last; an invalid cap (at or below zero, a
    count that is no whole number) is `BadName`. Done: the caps as held.
  - Each names its `group`. `group.stop@1` asks every program in the group and its groups to stop.
    `group.kill@1` ends them and the group goes on. `group.end@1` never answers `NotFound`. It answers done
    for an absent name or after [successful disposal](37-platform.md#the-parts), barring the name for
    this Hal's lifetime in either case. Done carries the group's final usage, or null if
    already absent. A generated name answers `BadName` even when unheld.
    A failed end keeps the group for another end and starts are refused as `GroupEnded`.
  - `proc.load@1` has no reach. Hal takes the named groups' handles under the table lock,
    skipping missing or releasing groups. Outside that lock it reads each group's current
    and peak committed bytes, processor time and process count, and whether that is only part of it. A start can delay its
    group's reading while unrelated releases proceed. Hal then reads the machine's total
    and available bytes, cumulative busy and total processor times and processor count,
    and stamps the reading with the monotonic clock. Include the accepted program trees still
    running and the last fifty exits in this Hal, newest exit first. Give the program name,
    tree, process id, start, and where available the end time, kind and exit code. The accepted
    start and the same exit observation that sends `proc.ended@1` maintain this list.
    The [measurements](37-platform.md#the-parts) travel together beside done. Both
    bodies stay empty. Only a platform without a load port answers done without a reading.
  - `proc.start@1`: its subject and `program` the program as the platform takes it (a bare name found on the
    environment's PATH, or a path in the system's spelling); `args` (a list of texts), `cwd` (a path, as a file act's),
    `env` (a list of `NAME=value` texts, as a process's environment block, which the service splits at the first `=`),
    `group` (absent: the machine's place), `tell` and `site` (absent: this system; at a
    [site](102-execution.md) every part is in its spelling). `program` crosses as written, in the system's spelling, while `cwd`,
    as every path, is parsed to its printed form. Done: `{tree, pid}`, and beside the reply the program's streams
    (`ProgramStreams`).
  - `proc.stop@1` asks a program to stop, `proc.kill@1` ends it: `tree`. A tree that ended is forgotten: `NotFound`.
  - `proc.environment@1`: the platform's required variables and the comparison for their names in the body.
    Callers [assemble the environment](73-ports.md) before a start. The service adds nothing. With `site`, the
    environment that site gives its owner, its home and the folders both systems reach, read once and
    `again` on request. Cancelling the caller releases its service slot immediately. Other callers can still use the
    shared reading until the platform completes it or ends the probe at its deadline.
  - `proc.sites@1`: this system's name and the [sites](102-execution.md) beside it, an empty list where there are none.
  - A start the platform refuses answers its kind (`NotRunnable`, `NoWorkingFolder`, `Unrepresentable`, `GroupEnded`,
    `AtCap`, `System`), which the protocol's faults hold after the files' seven and before the kernel's words, the client
    reading each by its name; `AtCap` is sent again by its caller as a timer, as `Busy` is. Other acts that
    require an existing group or tree answer `NotFound` for an unknown name.
    A group that ended with the group around it keeps its name until its own end or its opener's, and an open or a start
    in it answers `GroupEnded`.
- **Events**, Hal's own messages, so judged and kept by the record (one refused is a row all the same, and the service
  goes on):
  - `proc.ended@1` about the start's `tell` (absent: the asker): `tree`, `end` (`Finished`, `Stopped`, `Killed`),
    `code`, `program`, `for` (the starter); its `Re` the start. Its tree's exit is awaited only once the kernel accepted
    the start's answer, so the record holds a start's done before its end, and a start whose answer was refused tells no
    end. An answer accepted in the batch that ends its caller has its streams dropped by the kernel: the tree ends, and
    its end is told.
    It carries no key: one wait for the exit sends it once, and the kernel would keep a key for ever.
  - `group.reached@1` about the open's `tell` (absent: the asker): `group`, `cap` (`MemoryNotice`, `Processes`),
    `for`; its `Re` the open. It ends and slows nothing: slowing is the hearer's `group.cap@1`.
- **Streams.** Bytes flow straight between the caller and the platform; the service copies none. Disposing the streams
  releases the tree, disposed once, which kills it where it still runs; an ended tree is kept until its caller lets go.
  The protocol references the kernel only, so the service hands the streams what releases the tree. A caller's handle
  disposed before the answer leaves the streams, with the answer, to its consumer's next handle to read; the consumer's
  end ends the program.
- **The table.** Each entry holds the group, tree, lease or watch (section 8) and its consumer. An end,
  stream disposal, a consumer sweep, a rejected answer and shutdown share a release in flight. The table holds the group
  through disposal even if the caller withdraws the end. Only success replaces the entry with a barred
  name. An accepted tree leaves at exit, a lease or watch on release.
- **Each end reaches the programs.** A tree never outlives the Hal that started it.
  - A consumer ends: the kernel broadcasts `kernel.consumer.ended` (attribute `consumer`), which Hal's own group
    `hal.ends` reads, apart from its acts, so an end never waits behind them. The service's reader handles such a
    broadcast itself once it takes it, waiting on no act (only a message with no sender, of that kind, carrying
    `consumer`). Hal starts releasing that consumer's entries off the reader, renews the take while the sweep
    runs and acknowledges it after the attempts finish. A failed release stays in the table for retry.
  - A start is always answered. When Hal's own handle is disposed, each act it took is interrupted (D26), its asker told
    `kernel.interrupted`, never handed to another, and the take's token fires; a start does not read the token: the
    kernel refuses its answer and disposes its streams, which releases the tree. The tree is held before the answer, so a
    consumer's end or the stop still reaches it; once the answer is sent, the act is told whether it was accepted (an
    acknowledgement that throws counts as rejection). The tree name stays hidden until acceptance, even
    when stream disposal starts first. A rejected open ends its group. For a rejected start,
    Hal registers tree cleanup before the next overlapping act and tells no exit. A stop or
    kill by that tree's name answers `NotFound` even while cleanup is pending. The group end waits for
    that cleanup alongside the kill under [one deadline](37-platform.md#the-parts). A whole write, its
    content's copy included, and a delete are bounded by the take's token, and one it
    cut answers `Busy`, cut before it finished, and sending it again finishes it: a cut whole write changes nothing
    (`IFiles.WriteWholeAsync`, `37-platform.md`), and a cut tree delete may have removed part of the tree, sending it
    again deleting what is there then. The kernel refuses that answer where the request truly ended; a start is not
    cancelled, and a start whose request ended has its answer refused and its streams dropped by the kernel.
  - Once reads end, Hal waits for its acts and drains the table, including nested groups, trees and failed
    releases. It tells no end. If any release still fails, `HalService.RunAsync` faults. If Daoris dies,
    Windows closes the last handles on the [tree and group jobs](37-platform.md#the-parts).
- **Stopping.** The caller chooses the grace between `proc.stop@1` and `proc.kill@1` (D23).
  A group's `IGroup.RequestStop` reaches the trees it holds. The consumer's end is the backstop.

## 8. A service's own leases, and the watch
A service reads and writes its own files (configuration's, its store's) too often to ask each, and hears a folder's
changes as they come. Two acts, each judged and recorded once, hand their asker a live object beside the reply, as a
start hands streams; Hal holds each in section 6's table under its opener, so each end there reaches it.
- **The acts**, each a request with a deadline that Hal's group `hal` reads, its subject and `path` the folder, and
  `tell`; an attribute of another kind than the act reads is refused `BadName`:
  - `lease.repository@1` opens a repository at the named folder. The caller reads objects through
    the returned repository handle for the lifetime of this lease. See [the Git package](140-packages.md).
  - `lease.open@1`: `write` the text `true` (absent: the lease only looks; another `BadName`). The folder need not be
    there: a first run makes it through the lease; a file there is `Taken`. Done carries an empty body and the
    lease (`ILease`) beside it. Section 6 generates its name from the open's seq.
  - `watch.open@1`: `most`, a whole number, one or more: how many changes may wait untaken before one rescan. Done:
    an empty body, its name generated as a lease's, and beside the reply the watch (`FolderWatch`). A folder not there is
    `NotFound`, a file `Taken`.
- **The uses.** A write lease can also create a temporary file exclusively with `TryHoldAsync`. An occupied path
  returns no hold. Readers can identify the owner until the caller disposes the hold and removes its file.
  A lease reads whole files, opens one for several parts with `OpenReadAsync` or fills a caller's buffer from a byte offset with `ReadRangeAsync`.
  A file opened so is its reader's to dispose, also where the lease ends first ([note 181](181-long-files-in-wsl-and-on-a-share.md)).
  Only a lease's stat tells when the system last changed a file and the time by the same clock ([note 183](183-many-files-at-once.md)).
  A listing can stop after a caller-supplied number of entries.
  It looks at and lists, and under `write` writes whole files and makes folders, each at a path
  relative to its folder (empty: the folder) joined by the platform's path, which refuses a rooted path and `..`: no
  use names a place outside. A use is its holder's own call into the platform: no handle, no row, no clock, beside the
  service's ordered acts and not in their order, the platform's promises holding there (a whole write lands as one
  step). A use refused throws `HalFault` with the fault a call answers: `BadName` for a path that leaves the folder,
  `Denied` for a change on a lease that only looks, `Ended` once the lease ended, else the platform's kind. Moves and
  deletes stay asked acts.
- **The watch** is the platform's channel mapped as its holder reads it (a path to look at again, or a folder to look
  at whole, a rescan, each relative to the watched folder as a lease's paths are, empty for the folder itself): one
  reader, no pump and no second buffer, so `most` stays the one bound, and no change is a row.
- **Events**, Hal's own messages about the open's `tell` (absent: the opener), their `Re` the open: `lease.ended@1`
  and `watch.ended@1`, with `lease` or `watch` (the name), `path`, `for` (the opener) and `end` (`LetGo`, `HolderEnded`,
  `Failed`), for `Failed` the platform's reason as text. One refused is a row all the same: eight rows a lease's life,
  its open and its end (section 9).
- **Each end reaches them.**
  - Its holder lets go: disposing the lease or the watch ends it, told `LetGo`.
  - Its holder ends: the table's sweep ends what that consumer opened, told `HolderEnded`.
  - The platform ends a watch (its folder gone): its end is told `Failed` once its one reader reads to it, since nothing
    reads for it, and its changes finish; one let go before that is told `LetGo`.
  - Daoris stops: the table's drain ends them all, waits for one already ending until it is released, and tells no end.
  - An ended lease refuses every later use, while a use in flight finishes; an ended watch's changes finish.
  - As a start: held before the answer, its end told only once the open's answer was accepted, so the record holds the
    done before the end; one whose answer reached no one is forgotten untold.
- **Left out:** ending another's lease by name (when configuration changes a rule), expiry and renewal, streamed writes,
  moves and deletes under a lease, links in a leased folder that lead out, and anything across a restart (a holder opens
  again).

## 9. The restart, and the rows measured
A stop and a crash leave the same record, and the next open reads it back; what was missing was where each run began.
- **Where a run began.** The kernel's open first writes its own broadcast, `kernel.opened` (no sender, judged by no
  rule, read by any group that reads its kind). A reader then needs one rule: a start, lease or watch answered done
  before the latest
  `kernel.opened`, with no end whose `Re` it is, was cut. Hal writes no ends at its open and no marker of its own (D20's
  note).
- **The restart as it is**, checked at the service. The open ends every consumer of the last run (D26), the old Hal,
  its callers and their helpers alike, and this run's are made afresh: Hal's declares its groups again and joins them.
  An act taken and not answered is closed at the open, recorded `interrupted`, its asker told `kernel.interrupted` in
  the record; it is never handed out again, so the platform saw it once. An act asked and not yet taken ends with its
  asker and never runs: it is in Hal's group no more, so the new service never reads it. So nothing a run asked of the
  platform is carried out in another, and a start is never started again. The new Hal starts with an empty
  table and no barred names. Section 6 applies to an end naming a group from the previous Hal. A lease still held
  refuses `Ended`, ended by the old run's drain as by a stop: the stop case checks that, not the restart's.
- **A record that refuses.** A batch the record refuses is undone and its senders told; the kernel's own tick then waits
  no less than the retry span `Microkernel.Open` requires of its opener (no default: configuration will seed it) until a
  batch is written, while a handle's send is still tried at once (D20's note). Since every step first settles what has
  fallen due, an overdue timer is tried once a span by that tick, and in the batch of any send between, which is tried
  anyway, so it adds no write.
- **The rows measured** (the cost, above): one test runs each act alone through a record that counts the rows and the
  commits it writes, then the mix. The mix's rows are the sum of its acts' (nothing grows with a session); its commits
  are not asserted. Afterwards the three queues the kernel reads back at its open are empty: no open request, no take
  or given-back message of a group's, no message waiting. The bytes a row and the mix's commits were measured once, as
  the cost says.
- **Left out:** telling the window the record is failing (the surface's), time per act (the machine's), listing what was
  cut (the record readers'), retention and segments, and opening leases and watches again (their holders').
