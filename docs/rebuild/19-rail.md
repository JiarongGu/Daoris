# The right panel: panes picked by tabs (window slice 17, redrawn by slices 6 and 8 of the window redesign)

> **History (2026-12-19).** The old right panel of the previous window, which is not in the solution. Current truth: [note 51](51-surface.md).

The right region is the panel, as in Claude Desktop: one pane at a time, picked by tabs at its head, each tab with a figure and a dot (`14-window-design.md`).
The assistant is the session the owner opens (`17-assistant.md`), so the panel holds nothing else: no assistant tab, `region/assistant`, `assistant.tsx` or
Ctrl+Alt+I. The eight cards (Environment, Agents, Progress, Changes, Acts, Calls, Context, MCP, Usage) stacked in a column with a detail over them and a Back
press are gone; a row opens where it stands.

## What stands on the right

Panes are `Region` rows of class `pane` (`pane/<name>`) under `region/rail`; each states its title, the figure `count` (its rows, not its links) and its `State`,
which is the dot on its tab. `SessionRail` in Views chooses them and counts them from the rows the units published (they name a line by Subject); the page
draws and computes no number.

| Place | Panes |
|---|---|
| A main session | **Sessions** (every session she handed out: its own line, or its link as it stands where the line is not there (the pane then says *Not reported*), worn with its role and repository, the cast of its newest start, its state, its stages and *Stop*; the footer *Landed today {n} · Failed {m}* while any landed or failed), **Decisions** |
| A session | **Changes** (the copy's folder with *Open folder*, commits, files with `+ −`, where it landed), **Checks** (the run's requirements, *n of m done*), **Agents** (each start with account and tier that ran, opened on its context, servers and tokens; the readers, holders and gate processes; the access; each account on its windows), **Decisions** (Daoris's calls and asks of this session, *All decisions of this session*) |
| Home | **Machine** (what the scheduler runs and holds back), **Usage** (the accounts, each on its windows) |
| Settings, a repository's set-up | no panel and no toggle (the strip offers `strip/rail` only where the layout has the region) |

A dot is amber while something waits on the owner and accent while something works; the strip's ◨ toggle shows the most urgent of them while the panel is shut.
A pane with nothing says *Nothing here yet* (or the words of its unit: *Nothing changed yet*, *No checks declared for this repository* for a landing that has none, *Checked once a commit is submitted* before a session has a landing); a pane nothing reports on
says *Not reported*. No figure of nothing stands ("0 at work", "0 open" are not said).

## The row

One anatomy in every pane: a mark, words, a detail line, how long, a chevron. Five rows then *Show {n} more*. A press opens the row in place: its acts, how it is
known, the rows it names (a start's output, context, servers and tokens), and where it goes (*Open* a session, the audit). Rows of a start are the part row's own
children (`SessionManager` names `output/`, `context/`, `mcp/`, `usage/`); a session handed out is its line's row, so its *Stop* is the line's act.

## Width and kept state

The panel stands beside the pane wherever its least (220px, `--size-panel-min`) and the pane's floor (320px, `--size-pane-floor`) fit: from 33.75rem, with the side
panel a column from 64rem and never given up for the panel. Its column is the kept width (400px until dragged) clamped between the least and what leaves the pane
its floor, so at 1280 the side panel (300) stays and the panel shrinks toward 220 before anything hides. Narrower than 33.75rem it is the sheet over the pane. The
sheet is modal; below 64rem the drawer is unchanged; below 45rem the sheet is the full window. The strip's toggle and Ctrl+Alt+B flip shown or hidden, which stays the window's one key `daoris.rail` (shown by default).

The left edge drags: no narrower than 220 and the pane keeps 320 (Orca's two limits), the edge keeping the distance from the pointer it was grabbed at and the pointer captured; the arrow keys move it by 16. The width (`panel.width`, `preference/panel`'s
figure, 400 until dragged) and the tab each kind of place keeps (`panel.tab.main`, `.session`, `.home`, `preference/panel/tab/<kind>`'s class) are Views'
preferences, kept in `preferences.json`; a width outside 220 to 1600 or a pane the kind does not have is refused. Each pane stands in a fault boundary: a pane that
throws is replaced by a line and *Try again*, and the rest of the window goes on.

## Her words carry the place

Words said to the assistant carry the place the window shows: Views stamps it on the say it presses on her line, from the place it recorded; Lines keeps it on the word, tells her
in one English line ahead of the word (*Root is looking at repository/r.*) and shows root the place on the word in the catalogues' words. "Set this repository up" said from a repository's set-up page then needs no name. The page judges nothing.

## Behaviours (one test each)

1. A session has four panes, a main session two, Home two and Settings none, each of class `pane`; the machine stands in its pane (`RailCardsTests`).
2. Changes, Checks, Agents and Decisions hold the rows of the line in their order, and say when nothing changed or nothing is declared (`RailCardsTests`).
3. A main session's Sessions pane lists what she handed out with role, cast, stages and only Stop, and counts landed and failed today (`RailCardsTests`).
4. A pane carries its figure and its dot, and the strip's toggle the most urgent (`ViewServiceTests`).
5. The width and the tab of each kind of place are kept by the next start, and out-of-range ones are refused (`SettingsTests`).
6. A start opens on its output, context, servers and tokens (`RailFactsTests`).
7. The panel stands beside the pane from 220 + 320 with or without the side panel and is a sheet below (`rail.test.ts`); a pane shows five rows; the edge keeps 220 and leaves 320 and a
   drag keeps its grab point; the kept tab falls back to the first pane (`pane.test.ts`).
8. Her send carries the place, and her line's prompt names it, root's story row shows it (`ViewServiceTests`, Lines' `StandingTests`).
