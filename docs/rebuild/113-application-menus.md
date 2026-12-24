# 113. Application menus

The page already says where the person is. Leave the middle of the caption free to move the window.
Put the menu after history and keep notices by the window controls. Below 760 pixels the same four groups
open from a single button. All of them use the [navigation library](../../src/Daoris.UI/src/navigation/overlay/Menu.tsx).

- File begins a conversation, chooses its optional working folder, switches places or opens Settings.
  Recent places and Ctrl+Tab share the same list. A place leaves it on archive, even if just visited.
- Edit acts on the selection from before the menu took focus. A draft keeps its own history and interprets
  pasted text as it does at the keyboard. A plain field keeps the browser's history. Search reaches every place.
- View travels, controls the columns, opens [the models](195-live-choice.md) of the open conversation and goes to
  the inbox, members and plugins. The open page determines which column contents are available. No menu keeps another copy of what is open.
- Help introduces the desktop and lists shortcuts. The menu and the help sheet read the same key labels.
  The [shell](../../src/Daoris.Page/src/templates/shell.tsx) carries out window commands whether the person
  pressed a key, a caption button or a menu item. [The keyboard table](93-desktop.md) lists the other ways in.
