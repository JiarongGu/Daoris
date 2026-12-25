# 38: the Hal service (D24)

Hal is the machine as Daoris's services see it: files, programs, leases on folders and the changes in them. One service
holds the platform, and every layer above asks it over the kernel's bus. An agent asks Hal for nothing: a maker's program
acts for itself inside the tree Hal started it in, known through its driver (D24).

This note is the contract of two packages. `Daoris.Hal.Protocol` is for whoever asks. `Daoris.Hal.Service` attaches a platform to a
kernel. What a call hands back is in `Daoris.Hal.Calls`. Layer 2 ([note 54](54-layers.md#what-is-built)) begins here. Two designers
of different families drew it in design 58 from a purpose brief, the stronger asked once more with the evidence it lacked.

## Use it in another host

Reference `Daoris.Hal.Service` and a platform, on Windows `Daoris.Hal.Windows`. This program runs one command in a group and says what
the group used:

```csharp
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;

var platform = new WindowsPlatform();
if (platform.Enter(args) is { } code) return code;   // first: this same program is started again for a moment to pass on an ask

var (clock, lease) = (TimeProvider.System, TimeSpan.FromSeconds(30));
var notes = new Service("notes", [], [], []);        // a service of yours, which publishes and answers nothing here
using var store = new SqliteStore("record.db");
var kernel = Microkernel.Open(store, clock, Charter.Of([HalService.Member, notes]), retry: TimeSpan.FromMilliseconds(100), lease);
var service = await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), platform.Files, platform.Processes, platform.Load, many: 4, lease, clock,
    repositories: platform.Repositories, person: () => platform.ProgramEnvironment);
var serving = service.RunAsync();

var me = kernel.Attach(kernel.Members[1]);
var hal = new HalClient(me);
DateTimeOffset Soon() => clock.GetUtcNow() + lease;  // by when Hal has to have taken the act

(await hal.OpenGroupAsync("checks", Soon())).Check();
var variables = (await hal.EnvironmentAsync(Soon())).Required().Start();  // a caller's own variables go in here
var git = (await hal.StartAsync("git", ["--version"], Environment.CurrentDirectory.Replace('\\', '/'), variables, ProgramGrace.WhenAsked, Soon(), group: "checks")).Required();
using (var streams = git.Streams!)
{
    streams.Input.Close();
    var error = new StreamReader(streams.Error).ReadToEndAsync();      // both, or a full pipe holds the program up
    Console.Write(await new StreamReader(streams.Output).ReadToEndAsync() + await error);
    while ((await me.ReadAsync())!.Message.Message is var told && (told.Kind != HalProtocol.ProcEnded || told.Subject != git.Tree)) { }
}
var used = (await hal.EndGroupAsync("checks", Soon())).OrThrow();      // whatever still runs gets its grace, then is killed
Console.WriteLine($"{used!.MemoryPeak >> 20} MiB at most");

await me.DisposeAsync();
await kernel.DisposeAsync();
await serving;                                       // Hal ends all it still holds
return 0;
```

To stop a program, let go of its streams or end its group. There is no act that only asks or only kills: each start says how long
its program is given ([section 6](#6-groups-and-programs)). A service that runs programs one at a time to their end uses
[ProgramCalls](../../src/Daoris.Hal.Protocol/ProgramCalls.cs), as [the repositories](146-repositories.md) do. An extension inside
Daoris is handed its handle and opens neither a kernel nor Hal ([note 100](100-plugin-services.md)).

## Its shape
- **One holder.** A consumer whose handle the surface attaches holds the platform: the Hal service. At its start it
  declares and joins four taking groups (note 40). `hal.folders` reads `file.*`. `hal.leases` reads `lease.*` and
  `watch.*`. `hal.programs` reads `group.open@1` and `proc.*`. `hal.ends` reads `group.end@1` and the kernel's broadcasts of consumers' ends, so an end never waits behind a long act
  or takes one's place. Every other layer asks through its own handle, a broadcast of Hal's kinds, so the gate judges the asker's
  whole chain before the service sees anything; the service carries the act out, checking only that what it names is valid.
- **Asked or leased.** A folder made, a link, a move, a delete and a start are each asked, judged and recorded. A service's own
  looks and whole writes (configuration's own files, its store) go through a lease, judged and recorded once at its open, its uses
  not recorded, ended by its holder, its holder's end or Daoris's stop (section 8).
- **Bytes are not acts.** A program's three streams, a lease and a watch travel as an attachment: a live object
  the kernel hands to the reader that takes its message, never writes, and disposes if its message ends before that
  reader takes it. A program's start is the judged act; its bytes flow at their own pace.
- **Events** are messages from the service about the consumer that asked, or the one a start's `tell` names: a program's end, a
  lease's or a watch's end. A watch is its own act, not a lease's use: its flood stays the platform's channel, handed beside its
  reply, a rescan its recovery.
- **Time is the kernel's.** Busy is an answer, "not before T", and the caller sends again as a timer. An act's
  deadline is the time by which the service must take it (D26): once taken, the act runs to its answer, the service
  renewing its take's lease on the kernel's clock (section 5). Its asker's withdrawal or end reaches the act through
  the kernel telling its taker; the service turns that into the platform's cancel.
- **A restart** begins with the kernel's note `kernel.opened` in the record. It tells a taken act interrupted and
  never hands it out again; the caller settles it by looking (a move's two ends). A start is never
  started again by the joint: the runtime decides. An act asked and not yet taken ends with its asker, whom the open
  ends with every consumer of the last run (D26), and never runs. Groups, trees, leases, watches and attachments are
  gone (section 9).

## Projects
- `Daoris.Hal.Calls`, what a caller holds (streams, leases, watches, an environment, how a call came out), references nothing. A driver
  can hold these and start nothing itself.
- `Daoris.Hal.Protocol`, the message kinds and the calls, references the kernel and Hal.Calls. A service that asks references it and
  nothing else of Hal, as callers of `fuchsia.io`, Minix's `vfsif.h` or an AIDL interface depend on the definition alone.
- `Daoris.Hal.Service`, the Hal service, references the kernel, the platform's contract and the protocol. Whoever opens the kernel
  composes it with a platform: the host, or the service's own tests.
- `Daoris.Hal` itself stays the platform's contract, knowing no kernel (D22). `tests/Daoris.Hal.Service.Tests` runs the
  service over the platform's stand-ins and the kernel on an in-memory record with the fake clock.

## The cost
The rows and commits of each act are a test's (section 9). An act answered, a stat or a folder made, is six rows (the
ask and its decision, the take, the answer and its decision, the request's end) in three commits (the ask, Hal's read
that takes it, the acknowledgement with its answer): the answer is its caller's call's, so nothing of it is read or
written again (D26). A start and its end, a lease's life and a watch's life are each eight rows in four commits.
After the act come the event and its decision. The reader takes and acknowledges that event in memory.
A consumer's end is four rows (the verb, the
kernel's broadcast, and their decisions) in three commits up to Hal's acknowledgement of the broadcast: its take from
`hal.ends` and that acknowledgement write a row of the group's table of takes and no message; renewing a lease writes
nothing. What a lease reads and writes and a program's bytes are never among them, though a start's environment is, in its act
and in the answer it was built from. So the local record holds what a variable holds, the password in a proxy's address included.
Two numbers were measured once, on 2026-12-12, and no test pins them. A row is about 107 bytes on disk: a temporary
case ran 1,000 stats of short paths through the service on a file, and the file's length once the record closed, over
the rows written, gave it; a longer path makes the rows that name it longer. A mix of 100 stats, 10 whole writes (an act of
their own then) and a start, eight at once, took 47 to 51 commits in six runs. One at a time takes 334.
Scheduling determines how many share a commit. The record's period segments and the retention service (record readers, this
layer) bound its growth.

## Slices
As they were built. An act for whole writes, limits on a group and the acts that asked or killed by name have left since
([note 213](213-documents-that-hold.md)).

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
- **The acts.** Each is a request with a deadline, a broadcast of Hal's kinds that its groups read:
  `file.stat@1`, `file.folder@1`, `file.move@1`, `file.link@1`, `file.delete@1` (a file or an empty folder, or with
  `recursive`, a folder and all it holds). Contents are read and written through a lease ([section 8](#8-a-services-own-leases-and-the-watch)).
  The subject and the attribute `path` are the path. A move or folder link adds `target`, a
  tree delete `recursive` as the text `true` (absent is false). A tree delete may supply the directory's
  `identity` from stat for one pass only. A replacement is refused as `Taken`. After a hold the caller
  must check the contents again before requesting another pass. The gate reads the attributes, and the service acts on the
  attributes alone, never on a body: it
  parses each path and acts on the parsed form, and refuses `BadName` one that does not parse or an attribute of
  another kind.
- **The answers.** The service acknowledges its take with the answer, naming no one, and the kernel makes the answer
  about the asker, `re` the request:
  `hal.done@1` (a stat's entry in the body, its kind, length, time, link flag and a folder's resolved path and identity where available,
  an empty body where nothing is), or `hal.fault@1` with the attribute `fault` (the platform's kind: `NotFound`,
  `Taken`, `Denied`, `Busy`, `NoSpace`, `BadName`, `Other`; a start's besides, section 6) and a one-line reason as its text. An unknown
  kind its groups read, such as another `file.` one, is answered `Other`. Another `group.` kind is read by no group, which the
  kernel says. One act's failure is its own; the service goes on.
- **Busy** is that fault: the caller sends the act again as a timer (`Due`) at the time it chooses; the service and
  the platform decide no time. A timer the gate refuses when it fires, or one no one reads, is told to its sender as
  refused (the kernel's rule for any timer, and for a held message released to no reader).
- **The service** reads what its groups read in read order, through its handle, and carries out several acts at once
  (section 5): each read takes its act (the take hands it the act's attachment and a token that fires for each cause
  `Read.Ended` names, which bounds a tree delete and the wait for a site); it acts, then acknowledges
  the take with its answer. It carries out only its take of a request (`Read.Request`): anything else it reads, a
  watching group's read of an act among them, it only acknowledges.
- **The calls** (`HalClient`) are each one call of the caller's own handle (`Handle.CallAsync`, slice 4) and return its
  outcome: done (with what the answer carries: a stat's entry, or section 6's), the service's fault, or what the kernel
  said first: `Refused` by the gate or its ask, or read by no group, `TimedOut`, `Ended`, `Interrupted`. The kernel gives the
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
The service carries out at most a number of file acts, as many lease and watch acts, and as many program acts, at once that its opener gives (configuration will seed it; below one
is refused), as a server sets how many calls it serves (QNX's thread pool, Binder's 15 threads, Windows RPC's
`MaxCalls`): it is the limit of each of the three groups (note 40), so the kernel hands it no more takes than that, and it keeps
no count of its own. A folder on a share that sleeps holds its place until the system answers. The three are apart so that such
folders keep no program from starting ([note 210](210-a-moment-of-trouble.md#a-slow-start-holds-up-nobody-else)). Order is kept per place, as Binder keeps it per object and QNX per attribute structure: two acts overlap where
a path of one is the other's or under it (both ends of a move or a link count, compared as the platform's path
values), or where they name one group (section 6), and an act starts only once every earlier act it
overlaps has finished, so acts on other paths and in other groups run side by side. A request is taken as it is read, so its deadline no
longer runs while it waits its turn, and from its read to its answer the service renews its take's lease at half its
groups' lease length, which its opener gives (`HalService.OpenAsync`), on the kernel's clock, which its opener gives it
beside the handle, each renewal once the last is in and one the record refused with its batch asked again at once: a
lease that lapsed would interrupt it. One whose request ended while it waited (its
token fired) never runs: its take is only acknowledged. A tree delete
is the platform's own walk (D24's second rejection), which reads the take's token before each entry, so a request's
end stops it between entries, the tree perhaps part gone. An act waiting on an earlier one holds its place: acts queued
behind a long one on their path can fill every place of their group, and the rest of it wait. One act's failure is its own; when its reads
end, the service waits for the acts in flight, then ends all it holds (sections 6 and 8).

## 6. Groups and programs
- **Names and order.** The caller names a group. The name is not empty, holds no `/` and does not begin with `~`, else it is `BadName`.
  Groups do not nest. Hal names a tree, lease or watch with `~` and its request's sequence number. A grouped tree
  carries the group's name too, as in `checks/~5140`, so a caller can name a group `5140` even when
  an ungrouped start is about to claim `~5140`.
  Section 5 orders the acts on one group: its open, the starts in it and its end. The end waits for what was asked of the group before
  it, through the acceptance or rejection of each answer, and nothing waits for the end: the table refuses what comes after it at once.
  A start alone reaches no name, and a program's act never overlaps a file's.
- **The acts**, each a request with a deadline whose subject is the name it acts on (`hal`
  where it acts in the machine's place, a start's its program); an attribute of another kind than the act reads is
  refused `BadName`:
  - `group.open@1`: `group`. Done has an empty body. A name held or barred answers `Taken`. A group limits nothing: how much may run is
    [the scheduler's](176-sharing-a-machine.md) to decide before a start.
  - `group.end@1`: `group`. Every program in it is given its starter's grace, all at once, and what still runs is
    killed and proved gone. It never answers `NotFound`: it answers done
    for an absent name or after [successful disposal](37-platform.md#the-parts), barring the name for
    this Hal's lifetime in either case. Done carries the group's final usage, or null if
    already absent. A failed end keeps the group for another end and starts are refused as `GroupEnded`.
  - `proc.load@1` has no reach. The names of the groups to read travel beside it. Hal takes their handles under the table lock,
    passing over a name it does not hold. A group still ending is read until its last program is gone. Outside that lock it reads each group's current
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
    `after_input` and `after_ask` (its grace, below), `group` (absent: alone), `tell` (a consumer's id, whom its end is told instead of
    the asker, which a rule reading `msg.tell` on the ask limits), `tag` (a text of the caller's that its end carries back, so that even an
    immediate exit can be matched) and `site` (absent: this system; at a
    [site](102-execution.md) every part is in its spelling). `program` crosses as written, in the system's spelling, while `cwd`,
    as every path, is parsed to its printed form. Done: `{tree, pid}`, and beside the reply the program's streams
    (`ProgramStreams`).
  - `proc.environment@1`: what the person's own programs find on this system, [read anew at each asking](211-programs-as-in-direct-use.md),
    with what the system needs over it, `Needed` to name the latter, and the comparison for the names, in the body. A service opened
    without `person` answers what the system needs alone. Callers [assemble the environment](73-ports.md) before a start, to which
    the service adds nothing. With `site`, the
    environment that site gives its owner, its home and the folders both systems reach, read once and
    `again` on request. Cancelling the caller releases its service slot immediately. Other callers can still use the
    shared reading until the platform completes it or ends the probe at its deadline.
  - `proc.sites@1`: this system's name and the [sites](102-execution.md) beside it, an empty list where there are none.
  - A start the platform refuses answers its kind (`NotFound`, `Denied`, `NotRunnable`, `NoWorkingFolder`, `Unrepresentable`, `GroupEnded`,
    `System`), the client reading each by its name. A start in a group Hal does not hold answers `NotFound`.
- **The grace.** Each start gives two spans in whole milliseconds: `after_input`, how long the program has to finish once its input
  has ended, and then `after_ask`, how long it has after the system's ask to stop. Only the starter knows which of the two its program
  heeds, so a start without either is refused `BadName`; both may be zero, which kills at once. `ProgramGrace.AtInputsEnd` is
  for a program that finishes when no more input can come, as an agent's does. `ProgramGrace.WhenAsked` is for one that works on whatever
  its input does, as Git or a check does. The two are never sent together, and nobody waits after an ask that could not go out.
  Whoever ends the program, its streams let go, its group's end, its starter's end or Daoris's stop, it is given that grace once and then
  killed within [one deadline](37-platform.md#the-parts) (D23).
- **Events**, Hal's own messages, so judged and kept by the record (one refused is a row all the same, and the service
  goes on):
  - `proc.ended@1` about the start's `tell` (absent: the asker): `tree`, `end` (`Finished`, `Stopped`, `Killed`),
    `code`, `program`, `for` (the starter) and the start's `tag`; its `Re` the start. Its tree's exit is awaited only once the kernel accepted
    the start's answer, so the record holds a start's done before its end, and a start whose answer was refused tells no
    end. An answer accepted in the batch that ends its caller has its streams dropped by the kernel: the tree ends, and
    its end is told.
    It carries no key: one wait for the exit sends it once, and the kernel would keep a key for ever.
- **Streams.** Bytes flow straight between the caller and the platform; the service copies none. Disposing the streams
  lets the program go: where it still runs it is given its grace and then killed, and the service reads what it says meanwhile, which is
  dropped, since a program stuck on a full pipe cannot finish. A caller's handle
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
    Hal registers tree cleanup before the next overlapping act and tells no exit. The group end waits for
    that cleanup alongside the kill under [one deadline](37-platform.md#the-parts). A tree delete is bounded by the take's token: one it
    cut answers `Busy` and may have removed part of the tree, and sending it
    again deletes what is there then. The kernel refuses that answer where the request truly ended; a start is not
    cancelled, and a start whose request ended has its answer refused and its streams dropped by the kernel.
  - Once reads end, Hal waits for its acts and drains the table, failed releases included. It tells no end. If any release
    still fails, `HalService.RunAsync` faults. If Daoris dies, Windows closes the last handles on the [tree and group jobs](37-platform.md#the-parts).

## 8. A service's own leases, and the watch
A service reads and writes its own files (configuration's, its store's) too often to ask each, and hears a folder's
changes as they come. Two acts, each judged and recorded once, hand their asker a live object beside the reply, as a
start hands streams; Hal holds each in section 6's table under its opener, so each end there reaches it.
- **The acts**, each a request with a deadline that `hal.leases` reads, its subject and `path` the folder;
  an attribute of another kind than the act reads is refused `BadName`:
  - `lease.repository@1` opens a repository at the named folder. The caller reads objects through
    the returned repository handle for the lifetime of this lease, and adds objects where `write` is the text `true`. Where the platform reads
    no repository, or not this one, the act is done without a lease and its body says `why`: Git is the one to ask. See [the Git package](140-packages.md).
  - `lease.open@1`: `write` the text `true` (absent: the lease only looks; another `BadName`). The folder need not be
    there: a first run makes it through the lease; a file there is `Taken`. Done carries an empty body and the
    lease (`ILease`) beside it. Section 6 generates its name from the open's seq.
  - `watch.open@1`: `most`, a whole number, one or more: how many changes may wait untaken before one rescan. Done:
    an empty body, its name generated as a lease's, and beside the reply the watch (`FolderWatch`). A folder not there is
    `NotFound`, a file `Taken`.
- **The uses.** A write lease can also create a temporary file exclusively with `TryHoldAsync`. An occupied path
  returns no hold. Readers can identify the owner until the caller disposes the hold and removes its file.
  A file left closed is a hold while its process runs. On a share the file's time does not say
  whether that id has since gone to another process ([note 160](160-repositories-on-a-share.md#working-on-one-and-landing)).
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
- **Events**, Hal's own messages about the opener, their `Re` the open: `lease.ended@1`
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
  anyway, so it adds no write. For a program, watch or lease that ended there is no second observation to
  wake the listener. Hal uses the kernel's record writer to retry a transient rollback of that notification
  within the service lease. Shutdown cancels the wait. The platform action never runs again.
- **The rows measured** (the cost, above): one test runs each act alone through a record that counts the rows and the
  commits it writes, then the mix. The mix's rows are the sum of its acts' (nothing grows with a session); its commits
  are not asserted. Afterwards the three queues the kernel reads back at its open are empty: no open request, no take
  or given-back message of a group's, no message waiting. The bytes a row and the mix's commits were measured once, as
  the cost says.
- **Left out:** telling the window the record is failing (the surface's), time per act (the machine's), listing what was
  cut (the record readers'), retention and segments, and opening leases and watches again (their holders').
