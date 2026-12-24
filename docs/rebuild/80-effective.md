# 80. What a role asks for and what runs

A role says which of a maker's own acts its agent may do: read, write, run, fetch, start helpers, anything else. Each program
keeps such a rule in its own way, or cannot keep it. A person who set "ask before running commands" should never learn afterwards
that one program did not ask. This serves goals 4, 7 and 9 of [the purpose](../purpose.md).

## The rule and what a launch can do with it

[OwnRules](../../src/Daoris.Runtime.Protocol/OwnRules.cs) holds the role's answer for each class: refused, ask or allow. Configuration
works it out with the gate's own judgement and keeps it with the attempt. A class with no rule is refused. A run starts with these rules
in [RunStart](../../src/Daoris.Runtime.Protocol/Driver.cs), beside the doors it is offered.

A driver's `Card` says what its launch can do with each class:

| `Hold` | What the program can do | Rules it can carry |
| --- | --- | --- |
| `Loose` | Nothing. An act of the class asks no one. A class the card does not name is loose | allow |
| `Omits` | Leave the class out | refuse, allow |
| `Waits` | Have every act of it wait for its decision | refuse, ask, allow |
| `Absent` | It never gives the class | any |

`Card.ReadOnly` names the classes a read-only launch still gives. A driver without such a launch names none, and is given no reading that
has to be one. What each program does is in its driver's note: [Claude Code](42-claude-driver.md), [Codex](45-codex-driver.md),
[Grok](74-grok.md) and [a program described for ACP](120-acp-programs.md).

## One judgement

[Fitness](../../src/Daoris.Runtime/Fitness.cs) alone says whether a cast can carry a session. Starts, moves, the choice of a reader, the
offer of `hand_over` and the preview of a role all ask it. It reads the card and nothing else about the maker. What stands in the way is an
[Unfit](../../src/Packages/Daoris.Configuration.Protocol/Unfit.cs) with its parts, so the window can say it in the person's language.

- A cast that cannot keep a rule is passed over. It is never run with the rule dropped.
- An opening the program refuses as asked is not tried again. A [move](194-directed-move.md) whose new cast never opened goes back.
- An effort the model does not offer is refused, not replaced by another ([note 190](190-agent-models.md), [note 200](200-effort-between-turns.md)).

## What is told of each act

| `Catch` | Meaning |
| --- | --- |
| `Decided` | Daoris decided it before it happened |
| `Seen` | It was only seen going ahead |
| `TurnedAway` | The program itself refused it before it began |

An act seen going ahead in a class the role does not allow unasked is recorded and ends the session, which says so. A program that went
beyond its role once is not trusted with the next act. Where the program still waits, the act is refused and the turn goes on.

## Three words for one model

What was asked for is the cast. What the program applied comes with the opening, where it says so. What ran comes with the turn, model and
effort together, since an effort belongs to the model it was reported with. A page shows the last as what ran and never fills it from the first
([note 193](193-choosing-and-running.md)).

## Decided, with what was rejected

- **Truth for each act.** One promise for a whole launch hid the acts that did not keep it.
- **Refuse the cast.** Running it and disclosing the difference leaves the person to find out after the act.
- **No switch of a maker that drops its own trust checks.** Codex is passed over where a role asks before running commands.
