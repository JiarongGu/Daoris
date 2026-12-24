# 191. What a model can do, and how hard it thinks

[The catalogue](188-model-catalogue.md) finds one model among hundreds. It then knew the model's name and little else. What a model can hold, what it takes and
which levels of effort it has are reported by the account that runs it. This note brings those facts to every place where a model is chosen, and brings the
whole choice back: model, effort and account together. It serves goals 1, 4, 6 and 8 in [the purpose](../purpose.md).

## What was wrong

- **Effort was a word to remember.** A role had an empty field for it. Nothing said which words a model knows, or that it knows none.
- **A new direction could not say how hard to think.** It named a maker and a model. The effort and the account of the choice had no place to go.
- **The slider hid what it set.** Its ends said *faster* and *smarter*, the names of the levels were out of sight, and it had no stop for *leave it to the
  model*. Whoever touched it once could not go back to that.
- **Not known and not possible looked the same.** Both were an empty list, so both drew nothing.
- **An effort crossed makers.** `high` of one maker was offered to the next as if it meant the same there.

## Three answers about effort

What an account reports of a model is one of three things, and each is drawn differently.

| The report | In the catalogue | In a role's form |
| --- | --- | --- |
| Levels | All of them by name, in one block, with *Default* first | A list, *Default* first |
| Nothing | A field to write in, and that nothing was reported | The same field |
| That there are none | One line: effort is fixed | A list that is shut and says *Fixed* |

- **Default is a choice.** It sends no effort at all, so the model uses its own. Where the report names that level, it stands under the block.
- **Names are the maker's.** `xhigh` stays `xhigh`. What is drawn is what is sent.
- **The order is from light to deep.** Makers report it in either direction. The names they share have one order here. A list with any other name in it keeps
  the order it came in.
- **A saved level that is no longer reported stays in sight**, with a warning. It is not changed behind anybody's back.

A model that has fewer levels gets the nearest one below, or its lowest. The foot says so before it is taken. A level in a maker's own words has no
neighbour, so it falls back to *Default*. What was wished for stays, and comes back on the next model that has it.

## Whose facts these are

One model can be more on one account than on another: a larger window, a deeper level, a fast mode.

| Chosen | Shown |
| --- | --- |
| One account | What that account says |
| *Automatic* | Only what holds on every account that could run it: the smallest window as *at least*, and the levels, inputs and abilities they share. A line says that they differ |

*Automatic* may end on any of them, so it must not promise what only one can do. Where an account is silent on a point, what its driver knows fills in. Where both
are silent, it says so: *Context not reported*. An account that is switched off says nothing. One that has not reported yet is taken to offer what its driver
names, until it has.

A role's form has its account beside the model. There the catalogue shows that account's facts, and has no accounts of its own to choose.

## Nothing crosses makers

Effort and account are remembered for each maker while the catalogue is open. Another maker starts at its default and at *Automatic*. Going back to the first
finds both as they were. The foot says that they stay behind.

A new direction follows the same rule. The one that was at work here goes on with its effort. As soon as another is taken, all three fields are the new one's,
and what was left at *Default* is sent as nothing. An account is known by its maker and its name, because two makers can each have one called *work*.

## What is sent

The words of a new direction leave with the choice. The press is `branch` on the conversation's row, and the draft keeps the same fields across a restart.

| Field | Holds |
| --- | --- |
| `provider`, `model` | The maker, and the model's name as its maker writes it, never the name on display |
| `effort` | The level as reported or as written. Missing means the model's own |
| `account` | The account's name with that maker. Missing means automatic |

A role saves the same four in its entry, as before.

## Keys

The keys of [the catalogue](188-model-catalogue.md#keys) stay. New are these:

| Key | Does |
| --- | --- |
| Ctrl+Up, Ctrl+Down | One level deeper or lighter for the marked model, from the search too. *Default* is the lowest step |
| Enter in the field for a level | Takes the model with what is written |

A level can also be [typed after a name](202-changing-effort.md#the-catalogue-answers-for-the-marked-model) in the search: `opus high`.

The new level is told to a screen reader. Alt with the arrows was not free: the window goes back and forward with it.

## Narrow windows

Levels stand in rows of at most four, so eight of them need no scrolling to the side and no name is cut off. Under 780 px of dialog they are on the page
behind *Adjust*, with the facts above and the account below. The foot goes on naming the whole choice there.

## What was compared

| Seen | Here |
| --- | --- |
| Orca gives each level a row in a column of its own, and names a value that no row offers | The names are in sight as there. They stand in a block, since the column also holds the facts and the account |
| Orca has one line for a model without levels | Two different answers: a field where nothing is known, a line where nothing can be set |
| Claude's window keeps search, effort and context close together, and a look can be called off | The same. Leaving never changes anything |

No code was taken.

## Where it comes from

- The runtime reports a `catalog` for each account, and one for each driver. A field that is missing was not reported. An empty list is an answer.
- [core/models.ts](../../src/Daoris.Page/src/core/models.ts) joins them: which account can run a model, what holds for all, and what each says otherwise. The result
  is kept for as long as the report is the same.
- [molecules/models.ts](../../src/Daoris.Page/src/molecules/models.ts) turns that into what the catalogue draws. The role's form and the new direction both use it.
- [run.ts](../../src/Daoris.UI/src/prompt/pickers/run.ts) fits a choice to a model on an account.
  [EffortPicker.tsx](../../src/Daoris.UI/src/prompt/pickers/EffortPicker.tsx) draws the levels: in the catalogue, behind a button, or as a form field.

The library knows no maker and no protocol. A model has the name to show and, where it differs, the name its maker writes. Both can be searched.

Joining what 352 models of eight makers report takes 1.4 ms when a new report arrives and 0.3 ms after that (medians of sixty). A search through them stays at
0.1 ms.

## Tests

| Where | Covers |
| --- | --- |
| [models.test.ts](../../src/Daoris.Page/models.test.ts) | Fitting an effort, facts over several accounts, silent and switched-off accounts, that a new direction inherits nothing |
| [window.test.ts](../../src/Daoris.Page/window.test.ts) | The press of a new direction, with its effort and account |
| Gallery `kit-models` | Levels in sight, a level that is lowered and comes back, two accounts of one maker, a level written by hand, the keys |
| Gallery `settings-models` | A role: a level the other account lacks, another maker, a model whose effort is fixed, one that is not known |
| Gallery `direction` | Model, effort and account taken at once. Looking and leaving changes nothing |
| Gallery `direction-accounts`, `direction-unreported` | The two harder answers, also on the narrow page |

The gallery's 352 models have the shapes real reports have: one maker tells everything, one gives its levels from deep to light and no window, one has other
names on the wire, one says that nothing can be set, one leaves the window to its driver, and one gives bare names. All names are made up.

## What was not chosen

- **One scale for all makers.** A slider from light to deep would promise that `high` is equally deep everywhere.
- **Translating the levels.** The name in the maker's own documents is the one to look up, and it is the one that is sent.
- **Showing the best of all accounts under *Automatic*.** It would be right on some runs and wrong on the others.
- **Closing the effort where nothing is known.** Whoever knows the level must be able to use it.

## What it does not do yet

- Familiar abilities have localized labels. A new ability keeps the short name reported by the driver.
- **A model that is not in use may stay silent.** Some programs tell the levels only of the model they are running. The others then have the field.
