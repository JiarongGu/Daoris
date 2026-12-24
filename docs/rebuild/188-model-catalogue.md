# 188. Choosing among hundreds of models

An account can offer dozens of models, and somebody with several makers has hundreds to choose from. A menu that drops down was made for five. Choosing a model
has to work for somebody who knows its name, for somebody who wants to see what there is, and without a mouse. It must not change more than was asked for. This
serves goals 1, 2, 4 and 6 in [the purpose](../purpose.md).

## What was wrong

- **A role's model was a plain menu of one maker.** To see another maker's models one had to choose that maker first, which emptied the model, the account and
  the effort.
- **The list in the chat was a small panel.** It could be searched, but not looked through by maker, and one press on a row changed the model at once.
- **A search was as strict as the spelling.** `gpt5` did not find `GPT-5`. Models of the same name at two makers were hard to tell apart.
- **Trying one had a price.** Pressing a model with fewer levels of effort lowered the effort for good. Going back to the first model did not bring it back.

## One catalogue

The same dialog opens everywhere, for five models and for five hundred.

| Part | Does |
| --- | --- |
| Search, on top | Has the focus from the start. Typing anywhere in the list goes there |
| Makers, at the left | *All* and each maker with its number of models. While searching, the number found. Narrow windows have them in a row above the list |
| Models, in the middle | Under their makers. Those used lately come first where there are more than twelve. Rarely used ones come last |
| What can be set, at the right | What is known of the marked model, its effort, speed and account ([note 191](191-model-choices.md)). It appears only where a caller has any of it |
| The foot | What would be taken: model, maker, effort, account. Under it why it cannot be, or what else will change |

**Marking is not choosing.** A press and the arrow keys mark a model. Enter, a double press or *Use* takes it. Escape, *Cancel* and the cross leave everything
as it was. Hundreds of rows are passed on the way to one, and none of them should count.

**Looking at a maker is not choosing it.** The marked model stays the marked one while other makers are looked through, and the foot goes on naming it.

**What was asked for is kept.** Effort and account are remembered as wished and fitted to each model that is marked. A model that stops at medium shows medium
and says so. The next one that can do more has the wished level again. Each maker has a wish of its own, so neither goes along to another.

**What cannot be used is shown, with why.** It can be marked and read, not taken. The one in use stays valid until another is taken.

### Keys

| Key | Does |
| --- | --- |
| Up, Down, Page Up, Page Down | Move through the models, from the search too |
| Ctrl+Home, Ctrl+End | First and last. Without Ctrl they belong to the text |
| Enter | Takes the marked one |
| Ctrl+Up, Ctrl+Down | A deeper or lighter level of effort |
| Escape | Back from a page of settings, then clears the search, then closes |
| Tab, then the arrows | The makers, as one group |

### Narrow windows

Under 780 px of dialog the settings get a page of their own, behind *Adjust*, with a way back. Under 560 px the makers stand in a row, and the dialog comes up
from the bottom as others do. Rows are higher under a finger.

## Search

For a maker with several enabled accounts the row shows which accounts listed the model. These names can also
be searched. An account which has yet to report might offer it too. Searching leaves the account choice alone.

Each word has to be found in the name, the identifier or the name its maker writes, the maker, the tags, the abilities or the description. Better places come first.

- Spaces, dashes, points and slashes do not matter: `gpt5` finds `GPT-5`, `orchard/summer-5.1` finds *Summer 5.1* of Orchard.
- Numbers never run together. `4.5` finds `4-5`, and `51` does not find `5.1`.
- `autumn 4` has 4.1 before 5.4. A whole version counts more than a part of another.
- A name cut short in front of its version works: `sum5` finds every *Summer 5*. A maker cut short does too, after those.
- Chinese names are found by the first letters of their pinyin.
- At equal places, what can be used comes before what cannot.

While one maker is looked at, the search stays there. If others have more, a line under the list says how many there are and leads to all.

## Where it is used

