# Delivery harvest

> **History (2026-12-19).** A lesson recorded from the old Delivery code, which is not in the solution. Current truth: [note 49](49-layer-5.md#delivery).

## What the reader needs to know (READERWORDS1)

At M1.5 the checks had passed, but the reader received only the patch and the repository brief. Unable to rerun
the checks in a read-only copy, the reader gave no verdict word. Delivery counted that as `Broken` and asked again
one minute later. The prompt should name the completed checks and their outcomes and tell the reader to skip
rerunning them. The verdict still needs to start with `PASS` or `RED`.

See `e0ff083:TASKS.md`, the M1.5 account in `docs/task-archive.md` and `DeliveryReader.cs` and `Judgement.cs`
in `src/Daoris.Delivery/` at `abf13f2`.
