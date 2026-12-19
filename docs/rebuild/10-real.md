# Wave 4a, slices 2 to 4: real agents, permissions through the one ruler, the role-holder runner

> **History (2026-12-19).** The M1.5 real-agent slices (real build, permissions, role-holder runner), whose code is not in the solution. Current truth: [note 41](41-runtime.md), [note 42](42-claude-driver.md) and [note 52](52-real-run.md).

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

## Slice 3, Lines: a builder's permission asks through Work's one ruler

- Each permission ask lowers to argv for Work's one ruler for commands (`06-work.md`, D11), a simple command each: a shell
  tool's text by its shell's recogniser, only in Codex's literal subset; its own argv only as exactly a shell and its script;
  a known file tool and the places it names; any other tool and its arguments; a tool with no name, nothing; each placed from
  the directory the ask says. The classifier that classed a command into kinds (`remote.push`, `history.rewrite`,
  `data.delete`, `reach.widen`, `unclassed`) is gone: one list of argv prefix rules (a pattern, a scope, an answer of allow,
  a role or root) answers every ask, each part its strictest matching rule, the strictest part deciding. Its seeds are
  the file tools on places in the copy but its `.git`, `.claude`, `.codex` and `.mcp.json` (the agents' own settings and
  servers, by which a builder in ask mode could switch its asks off), a search only naming its place there, and no shell: a
  seed is an allow nobody chose. A part nothing matches, or an ask that could not be lowered, is root’s. The ruler holds
  on its own, failing closed; an agent's sandbox, where it runs one, is a further layer, and neither excuses the other.
- An allow-once verdict never chooses the agent's `allow_always` option; where only that is offered, the ask is rejected.
- allow → allowed once (an allowance for the run is the agent's by tool, so a later ask beyond the copy would pass
  unseen); a role → a question to the role's holder (Work), the agent waiting on the answer within the ask's deadline;
 root → a question to root, the line's row NeedsYou; a timeout denies with its reason. A role with no holder
  walks up to the final exit.
- The harness's own access limits are cast per role, `mode` in the role's row of `casting.json` (root, 2026-12-02), picked in set-up and Settings'
  *Roles* for the builder (a holder answers read-only): `own`
  (the default, for every role) sets none, so the harness runs its own default (Claude's `auto`, which
  decides alone; Codex's workspace-write with its own review), as long-running work needs; `full` its full access (Claude's
  `bypassPermissions`, Codex's `danger-full-access`), where no ask arises; `ask` its ask mode (Claude's `default`, Codex's
  read-only sandbox asking on request), whose asks go through the one ruler as above, and acts the agent's own settings allow pass unasked, the
 root’s configuration. A harness with no such mode refuses the start with its reason. The Agents pane states the mode the agent
  reported, never the one asked for, and follows a later one. A row with a key the table does not know (an earlier
  build's `access` among them) leaves the table unread, as any unknown key does. Readers and holders stay read-only.
- Daoris's own provision limit, a second and separate setting per role (only Daoris's tools), is the next slice, with
  Daoris's own tool set; its field is added then.
- A home with no `casting.json` casts the machine's Claude (through ACP) as the `permissions` holder, which receives an ask only where a
  rule names it (none does by default: what no rule matches is root’s), and the machine's Codex,
  on model `gpt-6.2-sol`, as the `reader`, so a fresh home
  is usable. The Host runs the holders.
- The line serves its builder three tools (and Daoris's own six, `05-lines.md`) over the builder's own ACP connection (`StartRequest.Tools`, an `acp` server in `session/new`,
  answered to `mcp/message`; shapes in `11-actors.md`): `ask { role, words }` (a question to a role, the answer returned; the role
  `panel` a brainstorm, `15-bus.md`), `ask_part { repository, title, brief }` (a part asked of another repository, judged as `ask.part`, its reply a later word) and `say { words }` (a word to its line's supervisor). None takes a line or a sender: the connection is the caller, and a call that
  names a field the tool has not is refused. No tool lets an agent answer, close, approve or land.

## Slice 4, Work: the role-holder runner

- A kernel port `IInquirer` (the shape of an inquiry), implemented by Agents and wired by the Host, so Work
  stays on the kernel alone.
- When a role question is asked and casting names a holder, Work starts an inquiry with the holder's agent, account rule,
  model and effort, read-only, the question's words and its place as the prompt, the deadline its turn's (`15-bus.md`); it binds
  the run's session as the question's `HolderSession`; the holder's last message beginning `YES` or `NO` (the rest its
  words) is its answer, with the tier that ran; anything else is `Broken`. A holder that cannot start, times out, is
  refused or fails in any other way (an exception of any type but a cancellation, logged with its type) makes the question root’s.

## M1.5

A real ask through `daoris-host ask` on a scratch copy of this repository: a real Claude builds, the declared gates run, a
real Codex reads, it lands, `rows` shows the quest Done, and every agent's tier is said. Root then sees it run before
the window is built.
