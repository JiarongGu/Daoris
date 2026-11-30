<!-- daoris:rules — generated; edit the canon, not this -->
# Doctrine

Generated from the shared canon; edit the canon, not this. `daoris reconcile` says how to keep a local edit.

## Where things are

- knowledge and skills, each with when it applies: `.claude/INDEX.md`, searched for your kind of change

<!-- daoris: core/core/rules/every-session.md @ 0.0.1 — canonical; edit via `daoris upstream` -->

## Rules for every session

1. **Ask the owner only what the risk policy puts to them.** Whether an act needs a yes, and whose, is one declared
   policy: where it declares none nothing waits, and only acts it classes theirs, and changes to the policy itself, go
   to the owner. With none: direction and targets, money and budgets, sign-ins and credentials, marked releases,
   history rewrites, deleting their data, publishing outside. The owner owns the outcome, not the steps: decide the rest, alone or with another agent; record
   why and go on. A question to the owner says what it is, what yes does, what no does
   and where to look. Work you cannot finish is reported as "gave up" with what you tried, never asked about.
2. **Ownership is local.** Change only this repository. What another needs is a request to whoever works there, with
   the evidence: a quest where a request system exists, a message to its owner where none does. Already touched one?
   Stop and say so (`reaching-in`).
3. **Delivery follows the risk policy:** what may run, land and publish unasked is declared (a policy,
   else a declaration beside the gates) and its brief names where; add no human step it does not name. Before landing come two agent reviews, wide (design, effects
   beyond the change) and close (details, edge cases, tests), from different agent families where two are ready.
4. **One way per job.** A better way deletes the old one in the same change: code, commands, options, words, defaults.
   An older reader kept for records already written names the condition that ends it.
5. **No private names** in tracked files or commit messages: machine paths, private repository, employer or customer
   names, credentials. Write a relative path or a neutral stand-in; keep private context untracked. The scan is a net,
   not a licence. A committed leak needs a history rewrite, the owner's call: report it at once (`leak-repair`).
6. **Act on what you read now.** A brief, note or memory is an earlier reading: read the tree, branch and check again
   before acting on them, and stamp a fact you pass on with its commit. Report each check as passed, failed or not run,
   with its command; a stand-in or a story proves only itself.
7. **Your done ends your turn, not the work:** a failed check or review comes back to you; carry it to landing.
8. **Stop what you start, and only that.** Every wait and background run has a deadline; stop no process or session
   you did not start. Remove a worktree you made, a subagent's included, saved first (`subagent-worktrees`).
9. **Use the file tools** to read, search and edit, never a script or a console redirection (`file-tools`). Scratch
   goes in the repository's ignored folder, never OS temp. Never route a command around an approval; pause before a
   destructive one.
10. **Project facts live in the repository,** never in an assistant's global memory.

<!-- daoris: family/packs/family/rules/family-pins.md @ 0.0.1 — canonical; edit via `daoris upstream` -->

# A family pins landed commits, and moves a pin as a change of its own

**A repository that builds against another pins one commit of it, landed on its line, and builds against that
commit, never against the neighbour's checkout as it happens to stand.**

## Why

A branch, a tag or "latest" names a different commit tomorrow, so a build that was green turns red with no change in the
repository that failed. A pin moved inside a feature hides what the move forced; a sibling checkout read as it stands makes
one machine's build differ from another's.

## How to apply

- **Never pin a branch, a tag or "latest".** The pin is one full commit id on the producer's line, kept in the consumer's own
  lock file, one pin for each producer. Two consumers may pin different commits.
- **A pin move is a change of its own.** It changes the lock and only what the move forces in this repository, never a
  feature. Run the checks at the new commit before landing it. If they stay red, leave the pin where it was and say the
  failing case to the producer's owner: the line stays green, and the producer fixes or says what to change.
- **Moving code into a shared repository is three changes, in order:** the shared repository gains the code with its tests
  and attribution; each consumer moves its pin to that commit; each consumer deletes its copy, its tests unchanged.
- **A feature across repositories lands its consumer part with the pin moved to the commit the producer's part landed.**
  Never land the consumer first and move the pin later, and never pin a commit that is not on the producer's line.
- Never write into another repository to move its pin: ask its owner, with the commit and the evidence.

Where a tool checks the family, run it before landing a pin move; where none does, read each pin against its producer's
history by hand.

<!-- daoris: core/core/rules/how-a-change-goes.md @ 0.0.1 — canonical; edit via `daoris upstream` -->

## How a change goes

1. Start from your brief or row, then the area document of the part you change. Find names through the index where one
   is generated, and read the ranges it gives, not whole files. Look the library (decisions, archive, fixes) up for a
   reason, never to orient; before reversing a rule an area states, look up why it stands.
2. Mirror one exemplar; new behaviour goes in a unit of its own.
3. Write the test first, see it fail, then the code: relations, never durations (`test-worth`).
4. In the same commit, rewrite each area sentence the change made false, in the present tense. Write a decision only
   for a choice that rejected an alternative; a finished row leaves the backlog for one archive line.
5. Run the checks your diff can reach (the brief names them); commit when green as `type(scope): what changed`, with
   your maker's `Co-Authored-By` line. A regression fix names its root cause and the commit that introduced it.
6. Land only the way the brief names. A red main line comes first.
<!-- /daoris:rules -->
