# 69. What the whole system does for one person

[Purpose](../purpose.md) gives the team its job. One person can bring
a request and some material, see who has taken it on, and return to a
checked result. A role can pass work to a colleague and use the reply.
A change of mind can justify another attempt. A restart or a quotation
in chat must leave the remaining attempts intact.

## What we saw

We reopened the desktop with the [postcard](68-unfinished.md) record.
The session names and the unread announcement could show instructions
written for an agent, including the material it received. A person
looking for the card had to read the brief to work out what it was.

We then opened the updated desktop on a copy of that trial's tide-table
record. Task 151 showed the club's request, the two materials, the station
assignment and an approved notice for 08:45 at 石帆渡. The unread
notification named the task. Two sessions of the same task still looked
alike because a temporary folder occupied the line below their titles.
The list now puts the role and maker first. The folder remains searchable
and available on hover. A standalone conversation with no project name
also shows its folder after the agent. The page tests exercise both cases.

This was a replay of real work. The original lead was Claude Sonnet 5.5.
The station and reader used GPT-6.3 Astra high. Reopening the record
did not ask a model for a new answer. The stand-in prepared the requests,
opened the application and checked the result. The [person's complete
window run](../../ROADMAP.md#evidence-from-the-earlier-plan) remains open.

## Where the responsibilities belong

Two independent proposals started from the eleven goals. DeepSeek Flash
and Claude Opus 5.5 both kept judgement with the agents and proposed a
shared record, role permissions, independent reading and recovery. GPT-6.3
Astra compared both proposals with the tree at `97af8c8`. We used the
existing kernel, board and session records. Making a new coordinator
responsible for each stage would give the same question several owners.

The review covered the 26 units counted by the repository. The rows
describe the boundaries we checked and what changed. It was a review of
responsibilities and selected implementations, with no claim that each
line or each maker has been exercised in use.

| Units | What owns the job |
| --- | --- |
| Kernel, Records | The kernel orders the facts and checks permission. Records serves scoped history. Shared setup for kernel tests keeps each case's own assertions. |
| Hal, Hal.Windows, Hal.Protocol, Hal.Service | Files and processes keep their platform operations. The memory and Windows implementations exercise the same contracts. Service tests share setup where the calls are identical. |
| Admission, Plugins | Admission owns resources and program execution. Extensions continue through the existing doors. |
| Configuration, Runtime.Protocol | Roles, places, accounts and the names of runtime operations already have owners. The refactor adds no settings, required roles or new permission checks. |
| Runtime, Driver.Claude, Driver.Codex, Driver.Cross, Capture | Both stream drivers now obtain the launch environment through Runtime. Each keeps its own protocol and capability description. Cross-maker tests cover the boundary. Capture remains a development tool. |
| Copies, Delivery, Map | The copy client owns the request key, reply and attachment handling. An ordinary room needs acknowledgement of its lease. A project proof needs the matching report. Delivery still recovers its outstanding calls. A task without a repository skips the map query and the assembly of a full brief for it. |
| Work | A reader needs a role, room, brief, author exclusions and deadline. Only a project submission needs a named check. The board owns the current candidate, landing and replacement history. The writer and reader retain their different stop and recovery rules. |
| Host, Desktop | The console and the native window share the host. Its orderly shutdown keeps the platform available through process exit. Each service still opens when its dependencies are ready. |
| Views, Views.Generator, Page | The list and unread announcement use the title from Views. A display name wins, followed by the board title with its task number, then the same first line Work uses. The preview shows [the last words the person can read](223-words-for-the-person.md). The generated interface and full evidence remain available. |
| Doctrine, Tools | The offline command keeps the repository checks. Landing reads commit bodies once for both attribution and the names check. Only the opening commit needs a file list to check tests first. Page and tool tests use one temporary tree helper and both run when it changes. |

## What the record can tell us

Under [D54](../decisions/D54.md), the board derives the answers as it folds
the same facts after a restart.

* A person quoted the complete lost-writer notice. Counting the text made
  the second replacement stall. Counting actual replacements lets both
  run. An ordinary resume has no lost predecessor.
* A part's draft records the changes and messages its lead had when
  the writer handed it back. A change while the room is being returned
  lets the lead ask again. An unchanged request uses the existing answer.
  A late landing still leaves the requested correction outstanding.
* An automatic start carries a reason. An explicit claim has no reason.
  Updating the dispatch rules no longer requires updating a second list
  of automatic reasons.

For the session list we followed the [Orca activity row](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/components/activity/thread-list/activity-thread-row.tsx).
The title names the button. Its description identifies the agent,
role and state, so a screen reader can distinguish agents on the same
task. The board and session can arrive in either order. A late
task updates only the sessions waiting for its title.

## Scale and remaining evidence

The starting census counted 42,194 lines of product and tools and 44,909
lines of tests. Much of the repeated work was in how calls were made or
how a test reached its starting state. For example, 24 copy test methods
started a service just to replace it with another configuration. They
now open the required service directly. The offline queue test still
registers a consumer before shutting it down. Real restart cases still
close and reopen the services.

The census covers the source extensions and paths in the repository's
[unit list](../../tools/units.json). It excludes local runs and design
notes. It measures size, while the recovery and window tests tell us
whether the work and its meaning survived. Test coverage, a replay
and a person completing their own project through the window answer
different questions.
