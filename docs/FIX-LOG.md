# Fix log

Root cause, fix, and verification for non-trivial defects — the record version control cannot carry:
a diff shows what changed and never why the old behaviour was wrong. Newest first. The knowledge
service indexes this file per entry, so a sibling can ask "has anyone hit this" without opening the
repository.

Defects before the rebuild (D4) are in the reference area's copy of this file (`local/reference/docs/FIX-LOG.md`).

## Copies never returned a check or reading copy

Defect: no consumer copy (Delivery's checks and readings, a proof) was ever returned, and a copy that failed
before it was held was left too. Root cause: the save refused a checkout holding ignored files, and every such
copy held some: the declared set-up's build output and the files Copies carried in. So cleanup stayed pending;
in S4's first run 21 copies held 11.9 GB against the 10 GB budget, every new copy was refused, and a host
restart freed nothing. Fix: a consumer's copy is returned whole when its consumer ends, ignored files included;
a task's copy keeps its guard, but what Copies carried in and what the set-up made (recorded by exact file as
what was brought, each set-up folder one entry by its own size) do not block its return; a copy that fails
before it is held is returned, only its ignored files unsaved; record version 32. Verified by the tests of
`Daoris.Copies.Tests` (written first, failing on main's behaviour) and the rebuild checks.

## A service's programs could not run this repository's .NET tools

Hal gives a program only `SystemRoot`, and the host handed its services only its `PATH`, so
`dotnet restore` failed (NuGet: "Value cannot be null. (Parameter 'path1')") and a real run stopped
at staffing on `copies.setup`. The host now hands its services its profile and program folders with
`PATH` (`ProgramEnvironment`) for declared programs; Daoris's own Git keeps the `PATH` alone (D41).
Copies', Delivery's, Plugins' and the terminal's tests check who receives them.

## EOF left input controls on a blocked command

Runtime refused new lines at EOF but waited for the writer to finish before telling Views.
The command now publishes the same state it uses for acceptance as soon as input closes.
The Host test fills an unread pipe, sends EOF, checks the refusal and controls, then cancels.

## A failed draft preview warned that an action might have taken effect

Page routed query rejections through the press timeout handler. A failed query now reports
the unavailable reading and keeps the bridge diagnostic. The gallery checks both languages
and delivers two draft replies in reverse order to verify that the newer preview stays visible.

## Machine polling and draft edits retained every sample id

Host bound each two-second load sample and each impact preview for the seat's lifetime.
These reads now check existing bindings without adding one. The Host test reuses each id
for a disk read and checks that a later sample respects the disk operation.

## Shared resets combined different logins with the same name

Views dropped account identity before grouping windows at a reset. It now groups the
facts for each account scope before applying display names. The Views test replays a
previous login alongside its replacement and checks their separate windows.

## Discard stranded task history on an earlier page

Views could record a continuation before its reply timed out. Discard kept the old page,
and the cached page prevented another read on opening. Page now reads the bookmark on
open and recovers a mismatched page when Discard leaves no operation in flight.

The timeline interaction lost the continuation after the watch in all five frames. It
now recovers on Discard, continues to the proof, reopens it and returns through Previous.

## A late Open reply cancelled a manual claim's visit

After leaving Home and returning, a person could claim a task from the watch before
Open replied. Open then cleared the destination on the claim it found by row, or
submitted another claim if the first had already answered. Each press now receives
its own navigation intent on creation. Open leaves an existing claim alone.

The Page tests delay Open until before and after the manual answer, then deliver the
session row. Both cases now visit the session once. Without a manual claim, Home stays put.

## A failed dependency refresh looked successful on the board

The live task used the presence of a commit to label a scan. Work also discarded the
diagnostic when no scan had succeeded. Work now carries the analysis flag and failure
through submission. Views checks for failure first on every surface.

The Work tests exercise a failed first scan and a retained commit. The Views tests compare
both task readings with the draft and repository. The Page regression failed in English
and Chinese before the fix and passed in both afterwards.

## A withdrawn start exposed its tree during cleanup

A kill by name could return `GroupEnded` between a rejected start and completion of the
tree's asynchronous release. Hal kept the tree to retry cleanup and exposed that same entry
to callers. Stream disposal could even begin before Hal heard the rejection.
[The table](../src/Daoris.Hal.Service/Table.cs) now hides the name until acceptance.
An ungrouped start orders the next act on its generated name. Group end and shutdown
still wait for release and can retry it.

The [service test](../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs) holds the program
through a failed group end and checks for `NotFound` before allowing exit. It reproduced
`GroupEnded` before the fix. The ungrouped case queues a kill through the public client
while the withdrawn start is still at the platform. It checks for `NotFound` while the
program still holds up cleanup. All 48 tests passed with
`dotnet test tests/Daoris.Hal.Service.Tests`.

