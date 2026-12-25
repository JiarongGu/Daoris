---
name: test-worth
description: Use when you write, change, cut or quarantine a test, write the test of a fix, review a change whose tests grew faster than its code, or find a test that passes alone and fails beside others
---
# A test earns its place, and says what it guards

Write a test for a behaviour a plausible change could break that no other test would catch. Assert how things relate,
not what the project happened to choose. Never assert how long something took.

## Why

A test is code every later change pays for: it runs, it breaks, it is read, it is updated. One that guards nothing still
charges all four, and a green run looks identical with it and without it. One repository's tests grew to twice its
production code and restated it (a count of call sites, a whole message where one phrase mattered, the value a setting
held on the day it was written). Each failed on edits that broke nothing, and a test that fails on unrelated edits is
updated by rote and stops guarding.

Time is the sharpest case. "Under a second" passes on a free machine and fails on a loaded one, and no change can break
it: it measures the machine. It trains readers to rerun red until green, which is how a real regression gets rerun away.

## How to apply

- **Ask what plausible change the test would fail on, and what else would catch it.** If none, or another test fails on
  the same change, it is not earning its place. Name the behaviour in its title.
- **Assert relations**: inside, wider, changed, unchanged, before, after, at most, the same as the input said. Pin a
  value only where it is the contract (a protocol, a stored format, a documented limit).
- **Never assert a wall-clock duration.** Instead:
  - assert the relation the clock only measures: the held answer came back while the work still ran; the cache was read
    and no process started;
  - hand the code a clock or sleep the test advances, where it takes one from a seam;
  - leave speed to a check that judges durations across the suite, naming and ranking the slow ones;
  - give a wait that must end a bound the test's own timeout holds: its failure is a hang, not an assertion.
- **A fix's test fails without the fix.** Run it against the code before the fix and see it fail for the bug's reason; a
  test never seen red proves only that it passes.
- **Beside work that goes on, assert only what has already happened.** A process, a background loop or an earlier
  instance runs in any order on a loaded machine, so a test that passes alone and fails beside others asserted early:
  - wait for the fact you assert from whoever writes it last: one part finishing its step says nothing of the record
    another writes after it;
  - assert an absence only once nothing can still add to it: what could add has stopped, or a fact closes it;
  - stop the old instance before changing what a restart reads; one still running reacts too;
  - read a file another process writes sharing every access, and take an unreadable or unparsable read as not yet;
  - bound repeated rounds by time as well as count, so a loaded machine runs fewer rather than passing the hang bound.
  A sleep, a retry of the assertion or a longer bound leaves the race in place.
- **Cutting or quarantining tests is a change of its own.** List each test removed, skipped or marked flaky, with why it
  guarded nothing or what now guards it. A deletion folded into a feature, or a skip with no owner and no date, is a
  loss nobody reviewed.
