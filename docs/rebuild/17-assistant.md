# The assistant, slice B: a role that changes configuration alone (D393)

The owner: the Daoris assistant is owner-like, "in the same state as the steward": it decides and acts alone
within what the owner's settings give it, and asks the owner only what the risk record puts to them. Today's front desk
(`13-window.md`, slice 8) is an agent whose served tools only propose: every call is a card the owner confirms. This
slice keeps the conversation, its cards and *Get started*, and changes three things: who it is, what its tools do, and
what its own harness asks come to. The design behind it is `local/scratch/brainstorm-assistant/synthesis.md` (v1-v5);
this note is the part that is built now.

## Who it is

The assistant is a role, `assistant`, cast at the machine and outside every repository, as the steward of this repository
is: the agent the machine's `assistant` casting row holds (else the first agent with a ready account) runs it, with the
account, model and `mode` (`own`, `full`, `ask`) that row says, as the builder's row says its own. It is not in
`CastRoles.All`, so set-up never casts it per repository and it cannot recast itself through its tools. The desk mints its
speaker as an `Agent` actor of that role when the owner's words start a turn (`Desk.Say`); no casting row, question,
quest, route or served tool of a line reaches it, and only the owner's words start its turns (as today). It has no logic
of its own anywhere: the judge, the ruler, the mode and the casting read treat it as any role, and the only code that
names it is the desk's read of its own row. The role was `desk`; no reader keeps an old `desk` row (with none the desk
falls back as above). The window's words for the place and its card say "Daoris assistant" (Daoris 助手) where they said
"front desk"; the code's name `Desk` and the place `#desk` stay until a slice that rewrites those files anyway.

## What its tools do

The `propose_*` tools become typed acts. Each is judged by the home's risk record (`06-work.md`, *One judge for every
yes*) as an act of the assistant, at the moment it is called:
- the verdict is `none`: it is done at once, as the assistant, and the agent hears what was done;
- any other verdict (`owner`, or `role`, which in this slice goes to the owner too): it is today's card, and the agent
  hears it waits on the owner; the owner's yes performs it as the owner, refused as stale once its target moved.

| Tool | Kind | Place | What it does |
| --- | --- | --- | --- |
| `add_repository` (name, full path of its root) | `config.repository` | machine | registers it, with `repo add`'s checks |
| `add_account` (agent, name) | `config.account` | machine | adds it, with `account add`'s checks |
| `sign_in` (account) | `config.account` | machine | starts its agent's sign-in; the owner finishes it in the agent's own page |
| `set_setting` (repository, setting, value), `cast` (repository, role, agent) | none | | change the repository's set-up draft only, as the window's *set* does; nothing is written until Apply |
| `apply_setup` (repository) | `config.setup` | the repository's | applies the draft with the plan's digest it read; a card for it is stale once the plan's digest moved |

The three kinds join the policy's kinds with catalogue words, and Settings draws a risk row for each as for every
settable kind. No row is written for them: a kind with no row is `none`, so the assistant does all of them alone until
the owner says otherwise (the owner, v3: "don't be so hard on the little assistant"). The owner tightens one by a row
like any other (`config.setup` at a repository, `owner`).

The tools call the owning writers directly (`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the
set-up rows' press), each with its own checks, from the Host, where the judge is asked. The console and pipe's channel
rule is unchanged: a press over them that is not the owner's still reads rows only.

The desk's text record line (`Desk.Settle`) stays the only trace: it names who proposed an act and, for one done alone, that the assistant did it.


## Its own asks

Whether the assistant must confirm anything is a setting, never a card of its own. Its harness runs in the mode its row
says (default `own`; today the desk ignores the row). A permission ask that reaches Daoris goes through the one ruler and
rules of a builder's ask (D391), for the role `assistant` at the machine: a matching rule answers (allow, or a role
reviews); with none it is the owner's question with the same once / always answers, an *always* writing a rule. Lines owns
the ruler, so it serves the ask of a role outside any line (`RoleAsk`), and the Host hands the desk that callback.

## Behaviours (one test each)

1. A tool whose kind has no row is done at once as the assistant; the agent hears it was done.
2. With an `owner` row for the kind, the same call is a card that performs nothing until yes; yes performs it as the
   owner; a target that moved refuses yes as stale.
3. `set_setting` and `cast` change only the draft; `apply_setup` applies it under the plan's digest, and a card for an
   apply whose plan changed is stale.
4. Her ask is answered by a matching rule without the owner; with none it is the owner's question; and her row's mode
   is the mode her harness runs in.
5. Settings offers a risk row for each of the three kinds.

## Rejected

- A new kind of actor: she is a role cast at the machine, outside every repository; her acts are judged as that role's.
- A card of her own for every harness ask: whether she asks is the owner's setting.
- A risk class `assistant` beside `none`: only the owner and the assistant reach a configuration act, so `none` already
  means the assistant does it alone. A class comes when someone else can answer for the assistant.
- Opening the console and pipe's channel to the assistant: its typed tools are its channel, judged in the Host.
- A card for each set-up value: a draft is not configuration; the act is Apply, judged once with the plan it applies.
- A fixed owner row for the assistant's own cast: it has no tool that reaches it.

## Not yet (slice C and after)

The mark on acts taken after a turn read repository, agent or plugin text, and the guard
the owner can switch on; a configuration file changed outside Daoris shown on Home with *Revert*; its memory and board;
a role holder answering its acts; questions the owner classes to it; delegates (the steward's door, v4-v5).
