# 93. One desk for every page

A conversation, a task, Settings and Home used to open in a frame each of them bent a little: the extensions' panels
pushed a page down, a status bar ran under the composer, and the files of an agent were the only thing that could stand
beside what the person was reading. The person asked for one desktop, close to how Claude Desktop and ChatGPT feel, that
serves work without a project as well as work in one.

## The room

```text
 ☰ ‹ › File  Edit  View  Help                                ◆ 2 need you   ⏚ ◨ ⚙   – ▢ ✕
───────────────┬──────────────────────────────────────────────┬──────────────────────
 list          │ the page                                     │ beside it
 (the history) │ conversation · task · Home · Settings        │ Inspect | This task | Extensions
 accounts      │ its own composer                             │
───────────────┴──────────────────────────────────────────────┴──────────────────────
```

[The shell](../../src/Daoris.Page/src/templates/shell.tsx) holds the strip, the notices, the two columns and the page.
Going from one place to another changes the page alone.

- **Columns.** [Pane](../../src/Daoris.Page/src/atoms/pane.tsx) is both columns: it slides, is dragged or moved by keyboard,
  gives the usual width back on a double press, and lies over the page where there is no room. What it holds stays mounted
  until it is out of sight, then goes. With reduced motion it goes at once.
- **Room.** [`arrange`](../../src/Daoris.Page/src/core/desk.ts) decides from the window's width alone. The list gives way
  first and waits in a drawer. The right column narrows next. Under 660px it covers the page. None of this changes what the
  person chose, so a wider window brings it back. Widths and the list's state are kept in the window's own browser store,
  never in the record. The gallery keeps none, so one frame cannot move another.
- **Beside the page.** An agent's files, changes and terminal belong to its conversation and return with it. The
  [overview](122-overview-beside.md) and the extensions' panels stay while the person goes from one conversation of a task
  to the next. The Store holds this one choice (`choosePane`). The page offers only what it has ([`offers`](../../src/Daoris.Page/src/core/desk.ts)).
  Live files can be read only from their open conversation, so a task's own page offers its overview and what its result holds.
  The button for the column is in the page's own head.
- **The strip.** The list, history and [application menus](113-application-menus.md) start the strip. Notices, extension
  panels and the window controls sit at the other end. The space between moves the window. File opens
  [recent places](../../src/Daoris.Page/src/organisms/switcher.tsx). See [the window layout](112-window-layout.md).
- **Keys.** One table, [shortcuts](../../src/Daoris.Page/src/core/shortcuts.ts). An input method's keys are never taken.

