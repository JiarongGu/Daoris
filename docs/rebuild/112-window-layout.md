# 112. A desktop for reading and acting

The person should be able to find a conversation, read a reply alongside its result, and answer another
agent without losing their place. These are the same jobs whether the work is a plan, a letter or a program.

## The window

- The [shell](../../src/Daoris.Page/src/templates/shell.tsx) keeps the sessions at the left. The name goes home,
  the pen begins a conversation and search covers every place. The list’s own filter searches conversations.
  The list keeps its project and section actions. The caption holds history, [menus](113-application-menus.md) and notices.
- [Members](106-members.md) and [the inbox](107-waiting.md) are distinct stops in the window history over
  the same home record. Both stay current through the existing events. The account menu, machine and usage
  stay at the foot of the list.
- A conversation has one title above its messages. The reading column and the message box share a measure.
  With room for the list and the conversation, [the overview](122-overview-beside.md) can open beside them.
  Opening a result gives it the right column. The title button and the keyboard act on the same visible column,
  including one opened automatically. Each column yields to the space available through
  [arrange](../../src/Daoris.Page/src/core/desk.ts). Returning to a conversation restores the person's choices.
- [Settings](108-settings-at-work.md) uses the left edge for sections and keeps the conversation list in a
  drawer. [One press](185-back-to-work.md) leads back to the work it was opened from. Plugins opens the extension
  section directly. The same scope field stands beside the permissions
  role or the plugin type when space permits. With less room they stack.

## Shared controls

The page root keeps the browser's font scale. Applying the library's body size to the root as well made a
14-pixel navigation label shrink twice. The sidebar and the reading pane share neutral greys with the library.
Text and controls keep their own sizes. Prose remains larger than metadata.

The account, role and plugin grids keep room for siblings even with one match. A row that needs more room to
sign in, edit or show details spans the grid. A provider filter and a search narrow the same set of accounts.
[Drafting a role](111-drafting-a-role.md) stays with that list until the person saves or leaves it.

## Evidence

The desktop run opens an existing conversation, its spreadsheet and a narrow window, then members, the empty
inbox, extensions, roles and accounts. The gallery supplies the populated examples, including a login in progress,
an account at its limit and a plugin whose files changed. The [interactive preview](../../src/Daoris.Page/src/gallery/assistant-host.ts)
uses the gallery's installed extensions and supplies an editable sample role. It calls no model.
