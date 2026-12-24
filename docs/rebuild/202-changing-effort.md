# 202. Changing the effort, and what it means here

Somebody asks three quick things and then one that needs thought. They raise the effort for that one and lower it again. It is the change people make most
often, and the page told it as the largest: *Waiting for Orchard · Summer to take over*, then a card saying that Summer handed over to Summer. It also said
nothing of the price. A program that opens a new session reads the whole conversation again, and that can be most of an allowance. This serves goals 1, 4, 5, 6
and 8 in [the purpose](../purpose.md). It goes on from [the choice under the box](195-live-choice.md).

## An effort is not a person

A change is one of effort when maker, model and account stay as they are. Then the same one goes on:

- The conversation has one quiet line, *Effort medium → high*, where it was changed. It has no card, no faces and no name.
- While it is under way the header and the entry of the open conversation say *Changing the effort to high*, and the chip turns. Nobody is waited for.
- The gauge stays. It is the same model with the same window.
- *Context* names the model once and puts its efforts in a row, `medium → high`.
- The window with [the changes so far](173-another-model.md) leaves it out.

Another account is another allowance and another program. That is still a hand-over, and tells both where the effort changed along with it.

## In use, next, really ran

Three things can differ, and each has one place:

| | Where | From |
| --- | --- | --- |
| **In use** | The two chips under the box | What the host has settled on, by the name last reported |
| **Next** | The same chip with a clock, or turning. *Next: …* in the *Work* column | The pick in this window, then the press, then the record |
| **Really ran** | The line under each reply | What the program reported for that turn |

Where a program reports another effort than the one asked for, the line under the reply names what ran and adds *high was chosen*. While that choice still
stands, the chip has a warning sign and says the same in words. A program that reports nothing is not accused of anything. *Default* names no level, so nothing
can differ from it.

## What it costs

The person is told before the change and after it, and only what somebody knows.

**Before.** The last lines of the effort list say that the model stays, when the change comes, and one thing about the price. If the effort was changed here
before, that is what the last change came to. If not, it is what may come: *A program that cannot do that in place rereads the conversation, about 84K tokens.*

**After.** An [in-place change](199-effort-in-place.md) carries its confirmation at once. For a reopen, the first answer adds the evidence.

| The record after the change | The line says |
| --- | --- |
| The live driver confirmed the adjustment | *went on without rereading* |
| The next turn belongs to the run from before | *went on without rereading* |
| A run was opened from its own earlier session | *went on without rereading* |
| A run was opened with the conversation given to it | *reread the conversation, about 61K tokens* |
| No confirmation and no subsequent reply or earlier run in view | Nothing about it |

The figure is the runtime's estimate of what it handed over. *Without rereading* means that Daoris did not give the conversation again. What a maker keeps or
drops in its own cache is not on record, so the page does not speak of it. A card for another model has the same sentence in its fold.

## While it cannot be changed

A pick made during a turn waits over the box as before. For an effort it says *When this turn is done, the effort changes to high* and *The model stays. Messages
sent before then are still answered at medium.* The button is *Stop and change the effort now*.

A change that did not come off has a line of its own there: what was not changed, what goes on, and why. *Try again* repeats that pick. For a model there is
also *Choose another*, which opens the catalogue. Where the answer was lost, nobody knows what is at work. The line says so, and *Try again* asks about the
same press and starts no second one. The words in the box are never touched.

## The catalogue answers for the marked model

Its foot used to have one sentence for all of them. Now it is about the one that is marked:

- the one in use: that it is, and what the last reply really ran at;
- the same at another effort: what the effort list says;
- another one: that it first reads the conversation so far, with the size;
- one whose window is smaller than the conversation: a warning with both figures. It can still be taken, because the size is an estimate and the runtime
  decides.

**Typing the effort.** `opus high` finds the models called *opus* and marks each at *high*. The heading over the results names the level, and *Enter* takes both.
A word that is part of a name or a maker is always read as that. The beginning of a level counts from two letters, and only where the whole text finds nothing.
A model without that level is found and keeps its own.

**Ctrl+Shift+M** opens the catalogue for the open conversation, also from the middle of a draft. *View* in the menu has the same line. *Escape* leads back to
the words.

## A chat of several

[Each has a model of their own](152-several-in-one-chat.md), so the line under the box is about whoever the words are for:

- **One is addressed.** Their face stands before the model and the effort. The gauge is theirs, and so is what is picked.
- **More than one.** A single chip says how many models are at work.

The face and the chip open the same list: everybody, what each has in use, what comes next, and what really ran where that differs. Picking one opens the
catalogue with their name in its title. What waits or failed names whose it is, so two picks can wait side by side.

Readings are kept apart too. The gauge of one used to take the last reading in the chat, whoever it belonged to.

## Narrow windows

The line keeps the model, the effort and the gauge. The folder and the branch fold to their icons to make room for them. Where a notice has two buttons or
more, they move under its words early, and the one that closes it stays in the first line.

## Where it is held

- [running.ts](../../src/Daoris.Page/src/core/running.ts) reads the record: whether only the effort differs, what is in use, what comes, what ran, and what a
  change came to. [switching.ts](../../src/Daoris.Page/src/molecules/switching.ts) puts the sentences together.
- `retuned` in [lines.ts](../../src/Daoris.Page/src/assistant/lines.ts) is the line in the conversation. [The foot](../../src/Daoris.Page/src/assistant/foot.tsx)
  and [the box](../../src/Daoris.Page/src/assistant/box.tsx) draw the rest.
- `RunSwitch`, `RunRoster`, `EffortPicker` and `ModelCatalogue` in [the components](../../src/Daoris.UI/src/prompt/README.md) know nothing of Daoris. `levelIn`
  in [catalogue.ts](../../src/Daoris.UI/src/prompt/pickers/catalogue.ts) finds the effort in the search.

The page never says that a change was free because it asked for one. It waits for the run that answered. A host that changes the effort inside a run and one that
opens a new run are both told correctly, without the page knowing which it is.

[The page tests](../../src/Daoris.Page/tuning.test.ts) hold what counts as an effort, every row of the table above, a change that failed, a chat of several and
both languages. The gallery has `switch-tuning` for a change under way and `switch-tuned` for three that were made. The `circle` and `switch` states are gone
through with the keyboard and the mouse, also in a narrow window.

## What was not chosen

- **A question before a costly change.** The price stands in the list where the choice is made. A question after it would be pressed away.
- **Hiding a change of effort.** Two replies of different depth need a reason in between.
- **Promising that nothing is read again.** Only the program knows before it is asked.
- **One effort for everyone in a chat.** The makers' levels do not mean the same.

What the controls and the catalogue took from Orca and Claude Desktop is in [note 195](195-live-choice.md) and [note 191](191-model-choices.md). No code was
used.

## What it does not do yet

- The host tells an effort change on other pages, in the list of a conversation that is not open and in *Team* with the words of a hand-over.
- Before the first change, nobody can say whether this program changes the effort in place.
- A change from before the lines that are loaded still stands in the window with the changes so far.
- A pick that waits is lost when the window closes.
