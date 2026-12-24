# 219. A model named at the console

A person at the console types who goes on with a conversation, in the words of [the directed move](194-directed-move.md). Two things there did not agree.
A test held that a maker without a model is refused, while the host rightly took it. And a field the host did not know was dropped, so a slip in its name
moved the conversation to a model nobody had named, and the answer was *Switch requested*. This serves goals 4, 6 and 7 of [the purpose](../purpose.md).

## What can be typed

| After `press session/7 move` | What happens |
|---|---|
| nothing | The next in the role's order, or `views.moveNone` where nobody is next |
| `provider=second` | The program's own default model, at that model's own effort |
| `provider=second effort=low` | The same model, asked for that effort |
| `provider=second model=second-model effort=low` | Exactly that |
| `model=second-model`, `effort=low` or `account=night` without a provider | `views.invalid`: *a model, an effort or an account needs its provider* |
| `provider=second modle=second-model`, `Provider=second` | `views.invalid`: *a move has no field modle*, with the four it has |
| a maker without a driver here, a model it does not offer, an account that is not ready, the cast at work | `views.moveRefused` with the runtime's reason |

Whether a maker can be named alone is on its card, and no maker is known by name here. As the drivers stand:

| Maker | Named without a model |
|---|---|
| Claude | Goes by the default its program has |
| Grok | Goes by the model on its card |
| An ACP program | Goes by the first of the `models` in [its description](120-acp-programs.md). Without any it needs a model |
| Codex | Needs a model. Its card has none, so the move is refused and says so |

## What comes back

The reply to the press says only that the change was asked for. The rest follows on the watch:

- The line *Another model, at your request* names both sides. It names an effort only where nothing but the effort differs.
- `evidence.opening.cast` on the session's row is what was asked for, effort included.
- The turn's line has the model and effort the program reported. A program may run at another effort than the one asked for. The scripted one in the tests was
  asked for *low* and reports *high*, and the line says *high*.

## What was wrong, and where it is repaired

- **The assertion.** `ConsoleTests` expected `views.invalid` for `provider=second`. [Note 194](194-directed-move.md#the-press) and `TaskPressTests` both allow it. The
  reply was a success, so it had no `refusal` to read, and that was the `KeyNotFoundException`. The test now refuses what names nobody and types both forms
  that name somebody.
- **The host.** `Presses.Target` in [Presses.cs](../../src/Daoris.Host/Presses.cs) read the four fields it knew and never looked at the others. A lone misspelt field
  left an empty selection, which means *you choose*. It now refuses a body it cannot read whole and names the word. Both seats go through it. The page sends
  only those four fields, so nothing changes there.

## What was not chosen

- **Refusing a maker without a model.** It would have made the old assertion pass, and closed the way to every program that has a default of its own.
- **Checking the fields in the console's parser.** It carries the fields of every verb and knows none of them. The desktop would have kept the gap.
- **Guessing the word that was meant.** The person reads which one it was and types it again.

## What it does not do yet

- The reason stands in English beside the translated *This action is unavailable*, as the runtime's reasons do.
- Other verbs still drop a field they do not know. `start` and `branch` are the ones where that can matter.
- The console's own lines do not set the effort asked for beside the one that ran. The desktop does ([note 202](202-changing-effort.md)). At the console it takes `evidence`.
- No real account has gone through this. The makers' table is read from their drivers, and the tests use scripted ones.

## Where it is held

[ConsoleTests](../../tests/Daoris.Host.Tests/ConsoleTests.cs) types both forms and three slips through the whole host, and sees one start with the cast that was meant.
[TaskPressTests](../../tests/Daoris.Host.Tests/TaskPressTests.cs) has the bodies one by one.
