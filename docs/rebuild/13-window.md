# Wave 4b: the window (D382, D383)

Purpose: the owner sees and answers everything the product puts to them, in one window that judges nothing. C# drives: every
state, wait, deadline and allowed act comes from the rows; the page only draws them and sends presses. Three units:
**Views** (`src/Daoris.Views`, .NET; 2,000 / 1,400), **Desktop** (`src/Daoris.Desktop`, the Shenora app; 1,500 / 1,000, its
entry and wiring about 600), **Page** (`src/Daoris.Page`, React and TypeScript; 8,000 / 3,000). The places: Home, Asks, Studio, Settings
(`09-window-pass.md` holds their screens; its Company is the Studio); a line's transcript is `session/<line>`, a place of Home's, whose side lists the conversations.

## The desktop and the seat

`Daoris.Desktop` is a Shenora app (`Shenora.Windows`: WinForms and WebView2; the published packages, the version written once as `ShenoraVersion` in
`src/Rebuild.props`, which the page's `@shenora/react` must equal: `tools/rebuild-checks.ts` fails when they differ) that composes the Host's units in process (the same composition `daoris-host serve` uses, one
code path) and serves the page the build laid beside the app (`page/`). Views is a Shenora IPC module: `open { place, params }` answers the
place's snapshot, a pushed event carries each change, `press { row, verb, payload, version }` answers the new row or a refusal.
Only the page the app loaded reaches the module, so a press through it is the owner's (D380); there is no console seat and no
child shell. The window pins the web view to the page's own origin: a navigation or a frame that leaves it is cancelled and a new window is
denied, so no other page holds Shenora's bridge. Development mode (devtools on, the page served by its dev server) is not a seat boundary: anything that can
reach the devtools port can press as the owner, and a release build runs without it. A renderer that fails ends the app, which stops the Host, so a
running Host never sits behind a dead window. `daoris-host serve` is the same composition (`HostRuntime`) headless; its console seat is off unless the
process is started with `--seat console` (D384). Views' module is
exercised in process over that runtime in the tests. Shenora's launcher and self-update install and update the desktop (not yet wired).

## Views

A place is a root row whose children are unit rows, chosen and ordered by a pure function over the rows the units publish;
Views computes no state, wait, deadline or act. The module is `VIEWS`: request `OPEN { place }` answers `snapshot { place, seq, rows }` (flat, by id, each naming its children), request
`PRESS { row, verb, payload, version }` answers `{ row }` or `{ refusal }` (the words), and the pushed event `CHANGE { seq, upsert, remove }`
carries whole rows. A gap in `seq` is answered by another `OPEN`, which is always a fresh snapshot. A press gets its
actor from the channel and goes to the unit that published the row (Views keeps which source each row came from); the unit refuses a stale version where it matters.
Views' own state is the owner's seen mark (facts, read once and kept in memory): the moment the window last closed, one for the whole window, which "finished since
you left" and a session's *Since you left* read.

**The conversations** are one selection (`HomePlace.Select`) that the side list, Home's sections, the activity badge and the status counts all read, so they cannot
disagree: the lines, each in its state, and the owner's decision cards (rows a unit shapes as Card that need the owner or ended). A question names its line (`Subject`)
and stands on it: when the line waits on the owner too it is the same wait, so the card is the entry and the line is not a second one. A line's run and parts stand
under it; copies, asks, accounts and a role's questions are not conversations. The sections that wait on the owner are in state NeedsYou while they hold anything, which
is how the window colours them, and Home draws its waiting entries as decision cards.

## The page: atomic layers

React and TypeScript through `@shenora/react` (its bridge carries the snapshot request and the presses, its event hook the changes),
built by Vite; React and `@shenora/react` (pinned to the published version) are the page's runtime dependencies. `src/Daoris.Page/src/`:

- `gen/` (ignored, built): the row contract's types generated from the .NET records, and the catalogue keys as a union.
- `tokens.css`: the earlier window's palette, type scale, space, radius and motion as custom properties (D386); light and dark by `prefers-color-scheme`, or by `data-theme`; the only file that holds a value (`check-css.ts`, with the twins and the contrast table as tests). `base.css` holds the reset and the base rules; one stylesheet sits beside each component.
- `atoms/`: the only components that render raw elements: box, text, icon (an in-house sprite), button, field, chip (chip, pill, count), rule, disclosure, time (an instant, or its age that keeps itself current), well (mono text that scrolls inside its box and follows its end).
- `molecules/`: state mark (colour + glyph + word), state line (state, the cause its unit worded, until when, the age), until (a row's deadline drawn by the time atom), meta and evidence lines (how known, as of when, the tier), act button (a held press fills the button for a second, for an act marked irreversible), note, prose, fold, said head, side item, place button, pick, bar, toast, label with count.
- `organisms/`: one row renderer by `Shape` (the kernel's row contract says how a row is drawn), the decision card, the run card, the transcript, the composer (one box with picks, a second send *Send now*, and the row's other acts under it), the dock (open waits, queued words, the composer), the digest, the rail with the agent row, the side list, the activity and status bars, toasts, a keyed list.
- `templates/`: `shell` (activity bar, side panel, pane, the rail from 80rem, status bar) and `reading` (bar, one scrolling column that follows the foot, the docked composer).
- `places/`: Home first; each place composes organisms and a template, nothing else.
- `core/`: the age (with `short`, the one reading of the clock, for display only), the rail's shown choice and its key (Ctrl+Alt+B), the row store fed by the snapshot and the changes (`views.tsx` is the one place the page speaks to the module), the router, translate.

A layer imports only the layers below it; `core` imports none of them. The layer check (`check-layers.ts`, run by
`tools/rebuild-checks.ts`) fails an upward import and a raw element (JSX or a DOM call) outside `atoms`. Catalogues `en.json` and `zh-Hans.json`;
authored text is never translated; `Intl` formats numbers and dates.

## Slice 1: Home and the decision card, through the window

The desktop starts the host's runtime and registers Views as its IPC module; Views serves Home (Waiting on you: what needs the owner; Moving now:
Working and Waiting; Finished since you left: Done and Failed newer than the seen mark; all chosen from the conversations, below); the page draws it with the decision card; pressing
yes or no on a question answers it as the owner.

The desktop's build runs the type generator (`gen/contract.ts`, `gen/catalogue.ts`: each language a record of every key, the units' `Words.json`
and the page's `locales/` merged), then the page's type check and its Vite build (a contract that moved, or a key one language lacks, fails the
build here), and lays the page beside the app in `page/`. Home is a root row `place/home` whose children are the region rows (slice 2); `Press`
carries the version shown and a unit refuses a row that moved (`work.refused.version`). `OPEN` is answered by a snapshot each time, which is also
how a gap is answered; a change that arrives before the snapshot it follows is kept and applied after it. An act marked irreversible takes a held
press. The Shenora packages are the published ones (`ShenoraVersion` in `src/Rebuild.props`, `@shenora/react` in the page's `package.json`).
Not yet: typed arguments in the catalogues (all are text), the narrow layout, Shenora's launcher and update.

Behaviours proved (tests first, in .NET: Views' module in process over the host's runtime, no window; `src/Daoris.Host.Tests/ViewsTests.cs`):
1. Opening Home answers a snapshot holding a question that needs the owner.
2. A press of yes on it answers the question as the owner; the change event that follows shows it answered.
3. The same press through the anonymous pipe is refused; a press naming a stale version is refused by its unit.
4. A change after a gap is answered by a fresh snapshot.
5. The layer check fails an upward import and a raw element outside the atoms (`src/Daoris.Page/check-layers.test.ts`).

## Slice 2: Sessions, Asks and Studio, the places M2 needs

Through the window alone the owner adds a repository, adds an agent's account that uses the machine's own sign-in and signs it in, asks in their own words for
one repository, watches the line it starts, and answers on Home. Views' places are pure functions over the rows (`Places.cs`): `home`, `session/<line>` (one line's panel: the line row with its parts, and a section holding its story in time order with the line's delivery run as one card among it, at the moment its first candidate came; the run's requirements (the checks and the reader, each with its state, findings and the tier that ran) stand under it;
`OPEN` carries `tail`, the number of newest entries, and the section's note says how many earlier ones are not shown), `asks` (the asks, each with
its quests, and the composer docked) and `studio` (the accounts and the repositories, each led by the composer that adds one). A line's story is rows of kind `story` that Lines
publishes, one for each fact the owner reads, at the fact's time; a saying or a last message of more than 2,000 characters is cut with an ellipsis in its row, and the fact keeps the whole. The activity bar lists Home, Asks and Studio (the side panel of every place lists the conversations, and a line's transcript is `session/<line>`, which belongs to Home: its own place row says so by `Subject`); every place is a root row whose children are region rows (`region/side`, `region/main`, `region/composer`, and for a line `region/rail`) beside `place/shell`, which carries the activities and the status items; a row carries a `Shape` its source sets, which the page draws by, a `Subject` (the key of what it is about: a line's own key is its quest's id, and a run and a question about it name the same key, so rows are joined by it and never by their words), an `Opens` (the place the window shows when it is opened, which Views sets for a conversation and an activity) and, for a row that takes words, a `Form` (the act that sends, the payload key and label of the field, the payload key and label of what to pick among its children, and the key a chosen folder fills), so the page keeps no table of its own; a press acts only on a row the place the
module has open shows (`views.refused.place` otherwise), and only the seat's owner presses at all.

