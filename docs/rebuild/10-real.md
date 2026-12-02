# Wave 4a, slices 2 to 4: real agents, permissions through the judge, the role-holder runner

These three slices, with the Host (`08-host.md`), reach M1.5: a real ask on this repository lands through the product,
headless. Tests first by shape in each (the land tool enforces it).

## Slice 2, Agents: a real build, and the shapes recorded

- The `Real` tests become a set, run only with `DAORIS_REAL_AGENTS=1` and the toolchain of the home `DAORIS_HOME` names
  (what `agent update` installed there), under the machine's own sign-in (no account home): Claude through ACP builds
  on a scratch repository (writes a named file, commits, ends its turn); Codex through ACP reads it read-only and answers
  `PASS` as its last message. Each stays small: a one-line task, one turn.
- Every shape the notes mark unrecorded is recorded from those runs into `02-agents-harvest.md` and turned into a table
  test from the recording (with private names, paths and keys cut): `authMethods`, the auth-required code, the model and
  effort config ids, a usage read's answer, the tier an ACP agent reports, the words of a refusal. A guessed word that the
  recording contradicts is fixed.
- Casting gives a role's agent its model, effort and harness mode (`casting.json`: role → agent, account rule, model, effort, mode); Lines and
  Delivery pass them in `StartRequest`; `TierRan` says what was asked, acknowledged and ran.

## Slice 3, Lines: a builder's permission asks through Work's judge

- Each permission ask becomes an act (`Act(kind, place, actor, paths)`). The classifier is an allow-list, never a
  deny-list of bad commands, which cannot be made complete. `none` is given only to a file tool's write or edit whose
  real path (links and junctions followed) is inside the line's copy and not under any `.git` or `.claude` nor a
  `.mcp.json` (the agent's own settings and servers, by which a builder in ask mode could switch its asks off), to a read inside the copy,
  and to a short list of read-only commands (`git status|diff|log|show` without `-c` or `--output`, `ls`, `dir`, `cat`,
  `type`), each matched after tokenizing (quotes and `.exe` stripped, case ignored) and only when the command has no
  separator, pipe, redirect or substitution. A command that shows a named kind keeps it when recognised: `git push` is
  `remote.push`, a forced push or a reset of a shared branch `history.rewrite`, a path beyond the copy (glued redirects
  and options included) `reach.widen`, a delete beyond it `data.delete`. Everything else is its own kind `unclassed` (the
  closed kinds list gains it), which the seed judges `role` with the role `permissions`: a permission-reviewing agent
  reads the command and answers. The seed keeps only `history.rewrite`, `data.delete` and `policy.change` as the owner's.
- An allow-once verdict never chooses the agent's `allow_always` option; where only that is offered, the ask is rejected.
- `none` → allowed once (an allowance for the run is the agent's by tool, so a later ask beyond the copy would pass
  unseen); `role` → a question to the role's holder (Work), the agent waiting on the answer within the ask's deadline;
  `owner` → a question to the owner, the line's row NeedsYou; a timeout denies with its reason. A role with no holder
  walks up to the final exit.
- Two restrictions are cast per role, each optional and apart, in the role's row of `casting.json` (owner, 2026-12-02):
  - The harness's own access limits, `mode`: `own` (the default, for every role and the front desk) sets none, so the
    harness runs its own default (Claude's `auto`, which decides alone; Codex's `agent`, its own review), as long-running
    work needs; `full` its full access (Claude's `bypassPermissions`, Codex's `agent-full-access`), where no ask arises;
    `ask` its ask mode (Claude's `default`, Codex's `workspace-write`), whose asks go through the judge as above, and acts
    the agent's own settings allow pass unasked, the owner's configuration. A harness with no such mode refuses the start
    with its reason. The rail states the mode the agent reported, never the one asked for, and follows a later one.
  - Daoris's provision limit, `daorisOnly` (only Daoris's tools: its served tools and plugin tools, the harness's own
    removed), off unless named. It is the next slice, with Daoris's own tool set; until then a row that names it on is
    refused, the table unread and every role vacant, saying it is not built yet.
  - The one setting an earlier build had, `access` (`restricted` or `full`), is refused, never read as a mode: a row that
    still names it leaves the table unread, and the walk says `mode` replaced it (`work.tried.access`). The file is the
    owner's, so the refusal says what to write (compatible-builds); mapping `full` to `full` would be the old reader it
    removes. Readers and holders stay read-only.
- A home with no `casting.json` casts the machine's Claude (through ACP) as the `permissions` holder and the machine's Codex,
  on model `gpt-6.2-sol`, as the `reader`, so a fresh home
  is usable and nothing waits on the owner unless the policy makes it theirs. The Host runs the holders.
- The line serves its builder three tools over the builder's own ACP connection (`StartRequest.Tools`, an `acp` server in `session/new`,
  answered to `mcp/message`; shapes in `11-actors.md`): `ask { role, words }` (a question to a role, the answer returned; the role
  `panel` a brainstorm, `15-bus.md`), `quest { repository, title, brief }` (a linked quest, judged as `quest.publish`) and `say { words }` (a word to its line's supervisor). None takes a line or a sender: the connection is the caller, and a call that
  names a field the tool has not is refused. No tool lets an agent answer, close, approve or land.

## Slice 4, Work: the role-holder runner

- A kernel port `IInquirer` (the shape of `IAgents.InquireAsync`), implemented by Agents and wired by the Host, so Work
  stays on the kernel alone.
- When a role question is asked and casting names a holder, Work starts an inquiry with the holder's agent, account rule,
  model and effort, read-only, the question's words and its place as the prompt, the deadline its turn's (`15-bus.md`); it binds
  the run's session as the question's `HolderSession`; the holder's last message beginning `YES` or `NO` (the rest its
  words) is its answer, with the tier that ran; anything else is `Broken`. A holder that cannot start, times out, is
  refused or fails in any other way (an exception of any type but a cancellation, logged with its type) moves the question up its
  line.

## M1.5

A real ask through `daoris-host ask` on a scratch copy of this repository: a real Claude builds, the declared gates run, a
real Codex reads, it lands, `rows` shows the quest Done, and every agent's tier is said. The owner then sees it run before
the window is built.
