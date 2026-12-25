# 234. Words that do not come from the keys

Somebody dictates, or uses a program that fills in a box for them. On Windows such a program can set the value through the
system's accessibility. The first page then showed the words with the hint printed over them, and could not send them. After
a look at Settings and a restart the chosen project was there and the words were gone. This serves goals 6 and 8 of
[the purpose](../purpose.md).

## What was wrong

The boxes for messages share [one editor](../../src/Daoris.UI/src/prompt/editor/PromptEditor.tsx): on the first page, in a
conversation, for a new direction, for a message still in the queue, for an answer under a question and for a word to one
agent of a team. Everything else is typed into the browser's ordinary fields, such as Settings, a search, the forms of a task or the
note on a permission, and this note is not about those.

The browser puts the letters into the shared editor, which reads them back when an `input` event says so. Setting the value
replaces what the box holds and sends no such event. The editor went on believing the box was empty, so:

| What happened next | What the person got |
| --- | --- |
| Nothing | The hint over the words, and Send still off |
| The page was left | The words were gone. The page never had them to keep |
| One more key | The letter landed in front of the words |
| The words were filled in while an input method was composing | The browser never said that the composition ended, and the box told the page nothing from then on |
| The box could not be changed at that moment | It was changed |

Keeping a draft over a restart worked all along.

## Where it is mended

The editor also watches what it holds, with one `MutationObserver`. A change nobody announced goes through the same reading as
a key does. It counts as one step for undo, the caret follows the words that were there, and the application hears of it once.
A box that cannot be changed puts its own words back and leaves the focus where it was. No page knows of any of this.

What the editor leaves alone:

- **Typing and composing.** The browser changes the text first and sends its event afterwards, and the observer is called
  between the two. While an input or composition event is on its way to the editor, that event does the reading. Without this, one
  key went over a long text six times instead of twice, and each letter would be an undo step.
- **What it draws itself**: undo, a draft put back, a reference put in. The records of its own drawing are thrown away as it draws.
- **The inside of a reference**, which React draws.

An application's change from outside still arrives as a property, as before. Reading later, on a timer, was turned down: a window
in the background delays its timers, and the words could be lost in between.

## Tried

- [editor.test.ts](../../src/Daoris.Page/editor.test.ts) opens [eight checks](../../src/Daoris.Page/src/gallery/editor.test.tsx) in headless Edge.
  Five fill the box or redraw it, and four of those were red before the repair. Two use the browser's own keys and its own
  composition. They were green before and had to stay so. The eighth fills the box during a composition. It was added with
  the repair, after a trial had shown the box going silent.
- A fill is imitated by setting `innerText`, which replaces the words and sends no input event.
- The first page in five frames: filled in, Settings, back, sent. Before the repair the hint stood over the words in all five.
- By hand in the same browser: a composition cancelled in an empty box, in the middle and over a selection, one over a reference,
  one that lost the focus, and one during which the application changed the draft. None was taken for a fill.

## Not tried

- The Windows window with a real accessibility client, a dictation program or an installed input method.
- The ordinary fields. No check here fills one.
- [The rich text editor](../../src/Daoris.UI/src/forms/rich/RichEditor.tsx) of the library's forms. It keeps its own model and the
  desktop does not use it. It neither takes such words nor puts its own back.