The three composers are rows of kind `composer` (`composer/ask`, `composer/repository`, `composer/account`) published by the Host (`OwnerRows`), with the
registered repositories (kind `repository`, read from `repositories.json`) and the agents that have a sign-in of the machine's own (kind `choice`) as children. A
press carries the owner's words as its payload (`{ repo, words }`, `{ path, name? }`, `{ agent, name }`; a pick, `repo` or `agent`, is the id of the choice row, never its title, and the Host reads it among the composer's own children) and runs the verb of the command line (`ask`, `repo
add`, `account add --machine`) through `Verbs` as the owner, so each is judged where it was; a refusal comes back as its words. The folder is chosen in
Shenora's folder dialog (its `FileDialogModule` is registered and the shell offers the folder picker). Signing in is the act `sign-in` of a signed-out account's
row, which runs the agent's own authentication through the same call the verb `account sign-in` makes: Agents judges and words it (`AccountRows.SignInAsync`), and a second sign-in for an account while one is in flight is refused with words. The page draws all of it (`organisms/composer`,
`section`, `places/`); the layer check also fails a page file outside `core` that judges: a state compared with a state's name, a clock read for a wait or a
deadline, an act looked for among a row's acts. That rule is a net of known shapes, not a proof: a page file can judge in a shape the check does not name, so the review reads the page for judgement, and the check is not taken as having read it.