- **The chat.** The model of [a new direction](92-branches.md) opens it, and takes the effort and the account with the model. Used lately are the models that last
  worked in this home.
- **A role's models.** Each entry in *Runs on* has a field that looks like the others and opens it. All makers are in it. A model of the same maker keeps the
  account, and the effort where it has that level. One of another maker brings the maker along, and starts at its own default, because account and effort
  belonged to the one before. The foot says so before it happens. The maker's own menu stays for whoever starts from there.
- **A name nobody reported.** Where a maker has not said what it runs, or one of its accounts has not, a written name is offered as a row of its own, for that
  maker. It is never offered beside a model that has exactly this name, on display or as its maker writes it.
- **None.** The field can be emptied by its cross, by Delete or Backspace. An entry without a model is refused by the runtime with the same words as before.

## Where it comes from

Nothing new is stored. What a model can do comes from [the accounts' reports](191-model-choices.md#where-it-comes-from).

- [catalogue.ts](../../src/Daoris.UI/src/prompt/pickers/catalogue.ts) searches and arranges. It draws nothing and knows no maker.
- [ModelCatalogue.tsx](../../src/Daoris.UI/src/prompt/pickers/ModelCatalogue.tsx) is the dialog, built on the library's own `Dialog` and `SearchField`.
  [ModelField.tsx](../../src/Daoris.UI/src/prompt/pickers/ModelField.tsx) opens it from a form. `RunPicker` and `ModelPicker` open it from the box.
- [models.ts](../../src/Daoris.Page/src/core/models.ts) makes the offer. The entry's own maker comes from the runtime's verdict, which knows the account chosen.
  The others come from the accounts the page already holds.

From Claude's window come the quiet list, the effort beside the model, and one place for all of it. From Orca's launch picker come the makers at the side, the
counts that follow the search, and a column for effort. No code was taken. Different here: marking apart from taking, the wish that survives a look, the reason
beside what cannot be used, and a page of its own on narrow windows.

## Measured

352 made-up models of eight makers, and a ninth that reports none. No model was called.

| | Median | Slowest |
| --- | --- | --- |
| Search and arrange 352, each letter | 0.1 ms | |
| The same with 3520 | 1.3 ms | |
| First search in a new list of 352 | 4 ms, once | |
| From the press to the drawn catalogue, 352 rows | 59 to 74 ms | 117 ms |
| From a letter to the drawn result | 17 to 20 ms | 105 ms |

The last two are from a headless Edge with four windows at work at once, twelve openings and sixty letters in each of five frames. All rows are on the page.
Those out of sight are not laid out, so a list that is longer by a few hundred needs no other mechanism.

## Tests

| Where | Covers |
| --- | --- |
| [models.test.ts](../../src/Daoris.Page/models.test.ts) | Search, order, counts, written names, what a role's entry is offered, what was used lately |
| Gallery `kit-models` | Everything a catalogue can show: search, marking, effort that is lowered and comes back, Escape, one maker, a model that cannot be used, and the page of its own on a narrow window |
| Gallery `settings-models` | A role's entry: same maker, another maker, its effort, a written name, and that leaving the catalogue keeps the draft |
| Gallery `direction` | A new direction in the chat, with its words kept and the focus back on the model |

## What was not chosen

- **A small menu for few models and a dialog for many.** The same choice would work in two ways, and change its way on the day an account offers one more.
- **Taking a model with the first press.** It is one press less, and it changes the work of whoever only wanted to read about a model.
- **Hiding what cannot be used.** Then nobody learns that a sign-in is all that is missing.
- **Drawing only the rows in sight.** It would hide the rest from a screen reader and from the browser's search, to save time that is not lost at this size.

## What it does not do yet

- **The price of a model** has its place in the catalogue, and no source yet.
- A word in the search is a name, a maker or [an effort](202-changing-effort.md#the-catalogue-answers-for-the-marked-model). There is no searching by the size
  of a window.
