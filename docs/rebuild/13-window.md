# Wave 4b: the window (D382, D383)

Purpose: root sees and answers everything the product puts to them, in one window that judges nothing. C# drives: every
state, wait, deadline and allowed act comes from the rows; the page only draws them and sends presses. Three units:
**Views** (`src/Daoris.Views`, .NET; 2,000 / 1,400), **Desktop** (`src/Daoris.Desktop`, the Shenora app; 1,500 / 1,000, its
entry and wiring about 600), **Page** (`src/Daoris.Page`, React and TypeScript; 8,000 / 3,000). The places: Home, Studio, Settings
(`09-window-pass.md` holds their screens; its Company is the Studio); a line's transcript is `session/<line>`, a place of Home's, which keeps Home's side (the conversations); the Studio's side is its own sections.

## The desktop and the seat

`Daoris.Desktop` is a Shenora app (`Shenora.Windows`: WinForms and WebView2; the published packages, the version written once as `ShenoraVersion` in
`src/Rebuild.props`, which the page's `@shenora/react` must equal: `tools/rebuild-checks.ts` fails when they differ) that composes the Host's units in process (the same composition `daoris-host serve` uses, one
code path) and serves the page the build laid beside the app (`page/`). Views is a Shenora IPC module: `open { place, params }` answers the
place's snapshot, a pushed event carries each change, `press { row, verb, payload, version }` answers the new row or a refusal.
Only the page the app loaded reaches the module, so a press through it is root’s (D380); there is no console seat and no
child shell. The window pins the web view to the page's own origin: a navigation or a frame that leaves it is cancelled and a new window is
denied, so no other page holds Shenora's bridge. Development mode (devtools on, the page served by its dev server) is not a seat boundary: anything that can
reach the devtools port can press as root, and a release build runs without it. A renderer that fails ends the app, which stops the Host, so a
running Host never sits behind a dead window. The window is Shenora's frameless `OptimizedForm` with `NativeCaptionButtons`: the page's title strip is its caption
(slice 16), and the window paints its own caption buttons. `daoris-host serve` is the same composition (`HostRuntime`) headless; its console seat is off unless the
process is started with `--seat console` (D384). Views' module is
exercised in process over that runtime in the tests. Shenora's launcher and self-update install and update the desktop (not yet wired).

## Views

A place is a root row whose children are unit rows, chosen and ordered by a pure function over the rows the units publish;
Views computes no state, wait, deadline or act. The module is `VIEWS`: request `OPEN { place }` answers `snapshot { place, seq, rows }` (flat, by id, each naming its children), request
`PRESS { row, verb, payload, version }` answers `{ row }` or `{ refusal }` (the words), and the pushed event `CHANGE { seq, upsert, remove }`
carries whole rows. Three more messages carry what reaches root outside the window (slice 13, below): request `LOOK` (the page's heartbeat, answered at once), request `FAULT { message, stack }` (the page stopped; the host writes it to its log) and event `GOTO { place }`; the waits not yet shown are rows of `place/shell`, not a message. A gap in `seq` is answered by another `OPEN`, which is always a fresh snapshot. A press gets its
actor from the channel and goes to the unit that published the row (Views keeps which source each row came from); the unit refuses a stale version where it matters.
Views' own state is root’s seen mark (facts, read once and kept in memory): the moment the window last closed, one for the whole window, which "finished since
you left" and a session's *Since you left* read, and which a restart reads to count a wait older than it as told; in memory only, the window's standing (in front or behind, as the desktop says; unknown until it does), the place shown, the waits noticed and the waits shown, and the places a click on a notice asked to open; and root’s preferences, theme and language (`preferences.json`, read at the start and kept on each change).

**The conversations** are one selection (`HomePlace.Select`) that the side list, Home's sections, the activity badge and the status counts all read, so they cannot
disagree. Home is a board of **threads**: a thread is what root said at a repository (Work's row of kind `ask`, its children the lines of its sessions and its figures `done` and `total`) with the sessions opened for it.
It stands once, where its leading session stands (the first by needs you, failed, working, waiting, stopped, done; Views copies that line's state, wait, deadline and moment and computes none), as a row Views makes
(`thread/<id>`, shape `Entry`, class `fold-open` while it needs root, else `fold`; opened, its line's words wrap and stand whole there, said once, as every entry's do): a line that opens in place, its words (one line, cut, whole in its tip), the repositories under them, `thread/<id>/progress` ("1 of 3 sessions
done", class `glance`, only where there is more than one session), then its state's word with what it waits on. Opened, its words stand whole on its own line, the decision cards that wait (oldest first), "Earlier questions: n"
(`thread/<id>/earlier`) where some are no longer shown, and `edge/<session>` where a landing queues behind another's. Each thing is said once: a thread of one session is that session (its title opens it, its line says the wait),
so the session is no line inside it; of several, each session is one line inside it (its state, title and repository) that opens `session/<id>`; a card that waits says its own wait, so
the opened thread's line does not say it again. A session's Finish and Stop are on its own page. A session whose line is not
published is counted and has no child; Lines holds a line for every session whose log it has, ended ones included, so this is a session that never started. Its title opens the leading session. The palette finds a thread by
its words and opens Home at it, and the words sent from Home's composer answer with the thread they made (Host names Work's `ask/<id>`, Views the thread), which the page brings into view, marks and focuses.
A line and a card that belong to no thread stand on the board as themselves. A question names its line (`Subject`) and stands on it: when the line waits on root too it is the same wait, so the card is the entry and the line is
not a second one. A line's run and parts stand under it; copies, accounts and a role's questions are not conversations. The sections that wait on root are in state NeedsYou while they hold anything, which is how the window
colours them. What waits on root is counted by what waits (`HomePlace.Chosen.Owing`: the cards and the lines that wait with no card on them, so a thread with two cards counts two, and a *Get started* step that waits), so the
strip counts what the board shows, while each band's heading counts its threads (one thread with two cards: the strip says 2, *Needs you* 1), and Home's activity badge and the status bar's moving count count threads too, not sessions. A card settled inside a thread (a landing refused, a question answered) leaves the board and is drawn nowhere after: its session's page keeps what it decided, an ask as its line in the rail's *Acts* card (Lines' `call` row, holding *See the rule* where its answer made a rule) and a landing in the story, and Settings, Audit lists the decision. A step is not a card: *Needs you* holds none, and *Get started* is the section that waits while a step does. From four threads on the first band carries a filter box (class `filter`, at the
end of its heading's line, as on the accounts page) that narrows the threads by words and repository; the older threads stand in *Earlier*, a closed fold. A card that offers rules has four answers in this order: *Once*, *From now on* (a menu in one list: this session, 1 hour, 1 day, *Always, in* its repository, *Always, everywhere*, and *A role decides these…*, a link to the rules in Settings),
*No*, and *Never* (a menu: a deny rule for every role in its repository or everywhere, and the ask answered no); a card that changes the rules or the roles (`grant`, `configure`), and a
judgement (a landing, a review, a publishing), offers one answer and No.

## The page: atomic layers

React and TypeScript through `@shenora/react` (its bridge carries the snapshot request and the presses, its event hook the changes),
built by Vite; React and `@shenora/react` (pinned to the published version) are the page's runtime dependencies. `src/Daoris.Page/src/`:

- `gen/` (ignored, built): the row contract's types generated from the .NET records, and the catalogue keys as a union.
- `tokens.css`: the earlier window's palette, type scale, space, radius and motion as custom properties (D386); light and dark by `prefers-color-scheme`, or by `data-theme`; the only file that holds a value (`check-css.ts`, with the twins and the contrast table as tests). `base.css` holds the reset and the base rules; one stylesheet sits beside each component.
- `atoms/`: the only components that render raw elements: box, text, icon (an in-house sprite), button, field, chip (chip, pill, count), rule, disclosure, time (an instant, or its age that keeps itself current), well (mono text that scrolls inside its box and follows its end), kbd, scrim.
- `molecules/`: state mark (colour + glyph + word), state line (state, the cause its unit worded, until when, the age), until (a row's deadline drawn by the time atom, in the state line, the row line, the agent row and the account card), meta and evidence lines (how known, as of when, the tier), act button (a held press fills the button for a second, for an act marked irreversible), menu (a button whose items, the acts that name its `Menu`, open over the window under their `Group` headings, `09-rows.md`), note, prose, fold, said head, side item, place button, pick, bar, toast, label with count, phase list (the steps a row names as children, each with its mark, words and time; faint while to come), command item, dialog (the floating box over a scrim that the palette and the shortcuts sheet both stand in).
- `organisms/`: one row renderer by `Shape` (the kernel's row contract says how a row is drawn), the decision card, the landing card, the account card (one line that opens in place: state glyph, name, provider and plan, the two usage meters the row marks `glance`, where it stands; opened, the limit and reset as the row words them, the sign-in's phases, acts), the transcript, the composer (one box with picks, a second send *Send now*, and the row's other acts beside the send, each pressed through the one `submit` and the one note), the dock (open waits, queued words, the composer), the digest, the rail with the agent row, the side list, the activity and status bars, the title strip, a session's lane in an ask is the row line with its run nested under it), toasts (a short outcome that leaves by itself, and a toast that stays for each wait not yet shown, with a door to its place), the note that says a host is silent, the page's boundary, a keyed list, the palette and the shortcuts sheet.
- `templates/`: `shell` (the title strip, activity bar, side panel, pane, the rail where the reading column fits beside it, status bar) and `reading` (bar, one scrolling column that follows the foot, the docked composer).
- `places/`: Home first; each place composes organisms and a template, nothing else.
- `core/`: the age (with `short`, the one reading of the clock, for display only), the rail's shown choice, its tab and its keys (Ctrl+Alt+B, Ctrl+Alt+I), the row store fed by the snapshot and the changes (`views.tsx` is the one place the page speaks to the module), the router, translate, `keys` (the bindings, one table, made from the places the shell lists; `use-keys` is the listener) `overlay` (what floats over the window now), `caption` (the strip's press: a drag only past the drag distance) and `window` (Shenora's window commands: the drag, the double click, the system menu, the top edge, the caption room's rectangles and colours).

A layer imports only the layers below it; `core` imports none of them. The layer check (`check-layers.ts`, run by
`tools/rebuild-checks.ts`) fails an upward import and a raw element (JSX or a DOM call) outside `atoms`. Catalogues `en.json` and `zh-Hans.json`;
authored text is never translated; `Intl` formats numbers and dates. A Chinese string spaces a Latin letter, a digit or a `{value}` from Chinese and never
pads full-width punctuation (`WordsTests`); where a value meets its sentence, the page (`translate.ts`) and Views' lexicon keep that space only beside a Latin
letter or digit, so a Chinese value joins its sentence.

## Slice 1: Home and the decision card, through the window

The desktop starts the host's runtime and registers Views as its IPC module; Views serves Home (Needs you: what needs root; Running:
Working and Waiting; Finished since you left: Done, Failed and Stopped newer than the seen mark; all chosen from the conversations, below); the page draws it with the decision card; pressing
yes or no on a question answers it as root.

The desktop's build runs the type generator (`gen/contract.ts`, `gen/catalogue.ts`: each language a record of every key, the units' `Words.json`
and the page's `locales/` merged), then the page's type check and its Vite build (a contract that moved, or a key one language lacks, fails the
build here), and lays the page beside the app in `page/`. Home is a root row `place/home` whose children are the region rows (slice 2); `Press`
carries the version shown and a unit refuses a row that moved (`work.refused.version`). `OPEN` is answered by a snapshot each time, which is also
how a gap is answered; a change that arrives before the snapshot it follows is kept and applied after it. An act marked irreversible takes a held
press. The Shenora packages are the published ones (`ShenoraVersion` in `src/Rebuild.props`, `@shenora/react` in the page's `package.json`).
Not yet: typed arguments in the catalogues (all are text), the narrow layout, Shenora's launcher and update.

Behaviours proved (tests first, in .NET: Views' module in process over the host's runtime, no window; `src/Daoris.Host.Tests/ViewsTests.cs`):
1. Opening Home answers a snapshot holding a question that needs root.
2. A press of yes on it answers the question as root; the change event that follows shows it answered.
3. The same press through the anonymous pipe is refused; a press naming a stale version is refused by its unit.
4. A change after a gap is answered by a fresh snapshot.
5. The layer check fails an upward import and a raw element outside the atoms (`src/Daoris.Page/check-layers.test.ts`).

## Slice 2: Sessions, Asks and Studio, the places M2 needs

Through the window alone root adds a repository, adds an agent's account (a provider's *Sign in*, or the machine's own sign-in) and signs it in, asks in their own words for
one repository, watches the line it starts, and answers on Home. Views' places are pure functions over the rows (`Places.cs`): `home`, `session/<line>` (one line's panel: the line row with its parts, and a section holding its story in time order with the line's delivery run as one card among it, at the moment its first candidate came; the run's requirements (the checks and the reader, each with its state, findings and the tier that ran) stand under it;
`OPEN` carries `tail`, the number of newest entries, and the section's note says how many earlier ones are not shown), `studio` (the repositories, led by the composer that adds one; the accounts are Settings' page `settings/accounts`, led by the provider list). A line's story is rows of kind `story` that Lines
publishes, one for each fact root reads, at the fact's time; a saying or a last message of more than 2,000 characters is cut with an ellipsis in its row, and the fact keeps the whole. The activity bar lists Home and Studio (each place has its own side: Home and a line's transcript list the conversations, and the Studio's side is its repositories as links; a line's transcript is `session/<line>`, which belongs to Home: its own place row says so by `Subject`); every place is a root row whose children are region rows (`region/side`, `region/main`, `region/composer`, and for a line `region/rail`) beside `place/shell`, which carries the activities and the status items; a row carries a `Shape` its source sets, which the page draws by, a `Subject` (the key of what it is about: a line's own key is its quest's id, and a run and a question about it name the same key, so rows are joined by it and never by their words), an `Opens` (the place the window shows when it is opened, which Views sets for a conversation and an activity) and, for a row that takes words, a `Form` (the act that sends, the payload key and label of the field, the payload key and label of what to pick among its children, the key a chosen folder fills, whether the row's title is drawn over the field, and whether its field is confidential: drawn masked, never shown back and emptied however the send ends, D390), so the page keeps no table of its own; a press acts only on a row the place the
module has open shows or on a row of the palette the page shows (`views.refused.place` otherwise; the page's `SHUT` drops the palette's rows when it closes), and only the seat's root presses at all.

The three composers are rows of kind `composer` (`composer/ask`, `composer/repository`, `composer/account`) published by the Host (`RootRows`), with the
registered repositories (kind `repository`, read from `repositories.json`) and the agents (kind `choice`) as children. A
press carries root’s words as its payload (`{ repo, words }`, `{ path, name? }`, `{ repo }` or none for a provider's row, which is the press itself; a pick, `repo`, is the id of the choice row, never its title, and the Host reads it among the composer's own children) and runs the verb of the command line (`open`, `repo
add`, `account add`) through `Verbs` as root, so each is judged where it was (words from `composer/ask` with no repository picked are no verb: Views presses them on the assistant's composer, `composer/desk`, with the place stamped; words at a repository while no account of any agent is ready are refused, `host.refused.no-account`, since no one could take them, and the refusal names Settings, Accounts, which the composer's note links to); a refusal comes back as its words. A composer's pick has its label beside its chips, and an accepted send clears the words and keeps the pick, so the next words go where the last went. The account composer is no form: `composer/account` is a `Providers` row (Settings, Accounts) whose children are `provider/<agent>` rows, one for each agent the window can add (a kind signed in by a key is not listed), each with its name and what it is, whether its adapter is installed and the acts `sign-in` (a home of Daoris's own) and, where the agent keeps one on this machine, `use-machine`; no name is asked, and a press adds the account (its key an id, `account add <agent> [--machine]`) and, where the adapter is here, starts its sign-in. The list gains a filter box once it is longer than six rows. 
Shenora's folder dialog (its `FileDialogModule` is registered and the shell offers the folder picker). Signing in is the act `sign-in` of a signed-out account's
row, which runs the agent's own authentication through the same call the verb `account sign-in` makes: Agents judges and words it (`AccountRows.SignInAsync`), and a second sign-in for an account while one is in flight is refused with words. An account row is drawn as `Shape.Account`; while its sign-in runs it names phase rows (`Shape.Phase`: Starting, Waiting on your browser, Checking the sign-in, each Done, in flight, Failed with the refusal's words, or To do (`Todo`), a finished one with its time) as children, which leave when it is signed in and stay, the failed one marked, after a sign-in that did not come to pass. While one runs the account itself reads Working (no wait on root, no second sign-in offered), so a reload or a second window sees the same; a failed one says its sentence once, in the failed step, and the account says in a word that it failed. The page draws all of it (`organisms/composer`,
`section`, `places/`); the layer check also fails a page file outside `core` that judges: a state compared with a state's name, a clock read for a wait or a
deadline, an act looked for among a row's acts. That rule is a net of known shapes, not a proof: a page file can judge in a shape the check does not name, so the review reads the page for judgement, and the check is not taken as having read it.

Not yet: the typed arguments in the catalogues, the narrow layout, a workflow's steps beyond a line's parts, per-account limits and costs (slice 15 of `14-window-design.md`), the install row,
the launcher and update.

Behaviours proved (tests first, `src/Daoris.Host.Tests/ViewsTests.cs` and `check-layers.test.ts`):
1. A repository added through a press is listed.
2. An account added with the machine's sign-in and signed in is Ready.
3. An ask pressed for a repository starts a quest and a line that Home lists, and the line's panel holds its parts and story.
4. A press from the anonymous pipe, or on a row outside the open place, is refused.
5. A page file that judges fails the layer check.

## Slice 5: the Studio and the account flow

The Studio lists the repositories (a line each), the plugins and what they serve; Settings, Accounts lists the accounts (each a line that opens in place to its card: the name shown (the owner's rename, else who it is signed in as), its state mark, what the agent is and what it waits on, "until" a time where it is limited, how it is known with the model tier where the row names one, and its acts); the plugins are a line each with its switch (`15-bus.md`), and what the switched-on plugins serve has a plugin's own settings among it (a form whose field may be confidential: masked, never shown back; `15-bus.md`, D390). Accounts are not in the Studio: they are Settings, Accounts (`#settings/accounts`, a domain of the Settings list, which every way in leads to: the status bar's *Accounts: N*, the *Get started* step and the no-account refusal's link), a provider list and one line per account (the layout is the last paragraph of this slice). An account is added with no name: pick a provider, then sign in (a provider whose adapter is not installed offers *Install* first, with progress and *Cancel*; its *Sign in* and *Use this machine's own sign-in* appear once it is installed, beside its adapter's version and *Update*). The card's title is the provider's ("claude-code account"); the name it shows is the owner's label where they renamed it (*Rename*, a box on the card; empty goes back), else who the account is signed in as, else the provider's, said by the account's child row of kind `name` (its detail, which the card picks by that kind and never by an id; the console's rows print titles, which never carry it). A signed-out account of an agent whose adapter is not installed says so (the package, why, and that it installs from the provider list) and offers no sign-in: the card only signs in. The Studio stands *Get started* (Home's steps) first while a step is to do. The new account is signed out and waits on root (amber, never drawn as a fault); *Sign in* runs the agent's own authentication, and its card shows the steps live (Starting, Waiting on your browser, Checking the sign-in) as a phase list Agents sends as rows; on the browser step the card says what the agent's own login asks of root, the address to open (Claude's terminal login, read from what it prints) or the address and the one-time code (Codex's device code), with *Open the sign-in page*, which the host opens in root's browser from the address the agent gave (no press carries one; `02-agents.md`); signed in, the steps leave and the card reads ready. A failed sign-in keeps its steps with the failed one marked and the refusal's words (one that ended with no word from the agent says why: no login offered, an address that cannot be shown, the login failing, the agent ending, no completion in time), until the next try. Every card offers *Remove*, which asks first on the card what is deleted (the sign-in Daoris holds; for the machine's own sign-in the record alone, its folder stays) and ends a sign-in under way; a card whose sign-in never came to pass (switched off, stopped, abandoned) offers *Sign in again*; switching an account off during its sign-in cancels it, ending its process and clearing its steps. Accounts stand signed in first, then not signed in, then switched off, each newest first by its last sign-in else by when it was added (Views orders them by the card's `rank` and `at` figures). An account is switched off and on by its row's act (Agents' choice never picks an account that is off), which is how root keeps Daoris off an account they use themselves. The provider list stands in a slot of its own, after the accounts in the section's rows (the section's class holds `beside`, and its lead then stands at the members' right where the pane is 71rem wide); a section states its count in its own words and the page counts nothing; the Studio's side is its repositories as a link, Settings' side lists its domains, Accounts among them, and an empty side or section says so from Views. One note says a refusal for every act of a composer. Under its name a signed-in card shows who it is signed in as (as the name itself where no label is given, else as a fact under the owner's label), where the agent's own profile in the account's home says (Claude's `.claude.json`, its `oauthAccount`: the name, the address and the organisation; the machine's own sign-in keeps that file beside its folder), read whenever the rows are built (again only once the file changed) and never from a credential, so Codex, which records who signed in only in its credential, shows none; it is a row's detail alone, with no `Subject`, so the command line's rows (titles) and the session rail never carry it, and no log, fact, bus record, prompt or tool answer does: everything that leaves the window names an account by its agent's name and number (`Claude Code 1`, `AccountView.Tag`), never by who it is signed in as or by the owner's label (`What_leaves_the_window_...` over the console's rows, the assistant's `read_accounts` and brief and everything the home keeps). Then what the usage read last said (slice 15): the plan the probe names (never the sign-in notice) and each window that holds now with its share as a bar and when it resets (a limit the agent said reads *Limit reached*, or *opus limit* for a model family's; a window past its reset is no row, by the one rule the account's judge counts with), as rows Agents states under the account; *Read again* runs the read now. Not yet: the accounts grouped per agent.

The accounts on a wide window (`accounts-desktop`). The accounts section's class holds `beside` (`Section.Class`, read by its words, which `Fold` was: `fold`, `fold-open`, `beside`); Views puts its lead (the provider list) after its members. An account row's class is `fold-open` while it needs root, signs in or holds a failed step, else `fold`, and its plan and at most two windows (the five-hour and the weekly where it has them, else the two fullest: `AccountJudge.Glanced`) are class `glance` or `glance-late` by their place in the line's two slots (`AccountJudge.GlanceClass`: a weekly window goes last, and one alone takes the late slot, so a weekly window stands where the others' weekly one does while the first slot is empty; no two windows share a slot, and below 45rem of card width the windows follow on with no empty slot kept); the identity never is. The page draws one account as one line of four cells (the name on one line, cut with an ellipsis and whole in its `title` and in the opened card, with its provider and plan; the glance cell, two rows of a fixed title, meter and words, one row for each slot; where it stands; the chevron) that opens in place to the card's body, open by the row's class and kept by the browser until the class changes; below 45rem of card width the line takes two rows, with the glance under the name; a settled card stays closed to its head, which shows the meters on any width. The pane is a container (`pane`): below 45rem the accounts are cards with a gap; from 45rem one framed list with hairlines and the providers after it as tiles; from 71rem the providers in a sticky 25rem column at the list's right, the reading column capped at `--size-board` (88rem). A filter box over the list stands on the heading's line at the list's right edge (not over the providers column) and keeps those whose name, provider or plan holds its words; Views says which lists have one (the section's class holds `filter` from four accounts, the provider list's is `filter` above six providers) and the page draws the box where it is marked and counts nothing. The one rule for what an act makes: the answer names the row (`Answer.Made`, `PressReply.Made`: the account a provider's press added or signed in, a repository an add made) and the page, in `sendAct`, opens it, scrolls its pane to it (and holds it there while the list settles, until the owner's own wheel, touch or key takes the pane, a row shown later takes the hold, or its moment ends), marks it for a moment and focuses it (`core/shown.ts`). The palette also finds an account by its label, provider or plan (`command/account/<id>`, whose `Subject` is the account and `Opens` Settings, Accounts), and opening it shows that account by the same rule. The Chinese word for an account is 账号 in every catalogue.

Behaviours proved (tests first, `AccountRowsTests`, `UsageAndSignInTests`, `ViewsTests`):
1. The sign-in press answers at once; the sign-in in flight shows phase rows under the account that advance as the agent goes and leave when it is signed in.
2. A sign-in that did not come to pass leaves the phase it stopped at failed with the sentence, and the next attempt starts again.
3. The fleet reports Starting alone where the agent is signed in, and Browser then Checking where it asked for authentication (the stub holds `authenticate` while `login-hold` exists, for at most a minute, test-only).
4. The provider list adds into a home of Daoris's own or the machine's with no name asked, Settings, Accounts draws each as an account and the status bar counts them, and a second account on the machine's folder is refused in words.
5. The browser step says the address (and the code) the agent's own login gave, with *Open the sign-in page* (`SignInStepTests`).
6. Cards are ordered by rank and recency, *Remove* deletes the record and the account's own folder and never the machine's, a number is not reused, a stopped sign-in offers *Sign in again* and *Remove*, and switching off during a sign-in ends it (`AccountRowsTests`, `AccountLifeTests`, `PlacesTests`).
7. A sign-in is unavailable until the adapter is installed, and *Install* and *Update* run the toolchain's update of that kind with progress and *Cancel* (`AdapterJobsTests`, `RootRowsTests`).
8. Each way Codex's device-code sign-in can stop without the agent saying so says why on the card (`AccountLifeTests`).
6. A signed-in account shows who it is signed in as from its agent's profile and nothing else the file holds; a signed-out one, one whose home keeps no profile or an unreadable one, and a Codex account show none, with no error.

## Slice 6: the palette, the keys and the side search

Ctrl+K (or the side panel's field) opens a 640px box over a scrim. Its rows are rows of kind command (shape Command) that Views chooses, ranks and matches (`Palette.cs`): the places; the conversations, each opening its session; the acts a row offers that one press takes, which are neither irreversible nor in need of root’s words (an account's *sign in*, a question's *yes*, *Caught up*, a line's *To codex-acp*: its *Hand over* menu is one act for each agent with a ready account, so each is one press); settings found by name in the reader's language (the host reads each unit's `Words.json` once into a `Lexicon` that Views is given, and keeps each row's search text for its id and version; they are offered once the `settings` place exists, which slice 9 built); and, once words are typed, *Ask the Daoris assistant: “…”* last, whose press is the desk composer's send carrying the words and the place in view (the window then opens the rail on the assistant). A query that finds nothing but that line is said by the palette root's detail (*Nothing matches “…”*), so the page decides nothing from an empty list. The match is a subsequence, a match at a word's start beating one buried inside it; with no words everything is listed in order. An act marked irreversible is never listed (the palette's press is not a held one) and neither is one marked `Needs` (its press carries no payload), so those stay on their card. `OPEN { place: "palette", query, lang }` answers a snapshot (a root row and the command rows) and leaves the place the window shows, and its pushed changes, as they are; `palette/side` is the side panel's own search, the same filtered to the conversations. A press on an act row is the press of the act it names, on the row it names with the version listed, as root, judged where it always was; Views refuses it when the row no longer offers the act, and the palette's rows are pressed no more once the page tells it the palette closed (`SHUT`). The page draws it (`organisms/palette` in a `molecules/dialog`, with `molecules/command-item`): arrows move, Enter presses the row's first act and opens the place it names (a refusal is said in the box, which stays open), Esc closes and returns the focus, and a key pressed while an input method composes is never read (`composing`, one check for the palette, the composer and the keys). `core/keys.ts` holds the bindings (Ctrl+K, Ctrl+/ the shortcuts sheet, Ctrl+1 to 9 the places in the order the shell lists them, Esc); a place key is not read while the focus is in a field, so a draft is not lost; the sheet (`organisms/shortcuts`) lists those and the command rows a key reaches.

Behaviours proved (tests first: `PaletteTests.cs`, `ViewsTests.cs`, `core/keys.test.ts`):
1. An empty query lists the places, the conversations and the acts a row offers, never an irreversible one or one that needs root’s words.
2. A query keeps what matches, best first, and its last row puts the words to the Daoris assistant.
3. Settings (theme, language, risk policy, answer times) are found by name in the reader's language and open their domain's page (`settings`, `settings/<domain>`).
4. The side's search is the palette filtered to the side's own conversations.
5. A press on an act row goes to the row it is about with the version listed, as root; a verb the row does not offer, an act the row has stopped offering and a row of a closed palette are refused.
6. An account is signed in from the palette through the module while the open place stays open.
7. Ctrl and a key is a binding, a place key following the shell's list; one more modifier, a key pressed while composing, or a place key pressed in a field, is not.
8. A query that finds nothing is said by the core in the palette root; what a row is matched on is said once for its version; closing returns the focus to where it was (`core/overlay.test.ts`).

Not yet: Ctrl+N, typed arguments in the catalogues.

## Slice 8: the Daoris assistant and *Get started*

The Daoris assistant (the second tab of the rail of a session or an ask, and the rail of every other place, `19-rail.md`) is root’s conversation with one agent
cast as the `assistant` role (`17-assistant.md`, D393). It is Agents' `Desk` (a row source of kind `desk`): the agent is the one the casting's `assistant` row holds at
the machine, else the first agent with a ready account. It runs in the mode that row says (`own` where none: its agent's default, where the harness's own review decides what
it reads and writes), in a folder of its own, and its permission asks that reach Daoris go through the one ruler and rules of a builder's ask, for its role at the machine
(a rule answers, else root’s question with once, its lifetimes and always); its brief names no folder (the accounts, the repositories, what is not set up or cast, whether anything was
asked). The conversation is an `Agent` actor of the role `assistant`, started by root’s words (a session of its own), minted when it begins. Each turn is story rows: root’s
words, and the agent's with the agent and the tier that ran, which only the tier the agent reports as having run sets (else *its tier not reported*; a new turn starts with none).
Its served tools (the Host's `DeskTools`: `add_repository`, `add_account`, `sign_in`, `set_setting`, `cast`, `apply_setup`, and the typed read-only `read_setup` (a repository's
declaration: line, push, checks; who holds each role there with its account, model, effort, mode and the place it is cast at) and `read_accounts` (each account's agent and
state)) act when called, each through the very writer the window and the console use (`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in start, which answers at once with
the install and each step on the account card, the set-up's `set` and Apply presses), with that writer's own checks, and answer the agent with what was done or the writer's refusal:
a repository's name by the one rule (the writer's) and free (the tool's own check: `Verbs.AddRepository` overwrites a taken name), its folder a full path (the tool's: a relative one would be read against the host's folder) and a git repository's root (the writer's); an account by its provider and number (the tool's own lookup) by the
rule and free (the writer's), of an agent the window signs in (the tool's); a setting by its key among the set-up's own (`Setup.Keys`) and a role among `CastRoles.All`. A setting or cast goes into the repository's
set-up draft only; Apply applies the plan as it reads now, under that plan's own digest, and tells each step by its name and outcome alone. Each tool is served as the actor of its run and waits on the door's token; only a refusal's own words reach the agent (any other failure is "the tool failed"). In the ask mode the harness asks about a served tool as about any tool (`mcp__daoris__<tool>`, whichever agent asks), and a builder's own served tools are seeded allowed. A press reaches the desk with the actor of the channel it came through (`Press.By`, which Views
sets from the seat), and only the words of a caller holding `operate` are answered. With no agent ready the desk takes no words and says the first account is added in Settings, Accounts: the first account is never the
assistant's.

*Get started* is the desk's judgement too, the floor that needs no model: `start/1` to `start/5` (an account signed in; a repository; each repository set up, holding
its `daoris.json` or `daoris.lock`; each repository's builder cast, not by a fresh home's default; something asked), each done, next (it needs root) or to do (`Todo`, worded “To do”),
as of the reading that found it, with when it is done and the screen that does it (Settings, Accounts, the Studio, a repository's set-up, Home), which a step not done draws as a door button (`Class` `door`, *Open*) beside its title link; a press, a set-up's press and an account
that changes read them again. Home stands it first while a step is to do; the empty assistant offers the steps
left as its starters. Every send carries the place the window shows, which the desk puts in the turn's prompt. The conversation lives in the process.

Behaviours proved (tests first, `DeskTests` over the stub agent, `ViewsTests`, `PermissionTests`, `PlacesTests`, `PaletteTests`):
1. A tool call does its work at once and the agent hears what came of it; a writer's refusal reaches it as the refusal.
2. The assistant's asks go to the ruler it was given, as its actor; the ruler answers by a rule for its role without root, else puts it to root, whose always writes the rule.
3. The mode of its row is the mode its harness starts in.
4. The host's tools refuse to the agent what their writers refuse, a setting or cast changes only the draft, and Apply writes it.
5. *Get started* advances as the machine's facts change, each step as of its reading, and with no agent the desk points at the form.
6. Home stands *Get started* first while a step is to do, the empty assistant offers the steps left, and the palette's last row presses the desk with the words and opens the rail on her.

Not yet: *Set up with the Daoris assistant* on *Get started*, a desk kept across a restart, the focus chip.

## Slice 9: Settings

Settings is a list and a page: the side lists the domains (Appearance, Language, Permissions, Audit, Answer times) as links with how many settings each holds, and the page is one domain (`settings`, `settings/<domain>`; the palette finds them by name). Each setting is a row of kind `setting` (Work's) or `preference` (Views' own), drawn as `Shape.Setting`: its label (an act's own name is chrome, translated, with the identifier a faint first part of the line that says where its value comes from; a rule's last use is a time of its words, drawn in the reader's own time) and its control, root’s `pick` chips. In Chinese a value of Latin letters or digits put into a sentence beside a Han character is spaced from it (`translate.ts`), as a sentence written whole would be. A repository's set-up choices are a kind of their own and never show here, whatever the repository is called. Appearance and Language are Views' preferences (`Preferences`, `preferences.json`; every place carries both rows, so the page switches before it draws). The risk policy and the machine's casting numbers are Work's (`SettingRows`). A press on an act's effect writes at once (D394): root's pick replaces the machine rule of that act without paths, *Clear* removes it so `*` applies again, and the policy checks root’s channel on the write; there is no proposal card and no accept. The row's detail says which rule decides the act, and the role where a rule of one role does (a landing's row also lists the files its statements name and their effect). The roles an effect may name are the one list in `CastRoles`. A policy that cannot be read is drawn as such, with its reason, in place of folds that hold nothing. The policy's acts stand in folds by the effect each holds (root’s open, the others closed) with the values on the fold line; the machine's two numbers (`vacancyHours` 0 to 720, `turnMinutes` 1 to 1440, one rule in `Casting` for the file and the row) say where each comes from and clear back to the default. Under the folds stand the policy's rules in one list, each naming its role (Work's rows of kind `rule`, the starting statements first, each drawn as a setting: its action, its effect for its principal and its place as its label, who made it, how many uses and the last as its hint, its pattern in a field whose *Save*, the items of one menu, *Change the effect…*, that set its effect to each other one, and the held *Remove* root’s channel alone takes).

Behaviours proved (tests first, `Work.Tests/SettingsTests`, `Views.Tests/SettingsTests`):
1. A pick on an act's row writes at once from a caller holding `configure` and `grant`, and the row says which rule decides it (D394).
2. The effects offered are allow, deny, root and a role's ask, and a clear makes `*` apply again; the window's words are Permissions 权限, Rule 规则 and Act 操作 (D396).
3. A landing's files are a rule of their own, replaced or removed by the files typed.
4. A machine setting says where its value comes from, clears to the default, and takes only a number within its bounds; a file beyond them reads as the default.
5. The theme chosen applies at once and is kept by the next start; the language switched is in every snapshot and the list and page show it.
6. Settings are picked by kind, so a repository named like a domain never shows in them, and an unreadable policy is drawn with its reason.

## Slice 11: the session, pinned and caught up

A line's bar says where it stands in one line (state, the cause its unit worded, until when where the wait has a `Deadline`, drawn by the time atom, and how long:
`Since`, the moment the line came to stand there, drawn as an age). Under the story, in the dock, stand the line's open waits (cards that need root, oldest
first, in `section/waits`), the words root has queued (rows of kind `word`, `section/queued`: their own ordinary words still held, each labelled with what it
waits for and offering *Send now*, edit or remove; Delivery's findings and Daoris's own words are never there) and the composer, whose second send, *Send now*
(`say-now`), stops the turn first; *Newest* stands on the dock's top edge. Once a wait is settled it stands in the story where it arose. The line offers *Hand
over*, *Finish* (Daoris tells the builder, once, to wrap up: at a running turn's end, and a parked builder wakes for it), *Stop the turn* (while one runs: it is cancelled,
nothing is told, and the line waits for root’s next word) and *Stop this line* (held to confirm) as separate presses; each refusal is its act's own words.
A line whose last part ended at its limit says on which account and until when (or that no reset is known), and offers *Go on now with…* where another account of
the agent is ready. Story rows carry a `Class` (root, turn, part, effect, failure, close); root’s presses stand in the story as window words, a word taken back
says so and a changed one shows what was told; an ended turn but the newest is one folded line, as is Daoris's nudge (the words it told under it, the follow-ups
below), and nothing else is folded. Where root left off (the window's
one seen mark: a mark per session is not built) Views stands a *Since you left* row, counted by class with no model, each line about the line and naming the first
entry of its class, which a press brings into view. `session/<line>` has a fourth region, `region/rail` (the rail's cards; every place has the rail, `19-rail.md`, and beside the cards the assistant's `region/assistant`; shown or hidden by a press in the bar or
Ctrl+Alt+B, the choice kept for the window, where the reading column fits beside it, 92.75rem with the side panel and 74rem without; narrower the bar wears a chip, worded by Views from the rail's own rows, that opens the rail over the pane as a modal sheet, and under 45rem as a
full sheet), with eight cards (`SessionRail` in Views, which chooses and counts the rows the units state about the line by `Subject`): *Environment* (the repository, which
copy the line holds with *Open folder*, the access the builder runs with: facts, each a label and its value on one line with no state mark (`Shape.Fact`), no machine path among them), *Agents* (each part of the line with its state now, account, the tier that
ran and its age, *Stop the turn* while it runs, and Delivery's readers and gate processes and Work's holders asked about the line), *Progress* (the delivery run's requirements as
a checklist, the open gate offering *Stop*) and *Changes* (commits, changed files with `+2 −1` or *binary*, a rename as one, a deletion listed, the gates line, which counts the gates alone, where the line landed; once it landed and its copy is returned, the landed commit and its files, read from the commits, the line before it landed to after; landed with its copy still held, the card says it reads them once the landing is done, never *not reported*) and *Calls* (slice 14, below), then
*Context*, *MCP* and *Usage* (slice 15), a row a part named by it (*claude-code · part 3*), each card its newest ten parts and a row saying how many came before: the share of
its context its agent last reported (a bar; opened, Daoris's own estimate of the brief with Daoris's own words (a nudge, a restart's), the tools served and root’s own
words, the rest *the agent's own*), how many servers Daoris gave its session (opened, each with the calls that ended through it, counted by call: *given*, *connected*, *answered*,
or *failed* once every call through it failed, never Daoris's own server for a tool's error; the card's figure counts servers, not rows) and one uncounted line for the agent's
own servers, its tokens summed over its turns (input, cached, output; opened, by model; a turn that ended badly, or a result after a quiet end, counted too) and the windows
with resets of each account the line ran on, each account's line ahead of its windows (Lines states the part's figures as rows, `context/`, `mcp/` with its `server/` rows,
`usage/` and a `fact` of class `account` naming the account's row; Agents states the windows under the account). A part opened before this host began says its context and
servers were *not kept across a restart* (they are kept in memory); its tokens are the line's facts. A card says what its newest part's row says where that row gives no figure. A ring
under the composer shows the fullest window of the account the newest part runs on, with its reset, and opens *Usage*. A press on any row but a fact (or a fact with rows under it) opens its detail over
the cards with a back press (an agent's last message or a gate's output in a `well`): the focus is on Back when it opens and returns to the press on going back, Esc goes back, and another place starts the rail afresh. A card nothing reports on says *not reported*, apart from one that is empty. Under 64rem
the side panel is a drawer (the strip's sidebar toggle, Esc closes); the drawer and the rail's sheet are overlays of the one store the palette is in (`core/overlay.ts`), so each is a dialog that holds the focus while it floats, one thing floats at a time, and the focus goes back to what opened it and the parts leave the bar; under 45rem the activity bar is the bottom tabs. A part reads *in a tool* while a
`tool_call` its agent reported is open, and its detail opens with its actor's line (`Actors.Describe`). Not yet: the Kernel's held processes beyond a gate's.

## Slice 12: set a repository up

A repository's line in the Studio opens its set-up (`repository/<name>`, a place of the Studio's; `16-setup.md` holds the design). Its settings are rows the host
publishes (`SetupRows`, kind `setup`), each with where its value comes from and *Clear* where the plan says it sets something back: the line and the push, the
checks, whether changes are read before they land, the generated paths, the doctrine (fixed once adopted), and the builder, reader and supervisor at the repository's place. The plan is
Delivery's (`Setup`), which judges it, casting included through the kernel's `ISeats`, read again only where the draft, the checkout or the casting moved,
with nothing written: `daoris.json` before and after in a well, the doctrine's files from `daoris apply --plan`, the casting rows, then what stops it and what the
root accepts in sections of their own, as lines with no state mark (`Shape.Item`). Apply is one held press, *Hold to apply*, bound to the plan's digest; each
step says done, refused with its reason, or skipped (a skipped one says so once, with no state mark); the repository's files land as one commit on its line by its own identity, else Daoris's (Copies' `CommitIdentity`), and a refusal puts back only
what Apply wrote, naming any other file it left.

Behaviours proved (tests first, `SetupTests`, `CastTests`, `DoctrineTests`, `PortTests`):
1. A plan is computed and writes nothing.
2. A checkout with uncommitted work stops a plan that changes files and refuses Apply; a plan of casting rows alone passes it.
3. Apply writes exactly the plan and commits it once on the line, by the repository's own identity (its own config, never the machine's), else Daoris's.
4. A plan that moved since it was shown refuses and writes nothing.
5. A file root saves during Apply, or that a failing doctrine did not name, is left as it is and named; a fault after the check is a refused step.
6. A malformed value and an ignored planned path stop the plan in words.
7. Casting writes only the rows the plan shows, keeps the model of an agent that stays, lands beside the rows kept and answers the repository's roles.
8. A value says where it comes from, and clearing it sets the default back.
9. A line asks the supervisor cast at its repository's place.
## Slice 13: announce and survive

**A wait reaches root outside the window, without taking focus.** C# decides (`Announcer`, in `ViewService.Announce`); the page draws. The desktop tells Views whether the window is in front
(`ViewService.Front`, from `MainForm`'s activation and deactivation; unknown until it first says, and until then nothing is noticed) and `OPEN` says the place it shows. A wait is a row of `HomePlace.Select`'s Waiting; it is *new*
the first time it is seen waiting and again only after it ended, and a new wait raises one notice through `IOutside.Notice`, only while the window is behind and only for a wait that began after the seen mark (a wait root saw before the
window last closed counts as told, so a restart repeats no notice): its headline is *Daoris needs you*, its body names
the wait by its title (never an id), both in root’s language (the preference, else the system's, said by the Lexicon). A wait is *shown* when the window is in front on a place that shows it (Home shows every
wait; a session shows its own), and once shown it is never a toast again; until then it is a row `announce/<row>` listed by `shell/announced` in `place/shell` (its `Opens` is where it opens), which the page draws as a toast that stays (no dismissal, a door to the
wait's place). Being rows, the waits arrive with the snapshot and by `CHANGE` with `seq` and recovery, so a window drawn again or a reloaded page keeps them. The taskbar's count (`IOutside.Count`) says the strip's one count, in its words.
A source whose watch fails (its first build throws: a locked `accounts.json`, say) is watched again after a backoff of two seconds, doubled to a minute, and `shell/failed` lists a row `failed/<kind>` (*views.failed*, waiting) while it is down, which the page draws as a toast that stays; the row goes once the source's snapshot is whole (`Settled`, which a feed sends after its snapshot, rows or none), so no timer guesses how long a first build may take, and the backoff grows until then. Views never leaves a place blank with only a log line. The same holds at the host's start: no unit reads a file while the host is composed (the desk reads its steps at its feed's first build), so a file held by another process at the start comes up as that part failing its first build, the window shows the toast, and the part stands once the hold is let go; `host.log` is opened before the composition and records a start that fails. Orca's per-region error boundary with a retry was read for this and not taken: Views' failed row and its one backoff already are that boundary for a source.
A click on a notice calls `ViewService.Go(place)`, which the module pushes once as `GOTO { place }` and the page opens; its place comes only from `HomePlace.Opens`. `IOutside` is optional (a host with no window has none).
**What the desktop does not yet do:** `Daoris.Desktop` does not implement `IOutside` yet: the OS notice and the taskbar count wait for Shenora's release of its primitives (the pinned 0.25.0 holds the tray icon but not the taskbar overlay, the flash
or the balloon, which are in Shenora's source and unpublished); the page's toast and every judgement above work now, and `MainForm` already tells Views when the window is in front.

**A dead page or a silent host is said plainly.** The page's `Boundary` (outside every provider) catches a render fault and says *The page stopped* with the fault's one-line message and a *Reload the page*
press; the host and its sessions keep running behind it. The boundary also sends the fault and its component stack to the host's log (`FAULT`). Every request the page makes passes `ask`, which a `Silence` watches: a request unanswered for 15 seconds with nothing heard from the host in that time
(an answer or any event; 15 s is three missed 5-second beats of the page's `LOOK`, inside the bridge's 30-second timeout, and a request the bridge gave up on no longer waits) draws *The host is not answering; this is the last it said, at <time>* over the window and covers nothing, so the rows and the composer's unsent words stay; the first word from the host ends it.

Behaviours proved (tests first, `Views.Tests/AnnounceTests`, `Page/src/core/silence.test.ts`):
1. A wait that arrives while the window is behind raises one notice in root’s language that names no id, and the taskbar counts it.
2. A wait is noticed once however often its row changes, and again only after it ended.
3. With the window in front no notice is raised, and the toast stays until the wait is shown.
4. A wait noticed behind stays unshown until the window is in front on a place that shows it.
5. Through the module: a wait while the window is behind is noticed by the desktop and is a row of the shell the page hears by `CHANGE`, a window drawn again keeps it, and a click on the notice opens it.
6. A wait shown is never a toast again, however root moves or the window turns; after a restart a wait root had seen raises no notice and none is raised before the window is known; a fault the page catches is written to the host's log.
7. A request unanswered past the limit with nothing heard is silence that says when the host last spoke; events heard keep a slow host from being called silent, and a request the bridge gave up on no longer waits; a page's fault is said on one line.

## Slice 14: requests, talk, plugin rows

A wait on a question names its request. Each request a question opened is a row of kind `request` (Work's), about the question's line or run and a child of the
question's row: whom it asked; while open, as its wait, who answers (the holder as `Actors.Worded` says it) and who is next (root, its exit), and until when (its `Deadline`, the bus request's, the holder's turn), read from `Bus.Request`, never re-derived; once
ended, its outcome and who ended it. A request is a row while its question is (the follow-ups below bound them); the bus keeps when each request was opened and
when it ended. A row line draws a row's `Deadline` by the until molecule. Delivery's wait on a route and the lines' waits on a supervisor do not name their request
yet. An ask stands once in the story, where it was asked: settled, as its question with its requests under it; while its question waits, each of its requests on its
own (who answers, then who, until when). An agent's ask to a role is agents' talk: one folded line (the asker, who answered, the outcome, the tier that ran) that
opens to what was put to the holder, its requests and the answer; it is root’s decision card only once nobody could answer it (its exit). A builder's
`say` is such talk too, titled by its kind, and its card, like any question's, stands for its line on Home and opens its session (`HomePlace` reads the first
segment of what a question is about: a line, or a run of one), so one stalled line is one card. The rail's fifth card,
**Calls**, holds Daoris's own calls on the line, oldest first, and counts those open: the tools served to the builder (`ask`, a panel's round among them, `say` and `ask_part`) with
the words they were given and their answers (one Daoris refused with nothing asked, `Refused` with its reason), and the permission asks the judge put to a role's holder or root, as their kind and the places they name relative to
the copy (never their raw arguments), with the verdict and who settled them (Lines' `call` rows, each holding the requests its question opened and, where its answer made a rule that still stands, *See the rule*); the asks the policy
allows, which write no fact and are one counted row a kind (*Pushing to a remote ×37*, kept in memory); the requests no call holds (Work's, a run's questions joined by
the run's line; a request of class `call`, whose question a line's agent asked and had answered, is its call's, so where that call is no longer shown it is counted
with it, not again); and the run's last route call with its outcome (Delivery's). It holds the newest fifty and a row that says how many came before them; a line publishes
its newest fifty calls and its row counts the rest (`Figures`), and a second row says how many questions about the line Work no longer shows (`questions-earlier`). Outcomes, verdicts and what a call was told are catalogue words (`outcome.*` in the Kernel's), never
English built in C#; the words an answer ended with show only where an agent or a plugin said them (root’s press and a unit's job are said by the outcome). Panels wait for the bus's slice 4. A plugin's `rows` entries are served: switched on, each entry is asked `rows.read@1` and its
answer's `rows` stand as rows of kind `plugin-row` in the Studio's *From plugins* section and never in the palette, each under the id it named
(`plugin-row/<plugin>/<entry>/<id>`), in the order the entry gave (a `plugin-entry` row's children), their words as written, the detail saying from which plugin and
the evidence the asking that last changed them (an answer the same as the last sends nothing). A plugin draws a row as a `Line`, an `Item` or a `Well` and sets only Idle, Working, Done or Failed: what waits on root, and the
root’s colour, are the core's. An answer past the bounds (50 rows, 3 acts a row, 200 characters a title), or with a row a plugin may not set, is refused whole and
logged. A press on an act, at the version root read, returns to the plugin as a `rows.press@1` request asked as the presser (root, from the seat), and its rows
are asked again once it ends; an entry an accepted update removes, or a plugin switched off, takes its rows with it, and a request about rows that ended unanswered is
let go. No new shape was needed.

## Window follow-ups (from the reviews of slices 14 and 15)

- **Root’s cards speak root’s language.** A question carries what the window needs as fields, never parsed from its words: its act kind,
  `Evidence` (what root decides on, as its asker wrote it: a permission ask's tool and whole input, a part's repository, title and brief, a landing's
  repository and commit, a part's title and brief) and `Places` (the places a permission ask names, relative to the copy). A question with a kind is said
  as `work.kind.<kind>` (*Deleting data*, *A line is landed*), its detail what yes and no do, a key of its own for a landing (`work.land.detail`), the one decision
  Delivery puts to a role as a landing's (a conflict its rebases did not settle, a route's landing abandoned: kind `land`, which only that decision passes
  through `IReviews.AskAsync`; titled *A landing conflict to decide*, `work.land.decide`), a check Delivery passes up to root (a reader's or a
  gate's: kind `change.check`, `work.check.detail`: yes passes the check and the change goes on to land, no sends it back to its builder, root’s no as a holder's
  NO, red), both said wherever they are held, at an exit or a vacancy by a variant that leads with since or until and ends with *What was tried:*
  (`work.land.decide.exit`, `.vacant`; `work.check.exit`, `.vacant`), a builder's say (kind `line.say`), which is agents' talk while a supervisor holds it and the
 root’s card once vacant (shown, nothing to answer) and at its exit, by the same exit variant (`work.say.exit`: since when, what yes and no tell the builder, then *What was tried:*), and a publishing
  (`work.publish.detail`), else the places a permission ask names (`work.permission.detail`), the asker a part; its `What`, with the YES/NO
  instruction, and the asker's English (`IfYes`, `IfNo`, `WhereToLook`, `HowKnown`) are its holder's prompt's, and a question with no kind waiting at a holder says
  only who asked. The evidence stands under the card as a well, captioned by what is decided on (*The commit to land*, a review's too, *The part as its asker wrote it*,
  *What the builder said*, else *What … asked to run*), whole up to 64 Ki characters (`Question.EvidenceCap`): one longer is cut when asked
  and its caption (each kind's own, with a `.cut` variant) says how long it was and how much is shown; the holder's prompt keeps its own cut. A well under a card is drawn as everywhere:
  its caption (the row's detail) above it, its text (the title) in it; what Daoris put to a holder is such a well, captioned *The words sent to the holder, as written*. At an exit
  or a vacancy, whose detail ends naming them, what was tried stands first under the card, then the wells, then the requests.
- **Asks grow the configuration.** Root’s card for a permission ask a rule may name (Home's, and the session's pinned card) answers it with held acts in the
  catalogue's words: *Once* (tip *Allow this one time*); *From now on…*, one menu (`work.act.always`) of one list with no headings: *This session*, *For 1 hour*, *For 1 day*, *Always, in lantern* (only where the ask is at a
  repository), *Always, everywhere*, and *A role decides these…* (an act that `Opens` `settings/risk`, never a press), each saying in full what it keeps as its tip (*Always
  allowed for the builder in lantern*, `work.rule`); *No* (tip *Refuse; it goes on without it*); and *Never…*, a menu whose items, *In lantern* and *Everywhere*, answer no and write a deny rule for every role there, since a refusal is about the act and trust is the role's.
  The card's title is its headline, said by Work from the asking role, its repository and the tool (*The builder in lantern wants to run a command*, *…to edit 2 files*, *…to use WebFetch*; `Question.Tool`), and it has no sentence about the buttons (only a lapsed grant's detail: *An earlier permission for this ended …*); a card that waits on root with nothing else in the way (class `denied`) shows its `Deadline` as the chip *Denied in 8 min*, which the page counts down, red in the last two minutes; a card waiting for the machine, a vacancy or a holder's turn is not denied at its deadline, so it has no chip and keeps its *until* wording.
  A rule typed in Settings may still hold at a workspace or be reviewed by a role; the card offers neither. A card for `grant` or `configure` offers *Once* and *No* alone: a standing power over the rules or the roles is given in Settings, not by a press that names one act. The card's form is the rules' patterns, a field labelled *Matches* at the head of each of the two menus that every always and never reads, a line a part of the command (`06-work.md`), prefilled with Claude Code's narrow suggestion
  (`npm test *`, or the exact command), which root may widen; an allow broader than any suggestion is said on the answered card. An always is a yes,
  then writes its rules, one a line (more than five are refused with the reason); the same ask after it passes with no card. A holder still answers YES or NO; a
  command that could not be lowered to argv, or a part that runs another or moves the shell's directory, is offered no rule (*Yes, once* and *No*).
- **An answer is said once.** A request ended by its question's answer says who and the outcome (its evidence says when); the words stand in the answer's row
  (an agent's ask) or the card, and the answer's row says who answered beneath them. Words stand as an answer's only where they are an agent's or a plugin's own:
  an answer Daoris read rather than its holder said (last words that begin with neither YES nor NO, the question repeated, a run that broke) or ended itself (its
  deadline, `deadline`; the one holder a panel's question was put to could not answer, by the reason it was passed: `refused`, `timed-out`, `not-started`, `fault`,
  `turn`) carries its reason and is said as `work.answer.<reason>`, and one a job or root’s press gave is said by its outcome; the asker still reads the English.
- **Rows bounded over a home's life.** Work's question rows are each open question and, of each subject's answered or withdrawn ones, the newest twenty by
  their last fact (`WorkRows.Bounded`), a subject being the first segment of what a question is about (`WorkRows.SubjectOf`): its line, with what the line's
  supervisor was asked `about` it; its run, with each candidate the run asked about; its ask, with its pieces. Requests follow their questions. A run's ended
  questions leave with its run's row (Delivery's `Gone`, a day after it finished, which the composition hands Work) and are counted nowhere; the rest left out are
  counted on the subject's row as the figure `questions-earlier`: an ask's (Work's own, drawn under the ask page's header) and a line's (Lines reads
  `IWork.QuestionsEarlier`; drawn on the Calls card). Work counts them once a change and a line's figure is read from that count, so a refresh of every line
  reads no log; a change that moves a count is told (`IWork.EarlierChanged`), and the lines' rows are built again then, not at their next change. The other
  sources, swept for rows kept per ended thing and never pruned: Work's holders (open questions only), settings
  (the policy's kinds and the casting's numbers) and asks and sessions (kept: root browses asks and sessions;
  Lines' lines (kept, for the same reason; a line's story and parts grow with that line, not the home) and calls (the newest
  fifty a line, counted); Delivery's runs (open, or finished in the last day); Copies' rows (the copies kept now); Agents' accounts (root’s) and windows (those
  that hold now); Plugins' rows (fifty an entry, the installed plugins); the Host's set-up plans (a repository being set up); Views composes the others.
- **Who is next is said again when the casting changes.** A source re-sends a row whenever its build's version rises or what it says changed, at a version
  above every one its id had, so a casting change alone updates the request rows it changes; a casting read refreshes Work's rows whether or not a vacant
  question moved. A row says only what changed it: an ask and a requirement are known as of the newest of the ask and its quests, never the moment they are
  read, so a question event re-sends no ask it did not change, and a write to the ledger refreshes the asks once.
- **English left in the Chinese window.** Daoris's nudge is a story line in the catalogue's words for its kind (`lines.story.nudge.commit`, the kind kept as the
  word's `Key`), opening to the words told, as written. What an exit or a vacancy tried is a row under its card a holder (`work.tried.<reason>`: `unset`,
  `unreadable`, `refused`, `timed-out`, `not-started`, `fault`, `turn`), the reason a field of the question's facts. A plugin's refusal carries its reason as
  catalogue words (`plugins.refused.<reason>`), and a plugin's row whose installed manifest no longer reads says why the same way (`plugins.version.unread`);
  its message is the console's and the log's. A run Delivery stops itself carries why in its words beside its English (`Stopped.Said`: `delivery.stop.holder` with
  the requirement and the outcome worded, `.unanswered`, `.undecided`, `.conflict`, `.abandoned`), and the line's stop and its story say those.
- `tools/worktree-remove.mjs` refuses a path that is none of the repository's worktrees, naming those `git worktree list` gives (exit 1); the main checkout,
  listed first, is never one of them, whichever checkout `--repo` names.
- The question store's shape moved (`Tried` holds a role, a place and a reason; an answer its reason; a question its evidence, its length where cut, and its
  places): a line an earlier build wrote in the old shape is not read, and a home whose questions an earlier build wrote is not supported (`compatible-builds`).

## Slice 16: the title strip

The window's own title bar, in place of the system's (`14-window-design.md` §1). The desktop's `MainForm` is Shenora's `OptimizedForm` with `FramelessChrome` and
`NativeCaptionButtons`, maps Shenora's `WindowCommandModule` from its constructor (the caption rectangles read against the web view, the theme applied to the frame's
ground, edge and dark mode) and tells the page `windowChrome`; until the page reports its caption room, it holds the buttons where the strip puts them, so a window
whose page never comes can still be closed. Views sends the strip as `shell/strip` in `place/shell`: `strip/waiting` (the one count in the window of what waits on root, the rows Home's *Needs you* holds: its decision cards and lines and a Get started step that waits on them, `HomePlace.Chosen.Owing`, counted as `Owed`, which the taskbar says too; a press that goes Home; Home's activity and the status bar no longer carry it), and
`strip/side` and `strip/rail`, a toggle for each region the place has. The page's `title-strip` draws the mark, Back and Forward (the window's history), the
command centre (*Search everything*, Ctrl+K, the palette; the place's title is the bar's alone), the waits (a ghost press), the toggles (pressed is what shows at the current width, the drawer below 64rem, the sheet where the rail has no room beside the pane; whether a region is shown is kept per window: the side panel by
Ctrl+B, the rail by Ctrl+Alt+B, both keys from the one table) and the caption room, mounted once above every place so they survive moving between places; its own space drags, double-clicks and right-clicks as a caption does, and a sliver on its top edge resizes.
The bar's rail toggle and menu press and the side panel's wordmark are gone into it.

Behaviours proved (tests first, `ViewServiceTests`, `caption.test.ts`, `keys.test.ts`):
1. The strip offers the rail toggle only where the place has a rail, and says no title (the bar does); a section that holds none states no count.
2. What waits on root is counted once, on the strip, and goes Home.
3. A press on the strip drags only past the drag distance, so a still click is nothing and a double click arrives; Ctrl+B is the sidebar and Ctrl+Alt+B the rail. A lone Alt does not take the keyboard into the system menu (the form answers `SC_KEYMENU`, an interim until Shenora does; Alt+Space still opens the menu).

## Slice 10: Asks (built; their place went in slice 11B1, and an ask stands as a thread on Home)

The Asks place and its page (`AskPage`, `AskPlaceTests`) are gone: what an ask held stands in Home's board. Its words are the thread's title; "n of m sessions done" is the thread's `progress` fact; its sessions, where it has
several, are lines inside the opened thread, ordered by repository (one session is the thread itself); *What waits on what* is the thread's `edge` items (a landing queued behind another's, worded from the two sessions' titles, each opening the session; the scheduler's waits for the
machine stay on the requirement and copy rows); the composer is Home's. Work no longer publishes a row for a session: its ask row names the lines (`line/<id>`) and counts them, and a session with no line has no child. The
activity bar is Home, Studio and Settings (Ctrl+1 to Ctrl+3). Behaviours proved (`ThreadTests`, `PlacesTests`): a thread stands once in its leading session's band and arrives open while it needs root; a card of a thread is inside it and
counted; a step is not a card; a session with no line is counted and has no child; an opened thread says each thing once.
6. A requirement is met when every session landed (failed when all closed and one did not), and the proofs and sessions follow the order the sessions were published.

## Slice 11B2: the records

*Rules you made*, the audit and the machine, each an entry or a panel of rows a unit published, never counted by the page.
- **Rules as entries.** A rule is `Shape.Entry`, class `fold quiet` (its line draws no state word), with the figures `made` (when, in ms), `seed` (1 for a starting rule) and `uses`; its detail names who made it, its uses and last use, its `Deadline` where it ends. Settings, Permissions opens with
  `section/settings-grown` (the rules that are not seeds, newest first, `filter rules` from four), then the three act folds, then `section/settings-seeds` (closed). The id of a rule is `Gate.IdOf`, its key hashed. An answer that wrote a rule keeps its id (`Rule` on
  the answered fact, and on the `Called` fact of the line that asked); its audit line and its line in the session rail's *Acts* card (`call/<line>/<n>/rule`) hold *See the rule* (one word, `rule.see`, and only while the rule stands: the rail's rows are built again when the policy changes), a fact that opens `settings/risk` with the rule's id as its subject, and the page (`OpensAt`) shows the rule there by `core/shown.ts`, open, in view, marked.
- **The audit.** `Gate.Audit(n)` reads `decided.jsonl` and `rules.jsonl`: the newest `n` decisions and rule writes with how many there are. Work's `AuditRows` (kind `decided`) makes `audit/<id>`, an entry whose title is the first line of what was asked (else its paths on one line, else the act), cut as a session's title is,
  whose `Opens` is its session, class `fold quiet` (its line draws no state word: a refusal is no session that stopped), with a well of what was asked, held to a card's bound (`Question.EvidenceCap`), *See the rule* (a fact that opens Permissions at the rule its answer made, else at the rule that decided it, while that rule stands), and its outcome (allowed by a rule, refused by a rule, an ask answered by you, once or with a rule, or by a role, still waiting; a rule made, changed, removed). An ask's decision
  names its question (`Decide(by, call, subject)`), so its answer is joined. A rule's write line holds *See the rule* while that rule stands. The rows are built again off the
  deciding thread (`AuditRows.Poke`, asks that arrive meanwhile one read), so an agent's call never waits for the two logs to be read. `audit/note` says an allowed command is counted on its rule, `audit/earlier` how many are not shown. Views: `settings/audit` (and `settings/audit/<session>`, which the rail's *Acts* card links to as its last line) is one section
  of class `filter audit`.
- **The machine.** `Scheduler.Items()` lists what runs and what waits (the keys left out) with each one's reason and bound and the reading. Host's `MachineRows` makes `machine` (a region row: counts, `Waiting` while any waits, the figures `running` and `waiting`), `machine/reading` and an entry a piece of work
  that waits (a session's opens its page), then one a check or a copy that runs; a running session is on the board, so it stands in the counts alone. Home's main region holds `machine` apart from the board: the page draws it beside the board from a pane of 71rem and as a closed fold after it below; Views' `status/machine` is the status bar's item. Settings' domain `machine` is now `times`, and its rows `times/<name>`.
- **Leftovers.** A label and its value are joined by the catalogue (`section.value`: a full-width colon in Chinese); a list inside a sentence is `Words.List(items)`, said with the catalogue's `list.separator` (a comma, the enumeration mark 、); a started session's story line no longer repeats its agent.
Behaviours proved: a decision is one audit line with its rule and session; a waiting item says the scheduler's reason and bound; a list is joined in the reader's language; *Rules you made* lists a Never's rule first; an audit line draws no state word; an answer that made a rule holds *See the rule* on its audit line and its *Acts* line while the rule stands, which opens Permissions at that rule, and a rule removed takes both links off; a running session stands in the machine's counts alone; a decision returns while the audit is still being built; an audit line is titled by the first line of what was asked, cut, and its well is bound as a card's evidence; a rule's write line holds *See the rule* only while the rule stands; a call decided under a subject of its own keeps nothing in the gate.

Then, one slice each: the launcher and the swap (versioned builds, a current pointer, a drain and the recovery path). `Daoris.Web` stays in the
reference area; nothing of it is read.
