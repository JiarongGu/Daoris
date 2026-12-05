# The rail on every place, with the assistant in it (window slice 17)

Root, 2026-12-03, saw that the right side looked unbuilt and that the strip's top-right toggle worked the left
panel. Today only a session or an ask has a rail (`Places.cs:37`), and Views offers the strip's rail toggle only there
(`ViewService.cs:219`). The research behind this note (the old product's D334, which gave the right side bar to the
assistant alone and was never built; Claude Code, Codex, Cursor, VS Code) and Fable's review are in
`local/scratch/window-design/right-side.md`. The Daoris assistant is `17-assistant.md`.

## What stands on the right

The rail stands on every place, and the strip shows its toggle on every place.

**The rail's content by place:**
- **A session or an ask** has two tabs at the rail's head: its own cards (today's rail, unchanged) and the assistant.
- **Every other place** (Home, Asks, Studio, Settings, Knowledge, a repository's set-up) has the assistant alone.

**The assistant** in the rail is today's `#desk` conversation:
- the story, the composer, *Get started*'s starters as its empty state, and her who-and-tier line;
- drawn by the page from Agents' `desk` rows, as the `#desk` place draws them today.

**The tab** is one kept choice per window (like `daoris.rail`), never reset by a navigation, so a conversation in
progress is not hidden. Places without cards show the assistant whatever the choice. These switch it:
- the ring and the bar's chip switch to the cards;
- Ctrl+Alt+I and the palette's *Ask* line switch to the assistant.

**Shown or hidden** stays the one kept state `daoris.rail`, shown by default; Ctrl+Alt+B and the strip toggle flip it.

## Width

The rail stands beside the pane only where the pane keeps its reading column. Otherwise it is the sheet over the pane,
as below 80rem today.

The breakpoint is computed from the tokens (side 18.75rem, column 46rem, rail 25rem; there is no activity bar since slice 3 of the window redesign):
- beside the side panel: 89.75rem;
- with the side panel hidden: 71rem.

Measure the exact numbers from the tokens, and say them in `14-window-design.md`.

The sheet is modal (its scrim and focus trap): say so in the note. Below 64rem the drawer is unchanged; below 45rem the
sheet is the full window. Drag-to-resize is later.

## Her words carry the place

Her send carries the place the window shows. Agents' desk tells her that place in the turn's prompt; the page judges
nothing. "Set this repository up" from a repository's set-up page then needs no name.

Her composer has its own placeholder naming her ("Tell the Daoris assistant…", in the catalogue). Only Ctrl+Alt+I and
the palette move the focus there, so words meant for her never land in a builder's composer.

## Deleted (one way per job)

- the `#desk` place and its page `places/desk.tsx`;
- the side's `DeskPin` in every side, and Home's link to the desk;
- the `strip/rail` condition at `ViewService.cs:219`: the row is always emitted;
- the note's "front desk on Studio and Settings" sentence.

## Choosing who she is

Settings offers her casting row: an agent, with any of its accounts, at the machine. The form is the same one that picks
the builder's agent and its mode (Work's casting rows). With no row, she is the first agent with a ready account, as
today. Nothing in the form names her role: it is the form for a role cast at the machine outside set-up.

## Behaviours (one test each)

1. Every place's layout has a rail region and the strip offers its toggle. A session's and an ask's rail have the two
   tabs; any other place's has the assistant alone.
2. The tab choice is kept across navigations. The ring and the chip switch to the cards; Ctrl+Alt+I and the palette's
   Ask switch to the assistant and focus her composer.
3. The rail is a sheet below the width where the reading column fits beside it, and that width depends on the side
   panel.
4. Her send carries the place, and the turn's prompt names it.
5. `#desk` is gone, and the palette's Ask opens the rail on the assistant with the words sent.
6. Settings writes her casting row (agent, account), and her next turn runs on it.

## Size

Views 1316/2000 and the page 3131/8000 have room. Agents has room in production (3192/3500). The Host tests are at
1033/1035 and the Work tests at their ceiling: fold first, and raise only to the measured number.
