# 38: the machine's seat (D418)

Layer 2 of `ROADMAP.md` begins with the joint between the kernel and the platform: how every layer above reaches the
machine. Designed in design 58 from a purpose brief by two designers of different families, the stronger asked once
more with the evidence it lacked (the platform's tree walk, the guards, the kernel's verbs).

## Its shape
- **One holder.** A principal `machine`, made by the surface, holds the platform and reads one address, `machine`.
  Every other layer asks from its own seat, so the gate judges the asker's whole chain before the port sees anything,
  and the port acts only from the fields the gate read.
- **Three rules.** An agent's act is always asked, one request each, reads included, so a guard can deny one path
  inside a repository. A change is always asked: write, folder, move, delete, start, stop, kill, seal, open. A
  service's own looks (configuration's own files, its store) go through a lease, judged and recorded once at its open,
  its uses not recorded, ended with the service or a rule's change.
- **Bytes are not acts.** A file's large content, a program's three streams, a sealed or opened value travel as an
  attachment: a live object the kernel hands only to the judged receiver, never writes, and disposes if its message
  ends before that receiver takes it.
  Small reads come back inline. A program's start is the judged act; its bytes flow at their own pace.
- **Events** are messages from the port to the address the ask named: a program's end, a cap reached, a lease's end. A
  watch's flood stays the platform's channel through a lease, a rescan its recovery.
- **Time is the kernel's.** Busy is an answer, "not before T", and the caller sends again as a timer. A request's
  cancel or deadline reaches the act through the kernel telling its taker; the port turns that into the platform's
  cancel.
- **Secrets** live only in attachments. The record holds labels, environment names, who asked and the outcome.
- **A restart** tells a taken act interrupted and never hands it out again; the client settles it by looking (a
  write's hash, a move's two ends). A start is never started again by the joint: the runtime decides. Leases and
  attachments are gone.

## Projects
- `Daoris.Machine`, the client (the message kinds, the calls, the lease keeper), references the kernel only; services
  reference it.
- `Daoris.Machine.Port`, the port, references the kernel, the platform's contract and the client (for the kinds); only
  the surface composes it.
- Two projects because the build must hold the split: only the port references the platform.

## The cost
Every agent act is about six rows (the ask and its decision, the take, the answer and its decision, the request's
end), never content. A busy agent-hour (about 18,000 reads, 1,800 writes, 180 starts) is about 120,000 rows, some tens
of MB; five sessions write a few hundred MB a day before retention. The record's period segments and the retention service (record readers, this
layer) bound it.

## Slices
1. The kernel tells a taker its request ended without its answer.
2. The kernel's attachments.
3. The port and the client: a stat, a whole write, a move, a delete, faults, busy as "not before".
4. The platform's delete takes a cancel token; the tree delete goes through the port.
5. Groups and starts, streams as attachments, the end and cap events.
6. Sealing, and a secret given to a program.
7. Service leases, and the watch.
8. Restart checks, and the row budget measured.

## 1. A taker told
A request taken and then ended without its answer (at its deadline, by its asker's cancel, or with its asker's end)
is told to the box that took it, the notice's cause the request: `kernel.timed_out` at the deadline, `kernel.ended`
when its asker took it back or ended. Before, a long act (a tree delete, a start) ran on for no one. The box's present
reader holds the request, as it does to answer it, so an address bound again tells its new reader. A box no one live
reads (a sink) is told nothing, nor one the asker reads itself: it took the request back, is ending, or hears the
deadline as the asker. A request not yet taken has no taker to tell; its reader's take is refused.

## 2. Attachments
A seat sends a message with an attachment beside it (`Seat.SendAsync(message, attachment)`): a live object, a stream
or a value the record must never hold, which the kernel keeps in memory only. It goes with the delivery to the reader
the message was sent to, where that reader gets the body, and to no observer; an address bound again hands it, with
what waits there, to its new reader. It is that reader's once the kernel accepts its take of the request or its
settling of the message; a message given back before that is handed over again with it. Only a send that writes a
message keeps one (a resend with a key already used brings none). The kernel disposes one whose message ends first
(refused, reaching no reader, a request ended untaken, its reader's principal ended) and every one it holds when it
stops, and goes on when one fails as it closes; a restart has none, so a reader handed a message without the
attachment its kind needs refuses it. Unix sends a descriptor over a socket the same way (`SCM_RIGHTS`): the right
travels, never the bytes.

## 3. The port and the client
- **Projects.** `src/Daoris.Machine`, the client, references the kernel only; `src/Daoris.Machine.Port`, the port,
  references the kernel, the platform's contract and the client (for the kinds); `tests/Daoris.Machine.Tests` runs the
  port over the platform's stand-ins and the kernel on an in-memory record with the fake clock. Two units hold the
  split: `machine` (the kernel) and `machine-port` (the kernel, the platform, the client), the tests under the port.
- **The acts.** Each is a request to `machine` with a deadline: `file.stat@1`, `file.write@1`, `file.folder@1`,
  `file.move@1`, `file.delete@1` (a file or an empty folder; a tree is slice 4). The subject and the attribute `path` are
  the path in its one printed form; a move adds `target` (`msg.to` is the address). The gate reads them, and the port
  acts on them alone, never on a body: it refuses `BadName` a path in another form or a subject other than the path,
  and answers `Other` an act not sent to `machine` (the principal's own box is no way around the rules on `machine`).
  A write's content is its attachment (a `Stream`); a write without one is refused `Other`.
- **The answers.** The port replies to the asker: `machine.done@1` (a stat's entry in the body, its kind, length and
  time; an empty body where nothing is), or `machine.fault@1` with the attribute `fault` (the platform's kind: NotFound,
  Taken, Denied, Busy, NoSpace, BadName, Other) and a one-line reason as its text. A kind the port does not know is
  answered `Other`. One delivery's failure is its own; the port goes on.
- **Busy** is that fault: the caller sends the act again as a timer (`NotBefore`) at the time it chooses; the port and
  the platform decide no time. A timer the gate refuses when it fires, or one that finds no address, is told to its
  sender as refused (the kernel's rule for any timer, and for a held message released into no address).
- **The port** reads `machine`'s seat in order: it takes a request, acts, answers, then settles it; one act at a time
  until slice 8 measures. Its notices (a taken act ended first) wait for slice 4, the first long act.
- **The client** (`MachineClient`) sends from its service's own seat and returns each call's outcome: done (with a
  stat's entry), the port's fault, or what the kernel said first (refused by the gate or an ask, timed out, ended). A
  call is known by its send's seq: the port's answer is its reply (`ReplyTo`, which only the act's holder may send, so
  no other principal can end a call), a notice of the kernel's names it as its cause. The kernel answers a send before
  it hands out what the send caused, so a message about a call not known yet waits for the sends in flight. A reply
  it cannot read (another kind, a body that does not parse) ends its call `Other`. The
  service's own loop hands each delivery to `MachineClient.TakeAsync`, which takes and settles the answers and notices
  about its calls and leaves the rest to the service. A call cut by a restart is told interrupted to the next run's
  seat, not this call. Paths cross as text: the client does not reference the platform.
