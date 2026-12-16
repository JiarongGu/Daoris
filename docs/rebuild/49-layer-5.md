# 49: programs, plugins and the work flow (D34, D35)

Layer 5 takes the person's words to a change proved on the repository's line. Each service is a
[charter member](39-configuration.md#rules-and-the-charter) with its own
[taking group](40-bus.md#consumers-and-groups). It folds its facts, asks the others on the
[bus](36-microkernel.md) and never reads their state. A restart recovers work by its
[request key and committed facts](43-once.md).

## Work

Work keeps the goals, tasks, notes, dependencies, claims and order on the board. It alone starts
[sessions](41-runtime.md). Starting one in the task's copy claims that task for the life of the
session. A helper shares the writer's claim. [The runtime](41-runtime.md#following-one-session)
bars a second writer even when a session has given up its place on the machine.

Agents can `claim`, `note`, `split`, `wait`, read `status` and see the `board`. Each child brief
includes the person's words verbatim. [`ask` and `hand_back`](41-runtime.md#inputs-between-turns)
keep their meanings. Agents have no `say` door. The service with a reason to steer a running
agent sends the message in its own name. The transcript, agent and
[window](46-thin-window.md) see who spoke.

Admission has one door for sessions and programs. It measures what fits on the machine.
Among requests that fit, prefer the repository holding least, then the session holding least,
then the oldest request (D16). There is no parallel count per scope.

## Copies

Copies owns every git act through [Hal](38-hal-service.md), the assignment of copies to work,
the disk budget, saves, removal, the merge rule and proof of landing. Follow Orca's design
in the order the person needs each operation.

1. Distinguish the project, the checkout and the occupant. A new occupant at an old path
   cannot inherit a removal meant for the old one. Reserve before creation, record lineage,
   create `daoris/<task id>`, carry the declared files and run setup. Lock a held worktree.
   A request that fails for a reason of its own leaves the queue so the next can proceed.
   Measure creation time before considering a preparation pool.
2. Accept every return. Before any clean, save leftovers under `refs/daoris/saves/<id>`
   and list ignored files the ref cannot keep (`worktree-at-risk-local-files.ts`).
   Check identity again before removal (`worktree-removal-path-identity.ts`). Move the
   checkout aside for deletion that can resume after a crash (`worktree-trash.ts`).
   Delete a branch only once its change is proved on the line.
3. At a merge take the line's copy for declared generated globs. Merge records by row id.

On Windows enable git long paths, clear the `GIT_*` variables that locate a repository or
checkout and set `GIT_OPTIONAL_LOCKS=0` on reads. Report a stale `index.lock` by path.
Never delete it.

## Delivery

Delivery carries one candidate through the requirements in the committed `daoris.json` read
at the head of the destination line. The candidate identifies the change independently of
that head. All requirements are owed. Admission may run them in any order. Checks and readers
use proof copies at the candidate, separate from the builder's copy.

| Requirement | What satisfies it |
|---|---|
| `run` | The declared program passes. |
| `role` | Work starts the supervising role in a separate session on the candidate. The reader returns a passing verdict. |

Give the reader the available check outcomes and the verdict format. Keep a pass by patch id
so it survives a clean replay. No making session can read its own change (D12). Use different
families for the wide and close readings where two are ready. Determine family from the
[model that ran](41-runtime.md#the-driver-interface). Otherwise use another session of the
same family and say so (D35).

Ask a required reader that gave no verdict again up to three times, then stop with the reason.
A vacancy has a deadline and one final notice. Every failure returns to Work with findings.
A fix starts a fresh session in the same copy with the task, its notes and the findings.
After the declared tries the task gives up and reports what was tried.

### Land after all pass

Only one landing can hold a destination at a time. Put a change to `daoris.json` or
`daoris.lock` to the person. Run only the declared land command. Copies proves the result
by content, following Orca's `localBranchHasNoUnmergedChanges` in `local-branch-merge-proof.ts`.

| Evidence | Result |
|---|---|
| The candidate is empty | Not landed |
| The nonempty change adds nothing to the line, including after squash or replay | Landed |
| The change would still add content | Not landed |
| The comparison cannot decide | Unknown. Return a failure with the conflict paths. |

These guarantees cover landings Daoris manages. An agent in a full harness can run git itself.

## Records, plugins and Map

Notes and findings are facts for the [record reader](36-microkernel.md#the-layers-and-what-each-does).
A retrospective is a role session proposing a documents change through this same flow.
There is no knowledge store. Daoris and the memory product never call each other (D9).

Plugins serve tools with descriptions and argument schemas under the caller's permissions.
Outside rules apply within their scope. Map comes last and supplies the relationships between
repositories and the code that briefs need.

## Slices in order

1. This note, one writer per checkout and attributed input in layer 3.
2. Typed doors and instructions.
3. The charter from the wiring and the spread across accounts.
4. Measured admission.
5. Copies.
6. Work's board.
7. Split and wait with steering.
8. Delivery's `run` requirements.
9. Role requirements.
10. Land.
11. The record reader and the retrospective.
12. Plugins with outside rules.
13. Map.
