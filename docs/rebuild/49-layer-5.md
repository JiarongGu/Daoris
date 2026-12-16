# 49: programs, plugins and the work flow (D34, D35)

Layer 5 takes the person's words to a change proved on the repository's line. Each service is a
[charter member](39-configuration.md#rules-and-the-charter) with its own
[taking group](40-bus.md#consumers-and-groups). It folds its facts, asks the others on the
[bus](36-microkernel.md) and never reads their state. A restart recovers work by its
[request key and committed facts](43-once.md).

Give each new service a `Service` declaration in its module. Include it once in
[Wiring.Compose](../../src/Daoris.Host/Wiring.cs). The host gives the charter to the kernel
and the same composition to configuration. It attaches every member on open. Start the
service with the handle under its declared name. Its publications and direct notices belong to it
alone. Its requests stay callable under the caller's permissions.

## Work

Work keeps the goals, tasks, notes, dependencies, claims and order on the board. It alone starts
[sessions](41-runtime.md). Starting one in the task's copy claims that task for the life of the
session. A helper shares the writer's claim. [The runtime](41-runtime.md#following-one-session)
bars a second writer even when a session has given up its place on the machine.

Put standing repository and role instructions in the [settings block](39-configuration.md#the-settings).
Work sends only the task's brief at start. The first successful preparation pins the
instructions and brief separately, ahead of any early messages. Moves and resumes
keep the recorded instructions, and helpers inherit them with a brief of their own.

Declare each Work door's `description` and `input` using the
[schema subset in configuration](39-configuration.md#the-settings).
The agent sees both. For a typed door such as `split`, the service receives the checked
argument object as JSON in the act body. A call with no arguments passes `{}` if the
schema allows it. The task brief can be one field among several.

Agents can `claim`, `note`, `split`, `wait`, read `status` and see the `board`. Each child brief
includes the person's words verbatim. [`ask` and `hand_back`](41-runtime.md#inputs-between-turns)
keep their meanings. Agents have no `say` door. The service with a reason to steer a running
agent sends the message in its own name. The transcript, agent and
[window](46-thin-window.md) see who spoke.

[Admission](50-admission.md) has one door for sessions and programs. It reads available
memory and idle processors through Hal, allowing for work still growing. It learns peak
bytes and processor time per wall second from successful runs. For each measure it takes
the largest of that key's last three samples plus a tenth. Among requests that fit, prefer
the repository holding least, then the session holding least, then the oldest request (D16).
Once a session has waited its span, later sessions wait behind it (D36). Programs remain
eligible. The first of a family goes even under pressure.

Automatic starts, resumes and moves count active sessions and pending destinations once
each and take the least busy eligible account in configured tie order. Sessions waiting on
the same [provider and account](44-limits.md#hold-and-wake-once) share one probe turn.
Only a turn on that provider and account can answer. A confirmed uninterrupted yield
wakes each waiter when idle. Another limit gives them one next probe time.

## Copies

[Copies](../../src/Daoris.Copies/CopiesService.cs) owns worktrees, saves and the disk
budget. Use [CopyClient](../../src/Daoris.Copies/CopyClient.cs) on the caller's handle.
The four requests take JSON bodies and answer `copies.done@1` with the result or
`copies.refused@1` with the reason. A creation key identifies one attempt across restarts.

| Request | Input | Result |
|---|---|---|
| `copies.take@1` | Main checkout in Hal's path form, task id and local source branch | A locked worktree on a new `daoris/<task id>` branch at the resolved tip |
| `copies.proof@1` | Same fields plus the full commit id on the named branch | A separate locked worktree detached at that commit. Returning it leaves the source branch alone |
| `copies.return@1` | Occupant id from either lease | Release with cleanup pending. A repeated return reports the last save ref, ignored paths at risk and any pending reason, and retries unfinished cleanup |
| `copies.usage@1` | `{}` | Bytes held and the budget in bytes |

One taking group serializes changes to the budget. Measure file lengths under the home's
`copies` directory, including ignored output and trash, skipping links. The repository owns
its object database. The host supplies the budget (10 GiB by default). Measure before creation
and again after setup. Over budget, report both numbers and release any new worktree.
A failed request leaves the queue. The held fact records creation time for the later decision
on a preparation pool (D34).

Record the reservation, source commit, branch and unique path before creation. Mark a new
branch's reflog and the worktree lock with the occupant id. Record the directory identity
before setup. Only a failed take can undo its own unused branch at the original tip.
Read `copies.carry` from the main
checkout's committed `daoris.json`. Copy only relative files through no link on either side
that Git ignores and leaves untracked in the new checkout. Run optional `copies.setup`
(an array of program name and arguments) there through [Hal](38-hal-service.md). Verify
branch and commit again. A proof must still be detached with both index and tracked
files matching the candidate. Commit the held fact, including the caller's consumer id,
and the answer together. A successful handoff takes precedence over late cancellation.
Return the copy through the usual path when its holder ends. A kernel restart ends all
previous holders. Reopening Copies alone preserves leases held by live consumers.

Accept every return. Record and answer the release immediately. **Delete only what a
verified save covers.** Pending means Work and Delivery can release their claims and
continue. Copies keeps the remaining files against its budget, records the reason and
retries on another return or restart. Cleanup has its own deadline, including after a
cancelled take. Delete a task branch only once its change is proved on the line (Land, slice 10).

Give each save of changes, deletions and untracked files a fresh private index. Remove it
after the attempt and clear abandoned private indexes and their locks in that worktree's
registration at the next save. Create each
`refs/daoris/saves/<id>/<save>` only if absent and verify its commit. The first parent
keeps the tip and a second keeps a distinct staged tree. Pin a moved clean tip directly.
Even a clean status needs a check for nested repositories and submodules. An incomplete
scan, unresolved conflict or uncertain identity leaves the copy pending. Keep cleanup
pending if the registration contains a `modules` directory. It can hold commits outside
the save even after the submodule is deinitialized.

Follow [Orca](../entries/orca-index.md) on ignored files, identity and removal. Expand
ignored directories apart from regenerable output. Skip links and byte-identical files
in the main checkout. Keep the copy pending for ignored files at risk, including uncertain
comparisons. Record the report and save before moving the checkout aside. Recheck directory
identity, registration in both directions and the lock reason. After the move, including
any Windows hold, scan again and save any change. Verify the checkout and record
`copies.deleting@1` with the save and directory identity before the first deletion pass.
Reopen resumes unfinished returns and abandoned reservations from Copies' facts. Until
deletion starts, retry the scan even in trash. Once it starts, Hal checks the recorded
directory identity on each pass. Cleanup can finish even if a previous pass removed `.git`.

- An ignored file added with `git add -N -f` escapes the scans.
- A returned copy has no session. The save does not cover files written after return begins.

Git runs through Hal's process door. Keep the long-path option, clean environment and
concurrent pipe reads from the old runner to handle Windows paths, prevent inherited
`GIT_*` settings from redirecting work and avoid a blocked pipe. Set `GIT_OPTIONAL_LOCKS=0`
on reads. Leave line endings to the repository. Report `index.lock` by path and leave it
in place. The old keeper's intent and completion records now use the bus so a crash leaves
one history. Its reusable slots, local Git library, network operations, builder tools,
snapshot readers and window rows have no job in this slice.

## Delivery

Delivery carries one candidate through the requirements in the committed `daoris.json` read
at the head of the destination line. The candidate identifies the change independently of
that head. All requirements are owed. Admission may run them in any order. Checks and readers
use proof copies at the candidate, separate from the builder's copy. Each reader is the
sole writer of its proof copy.

| Requirement | What satisfies it |
|---|---|
| `run` | The declared program passes on the candidate tree. Record the requirement, tree id and result together. |
| `role` | Work starts a separate session of the supervising role for each requested reading. Every reading must pass. |

This repository requires two readings (D35). Its `role` requirement will ask for both in
one entry of `checks` in `daoris.json`.

```json
{ "name": "reader", "role": "reader", "readings": ["wide", "close"] }
```

Give each reader its scope, the available check outcomes and the verdict format.
Record each reading separately with the requirement name, scope, patch id, verdict,
findings, reader session and the [model that ran](41-runtime.md#the-driver-interface),
including its tier and family. A wide verdict satisfies only the wide reading. No making
session can read its own change (D12). Use different families where two are ready.
If only one family is ready, use distinct sessions of that family and record why.

Ask a required reader that gave no verdict again up to three times, then stop with the reason.
A vacancy has a deadline and one final notice. Every failure returns to Work with findings.
A fix starts a fresh session in the same copy with the task, its notes and the findings.
After the declared tries the task gives up and reports what was tried.

### Land after all pass

Slice 10 owns both merge rules. Take the line's copy for declared generated globs
and merge records by row id. Neither rule runs when Copies makes or returns a checkout.

Only one landing can hold a destination at a time. Put a change to `daoris.json` or
`daoris.lock` to the person. If the line moves after checks, read the requirements at its
new head, merge the candidate with that head and run every `run` requirement again on
the merged tree. A reading carries over a clean replay when its patch id and requirement
are unchanged. A changed patch or conflict resolution needs fresh readings.

Land only when every required reading has passed and every `run` has passed on the exact
tree about to land. Run only the declared land command. Give it the expected candidate, tree id and
destination head. Refuse any drift and prove the new result before trying again.

**In this repository Delivery stops at “ready to land”.** It stays there until
[`tools/land.ts`](../../tools/land.ts) has an expected-candidate mode that refuses drift
and [`daoris.json`](../../daoris.json) declares the land command and both readings.
The present single `reader` entry leaves the two scopes unspecified.

After the declared command runs, Copies proves the result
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
The doors a repository or plugin declares may add actions and narrow permissions.
They may never loosen an existing rule.
Outside rules apply within their scope. Map comes last and supplies the relationships between
repositories and the code that briefs need.

## Slices in order

1. This note, one writer per checkout and attributed input in layer 3.
2. Typed doors and instructions.
3. The charter from the wiring and the spread across accounts.
4. Measured admission.
5. Copies (built). Task and proof worktrees, return with saves and an at-risk report, measured disk budget.
6. Work's board.
7. Split and wait with steering.
8. Delivery's `run` requirements.
9. Role requirements.
10. Land, including generated globs, records by row id and proof of landing.
11. The record reader and the retrospective.
12. Plugins with outside rules.
13. Map.
