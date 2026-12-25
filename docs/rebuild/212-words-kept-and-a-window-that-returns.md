# 212. Words kept and a window that returns

A person writes to an agent, often with an input method, while answers arrive and the page changes under
them. What they wrote must stay theirs until they send it or throw it away, and a page that fails must not
take the running work with it. This note covers the desktop shell, the page's forms and the box a message is
written in. It serves goals 1, 5, 6, 8 and 10 of [the purpose](../purpose.md).

## A page that fails comes back

Before, the failure of any WebView2 process ended the app, and with it the Host and every agent, even where
WebView2 starts the process again by itself. [PageLife](../../src/Daoris.Desktop/PageLife.cs) now decides by what failed:

|What failed|What happens|
|---|---|
|The page's renderer|Shenora reloads it. If no load starts within 15 seconds, the desktop asks for one itself, up to three times, and then ends|
|The page beside the program was loaded and never spoke|It is asked for again in the same way, and the desktop ends when it [stays silent](233-first-start.md)|
|The whole browser|The app ends at once, for the control cannot be used again|
|Graphics, network or another helper|Nothing. WebView2 starts it again|

A page that stood for a minute after a load begins its count anew. The wait of our own is needed: Shenora
pauses after a reload, and a second failure inside that pause left a dead page with nobody to reload it. When
the desktop does give up, it says why in a dialog instead of vanishing. Drafts are written down as they are
typed, so a reload returns them.

A link that opens a mail goes to the mail program. `http`, `https` and `mailto` leave the window; any other
address is refused.

## What was typed is added to what is there now

The composer handed back its whole text on every change. A sentence composed while the one before it was
leaving the box therefore brought that one back: `第一句` sent and `第二` composed gave `第一句第二`. The same
happened without an input method when a letter landed after the store had let go of the text and before the page
had drawn that.

A change now also says what it began from. [rebaseDraft](../../src/Daoris.UI/src/prompt/core/draft.ts) takes
the person's own words out of it and puts them into the text as it stands. The library does this at the end of
a composition, and the page does it against its store for every change. Enter that takes a candidate sends
nothing.

## Escape puts a form away

Escape in a form used to throw away what was in it. It now puts the form away as it was written. A line over
the box names it and opens it again. Cancel is the button that throws away. This holds for handing work out,
changing direction, the other task forms, a lesson, words being changed in the queue and a new project's name.
Work half handed out is kept on this
computer across a restart, put away or open. The other task forms last as long as the window, as before. When the form is opened for another act, the one put
away stays beside it. A key that belongs to the input method never reaches the form.

A second `editor.unsent` further down each catalogue had hidden the first, so a message that did not leave
before a restart was described with a sentence about another place. It is `editor.unsentAt` now, and a test
refuses a key written twice.

## One display and one menu

- [OperationFeedback](../../src/Daoris.Page/src/molecules/press.tsx) is the only drawing of what became of a
  press: under way, done, refused, with asking again, putting away and taking words back. Settings and
  extensions each had one of their own. The box keeps its own line, which is the composer's notice. The words of
  a refusal come from one `toldOf` in `core/translate.ts`.
- The account menu is the library's `Menu`. The page's `Popup`, `MenuGroup`, `MenuItem`, `core/placing.ts` and
  the unused `atoms/switch` are gone.
- The window asks the library whether anything floats before Escape closes a pane or a drawer. The old question
  only knew the old popup.

## Moving from a list to a file

Opening a file can take its button out of the document. When the focus falls back to the page, the inspector
takes it so Escape can return it to the control that opened the column. The [window tests](../../tests/Daoris.Desktop.E2E.Tests/WindowTests.cs)
also change a file while reading it, retry from the notice and check for the new text. The window's Open Folder
shortcut exercises quitting while the native picker is still open.

## Evidence

- The old composition fault was reproduced in a hidden Edge with real input-method events before it was
  changed. The new wiring gave the right text there, for a composition called off, one over a selection, and
  Enter on a candidate as well.
- A hidden WebView2 control, with nothing of Daoris running, had its renderer crashed twice and its
  graphics process ended. The page came back each time and the program kept running.
- The gallery state `return-unsent` puts a filled form away with Escape, opens it again, and composes while a
  message leaves, in all five frames. With either change taken out the state fails.
- `account-menu` and `kit-floating` cover the arrows, a letter, Escape, a press outside and where the focus goes.

## Not covered

- The complete desktop was not opened, by instruction. The recovery was seen on a bare control and in the
  tests of `PageLife`, not with a running Host behind it.
- A real Chinese input method was not typed by hand. The events came from the browser's own input-method interface.
- That a mail program opens was not tried. The probe shows that the address reaches the desktop.
