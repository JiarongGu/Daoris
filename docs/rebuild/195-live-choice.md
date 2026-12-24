# 195. Another model or effort, where the conversation stands

A conversation is under way and the next question needs a deeper answer, a cheaper model or an account with room left. The person could ask for
[the next model in the role's order](173-another-model.md), or leave for [a new direction](92-branches.md) to name one. Neither was a choice in place, and an
effort could not be changed alone at all. Now the model, its effort and its account are picked under the box, in the same conversation. This serves goals 1, 4,
5, 6 and 8 in [the purpose](../purpose.md).

## Two controls, apart from the window

At the end of the line under the words stand two groups:

| Group | Tells | Opens |
| --- | --- | --- |
| *Context*, and the bar with a percentage | What the agent was given and [how full its window is](126-context-beside-the-model.md) | Reading, and compacting |
| The model, and its effort | Who is at work and how deep it thinks | A change |

The second group has a ground of its own, so nobody presses one to get the other. The bar no longer carries the model's name while the group stands beside it.
A conversation that has ended can change nothing. It has no group, and its bar keeps the name.

- **The model** opens [the catalogue](191-model-choices.md), where model, effort and account are settled at once. It is the same list a role and a new
  direction use. It opens on the one at work.
- **The effort** opens the levels of this model above it. *Default* comes first and says which level that is, where that is known. A change of effort takes one
  press on the control and one on the level, and keeps the model and an account the person chose. Under the levels stands
  [what the change may cost](202-changing-effort.md).

The name is that of the model that ran, as the last reading tells it. The catalogue marks the one that was asked for.

Every other way to change the model leads to the same catalogue: the conversation's menu, *View* in the window's menu, Ctrl+Shift+M, *Context* and *Team*. The role's own order is one line further, in the
catalogue. It opens [the window](173-another-model.md) with what stays, what goes along and what happened before. That window leads back to the catalogue, and its
button still asks for whoever is next. What the runtime does by itself at a limit is as it was.

## Looking changes nothing

In both lists the arrows only move. *Enter*, a press on a level, or *Use* takes the choice. *Escape* and *Cancel* leave everything as it was and lead back to the
control. After a pick the keyboard is in the message box, because the next thing is to write. The words in the box, its files and its quotations are never
touched.

A model whose effort is fixed has a control that does not open and says why. It can still be reached from the keyboard.

## When it can take over

The runtime changes the model only while no turn runs. A person decides when they think of it. So a pick is taken at once where it can be, and waits where it
cannot:

- A line over the box says what comes, after what, and who answers until then. The control shows what comes, with a clock.
- *Cancel* takes the pick back. Picking what is at work already does the same. Another pick replaces the first.
- *Stop and change now* ends the turn, where only the turn is in the way.
- Messages in the queue are taken up as soon as a turn is over, so they go before the change. The line says that, and offers no stop: it would only
  start the next message.
- The pick is asked for with the first picture that allows it, also while the person reads another page. It is asked for once.
- During a change, the control shows what comes next. A change of model shows [whom it waits for](173-another-model.md).
  [An effort adjustment](202-changing-effort.md) can take effect [in the open program](199-effort-in-place.md) before another turn.

A turn can begin between the picture and the press. The runtime then refuses, and the pick goes on waiting for the next picture that allows it. If that is refused
too, the person reads why. There is no third attempt.

The pick belongs to this window and is not kept. A model that changes when the window is opened days later would surprise more than it helps.

## When it cannot

The line over the box says what was not changed and what goes on, and gives the runtime's reason. From there the same pick can be tried again, or another model
chosen. The control shows the one at work, and the words are still there. An answer that was lost
is asked about again with the same press, and no second change goes out meanwhile. A model that took over and could not start is a line of
[the conversation](173-another-model.md), as before.

## What is known, and when it is read

Accounts nobody has read are asked for their models when one of the two lists is opened, and not when a conversation is. The effort list then shows *Default* and
the level at work, says that it is reading, and fills in place. The mark stays on the level at work, so *Enter* never takes a level that moved under it. The new
direction shares this reading. Its list used to keep what it knew when it was drawn first, and stayed empty until it was opened again.

Nothing here knows a maker by name. A computer without Codex shows the makers it has. A [program that names no model](120-acp-programs.md) stands under its own
name and in the list as the one at work. Where it reports no levels, one can be written, and it is taken with *Enter* or *Use* and not while it is typed.

## What goes to the host

The press is `move` on the conversation, as before, now with a payload:

| Field | |
| --- | --- |
| `provider`, `model` | The one that was picked. There is no `model` where the program named none |
| `effort` | Left out for *Default* |
| `account` | Left out for *Automatic*. It is sent when the person chose one, also when only the effort changes |

An empty payload is the next in the role's order. An account that Daoris took by itself is not sent as if the person had chosen it. The record says which it
was, in `pinned` of the last run.

A change of effort alone is [one line about the effort](202-changing-effort.md) in the conversation. A change of account is a hand-over told by the account.

## Where it is held

- [choosing.ts](../../src/Daoris.Page/src/core/choosing.ts) keeps the pick that waits, asks for it and reads the accounts. `Store` settles it with every picture
  and after every press.
- [The foot](../../src/Daoris.Page/src/assistant/foot.tsx) draws the two groups, [the box](../../src/Daoris.Page/src/assistant/box.tsx) the line over it, and
  [the window](../../src/Daoris.Page/src/organisms/choosing.tsx) the catalogue. `catalogueOf` in [models.ts](../../src/Daoris.Page/src/molecules/models.ts)
  makes the list for it and for a new direction.
- `RunSwitch`, `EffortPicker` and `ModelCatalogue` in [the components](../../src/Daoris.UI/src/prompt/README.md) know nothing of Daoris.

[The page tests](../../src/Daoris.Page/choosing.test.ts) hold the payload, the wait, the queue, a refusal over an old picture, a lost answer, a pick on its way,
both languages, a program without models and accounts that were not read. The gallery's `switch` states are gone through with the keyboard and the mouse, in
both languages and in a narrow window.

## What was not chosen

- **One control for model and effort.** The effort is the more frequent change. It should not lead through a list of hundreds.
- **The control inside the box.** The box gives way to a permission and is gone while the next model starts. The line stays.
- **Closing the control while a turn runs.** The person would have to remember what they wanted.
- **Changing with the next message.** The change would be found not to work only after the words were sent. Asked for at once, a failure is known before.
- **The next in order as the first thing to press.** It answers *who takes over when this one cannot*, not *which one do I want*.

The place under the words, a pick that waits and says so, and the way the keyboard goes follow Orca's chat and Claude Desktop. Their code was not used.

## What it does not do yet

- A pick that waits is lost when the window closes.
- The runtime's reason is in its own language.
