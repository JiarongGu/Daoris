# 98. A preview to try the desktop in

The gallery was a list of ids and five fixed frames for each one. It served the
capture script. A person who wanted to see the desktop had to know which id to
open, and nothing they pressed led anywhere.

`npm run dev` in `src/Daoris.Page` now opens on the desktop itself at
[`/gallery.html`](http://localhost:3920/gallery.html). It is the real
[Window](../../src/Daoris.Page/src/places/window.tsx) over the real
[Store](../../src/Daoris.Page/src/core/store.ts). There is no host, account or
agent behind it, and the page says so.

## One window, kept open

The [studio](../../src/Daoris.Page/src/gallery/studio.tsx) holds one window in a
frame and asks it to draw a state. Changing the state, language or theme never
reloads the frame. Language and theme also keep what was typed. Each request has
a number, so an answer to an earlier one is dropped.

A chosen width is the width the window lays out at. If the room is narrower, the
picture is scaled down and the bar says by how much.

The address bar is always the link to what is on screen. Another state is a step
that Back returns from. A width, language or theme replaces the current step.

| Address | Opens |
| --- | --- |
| `?view=<state>&width=&lang=&theme=` | The preview |
| `?id=<state>` | That state in the five capture frames, side by side |
| `?id=<state>&theme=&lang=` | The state alone. The capture script reads this. |
| `?page=<name>` | Another page of the gallery |
| `?live` | The window inside the preview |

To add a page, give it an entry in `pages` in
[main.tsx](../../src/Daoris.Page/src/gallery/main.tsx). The preview's bar links to
it from there.

## A piece of work to follow

[market.ts](../../src/Daoris.Page/src/gallery/market.ts) tells one story in eight
steps. A person plans a neighbourhood winter market with four makers. The wish
comes with a stall list, last year's notes and the venue's terms. One maker leads,
one plans the site, one does the budget and one checks. The site plan raises a
question for the person. The writing then goes to another maker, the check finds a
wrong entry time, and the corrected notice comes back.

It stands where the host stands, answering OPEN and PRESS. Each step sends one
CHANGE with only the rows that differ. Starting the work, answering the question,
handing over and asking for the change each move the story on. So does Next.
While the change is being made, the old notice stays in view and says that the
request has moved past it ([222](222-current-result.md)).

The replies are written in advance. The person's own words appear in the record,
but they do not alter what the makers say next. Work asked for in other words is
kept unstarted, because there is nobody in the sample to do it.

## Adding a state

Add its id to [frames.ts](../../src/Daoris.Page/src/gallery/frames.ts), its rows to
[rows.ts](../../src/Daoris.Page/src/gallery/rows.ts) and its name in both languages
to [guide.ts](../../src/Daoris.Page/src/gallery/guide.ts). A state with no name is
still listed, by its id under Others.

## Evidence

[The gallery's tests](../../src/Daoris.Page/gallery.test.ts) cover the guide, the
links, the scaling and the story played through the window's presses. Those tests
remain pending. On 2026-12-22 a separate check opened the sample at Home and took
Next six times. It recorded all six changes in order and rendered seven distinct
React views containing the market's name. This covered the sample before the
desktop merge. The headless browser exited during startup, so the layout and
pointer interactions remain unverified.
