# 70. Which work is repeated across the system?

[The purpose](../purpose.md) gives the same person a team for a conversation, a
folder of material or a software project. [The previous review](69-whole.md)
traced the request across the whole system. The census then moved from
87,103 lines to 87,102. Moving responsibilities had left most of the repeated
work in place. This pass follows the same cases through their call sites and
test fixtures, including the paths on either side of a service boundary.

## Keep the space with the task

Start a writer, leave progress in its folder, close the host, reopen it
and finish the task. The writer should find the work where it left it.
Run this with a plain folder and with a checkout. Both use one reservation,
one record of the folder's identity and one handoff committing the lease
with the answer. The task owns either space until it gives it back.
[Copies](../../src/Daoris.Copies/CopiesService.cs) now records the outcome
of cleanup once, including any failure the next run must retry ([D55](../decisions/D55.md)).

The [restart test](../../tests/Daoris.Copies.Tests/CopiesTests.cs) writes a file
before closing and checks both the original and moved locations after return.
It also checks that no program ran for the plain room. A checkout still needs
its branch, a save of the final contents and removal of its Git registration.
An unfinished save must leave its reason visible. During this change seven
cases caught the shared caller clearing that reason after an early return.
The checkout now tells the caller whether it completed before the caller
records removal.

## One source for each action

* Work opens direct requests, delegated parts and retrospectives through its
  opening function. Dependency information comes from a registered repository
  when there is one. A retrospective still reads the requested pages before
  a separate writer gets its proposal.
* Configuration reads the embedded door declarations for Work, Records, Map
  and the built-in roles. Each service owns the declarations and selects the
  members that may serve them. Runtime uses the same end-of-session predicate
  in its reader and its recovery path. Configuration used to turn opening,
  switching and ending a session into seven kinds of instruction, interpreted
  once in production and again by the tests. Sessions now performs these
  operations directly. The tests observe their effects in the kernel record,
  including a refused join and retirement of a shared profile. A queue whose
  message kind changed could be refused by the kernel while a replacement
  still reported success. Checking every queue declaration before changing
  membership also keeps a refused replacement from joining part of its new set.
* Capture walks both makers' recordings
  once per pass with the respective field and text rules.
* The window store notifies the page of local edits as well as changes from
  the host. Views arms one timer for the next account reset or quiet session
  and recomputes both deadlines when it fires. The gallery and its tests
  construct the same initial rows. The gallery still simulates interactions
  so that it can run without a host.

## What the checks cover

A writer can hand out two parts, yield and resume with the replies. The
tests that exercise this share the initial exchange. Tests that still need
the lead's open channel keep it. The storage and file doubles share forwarding
and allow each test to interrupt the operation it cares about. The window
test for a stopped writer starts with that writer in place, saving a boot
and shutdown before the stop under test.

Use [the same census](../../tools/units.json) for the before and after counts.
It covers 26 units and counts production and tests separately. Declarations,
generated output and the local run archive have the same treatment in both.
A full run exercises the desktop as well as the tools. The independent
person-led run in [the roadmap](../../ROADMAP.md) remains open.
