---
name: compatible-builds
when: you change what a store keeps (a table's columns, a file's keys, a stored name or value), or are tempted to keep a reader, a migration or a guard for a record an earlier build wrote
---
# Compatible builds: none, every store has the one current shape

No build reads a record in a shape an earlier build wrote (D323). A change to what a store keeps changes the shape, the
writer, the reader and the tests together and leaves nothing behind that accepts the old shape. A store an older build
opens after a purge is not supported.

## What goes with a change of shape

- **The old reader**: a key, column, file, stored name or lock field that only an earlier build wrote is read by no code.
  A value outside the current shape is refused as unknown or read as absent, never mapped to a former spelling.
- **The migration**: none is written. Edit the store's one creating statement; a store whose shape moved is purged, not
  converted.
- **The shim and its test**: a test that lays an older record to prove it still reads leaves with its reader. A comment
  saying "kept for records already written" is a reader this rule removes.

## What stays

- **A guard that refuses a store a newer build wrote**: it reads no older shape, it declines a newer one.
- **A shape a current writer still produces**, even where often absent, is current. Find the writer before you delete a
  reader: where none remains it is an old record and goes.
- **A file a person or a repository wrote** (a declaration, a lock, hooks): an older shape there is still in front of this
  build, so refuse it with a sentence saying what to do. Never crash on it and never ignore it in silence.
- **Wire fields an older peer may omit** while both ends run as one release are not records.

## How to apply

Change the shape in place: rename the column, drop the key, replace the value, in one change. Add no second reading "for
now", no nullable column or version stamp kept to protect rows from older builds. Say once in the change's note that older
builds over a purged store are not supported. A test lays only the current shape.
