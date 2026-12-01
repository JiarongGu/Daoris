# Wave 4b: the window (D382)

Purpose: the owner sees and answers everything the product puts to them, in one window that judges nothing. C# drives: every
state, wait, deadline and allowed act comes from the rows; the page only draws them and sends presses. Three units:
**Views** (`src/Daoris.Views`, .NET, inside the Host; 2,000 / 1,400), **Shell** (`src/Daoris.Shell`, the WinForms and WebView2
executable, with the launcher, the swap and the type generator later; 1,500 / 1,000), **Page** (`src/Daoris.Page`, TypeScript;
8,000 / 3,000). The places: Home, Asks, Sessions, Company, Settings (`09-window-pass.md` holds their screens).

## The channel and the seat

`daoris-host serve` starts the shell (from its own build folder) as a child with two anonymous pipes as the shell's standard
input and output, newline-delimited JSON; the shell forwards each line to the page (`PostWebMessageAsJson`) and each message
from the page back, and itself handles only `title`, `focus` and `close`. A press on those pipes is the owner's (D380). The
console seat is deleted. The shell starts with a scrubbed environment, developer tools off, navigation pinned to the page's
folder (mapped as `https://daoris.page/`), new windows denied. Closing the window leaves the seat empty; work goes on. Tests
drive the seat through a stand-in shell (a small test executable, like the stub agent) named by a knob honoured only with
`DAORIS_HOST_TESTING=1`.

## Views

A place is a root row whose children are unit rows, chosen and ordered by a pure function over the rows the units publish;
Views computes no state, wait, deadline or act. Messages: page → `open { place, params }`, `press { n, row, verb, payload,
version }`; Host → `snapshot { place, seq, rows }` (flat, by id, each naming its children), `change { seq, upsert, remove }`
(whole rows), `answer { n, row }` or `refusal { n, words }`. A gap in `seq` is answered by a new snapshot. A press gets its
actor from the channel and goes to the unit that owns the row's kind; the unit refuses a stale version where it matters.
Views' own state is the owner's seen mark (facts), which "finished since you left" reads.

## The page: atomic layers

TypeScript compiled by `tsc` to ES modules, unbundled, no framework and no runtime dependency (`typescript` is the one
development dependency). `src/Daoris.Page/src/`:

- `gen/` (ignored, built): `contract.ts`, generated from the .NET records by the shell's type generator, and the catalogue
  keys as a union, so a missing key is a type error.
- `tokens.css`: colour, space, type, radius as custom properties; light and dark by `prefers-color-scheme`.
- `atoms/`: the only files that create DOM elements (`h()`), text, icon, button, badge, time, field.
- `molecules/`: state mark (colour + glyph + word), evidence line (how known, as of when, the tier), act button (held press
  for an act marked irreversible), label with count.
- `organisms/`: one row renderer by kind, the decision card (one anatomy for every owner item), a keyed list.
- `templates/`: the rail and the list and detail panes.
- `places/`: Home first; each place composes organisms and a template, nothing else.
- `core/`: the store (rows by id, notify per id), the connection (messages over `chrome.webview`), the router, translate.

A layer imports only the layers below it; `core` imports nothing of the layers. A check (`src/Daoris.Page/check-layers.ts`, run
by `tools/rebuild-checks.ts`) fails an upward import and any element created outside `atoms`. Catalogues `en.json` and
`zh-Hans.json`; arguments typed (text, number, instant, row, authored), authored text never translated, `Intl` for numbers and
dates.

## Slice 1: Home and the decision card, through the window

The Host starts the shell; Views serves Home (Waiting on you: NeedsYou rows; Moving now: Working and Waiting; Finished since
you left: Done and Failed newer than the seen mark); the page draws it with the decision card; pressing yes or no on a
question answers it as the owner. Built: the shell, the channel, Views for Home, the type generator, the page's core and the
atoms, molecules and organisms Home needs, both catalogues for their keys, the layer check, the console seat removed.

As built: the shell's build runs the type generator (`gen/contract.ts`, `gen/catalogue.ts`: each language a record of every key, the units'
`Words.json` and the page's `locales/` merged), then `tsc`, and lays the page beside the shell; the Host's build lays the shell in `shell/`.
Home is a root row `place/home` whose children are the three section rows; `Press` carries the version shown and a unit refuses a row that moved
(`work.refused.version`). The page's `open` is answered by a snapshot each time, which is also how a gap is answered. A typed press (a verb and
its words) is a message of its own, `verb { n, words }` answered by `reply { n, ok, text }`, the door the Asks composer will use. An act marked
irreversible takes a held press. Not yet: typed arguments in the catalogues (all are text), the narrow layout, the other four places.

Behaviours to prove (tests first, in .NET through the executable and the stand-in shell):
1. The Host starts the shell; `open Home` gets a snapshot holding a question that needs the owner.
2. A press of yes on it answers the question as the owner; the change that follows shows it answered.
3. The same press through the anonymous pipe is refused; a press naming a stale version is refused by its unit.
4. A gap in the sequence is answered by a fresh snapshot.
5. The layer check fails an upward import and an element made outside the atoms.

Then, one slice each: Sessions (a line's header, steps, its story tail-paged); Asks (the composer for one repository);
Company (accounts with sign-in, the install row); the launcher and the swap (versioned builds, a current pointer, a drain and
the recovery path); Settings. `Daoris.Web` stays in the reference area; nothing of it is read.
