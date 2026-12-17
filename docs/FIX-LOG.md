# Fix log

Root cause, fix, and verification for non-trivial defects — the record version control cannot carry:
a diff shows what changed and never why the old behaviour was wrong. Newest first. The knowledge
service indexes this file per entry, so a sibling can ask "has anyone hit this" without opening the
repository.

Defects before the rebuild (D4) are in the reference area's copy of this file (`local/reference/docs/FIX-LOG.md`).

## A withdrawn start exposed its tree during cleanup

A kill by name could return `GroupEnded` between a rejected start and completion of the
tree's asynchronous release. Hal kept the tree to retry cleanup and exposed that same entry
to callers. Stream disposal could even begin before Hal heard the rejection.
[The table](../src/Daoris.Hal.Service/Table.cs) now hides the name until acceptance.
An ungrouped start orders the next act on its generated name. Group end and shutdown
still wait for release and can retry it.

The [service test](../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs) holds the program
through a failed group end and checks for `NotFound` before allowing exit. It reproduced
`GroupEnded` before the fix. The ungrouped case disposes the streams before reporting
rejection and caught the disposed entry at lookup. All 48 tests passed with
`dotnet test tests/Daoris.Hal.Service.Tests`.

