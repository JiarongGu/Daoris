# The assistant, slice B: a role whose tools act and whose asks follow settings (D393)

The owner: the Daoris assistant is owner-like, "in the same state as the steward", and the model is the builders' ask mode:
whatever has no permission yet asks, and the answers (once, or always) grow the rules. Today's front desk (`13-window.md`,
slice 8) is an agent whose served tools only propose: every call is a card the owner confirms, and every ask of its harness
is denied. This slice keeps the conversation and *Get started* and changes three things: who it is, what its tools do, and
what its harness asks come to. The design behind it is `local/scratch/brainstorm-assistant/synthesis.md` (v1-v5); this note
is the part that is built now.

## Who it is

The assistant is a role, `assistant`, cast at the machine and outside every repository, as the steward of this repository
is: the agent the machine's `assistant` casting row holds (else the first agent with a ready account) runs it, with the
account, model and `mode` (`own`, `full`, `ask`) that row says, as the builder's row says its own. It is not in
`CastRoles.All`, so set-up never casts it per repository and it cannot recast itself through its tools. The desk mints its
speaker as an `Agent` actor of that role when the owner's words start a turn (`Desk.Say`); no route or served tool of a
line reaches it, and only the owner's words start its turns (as today). It has no logic of its own anywhere: the ruler, the
mode and the casting read treat it as any role (a builder's question addressed to the role `assistant` reaches its row as
any role's does), and the code that names it is the desk's read of its own row and the lists of roles the window and Work
tell apart (`Ports.cs`, `Work.cs`). The desk reads the row at each turn, so a changed row applies from the next. The role was `desk`; no reader keeps an old `desk` row (with none the desk falls back as
above). The window's words for the place say "Daoris assistant" (Daoris 助手) where they said "front desk"; the code's name
`Desk` stays until a slice that rewrites those files anyway; the place `#desk` is gone, the assistant standing in the rail of every place (`19-rail.md`).

## What its tools do

The `propose_*` tools become tools that act when called, each through the owning writer with its own checks
(`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the set-up rows' press), and answer the agent with
what was done or with the writer's refusal. They need no judge of their own: whether she must ask before a call is her
harness's ask, below. The desk's proposal cards, with their yes, no and staleness, are gone.

| Tool | What it does |
| --- | --- |
| `add_repository` (name, full path of its root) | registers it, with `repo add`'s checks |
| `add_account` (agent, name) | adds it, with `account add`'s checks |
| `sign_in` (account) | starts its agent's sign-in; the owner finishes it in the agent's own page |
| `set_setting` (repository, setting, value), `cast` (repository, role, agent) | change the repository's set-up draft only, as the window's *set* does; nothing is written until Apply |
| `apply_setup` (repository) | applies the plan as it reads now, under that plan's own digest, as the window's Apply does |

Each tool acts as the actor of its run (her conversation's), and each waits on the door's token. Only the words of a refusal
the tool's own checks or the writer made reach her; any other failure is "the tool failed", so no machine path or system
message does. `apply_setup` tells each step by its name and outcome alone (a why can carry a path or a remote's address; the set-up page says it). The console and pipe's channel rule is unchanged: a
press over them that is not the owner's still reads rows only. No record is added: what tells her acts is her conversation.

## Its asks

Whether the assistant must confirm anything is a setting, never a card of her own. Her harness runs in the mode her row
says (default `own`, where she does not ask; today the desk ignores the row). A permission ask that reaches Daoris goes
through the one ruler and rules of a builder's ask (D391), for the role `assistant` at the machine: a matching rule answers
(allow, or a role reviews); with none it is the owner's question with the same once / always answers, an *always* writing
a rule for the role. Lines owns the ruler, so it serves the ask of a role outside any line (`RoleAsk`, which a line's own
ask uses too) and the Host hands the desk that callback. Scoping her rules by repository is the next slice.

A served tool's call is allowed by the harness's door and the ruler never hears it, unless the run is in the `ask` mode
(recorded 2026-12-02: Claude's ask mode asks about it). There the ask goes through the ruler like any other, named
`mcp__daoris__<tool>` whichever agent asks (Codex's names none). A builder's own served tools are seeded allowed, so a
builder in ask mode stays quiet; she has no seed, so her first call asks the owner, and an *always* writes the rule.
Settings offers the mode of every casting row of a role that runs in one (the builder's, or a role cast at the machine
outside set-up), the same picker; the form that casts such a role at the machine (an agent for a role) is not built: her row
is still written by hand until it is.

## Behaviours (one test each)

1. A tool call does its work at once and the agent hears what came of it.
2. A writer's refusal reaches the agent as the refusal.
3. `set_setting` and `cast` change only the draft; `apply_setup` applies it.
4. Her harness ask is answered by a matching `assistant` rule without the owner; with none it is the owner's question,
   and an always answer writes the rule.
5. Her row's mode is the mode her harness starts in.

## Rejected

- A judge or kinds of the assistant's own beside her harness's ask and the ruler: one ruler, settings decide.
- Proposal cards for every call: whether she asks is her mode and the rules.
- A new kind of actor: she is a role cast at the machine, outside every repository.
- Opening the console and pipe's channel to the assistant: her typed tools are her channel.
- A fixed owner row for the assistant's own cast: no tool of hers reaches it.

## Not yet (slice C and after)

Her rules scoped by repository; the mark on acts taken after a turn read repository, agent or plugin text, and the guard
the owner can switch on; a configuration file changed outside Daoris shown on Home with *Revert*; its memory and board;
a role holder answering its acts; questions the owner classes to it; delegates (the steward's door, v4-v5).