| Key | Does |
|---|---|
| Ctrl+B, Ctrl+Alt+B | Puts the list or the right column away and brings it back. Words being typed keep the focus. |
| Ctrl+Tab, Ctrl+Shift+Tab | Steps through the last places. Letting go of Ctrl goes there, so one tap goes back and forth. |
| Ctrl+K, Ctrl+N, Ctrl+, | Search, a new conversation, Settings. |
| Ctrl+O | Choose the working folder for a new conversation. |
| F1 | Show the application shortcuts. |
| Alt+F, Alt+E, Alt+V, Alt+H | Open File, Edit, View or Help in the full menu bar. |
| Alt+Left, Alt+Right | Back and Forward. |
| Ctrl+Shift+E | The files of the open conversation. |
| Ctrl+Shift+M | [The model and effort](202-changing-effort.md) of the open conversation. |
| Ctrl+F | Looks in the open conversation. |
| Shift+Escape, Ctrl+Shift+Q | [Goes to the words](105-desktop.md#one-box-reached-from-the-whole-page), and answers what is selected. |
| Escape | Closes a menu, then the drawer, then a covering column or an agent's files. |

## Starting

[Home](../../src/Daoris.Page/src/places/home.tsx) is one question, who should have it, and the words. Giving it to the
team needs no project. Talking to one agent asks for a folder and a role, because Runtime starts no session without them.
The words stay when the person changes who gets them. On an empty desk the question stands in the middle with a few
requests to begin from. Once there is work, what waits, what moves and what came back follow under it.

## Reading and measuring

One reader serves each kind of content, wherever it appears.

- **Code and files.** The library's [CodeView](../../src/Daoris.UI/src/developer/code/CodeView.tsx) numbers, colours, folds and searches a file and loads
  the rest as the person nears its end. Lines are picked by their numbers, in one run or with Ctrl in several, then copied or sent to the agent with
  their places. Folded lines inside a run go with it. A log marks errors, warnings and passes. `CodeBlock` is the same reading inside other words.
- **Changes.** The library's [ChangeReview](../../src/Daoris.UI/src/developer/diff/ChangeReview.tsx) draws a patch in one column or two and marks the words
  that differ. It takes two columns where both fit, until the person chooses. A patch that names no line numbers shows none.
  Stepping through the changes goes round at either end, and marks beside the scrollbar show where they stand. A run picked across lines that are not
  shown takes them when the whole file is known. Otherwise the bar says how many are missing, and what is sent breaks there under its own `@@`.
- A conversation, its results and the file pane all read through these. The page's [code](../../src/Daoris.Page/src/atoms/code.tsx) and
  [diff](../../src/Daoris.Page/src/atoms/diff.tsx) atoms only add where picked lines go and which file opens.
- **Program output.** The library's [TerminalView](../../src/Daoris.UI/src/developer/terminal/TerminalView.tsx) serves the terminal, a check's output, a
  log file, an extension's log and the commands in a reply. It keeps the program's colours, follows it, and holds its place when the person
  scrolls away, leaves the tab or changes the width. It walks from error to error and can leave only the lines a search found. The terminal's
  row says how much of the beginning it let go of (`start`), so each piece joins the last.
  [Speaking](../../src/Daoris.Page/src/assistant/speaking.tsx) gives the copy buttons and shortcuts the desktop's
  clipboard writer. The same components on their own use the browser. Neither has to know which shell is running.
- **Charts.** Usage, limits, the context window and the machine's load are drawn by [the components](../../src/Daoris.UI/src/data/API.md), and so are the
  charts of an extension. The page [adds up the readings](../../src/Daoris.Page/src/core/usage.ts).
  The driver reports the period of a quota window and any allowance or model it belongs to
  ([driver contract](../../src/Daoris.Runtime.Protocol/Driver.cs)). The [page](../../src/Daoris.Page/src/core/quota.ts)
  prints the duration in the reader's language. Where the driver gave only an identifier the page prints that identifier.
  A figure nobody reported is hatched and never a zero.
- **Extensions.** Their [blocks](88-plugin-displays.md) are drawn by these same parts.

## Coming back

The window reopens at its last place. Until that place has been read the page says it is loading, or says what failed and
offers to try again. A place that has left the record says so and leads Home. After a page has been read, a lost
connection or a restart is a line over the page, which stays as it was and can still be read.

## Rejected

- **Agents and parts in the list as well as beside the page.** A task is one entry of the list. Who is on it and its parts
  stand in its column, where there is room to say what each is doing and to act on it.
- **An inspector for a task's agents on the task's own page.** The host answers `inspect` for the place that is open. Asking
  for another conversation would need a second open transcript in Views.
- **A search field in the list that only filters.** It knew what the list had already read and nothing else. The field the
  list has now asks the whole record, as the [search panel](91-history.md) (Ctrl+K) does from any place.

## Not run yet

Before the [independent components](105-desktop.md) came in, the joined page type-checked, its layers and styles passed, and so did the tests that need no window: the [layout](../../src/Daoris.Page/desk.test.ts),
drafts, queue, logs, charts and code. Of the [window tests](../../src/Daoris.Page/window.test.ts) only those about files, patches, extensions, context,
drafts and missed changes have been run, and they pass. The rest have since been rewritten for the new list and pages. The gallery, the desktop
build and the .NET tests have not been run on the joined tree.
