# 38: the Hal service (D418)

Layer 2 of `ROADMAP.md` begins with the joint between the kernel and the platform: how every layer above reaches the
machine, through Hal as a service on the bus. Designed in design 58 from a purpose brief by two designers of
different families, the stronger asked once more with the evidence it lacked (the platform's tree walk, the guards,
the kernel's verbs).

## Its shape
- **One holder.** A principal `hal`, made by the surface, holds the platform and reads one address, `hal`: the Hal
  service. Every other layer asks from its own seat, so the gate judges the asker's whole chain before the service
  sees anything, and the service acts only from the fields the gate read.
- **Three rules.** An agent's act is always asked, one request each, reads included, so a guard can deny one path
  inside a repository. A change is always asked: write, folder, move, delete, start, stop, kill, seal, open. A
  service's own looks (configuration's own files, its store) go through a lease, judged and recorded once at its open,
  its uses not recorded, ended with the service or a rule's change.
- **Bytes are not acts.** A file's large content, a program's three streams, a sealed or opened value travel as an
  attachment: a live object the kernel hands only to the judged receiver, never writes, and disposes if its message
  ends before that receiver takes it.
  Small reads come back inline. A program's start is the judged act; its bytes flow at their own pace.
- **Events** are messages from the service to the address the ask named: a program's end, a cap reached, a lease's end. A
  watch's flood stays the platform's channel through a lease, a rescan its recovery.
- **Time is the kernel's.** Busy is an answer, "not before T", and the caller sends again as a timer. A request's
  cancel or deadline reaches the act through the kernel telling its taker; the service turns that into the platform's
  cancel.
- **Secrets** live only in attachments. The record holds labels, environment names, who asked and the outcome.
- **A restart** tells a taken act interrupted and never hands it out again; the caller settles it by looking (a
  write's hash, a move's two ends). A start is never started again by the joint: the runtime decides. Leases and
  attachments are gone.

## Projects
- `Daoris.Hal.Protocol`, Hal's protocol (the message kinds and the calls; slice 8 adds the lease keeper), references the kernel only;
  callers reference it and nothing else of Hal, as callers of `fuchsia.io`, Minix's `vfsif.h` or an AIDL interface
  depend on the definition alone.
- `Daoris.Hal.Service`, the Hal service, references the kernel, the platform's contract and the protocol; only the
  surface composes it, so only it is handed the platform.
- `Daoris.Hal` itself stays the platform's contract, knowing no kernel (D416); the service's tests are their own
  project, since a test project references only what its unit may.

## The cost
Every agent act is about six rows (the ask and its decision, the take, the answer and its decision, the request's
end), never content. A busy agent-hour (about 18,000 reads, 1,800 writes, 180 starts) is about 120,000 rows, some tens
of MB; five sessions write a few hundred MB a day before retention. The record's period segments and the retention service (record readers, this
layer) bound it.

## Slices
1. The kernel tells a taker its request ended without its answer.
2. The kernel's attachments.
3. The Hal service and its protocol: a stat, a whole write, a move, a delete, faults, busy as "not before".
4. The kernel's call: a request sent and its answer, or the kernel's word on it, awaited and matched in the kernel's
   loop (seL4's `Call`, Zircon's `zx_channel_call`); a take hands its reader the request's cancel and its attachment.
5. The platform's delete takes a cancel token; the tree delete goes through the service, which carries out many acts
   at once, in order per path, how many its opener's to give (configuration will seed it).
6. Groups and starts, streams as attachments, the end and cap events, and each end reaching the programs.
7. Sealing and opening under a label sealed in with the value, and a secret given to a program as its envelope.
8. Service leases, and the watch.
9. Restart checks, and the row budget measured.

## 1. A taker told
A request taken and then ended without its answer (at its deadline, by its asker's cancel, or with its asker's end)
is told to the box that took it, the notice's cause the request: `kernel.timed_out` at the deadline, `kernel.ended`
when its asker took it back or ended. Before, a long act (a tree delete, a start) ran on for no one. The box's present
reader holds the request, as it does to answer it, so an address bound again tells its new reader. A box no one live
reads (a sink) is told nothing; one the asker reads itself is told as any other, its take a wait apart from its call
(slice 4). A request not yet taken has no taker to tell; its reader's take is refused.

