# The rail: the cards of a session (window slice 17, redrawn by slice 6 of the window redesign)

The right region is the rail of a session's cards (Environment, Agents, Progress, Changes, Acts, Calls, Context, MCP, Usage; `14-window-design.md`).
It stood on every place with the Daoris assistant as a second tab, and as the only content of every place without cards. The assistant is now the
session the owner opens (`17-assistant.md`), so the rail holds nothing else: the tab, `region/assistant`, `assistant.tsx`, the Ctrl+Alt+I key, the
`rail.tab.*` words and the page's kept tab are gone. The window redesign (`local/` scratch, kept out of the tree) plans the rail's next form, panes picked by tabs (slice 8).

## What stands on the right

- **A session or an ask that has cards** has the rail, `region/rail`, and the strip shows its toggle (`strip/rail`, which Views emits only for a layout that has the region).
- **Every other place** (Home, Settings, a repository's set-up, the assistant's own session) has no rail and no toggle: the pane takes the width. Shown or hidden
  stays the one kept state `daoris.rail` (shown by default); Ctrl+Alt+B and the strip toggle flip it.
- The ring under the composer and the bar's chip open the cards.

## Width

The rail stands beside the pane only where the pane keeps its reading column. Otherwise it is the sheet over the pane.

The breakpoint is computed from the tokens (side 18.75rem, column 46rem, rail 25rem; there is no activity bar since slice 3 of the window redesign):
- beside the side panel: 89.75rem;
- with the side panel hidden: 71rem.

The sheet is modal (its scrim and focus trap). Below 64rem the drawer is unchanged; below 45rem the sheet is the full window. Drag-to-resize is later.

## Her words carry the place

Words said to the assistant carry the place the window shows: Views stamps it on the say it presses on her line, from the place it recorded, and Agents' desk
tells her that place in the turn's prompt. "Set this repository up" said from a repository's set-up page then needs no name. The page judges nothing.

## Behaviours (one test each)

1. A place's layout has a rail region only where it has cards, and the strip offers the toggle only there (`PlacesTests`, `ViewServiceTests`).
2. The rail is a sheet below the width where the reading column fits beside it, and that width depends on the side panel (`rail.test.ts`).
3. Her send carries the place, and the turn's prompt names it (`ViewServiceTests`, `DeskTests`).
