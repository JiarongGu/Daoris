# 185. Back to work from Settings

Settings is an errand. The person leaves a piece of work to sign in, change a role or switch something on, and wants to go on where they
were. In their words: "进了设置后没有明显的返回键" (once in Settings there is no obvious way back). This serves goals 1, 6 and 8 in
[the purpose](../purpose.md): agents go on meanwhile, coming back takes one move, and nothing in hand is lost.

## What was wrong

| What the person met | Why |
|---|---|
| No way out to be seen | Settings takes the place of the list at any width. What was left was the small arrow in the caption, without words, and the list's drawer |
| Back threw them out from the third page they had read | The window's history held Settings as one stop. Its pages were not in it |
| Another page of Settings opened somewhere in its middle, and Members or Home came back at their top | Nobody kept how far a page had been read. Only a conversation did |
| The overview was gone after Settings in a small window | Going anywhere put away a column that covers the page, and it counted as closed by the person |
| The name of a new role, companion or action vanished with its page | It lived in the page that was drawn, not with the other words the person types |
| An open change was kept, but nothing outside Settings said so | Only a notice inside Settings told of it |

## What it is

- **One button leads back, and says where.** *Back to "Check the planting calendar"*, *Back to Members*. It is the first thing in
  Settings, over its sections. In a narrow window it shares a line with the title and stays while the page is read down.
- **It goes to where Settings was opened from**, whatever was read there since. A place that is gone gives way to the one before it, and a
  window that opened on Settings goes Home, so the button always leads somewhere.
- **Escape does the same**, after whatever is open has had it: a menu, a list, a search with words, an editor. It never leaves with the
  keyboard in a field that holds words or in a change that is not saved.
- **Back and Forward go page by page.** Each page of Settings returns with its card, scope, search and reading place. A card that opens is
  not a page. The side buttons of a mouse do the same as the arrows.
- **The work is as it was**: its words, its reading place, the column beside it and whether that had the whole window. The keyboard is in
  the box for words, or in the column that covers it.
- **Nothing asks before leaving.** A change that is not saved stays open, and *Unsaved* stands beside Settings in the list until it is saved
  or discarded.

## The pieces

| Piece | What it does |
|---|---|
| [Store](../../src/Daoris.Page/src/core/store.ts) | The one history. A stop now also holds the page of Settings and how far down it was read. `origin` finds the way back, `comeBack` goes there without ending the way forward |
| [settings](../../src/Daoris.Page/src/core/settings.ts) | Every way to another section passes through one place, which tells the history first. `reopen` shows a page as it was left |
| [left](../../src/Daoris.Page/src/core/left.ts) | How far Home, its pages and Settings were read. What arrives late is waited for until the reader moves |
| [shell](../../src/Daoris.Page/src/templates/shell.tsx) | Escape, the keyboard, and the column that waits while Settings is open |
| [SettingsShell](../../src/Daoris.UI/src/preferences/shell.tsx) | Draws `back` in a wide and a narrow page. Where it leads is the caller's to say |

A new page of Settings, or a new way into it, needs nothing for this as long as it goes through `visit`.

## Rejected

- **A dialog over the work.** Settings holds long lists and files that are edited beside their values, and several of its pages lead on to
  conversations. The page stays; it needed a way out.
- **Making the caption's arrow bolder.** It leads one step back, which is another page of Settings as soon as two were read.
- **A question before leaving with something unsaved.** The change is kept, so there is nothing to decide.
- **A history of its own for Settings.** Two of them would disagree on what Back means.

## Not done

- An unsaved change to a setting ends with the window, as it did before ([108](108-settings-at-work.md)).
- A half-filled form for a new scope, and what was unfolded on Members or Home beyond the open member, are not kept.
