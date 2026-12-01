---
name: set-up-documents
description: you set a repository up for agents, or repair its brief, area documents and records
---
# Setting up a repository's development documents

Every session pays for what this sets up: the brief on every start, an area document on every change, a missing line on
every search. Done by accretion the brief outgrows an agent's byte limit and loses its tail, and the records grow until
nobody reads them. The result changes what every later session reads, so leave it for a person to see whole.

## Before you start

- **The repository's own words are kept.** Every step moves, trims or declares what is already there. Nothing is deleted
  until each of its lines is somewhere else; the test for a line is not "is it obvious" but "does anything else say it".
- **This repository only.** A document another repository should change is a request to whoever works there.

## Steps

1. **Inventory by role.** For each role name the file that plays it, or none: brief (the root instruction file), router,
   area documents, backlog, archive, decisions, fix log, changelog. Note a file playing two roles. Measure the brief in
   words and bytes.
2. **Trim the brief** to what every session needs and cannot derive: who decides what, where things are, how work lands,
   the build and the one command that means done. Move each line that fails that test to the tier that holds it: what one
   part needs to that part's area document, a deep dive to its own document, history and what was rejected to the
   decisions, status and counts to the backlog, a permission to the declaration.
3. **Write one area document per part a change is made in**: the lines to start at, one exemplar, the folder new
   behaviour goes in, the filtered test command, the traps, and per kind of addition the place, the registration and the
   check that fails until it is there. List them in the router.
4. **Trim the records to their shape.** Backlog rows of a line or two, each naming its area document. A finished row
   leaves for one archive line. A decision only for a choice that rejected an alternative. A fix entry only for a
   regression, naming its root cause and the commit that introduced it. Old entries stand as written.
5. **Declare the safe work**: the checks a session runs after every change, the build, the install from the lockfile; one
   exact command each. It takes effect when the owner accepts it.
6. **Measure.** Each document against its ceiling in words; the brief against the smallest limit among the agents the
   repository serves. Over is reported, never hidden: move, then condense, then raise the ceiling with the reason.
7. **Check and hand over**: each line that left the brief and where it went, each area document written, each record
   trimmed, the declaration and what it allows, every measure against its ceiling.

## The shape of each document

- **Area**: purpose in a line; where to start; the exemplar to mirror; the traps; how to add to it; the test command.
- **Decision**: the choice, why, and what was rejected. Nothing else.
- **Backlog row**: the outcome, the area document, what blocks it.
- **Archive line**: what landed, the commit, the date.
- **Fix entry**: the symptom, the root cause, the commit that introduced it, the test that now fails without the fix.

Replace every placeholder you write; one left in place reads as an instruction to whoever opens the file next.