## 2. Attachments
A seat sends a message with an attachment beside it (`Seat.SendAsync(message, attachment)`): a live object, a stream
or a value the record must never hold, which the kernel keeps in memory only. It never goes with a delivery: it is
given to the reader the message was sent to, where that reader gets the body, and to no observer, when the kernel
accepts that reader's take of the request (`Taken.Attachment`) or its settling of the message (what `Seat.Done`
returns), and a reply's goes to its caller with the answer (slice 4). An address bound again leaves it, with what waits
there, to its new reader; a take the record refused leaves it the kernel's. Only a send that writes a message keeps
one (a resend with a key already used brings none). The kernel disposes one whose message ends first (refused,
reaching no reader, a request ended untaken, its reader's principal ended) and every one it holds when it stops, and
goes on when one fails as it closes; a restart has none, so a reader whose take brings none where its kind needs one
refuses it. Unix sends a descriptor over a socket the same way (`SCM_RIGHTS`): the right travels, never the bytes.

## 3. The Hal service and its protocol
- **Projects.** `src/Daoris.Hal.Protocol` references the kernel only; `src/Daoris.Hal.Service` references the kernel,
  the platform's contract and the protocol; `tests/Daoris.Hal.Service.Tests` runs the service over the platform's
  stand-ins and the kernel on an in-memory record with the fake clock. Two units hold the split: `hal-protocol` (the
  kernel) and `hal-service` (the kernel, the platform, the protocol), the tests under the service.
- **The acts.** Each is a request to `hal` with a deadline: `file.stat@1`, `file.write@1`, `file.folder@1`,
  `file.move@1`, `file.delete@1` (a file or an empty folder; with `recursive`, a folder and all it holds). The subject and the
  attribute `path` are the path in its one printed form; a move adds `target`, a tree delete `recursive` as the text `true`
  (absent is false; `msg.to` is the address). The gate reads them, and the service
  acts on them alone, never on a body: it refuses `BadName` a path in another form or a subject other than the path,
  and answers `Other` an act not sent to `hal` (the principal's own box is no way around the rules on `hal`).
  A write's content is its attachment (a `Stream`); a write without one is refused `Other`.
- **The answers.** The service replies to the asker: `hal.done@1` (a stat's entry in the body, its kind, length and
  time; an empty body where nothing is), or `hal.fault@1` with the attribute `fault` (the platform's kind: NotFound,
  Taken, Denied, Busy, NoSpace, BadName, Other; a start's and a sealed value's besides, sections 6 and 7) and a one-line reason as its text. A kind
  the service does not know is answered `Other`. One delivery's failure is its own; the service goes on.
- **Busy** is that fault: the caller sends the act again as a timer (`NotBefore`) at the time it chooses; the service and
  the platform decide no time. A timer the gate refuses when it fires, or one that finds no address, is told to its
  sender as refused (the kernel's rule for any timer, and for a held message released into no address).
- **The service** reads `hal`'s seat in order and carries out several acts at once (section 5): it takes a request as
  its act starts (the take hands it the act's attachment and a token that fires for each cause `Taken` names, which
  bounds a whole write, its content's copy included, and a delete), acts, answers, then settles it.
- **The calls** (`HalClient`) are each one call of the caller's own seat (`Seat.CallAsync`, slice 4) and return its
  outcome: done (with what the answer carries: a stat's entry, or sections 6's and 7's), the service's fault, or what the kernel
  said first (refused by the gate or an ask, timed out, ended, interrupted). The kernel matches the service's reply, which only the act's holder may send,
  so no other principal can end a call, and a caller needs no loop; a call's token takes the act back. A reply it
  cannot read (another kind, a body that does not parse) ends its call `Other`. A call cut by a restart is told
  interrupted to the next run's seat, not this call. Paths cross as text: the protocol does not reference the platform.

## 4. The kernel's call
A seat's call is matched in the kernel's loop (design 59), as seL4's `Call`, Zircon's `zx_channel_call` and QNX's
reply to a `rcvid` match theirs: registered at the send's step, before anything the send caused is handed out,
matched where rows are handed out, and completed once the loop's own settling of the reply or notice is in the record
(`36-microkernel.md`). A send refused at once (denied, no address, a key already used) completes at once. A take
(`Seat.Take`) hands its reader the attachment and a token that fires for each cause `Taken` names; the reader's own
answer ends it without firing. A caller's cancel steps the caller's own `kernel.cancel`, which its rules
must allow (the charter's or configuration's to give), or the call keeps to its deadline; carried out, the call ends
`kernel.ended` and the taker's token fires, so an asker that took its own request has its act stopped too (slice 1's
exception for a box the asker reads is gone). The record gains nothing: a crash before the settling leaves the reply
owed to the next run's seat as a plain message, as `kernel.interrupted` is. The cost is one more group commit before
a caller resumes, measured with the row budget (slice 9).

## 5. Many acts at once
The service carries out at most a number of acts at once that its opener gives (configuration will seed it; below one
is refused), as a server sets how many calls it serves (QNX's thread pool, Binder's 15 threads, Windows RPC's
`MaxCalls`). It reads its inbox in order and waits for a free place before it reads on. Order is kept per place, as
Binder keeps it per object and QNX per attribute structure: two acts overlap where a path of one is the other's or under
it (a move's source and target both count, compared as the platform's path values; case aliases are a later guard's),
or a name of one is the other's or under it (section 6),
and an act starts only once every earlier act it overlaps has finished, so acts on other paths run side by side. A
request is taken as its act starts: one that ended while it waited is refused its take, and only settled. A tree delete
is the platform's own walk (D418's second rejection), which reads the take's token before each entry, so a request's
end stops it between entries, the tree perhaps part gone. An act waiting on an earlier one holds its place: acts queued
behind a long one on their path can fill every place, and the rest wait. One act's failure is its own; when the inbox
ends, the service waits for the acts in flight, then ends the programs it holds (section 6).

## 6. Groups and programs
- **Names.** A group's name is its opening request's seq (`5120`), a group opened in it `5120/5133`, a tree started there
  `5120/5133/5140`, a tree started in no group its own seq. Names join section 5's order as a second kind of place beside
  paths, one order and not a second: two acts overlap where a name of one is the other's or under it, and a program's act
  never overlaps a file's. An act reaches the thing it names; an open or a start reaches the group it is in, and one in no
  group reaches nothing.
- **Owner.** Every act on a group or a tree carries `owner`, the principal that opened or started it (a number, as the
  gate reads `msg.sender`); the service refuses `BadName` where it is false or absent. An open with no `in` and a start
  with no `group` act in the machine's place, which no one owns: one that names an `owner` is refused `BadName`. A new
  group's or tree's owner is its asker. "Only its own" is then a rule (`msg.owner Eq msg.sender`), and the service
  decides nothing about whose.
- **The acts**, each a request to `hal` with a deadline whose subject is the name it acts on (`hal` where it acts in the
  machine's place, a start's its program's path), refused `BadName` where it differs, as a file act's path; an attribute
  of another kind than the act reads is refused `BadName` too, the act not being what a rule read. `tell` lets Hal send
  an act's events to the address the asker names, which a rule reading `msg.tell` on the ask limits:
  - `group.open@1`: `in` and `owner` (absent: the machine's place), `tell`, `memory_notice`, `processors`, `processes`,
    each absent unless given. Done: `{group, caps}`, the caps as the platform holds them.
  - `group.cap@1`: `group`, `owner` and the three caps, the whole set replacing the last; an invalid cap (at or below
    zero, a count that is no whole number) is `BadName`. Done: the caps as held.
  - `group.stop@1` asks every program in the group and in its groups to stop, `group.kill@1` ends them and the group goes
    on, `group.end@1` ends it and answers once all in it ended: each `group` and `owner`.
  - `proc.start@1`: its subject and `program` the program's path in its one printed form, read as `cwd` is (a bare
    name, or a name relative to the working folder, is refused `BadName`) and handed to the platform in the system's
    spelling (`IPaths.ToSystem`); `args` (a list of texts), `cwd` (a path in its one printed form, as a file act's), `env`
    (the variables' names, a list), `group` and `owner` (absent: the machine's place), `tell`, and a secret's `sealed`
    (section 7). The values are the act's attachment (`ProgramEnvironment`, a frozen copy), never recorded, a sealed
    value's envelope among them; names other than `env`'s are refused `BadName`.
    Done: `{tree, pid}`, and beside the reply the program's streams (`ProgramStreams`).
  - A program is named by its path. The platform keeps its search on a PATH, which the service does not offer: a search
    over values the gate never read would add what it did not judge, and the record could not say what ran. How a caller
    finds a program is the gate's program identity, a later item of this layer, due before any layer lets agents start
    programs under rules on names. On Windows PATHEXT, the caller's and a value the gate does not read, completes a path
    whose extension is not one of PATHEXT (a path with none included), so a rule holds to the folder and the name's stem
    whatever extension it names, until the gate's program identity; a start's fault may name the file found, the path
    given with that extension.
  - `proc.stop@1` asks a program to stop, `proc.kill@1` ends it: `tree`, `owner`. A tree that ended is forgotten:
    `NotFound`.
  - `proc.environment@1`: the platform's required environment in the body, which the caller copies into its starts, since
    the service adds nothing the gate did not read.
  - A start the platform refuses answers its kind (`NotRunnable`, `NoWorkingFolder`, `Unrepresentable`, `GroupEnded`,
    `AtCap`, `System`), which the protocol's faults hold after the files' seven and before a sealed value's two and the kernel's words, the client
    reading each by its name; `AtCap` is sent again by its caller as a timer, as `Busy` is. An unknown name is `NotFound`.
    A group that ended with the group around it keeps its name until its own end or its owner's, and an open or a start
    in it answers `GroupEnded`.
- **Events**, Hal's own messages, so judged and kept by the record (one refused is a row all the same, and the service
  goes on):
  - `proc.ended@1` to the start's `tell` (absent: the asker's box): `tree`, `end` (`Finished`, `Stopped`, `Killed`),
    `code`, `program`, `for` (the starter); its cause the start. Its tree is watched only once the kernel's verdict on the
    start's reply is delivered, so the record holds a start's done before its end, and a start whose reply was refused
    tells no end. A reply delivered in the batch that ends its caller has its streams dropped by the kernel: the tree
    ends, and its end is told.
    It carries no key: one watch sends it once, and the kernel would keep a key for ever.
  - `group.reached@1` to the open's `tell` (absent: the asker's box): `group`, `cap` (`MemoryNotice`, `Processes`),
    `for`; its cause the open. It ends and slows nothing: slowing is the hearer's `group.cap@1`.
- **Streams.** Bytes flow straight between the caller and the platform; the service copies none. Disposing the streams
  releases the tree, disposed once, which kills it where it still runs; an ended tree is kept until its caller lets go.
  The protocol references the kernel only, so the service hands the streams what releases the tree. A caller's seat
  that leaves before the reply leaves the streams, with the reply, to its principal's next seat; the principal's end ends
  the program.
- **The table.** The service holds one, name to the group or tree and its owner, safe under many acts at once; what only
  a tree's end needs (its `tell`, its start, its program) goes with the watch of it. A tree leaves at its end, its event
  sent; a group at its end.
- **Each end reaches the programs.**
  - A principal ends: the kernel writes `kernel.ended` (attribute `principal`) to its parent's box. Whoever opens the
    service binds `hal` an observer address, `hal.ends` (`HalProtocol.Ends`: kind `kernel.ended`, to and subject
    `principal/*`), so the notice reaches Hal only where its subject is a principal's box, and a request's end told to
    its asker passes by. The inbox's reader handles such a row itself once it reads it, taking no place (only a row with
    no sender, of that kind, carrying `principal`): that owner's groups and trees leave the table as the row is read and
    are disposed off the reader, each tree's `proc.ended@1` (`Killed`) following, and the row is settled.
  - A start is always answered. The take's token fires also when Hal's own seat leaves with the request still open, so a
    start does not read it; where the request truly ended, the kernel refuses the reply and disposes its streams, which
    releases the tree. The tree is held before the answer, so a principal's end or the stop still reaches it; once the
    reply is sent, the act is told whether it was delivered (a send that throws counts as not): a start's tree is then
    watched, or forgotten (out of the table, disposed, no end told), and an open's group is forgotten where its reply was
    not delivered. A whole write, its content's copy included, and a delete are bounded by the take's token, and one it
    cut answers `Busy`, cut before it finished, and sending it again finishes it: a cut whole write changes nothing
    (`IFiles.WriteWholeAsync`, `37-platform.md`), and a cut tree delete may have removed part of the tree, sending it
    again deleting what is there then. The kernel refuses that answer where the request truly ended; a start is not
    cancelled, and a start whose request ended has its reply refused and its streams dropped by the kernel.
  - Daoris stops: once the inbox ends, the service waits for its acts, then drains its table, disposing every group and
    tree in it once, nested ones included (so a tree in a group is disposed, not only killed by its group), and tells no
    end.
- **The platform** gains a group's ask to stop (`IGroup.RequestStop`, over the trees `Group` already holds); a start
  gains no cancel token. Orca stops politely, then kills at graces it fixes; here the grace is the caller's (D417): the
  service holds no clock and no number, stopping is `proc.stop@1`, then the caller's own `proc.kill@1`, and the
  principal's end is the backstop.

## 7. Sealing, and a secret given to a program
- **The acts**, each a request to `hal` with a deadline whose subject and `label` are the value's name (a text, not
  empty; a rule globs it, `msg.label Glob vault/*`), refused `BadName` where it has none or the subject differs. A label
  that is empty, or no text a strict UTF-8 encoder takes, is refused `BadName` before the platform is called, by the
  seal, the open and a start alike, so one frame's label never stands for two:
  - `seal.seal@1`: the plain bytes beside the act. Done: an empty body, and beside the reply the envelope.
  - `seal.open@1`: the envelope beside the act. Done: an empty body, and beside the reply the plain bytes.
  Each travels as a `Confidential`, bytes zeroed at its disposal, the one type for plain and sealed alike, naming no kind
  of data. An act without one answers `Other`, as does a sealing the system refused (its message, never the bytes); an
  envelope the system will not open now answers `NotHere` (the platform's "not here", which may open later), one it never
  will `Damaged`, which the protocol's faults hold after a start's and before the kernel's words. These acts reach no
  place (section 5), so they run beside every other act.
- **The label is sealed in.** The service seals a frame, the label's length (four bytes, little-endian), the label in
  UTF-8, then the value, and on opening compares the label with the act's: another label is `Damaged`. Without it
  `label` would be the asker's claim, and a rule would judge a name with nothing behind it. The frame is the service's,
  the same on every system; the platform's seal (`37-platform.md`, D417) binds no label of its own.
- **How a secret reaches a program.** The owner types a value; the vault sends `seal.seal@1` and keeps the envelope. A
  starter asks the vault for label L, and the hand-over is a message carrying `label` with the envelope beside it, judged
  by the gate and handed to that receiver alone. The starter sends `proc.start@1` with `sealed`, the labels in its
  variables' order, and per label `sealed.<label>`, the variable it goes into; `env` still names every variable, and the
  environment attachment holds the envelope under its variable (`ProgramEnvironment.Sealed`). The service refuses
  `BadName` unless the `sealed.<label>` attributes are exactly `sealed`'s labels, each once, each naming a variable of
  `env` the attachment holds sealed. Once every check of the start has passed, the program's spelling for the system
  among them, it opens each through its sealing piece: an envelope sealed under another label is
  `BadName` (the act is not what the gate read), one not here or damaged answers that fault naming the label, and in each
  case nothing starts. It decodes each value strictly from UTF-8 into the string the platform's start takes (a value
  that is not UTF-8 text is refused `BadName`, its reason naming the label and never the decoder's, which quotes the
  bytes), zeroes the array it opened into, and starts; the attachment's disposal at the act's end zeroes the envelopes.
  A fault reaches the asker of the open or the start; the starter tells the vault, which asks the owner. The vault, its
  hand-over and its store are its own service's, later in this layer. A sealed value is for the program's own use, never
  a variable the platform reads to find the program (on Windows `PATH` and `PATHEXT`): the gate's program identity, an
  item of this layer, will name those variables.
- **Rules on a secret.** The gate reads the sender's whole chain, `program`, `env`, `sealed` and `sealed.<label>`, on one
  message: "L only into P" is a deny where `msg.sealed Has L` and `msg.program Ne P`, "L only as X" a deny where
  `msg.sealed.L Exists` and `msg.sealed.L Ne X`, and "nothing sealed from this chain" a deny where `msg.sealed Exists`.
  An allow on a list never bounds what else the list holds, so limits on a secret are written as denies per label, as
  they are for `env`.
- **Who holds what.** A plain value: the vault while the owner's typing is sealed, then only `hal`, inside one open or one
  start. The starter holds the envelope between the hand-over and its start, as sensitive as the value to a program of
  this user, but useless through Hal: its own `seal.open@1` is the rules' to deny, and no label but L opens it. An agent
  is handed neither, attachments being live objects no prompt carries. A consumer inside Daoris (a driver calling a
  service itself) gets plain bytes by the vault's `seal.open@1` and its hand-over, and disposes them. The service disposes
  a seal's plain bytes at the act's end and zeroes the frame after the platform's call; an open's value beside the reply
  is its last holder's to dispose, the kernel's where the reply reaches no one. Where the caller's seat left before the
  reply, the plain bytes are owed with it to its principal's next seat, in memory only, and zeroed when its principal ends.
- **The record** holds the hand-over's label, a start's `sealed`, its `sealed.<label>`, `env`, `program`, sender and
  verdicts, and a fault's label; no byte, plain or sealed.
- **The limit.** No holder keeps a plain value past its use, and a `Confidential` zeroes its bytes at disposal; but the
  string a start decodes is .NET's, which cannot be cleared, so a plain value may stay in this process's memory until it is
  collected, and is in the program's environment as long as it runs, where this user's programs can read it, as they can
  open a value sealed for this user (`37-platform.md`'s limits). Zeroing the block the platform hands the system would
  guard against no one the seal guards against, so the platform gains nothing.
