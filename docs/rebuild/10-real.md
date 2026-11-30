# Wave 4a, slices 2 to 4: real agents, permissions through the judge, the role-holder runner

These three slices, with the Host (`08-host.md`), reach M1.5: a real ask on this repository lands through the product,
headless. Tests first by shape in each (the land tool enforces it).

## Slice 2, Agents: a real build, and the shapes recorded

- The `Real` tests become a set, run only with `DAORIS_REAL_AGENTS=1` and the program paths given by environment
  (`DAORIS_CLAUDE_ACP`, `DAORIS_CODEX_ACP`), under the machine's own sign-in (no account home): Claude through ACP builds
  on a scratch repository (writes a named file, commits, ends its turn); Codex through ACP reads it read-only and answers
  `PASS` as its last message. Each stays small: a one-line task, one turn.
- Every shape the notes mark unrecorded is recorded from those runs into `02-agents-harvest.md` and turned into a table
  test from the recording (with private names, paths and keys cut): `authMethods`, the auth-required code, the model and
  effort config ids, a usage read's answer, the tier an ACP agent reports, the words of a refusal. A guessed word that the
  recording contradicts is fixed.
- Casting gives a role's agent its model and effort (`casting.json`: role → agent, account rule, model, effort); Lines and
  Delivery pass them in `StartRequest`; `TierRan` says what was asked, acknowledged and ran.

## Slice 3, Lines: a builder's permission asks through Work's judge

- Each permission ask becomes an act (`Act(kind, place, actor, paths)`): a tool that writes inside the line's copy is
  `none` by the seed; a shell command naming `git push` is `remote.push`, a forced push or a reset of a shared branch is
  `history.rewrite`, a path outside the copy is `reach.widen`, a delete outside the copy is `data.delete`; anything the
  table cannot class is its own kind `unclassed`, which the judge reads as `owner` (the closed kinds list gains it).
- `none` → AllowForRun; `role` → a question to the role's holder (Work), the agent waiting on the answer within the
  ask's deadline; `owner` → a question to the owner, the line's row NeedsYou; a timeout denies with its reason.
- A connector gives the builder two tools over the Host's pipe: `ask` (a question to a role, the answer returned) and
  `say` (a word to its line's supervisor). Nothing else: no tool lets an agent close, approve or land.

## Slice 4, Work: the role-holder runner

- A kernel port `IInquirer` (the shape of `IAgents.InquireAsync`), implemented by Agents and wired by the Host, so Work
  stays on the kernel alone.
- When a role question is asked and casting names a holder, Work starts an inquiry with the holder's agent, account rule,
  model and effort, read-only, the question's words and its place as the prompt, the deadline the question's; it binds
  the run's session as the question's `HolderSession`; the holder's last message beginning `YES` or `NO` (the rest its
  words) is its answer, with the tier that ran; anything else is `Broken`. A holder that cannot start, times out or is
  refused moves the question up its line.

## M1.5

A real ask through `daoris-host ask` on a scratch copy of this repository: a real Claude builds, the declared gates run, a
real Codex reads, it lands, `rows` shows the quest Done, and every agent's tier is said. The owner then sees it run before
the window is built.