Not yet: the typed arguments in the catalogues, the narrow layout, a workflow's steps beyond a line's parts, per-account limits and costs, the install row,
Settings, the launcher and update.

Behaviours proved (tests first, `src/Daoris.Host.Tests/ViewsTests.cs` and `check-layers.test.ts`):
1. A repository added through a press is listed.
2. An account added with the machine's sign-in and signed in is Ready.
3. An ask pressed for a repository starts a quest and a line that Home lists, and the line's panel holds its parts and story.
4. A press from the anonymous pipe, or on a row outside the open place, is refused.
5. A page file that judges fails the layer check.

## Slice 11: the session, pinned and caught up

A line's bar says where it stands in one line (state, the cause its unit worded, until when where the wait has a `Deadline`, drawn by the time atom, and how long:
`Since`, the moment the line came to stand there, drawn as an age). Under the story, in the dock, stand the line's open waits (cards that need the owner, oldest
first, in `section/waits`), the words the owner has queued (rows of kind `word`, `section/queued`: their own ordinary words still held, each labelled with what it
waits for and offering *Send now*, edit or remove; Delivery's findings and Daoris's own words are never there) and the composer, whose second send, *Send now*
(`say-now`), stops the turn first; *Newest* stands on the dock's top edge. Once a wait is settled it stands in the story where it arose. The line offers *Hand
over*, *Finish* (Daoris tells the builder, once, at the end of a turn, to wrap up; it never starts a turn), *Stop the turn* (while one runs: it is cancelled,
nothing is told, and the line waits for the owner's next word) and *Stop this line* (held to confirm) as separate presses; each refusal is its act's own words.
A line whose last part ended at its limit says on which account and until when (or that no reset is known), and offers *Go on now with…* where another account of
the agent is ready. Story rows carry a `Class` (owner, turn, part, effect, failure, close); the owner's presses stand in the story as window words, a word taken back
says so and a changed one shows what was told; an ended turn but the newest is one folded line, and nothing else is folded. Where the owner left off (the window's
one seen mark: a mark per session is not built) Views stands a *Since you left* row, counted by class with no model, each line about the line and naming the first
entry of its class, which a press brings into view. `session/<line>` has a fourth region, `region/rail` (from 80rem, shown or hidden by a press in the bar or
Ctrl+Alt+B), whose first card is *Agents*: each part of the line with its state now (thinking, between turns, waiting on a permission, at its limit until its reset,
ended), account, the tier that ran and its age, *Open* for its last message in a `well` over the cards with a back press, and *Stop the turn* while it runs. Not
yet: Delivery's readers, Work's holders and the Kernel's held processes in the card, an agent's family and maker, a part "in a tool" (the agents' doors report no
tool state), the Environment, Progress and Changes cards and the narrow forms (slice 7).

Then, one slice each: the launcher and the swap (versioned builds, a current pointer, a drain and the recovery path); Settings. `Daoris.Web` stays in the
reference area; nothing of it is read.
