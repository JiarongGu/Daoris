# 215. What a service needs to run

A service that asks the machine to act uses its contract. Only the program
assembling the system supplies an implementation. A test can assemble that
system too. The two uses have different dependencies even when the test lives
beside its service in the same unit.

## The reference table

The [reference census](../../tools/references-census.ts) already distinguishes
production from tests. The [unit table](../../tools/units.json) now puts the
platform service used by a test fixture in `testReferences`. This also applies
to the extra dependencies of the Git adapter, configuration, map and work
tests. Units consisting entirely of tests still declare their own references.

Work.Service and Records used no type from Hal.Protocol. Both now build
without a direct reference to that assembly. Hal.Calls carries values and
results in the same namespace as Hal.Protocol. A namespace alone does not
identify the package a consumer needs. See [the package table](140-packages.md).

The reference test wires a platform service into a runtime test and also
plants the same dependency in the runtime itself. Only the latter is a
violation. Looking only at the actual graph would miss an allowance a future
change could accidentally use.

## What remains in a record

Copies keeps the identity of a retained result and answers browse requests.
No caller needs a separate request to read a blob. The old request is gone
from the group’s declaration. [Hal](210-a-moment-of-trouble.md) also declares separate groups for
file operations, leases and watches, and programs. Group membership is part of the record, so
[record version 45](36-microkernel.md#store-compatibility) starts in a fresh
home. Keep an existing home with the build that wrote it, or [bring it into a new one](227-bringing-an-earlier-home.md). An earlier build
over a purged store is unsupported.
