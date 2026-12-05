# Wave 4b: the window's design (D386)

The design the window is built to, from the purpose and from the earlier window's good parts (ported, not redrawn).
Written by the designer (Fable) on 2026-12-01; the steward's choices on its open questions are in D386. Each slice of
`13-window.md` builds a part of this; when a slice lands, the parts it built are stated there in the present tense.


A plan to build from, with `assets/14-window-mockup.html` beside it (the main screen: a line's transcript, its delivery run, a decision card;
light and dark, wide and phone). It refines what `docs/rebuild/13-window.md` built and **ports the good parts of the earlier
window** (`local/reference/src/Daoris.Web`, read-only) toward two references: the reading experience of Claude's desktop app
(a calm sidebar of conversations, one reading column, a docked composer) inside the frame of VS Code (activity bar, side
panel, status bar, palette). The rules that do not move: C# judges, the page draws rows and sends presses; atomic layers, one
way per job; React and `@shenora/react` are the only runtime dependencies; every word of chrome is in both catalogues.

## 1. Layout

```
┌─────────────────────────────────────────────────────────────────────────────┐
│ Title strip: mark ‹ ›     [⌕ Search everything    Ctrl+K]    ◆ 2  ◧ ◨  – ▢ ✕ │
├────┬───────────────┬──────────────────────────────────────────┬─────────────┤
│ A  │ Sidebar       │ Bar: title · state · parts               │ Rail: tabs  │
│ c  │ search/palette│──────────────────────────────────────────│ cards (env, │
│ t  │               │ Reading column, 72ch / 720px, centred    │ agents,     │
│ i  │ Needs you    │   transcript or the place's sections     │ progress,   │
│ v  │ Running       │                                          │ changes,    │
│ i  │ Finished …    │──────────────────────────────────────────│ calls, ...) │
│ ty │               │ Composer, docked, same column            │             │
├────┴───────────────┴──────────────────────────────────────────┴─────────────┤
│ Status bar: host · moving · accounts · language · version                   │
└─────────────────────────────────────────────────────────────────────────────┘
```

- **Title strip** (40px, the `page` ground, a hairline under it): the window's own title bar, in place of the system's. The desktop is
  Shenora's frameless `OptimizedForm` with `NativeCaptionButtons`; nothing of the frame is made again in Daoris. Three groups on one line,
  the outer two growing alike so the middle is centred on the strip while both fit, and narrowing first when they do not (the earlier
  window's app strip, D56):
  - **Left**: the Daoris mark, then Back and Forward through the places visited (the window's history; Alt+Left and Alt+Right),
    each greyed where there is nowhere to go, then the left panel's toggle (Ctrl+B: from 64rem it shows or hides the side panel, kept per window; below, it opens the drawer), so each toggle stands on the side it controls.
  - **Centre**: the command centre, a bounded field-like press (VS Code's) that says *Search everything* and prints Ctrl+K; it opens the
    palette. **The title is the bar's alone** (a place's title, a session's own with its state): the strip says no title, so none is said twice.
  - **Right**: what waits on root (◆ and its words in amber, a ghost press that goes Home; *Nothing waits on you* quiet), the rail toggle
    (Ctrl+Alt+B; every place has a rail; it stands on the right, the side it controls), then the room for the caption buttons. The window paints minimize, maximize and close
    there itself: the page reserves three slots, reports their rectangles and colours them from its tokens, so the maximize button is
    the system's and offers Snap Layouts.
  - **It is the caption**: the strip's own space (never a control) drags the window once a press travels past 4px, a still click does
    nothing, a double-click maximizes or restores, a right-click opens the system menu, and a 4px sliver on its top edge resizes. The
    caption buttons and the frame's edge follow the theme, light or dark.
  - **Narrow**: under 64rem the waits' words leave for their count; under 45rem the command centre is its glyph alone.
  - **What it takes over** (one way per job): the bar's rail toggle and its menu press (the drawer) move up into it, the side panel's
    wordmark leaves for the strip's mark, and what waits on root leaves the status bar and Home's activity: the strip's is the one
    count in the window (a section states its own count only when it holds some, so *Needs you* on Home and in the side states none when nothing waits). The strip is mounted once above every place. Its toggles are pressed when their region is on show at the width the window has. Its words are rows of
    `place/shell` (`shell/strip`: the count, the toggles the place offers); the page draws them, and keeps per window only
    whether a region is shown, as it keeps the rail's.
- **Activity bar** (48px, the `sunken` ground): Home, Studio at the top; Settings at the foot. An icon with a tip and an
  accessible name; the current place has an accent rule. The places are rows the core sends (`place/shell`), so the page lists only
  the places there are.
- **Sidebar** (300px, the `page` ground): each place's list. Home's is the conversations: the palette's field, then the sections the core sends (Needs you, Running, Finished since you left, Earlier), each item a
  mark, a title, one line of where and what, a time. **Sessions is not an activity**: its list is Home's sidebar, the way the
  Claude app keeps conversations beside the conversation; a line's address stays `#session/<id>`.
- **Main pane** (the `raised` ground): a bar (title, state mark with its word, the parts as chips), a scroll area with one
  reading column, and the composer docked under it where the place has a composer row.
- **Composer**: one box, rounded, its edge turning accent on focus; a row under the words with the picks as chips (the
  repository, or who it goes to) and the send press. Enter sends, Shift+Enter breaks a line (IME composition never sends).
- **Rail** (400px, right; the reference is the session rail of Claude Code's desktop app): the right region of every place (`19-rail.md`). Beside a session or an ask it has two tabs, its
  cards and the Daoris assistant; every other place's rail is the assistant alone. The cards are section rows under `region/rail`, each with a header carrying its figure, opening in place. Because
  Daoris runs a mix of agents, the rail shows what passes through Daoris's own interfaces, not one agent's view:
  | Card | Holds | Rows from |
  |---|---|---|
  | **Environment** | repository, the copy (*Open folder*), access mode: what the line runs in, not its parts | Lines, Copies |
  | **Agents** | every actor working for this line (builder parts, readers, holders, panel members, plugins): agent and maker, account, the tier that ran, its state now (thinking, in a tool, waiting on a permission, limited until, ended), elapsed, *Open* its output, *Stop* where offered | Lines, Delivery, Work, Agents, Kernel's held processes |
  | **Progress** | the requirements as a checklist (mark, attempt, tier), gate runs with *Open* and *Stop* | Delivery |
  | **Changes** | commits, changed files with +/-, the checks line, landed where | Copies, Delivery |
  | **Calls** | Daoris's internal calls on this line, the newest fifty and how many came before: the tools served over ACP (`ask`, `say`, `quest`) with their answers, the permission asks put to a role's holder or root with the judge's verdict and who settled them (those the policy allows, one counted line a kind), each with its requests under it and *See the rule* where its answer made one that still stands, the requests no call holds with who answers, until when and the outcome (D387), the run's route call; plugin tool calls once plugins serve tools | Lines, Work, Delivery |
  | **Context** | per agent part (the newest ten, and how many came before, as for each of these three cards), the share `used / size` of its latest `usage_update` (both adapters; Claude's size reads its 1M default until a result confirms the window, shown as reported); opened, what Daoris sent it (the brief with Daoris's own words, the tools served, root’s own words), each Daoris's own count marked as an estimate, the rest *the agent's own*; *not reported* until the agent reports, *not kept across a restart* for a part opened before the host began. Rejected: running `/context` and parsing its markdown (it lands in the transcript as the agent's message, twice, and its table is no contract) | Agents, Lines |
  | **MCP** | per part, the servers Daoris gave its session (what it put in `session/new`) with the calls through each, read from `tool_call` (Claude `mcp__<server>__<tool>`, Codex `rawInput {server, tool}`): *given* until a call ends, then *answered*, or *failed* once every call through it failed (calls counted by id; the card counts servers, not rows), Daoris's own served server *connected* once the agent reaches it and never *failed* for a tool's own error; one uncounted line for *the agent's own* servers (an account's connectors, a home's config). Codex's Guardian Review is the agent's own check, not a call. Rejected: parsing `/mcp` markdown | Agents, Lines |
  | **Usage** | this line's tokens per part, input / cached / output, the sum of its turns' prompt results (neither adapter gives a session total), opened by model (`_meta.quota.model_usage`); the windows with resets of each account the line ran on, each under its account's line, Claude's live from its `usage_update` rate limit, Codex's from the usage probe after a turn. Rejected: cost (Claude's `usage_update.cost` is a running total at API prices, not what a plan pays, and Codex gives none: shown as an estimate it invites a wrong reading) | Agents, Lines |

  It absorbs the earlier session panel (Passage, Running, Made) and the inspector: a press on a finding, a file, a
  requirement or a call opens its detail over the cards with a back press. The tab is one kept choice per window (a navigation never resets it, so a conversation in progress is not hidden;
  a place without cards shows the assistant whatever it is); the ring and the bar's chip switch to the cards, Ctrl+Alt+I and the palette's *Ask* line to the assistant. Shown or hidden is
  the one kept state, by the strip's rail toggle or Ctrl+Alt+B (on by default only where it fits beside the pane and the side panel, from 92.75rem; the owner's own press stands at any width it fits, so hiding the side panel never brings the rail in by itself). **Width**: the rail stands beside the pane only where the pane keeps its reading column (46rem, `--size-column`):
  from 92.75rem with the side panel (activity 3 + side 18.75 + column 46 + rail 25) and from 74rem with it hidden. Narrower it is a sheet over the pane, from the strip's toggle or, in the bar,
  one chip from the same rows (*3 of 5 · +120 -30 · 2 agents running*); the sheet is modal (a scrim and a focus trap, Esc and the scrim put it away). A ring under the composer shows the
  fullest window of the account the line's newest part runs on, with its reset, and opens Usage. Drag-to-resize is later.
  What the plan pulls in from the old window, and why, is in the steward's scratch (`window-design/pull-in.md`).
- **Status bar** (24px): rows of kind `status` from the core, drawn as items: host state, moving, accounts in a sentence, the
  language, the version (what waits on root is the strip's). An item with an act is a press; the page computes none of the numbers.
- **Palette** (Ctrl+K, also the sidebar's field): a box over a scrim, 640px. The core answers `OPEN { place: "palette", query }`
  with rows of kind `command` (places, sessions, the acts a row offers that one press takes, settings, and *Ask the Daoris assistant: "…"* last, once words are typed and the assistant has a composer); arrows
  move, Enter opens the row's place or presses its first act (the *Ask* line sends the words with the place in view and opens the rail on the assistant). Views ranks and matches (a subsequence, a word's start first) in the reader's language; the page ranks
  and matches nothing. The sidebar's field opens it filtered to the side's own conversations.
- **Narrow**: under 64rem the sidebar is a drawer over the pane (the strip's sidebar toggle, Esc closes) and the parts leave the
  bar; under 45rem the activity bar becomes the bottom tabs, the status bar goes, the rail's
  sheet is the full window, the decision card's answers stack, and the side gutter is 16px. No horizontal scroll at any width.

## 2. The places

Every place is a root row whose children are **region rows** (`…/side`, `…/main`, `…/composer`), and every snapshot also carries
`place/shell` (the activity places, the status items). The templates map a region to a slot; that is layout, not judgement.

| Place | Sidebar | Main pane |
|---|---|---|
| **Home** `#home` | conversations | A greeting line, then *Needs you*: one line a wait, soonest deadline first, its decision card inside it (*Running*, *Finished since you left* and *Earlier* are the side list's; a *Caught up* press in the palette moves the seen mark). The composer is docked: its picks are the repositories and *Daoris assistant*, so the first thing root can do is type. With nothing set up, the *Get started* section stands first (below). |
| **Session** `#session/<id>` | conversations | The transcript (below), the composer where the line takes words. |
| **Studio** `#studio` | Repositories as a link to its section, with the count the core states (later Roles, Connectors) | Accounts are Settings, Accounts (`#settings/accounts`): the provider list (one row per agent the window can add: name, what it is, installed with its version or not, *Install* until it is, then *Sign in*, *Use this machine's own sign-in* and *Update*; a filter box once it is longer than a screenful) and one line each that opens in place to its card (the provider's title; the name shown is the owner's rename, else who it is signed in as; state mark, limit and reset as the row words them, acts: sign in or sign in again, switch off or on, remove after its confirm on the card, rename; the cards stand signed in first, then not, then switched off, each newest first). Repositories: one line each (name, state, and *Open folder*, which the desktop answers; no row carries a machine path), *Add a repository* with the folder dialog; a repository's line opens its set-up (`#repository/<name>`, `16-setup.md`): its settings, the plan and what Apply did. Plugins: one line each (its id, version and what it declares, state mark and switch, whose on grants what the line root read declares, the CLI sign-in it uses among it; `15-bus.md`). What a plugin serves follows, its own settings among it: a form, its title as the plugin wrote it over the field, whose confidential field is masked (the browser's own eye shows it to root typing), starts empty and empties however the send ends (D390). *Ask the Daoris assistant* opens it in the rail. |
| **Settings** `#settings` | the domains (Appearance, Language, Accounts, Permissions, Audit, Answer times, Roles), each a link with how many settings it holds | One domain (`settings`, `settings/language`, `settings/risk`, `settings/audit`, `settings/times`): setting rows (label, where the value comes from, control), each a row of shape `Setting`. Risk policy: what waits on root as a decision card first (a change is a proposal; *Hold to accept* is root’s channel alone, D380), then *Rules you made* first (an entry a rule, newest first, a filter from four: the rule in words, by whom, its uses and last use, where a temporary one ends; opened, the pattern in a field, *Save*, a menu that sets its answer and a held *Remove*; an audit line or a session's *Acts* line whose answer made one holds *See the rule*, which opens it here), the acts in folds by class, each fold line showing its values, then *Daoris's rules from the start* in a closed fold. Audit: one entry a decision (an ask answered, a refusal, a rule made or removed), newest first, the newest 100 with the count of those not shown, a filter over it; a plain allowed command is not listed (its rule counts it). Answer times: casting's `vacancyHours` and `turnMinutes`, each with its source and *Clear*. Updates and About come with their units. |

**A session's transcript** reads like a conversation, in the core's time order, one renderer per shape:
- root’s words: a bubble on the `sunken` ground, right-aligned, authored text as written;
- an agent's words: no bubble, a small head (role, agent, **the tier that ran**, time) and prose at the reading size;
- a burst of tool runs: one folded line that counts them (*Worked for 9 min · 14 tool runs · 6 files changed*), opening in place
  to one mono line per run;
- a step rule: a labelled hairline where the workflow moved (build, review, land);
- **the delivery run, inline**: a card with one line per requirement (gates, the wide review, the close review, the reader, the
  landing, what is root’s), each with its mark, its words, the agent and tier that ran, and its findings opening under it;
  the head carries the evidence line (measured here, when, on which commit). A new attempt is a new card; older ones fold;
- a decision: the decision card, in place, where the story reached it; it is also on Home;
- the read mark: a dashed rule before the first entry after the seen mark; *Earlier entries* asks for more (`tail`).

**The Daoris assistant** (built in slice 8, `13-window.md`; `17-assistant.md`) is an agent with tools, in C#, cast as the `assistant` role at the machine: its tools do the same things the window does (`repo add`, `account add`,
`account sign-in`, a set-up setting's set, a role's cast, Apply) through the same writers, and tell the agent what was done or why not. Whether it must ask first is its
harness's own ask, set by its row's mode and answered by the rules a builder's asks have; the page draws the conversation as a session and adds no component. The Studio's own forms stay: they are the path
that needs no model (the first account cannot be added by an assistant that needs an account), and the assistant's head
always says which tier ran. *Get started* is the earlier window's guide: the ordered steps (an account signed in, a
repository, set up, its builder cast, an ask) as rows with their states, each opening its screen; the empty assistant offers the steps
not yet done as its starters (*Set up with the Daoris assistant* handing them to the conversation comes later). It orders screens that exist and sets nothing itself.

## 3. Tokens

Ported from the earlier window's `tokens.css` (roles and values, with the contrast table that came with them), as plain custom
properties. Components name roles, never a value; only `tokens.css` holds one.

- **Colour roles** (light / dark): surfaces `page` #f6f7f8 / #111316, `raised` #fff / #191b1f, `sunken` #eeeff1 / #0b0c0e,
  `overlay`, `hover`, `scrim`; lines `line-subtle`, `line`, `line-strong` (a control's edge, 3:1); ink `ink`, `ink-soft`,
  `ink-faint` (each 4.5:1), `ink-disabled`; **one accent** `accent` #2f5bd3 / #5f86f2 with `accent-ink`, `on-accent`,
  `accent-soft`: what can be pressed, the focus ring, what moves; **root’s amber** `you` #b27400 / #f0b03a with `you-ink`,
  `you-soft`, `on-you`: what waits on root and nothing else; `fail` (crimson) for a failure alone; `ok` (green) for an
  outcome, never a large fill; `close` (Windows' red, both themes) for the close button under the pointer alone. No neutral state colour: waiting, idle, off and ended are told by the mark's shape in `ink-soft`.
- **State is colour, glyph and word**: NeedsYou ◆ amber, Working ● accent (pulses three times on arriving, then still),
  Waiting ◷ soft ink, Done ✓ green, Failed ▲ crimson, Stopped ⊘ faint ink (a session you stopped; one Daoris gave up on is Failed), Idle ○, To do ○ and Off ⊘ faint ink.
- **Type**: `font-ui` "Segoe UI Variable Text", "Segoe UI", system-ui, "Microsoft YaHei UI", "PingFang SC", "Noto Sans SC";
  `font-mono` "Cascadia Mono", Consolas, "Sarasa Mono SC". Scale in rem: caption 12, small 13 (rows, menus, controls), body 14,
  **read 15 (new: the transcript's prose, leading 1.7)**, heading 16, display 20. Nothing under 12px. `:lang(zh)` resets each
  step's leading taller, sets `line-break: strict`, and leads with the Han punctuation alias so quotes, ellipsis and dashes
  are full width; authored text carries its own `lang`. `font-synthesis-style: none` (an ideograph has no italic). Emphasis by
  weight (400, 600). Measure 72ch.
- **Space**: a 4px grid, `space-1…8` = 4, 8, 12, 16, 24, 32, 48, 64. Named sizes: control 32, control-sm 28, row 32, row-2 44,
  statusbar 24, activity 48, side 300, rail 400, palette 640, strip 40, caption 46 (one caption button's width, as Windows draws it).
- **Radius**: control 6, card 8, overlay and composer 12, pill 999 (the earlier 4 / 6 / 8, each one step rounder; rows have none).
- **Elevation**: borders, not shadows; a shadow only on what floats (palette, menu, toast).
- **Motion**: quick 120ms (hover, press), move 180ms (expand, a drawer, a card settling), sheet 240ms, hold 1000ms (the held
  press's fill, linear); `ease-enter`, `ease-exit`; every duration 0 under reduced motion. Motion only where a state changes.
- **Layers and breakpoints**: z sticky, sheet, palette, popover, toast, tooltip; narrow 45rem, mid 64rem, and the rail's two widths, 74rem and 92.75rem.
- **Theme**: system, light or dark; `data-theme` on the root when chosen, the two copies of each palette held equal by a test.

## 4. Components, by layer

One CSS file beside each component, in tokens only. A layer imports only the layers below. *Now* names what the page has today.

**Atoms** (the only files with raw elements)
| Component | States | Now |
|---|---|---|
| `box`, `text` (heading, paragraph, text; tones ink, soft, faint, mono), `time` | — | reused |
| `button` (primary, default, ghost, danger, search; sizes control, control-sm, icon) | rest, hover, pressed, focus, disabled, sending, holding | replaces `button` (keeps `Link`; `Nav` moves into `place-button`); the search variant, the side panel's field that opens the palette, built (slice 6) |
| `icon` (an in-house sprite of about 24 glyphs and the 7 state shapes) | — | replaces `icon` |
| `field` (one line, many lines growing to 8, search) | rest, focus, disabled, invalid | extends `field`; the search form, a combobox over the list it controls that takes the focus on arriving, built (slice 6) |
| `chip`, `pill` (tones neutral, accent, you, ok, fail), `count` | — | replaces `badge` |
| `kbd`, `rule` (plain, labelled, dashed), `scrim`, `well` (mono text as written, scrolls inside; follows its end where asked) | — | new; `kbd` and `scrim` built (slice 6), `well` (slice 11) |

**Molecules**
| Component | States | Now |
|---|---|---|
| `state-mark` (glyph + word; word hidden where the control names it) | the 7 states | reused, restyled |
| `meta-line` (items joined by a middle dot) and `evidence-line` (a meta-line of how, when, tier) | — | `evidence-line` reused over the new `meta-line` |
| `act-button` (one press, or a held press for `Confirm`) | rest, holding, sending | reused; the fill replaces the 3px bar |
| `row-acts` (a row's acts, the refusal said where pressed, focus returned) | rest, sending, refused | reused; the refusal becomes a `note` |
| `menu` (the acts that name one `Menu`: a button whose items open over the window under their `Group` headings) | closed, open | new |
| `note` (tones plain, you, caution, fail) | — | new; replaces the `refusal` paragraph |
| `label-count` | — | reused |
| `prose` (authored text: paragraphs, lists, inline code, code blocks, links, bold) | — | new |
| `fold` (a summary line that opens in place) | closed, open | new |
| `said-head` (role, agent, tier, time) | — | new |
| `side-item` (mark, title, one sub line, time) | rest, hover, current, unread | new; replaces `row-line` in lists |
| `place-button` (icon, tip, count) | rest, hover, current | new; replaces `Nav` |
| `pick` (chips that choose one of a row's children; a combobox past six) | rest, open, picked, none to pick | replaces `Choice` in `composer` |
| `setting-row` (label, hint, control) | rest, focus, disabled | built (slice 12) under the `setting` organism; `pick` chips serve its controls (slice 9) |
| `passage` (a `well` under its caption; `Shape.Well`) | — | built (slice 12) |
| `phase-list` (done with its time, now with time running, waits on you, failed with its sentence, to come) | — | built (slice 5) |
| `middle-path` (a long unbroken text cut in its middle; no row carries a path now, so it cuts long names) | — | new (`cut`) |
| `toast` | ok, error | new |

**Organisms**
| Component | States | Now |
|---|---|---|
| `row-view` (the one renderer: a row's shape picks its organism) | — | reused; the `card` flag goes |
| `row-list`, `section` | empty, loading, with earlier entries | reused |
| `decision-card` (mark and who asks, title, what each answer does and where to look, evidence, acts) | waiting, sending, refused, settled, withdrawn | reused, restyled; also draws a proposal |
| `entry` (a thread: mark, title on one line, repositories, glance facts, state and wait; opened, its words whole, its cards, each session of several as one line, and its acts) over the `entry-line` molecule (the account line's closed half) | closed, open, filtered out | new; an account is an entry with its own body |
| `transcript` (said-to, said-agent, tool fold, step rule, read mark) | empty, live, ended | new; replaces the story's `row-line`s |
| `landing-card` (a landing: head, one line per requirement, findings under it) | running, passed, failed, waits on you, older attempt folded | new |
| a session row (a session's row in an ask: a `row-line`, `nested`, with its landing's card drawn under it, no component of its own) | as the line's | new (slice 10) |
| `composer` (words, picks, send; a folder press for a repository) | empty, typing, sending, refused, nothing to pick, queued words | replaces `composer` and its `forms` table: the row's children say what to pick |
| `account-card` (state, limits, acts) and `sign-in` (the three steps, the phases, link and code, the tool's own output) | signed out, signing in (each phase), ready, at a limit, off, failed | built (slice 5) as `account-card` (one line that opens in place, from `accounts-desktop`), whose phase list is the sign-in's steps (the browser step says the agent's link, and its code where it gave one, with *Open the sign-in page*), and whose facts under the name start with who it is signed in as; the three steps of adding are the account composer (agent, name, which home) |
| `side-list` (sections of side-items) | empty, loading | new |
| `palette` and `shortcuts`, each in a `dialog` (the floating box over a scrim) | closed, open, no match | built (slice 6) |
| `status-bar`, `activity-bar` | — | new; replace the rail in `frame` |
| `title-strip` (mark, back and forward, the command centre, the waits, the toggles, the caption room) | rest, maximized, narrow; a toggle pressed or not | new; the earlier `AppStrip` and `CommandCenter` |
| `rail` (cards as sections, a detail over them with a back press, the chip) | closed, open, sheet, chip; a card empty, loading, not reported | new; absorbs the inspector |
| `toasts` | — | new |

**Templates**: `shell` (title strip, activity bar, sidebar, pane, rail, status bar, the narrow forms; replaces `frame`), `reading`
(bar, scrolling column, docked composer). `places/board.tsx` is a place, not a template: the bar and sections of the Studio, a repository's set-up and Settings on `reading` with no composer docked.
**Places**: `home`, `session`, `studio`, `settings`; each composes one template and organisms.
**Core**: `store`, `views`, `translate`, `dialogs` reused; `router` reads the places from `place/shell` and adds `#ask/`,
`#settings`; `keys` (the bindings, with `overlay` and `use-keys`) built (slice 6); `appearance` (applies the theme row and takes the language row before anything draws).

**What the core must send that it does not yet** (requests to Views and the units, same repository):
1. `Row.Shape` (line, card, said-to, said-agent, fold, rule, run, requirement, form, command, status, setting, phase, activity): how a
   row is drawn is said by its source, so the page never reads a kind or a state to choose. The fallback with no contract
   change is one kind-to-shape table in `row-view`; the field is better because a new unit then needs no page change.
2. Region rows and `place/shell`; the `palette` place with `query`; `status`, `command`, `setting` and `phase` rows; story rows
   split into root’s words, agent's words, tool runs and step rules; the seen mark's position in a story.
3. A sign-in's link and code in its browser step's words (read in C# from the login's output or the agent's address request, never by the page), and an act on the account that opens the link the host kept.
4. Built with slices 1 to 4: `Row.Subject` (the key of what a row is about, so a run and a question join their line by it, never by their words), `Row.Opens` (the place a
   row opens, which the page links to and the router never has to guess) and `Row.Form` (a composer's send act, field, pick and folder key, so the page keeps no table of
   composers). The side list, Home and the counts read one selection of the conversations (`13-window.md`).

## 5. Reuse: what is ported from the earlier window, and what is replaced

*Ported* means moved in by a builder, adapted to the row contract and the layer rules, its Tailwind classes rewritten as the
component's CSS in tokens. Nothing is imported from the reference area, and nothing below was copied by this plan.

**Tokens** (`src/tokens.css`)
- Ported: every colour role and value in both themes; the contrast rules (4.5:1 text, 3:1 marks and edges) as a test; the type
  scale, the `:lang(zh)` leading and the Han punctuation `@font-face`; the font stacks; durations, eases, z layers; the named
  sizes, containers and breakpoints; the base rules (focus ring, selection, the thin scrollbar, no native search clear button,
  `font-synthesis-style`); the three-times pulse; the test that holds the theme twins equal.
- Replaced: `@import "tailwindcss"` and `@theme inline` (no Tailwind: one more build dependency and a second way to style);
  `live` (the accent under a second name); the amber aliases `st-open`, `warn` (a migration that ended); `ident-*` (plugins are
  out); `frame-held` (zoom is out). The page's present `tokens.css` goes: its waits-on-you and failed are one red.

**Atoms** (`src/design/atoms`, `src/design`)
- Ported: `Button` (variants, the rule that a button is `type="button"` unless it says it submits); `Dot` / `DotMark` (shape by
  tone, the word is the name) into `state-mark`; `MetaLine`; `MonoWell` as `well`; `MiddlePath`; `Pill`, `Chip` (the drawing
  alone); `Card`'s frame and edges (wait, failed), `CardHeader`, `Prose` / `Inline` / `CodeText` into `prose`; `Note`;
  `EmptyState`; `Drawer` (its focus trap, for the narrow sidebar and the rail sheet); `Tip`, `CountBadge`; `Segmented`,
  `CheckField`, `SelectField`; `SettingList` / `SettingRow` / `FormField`; `ChipCombobox` (cut to what `pick` needs); `Toasts`;
  `Mark` (the seal) for the title strip's start; `PhaseList` / `Elapsed`; `ExternalLink`; `theme.ts`'s three-state apply.
- Replaced: `Icon`'s Lucide roster (a dependency; an in-house sprite keeps the names); `Pill.tsx`'s tone tables and
  `shownState`, `limitedOr`, `answeredPark` (the page deriving a state: the row's state is the state); `Tile`, `PageHeader`
  (no dashboards); `Menu` (the `menu` molecule, new: the acts that name one menu, on the browser's popover layer); the canvas, `RankedFlow` and flow files
  (left out, §8); Storybook stories (a dependency; a state is proved by its row in a .NET test).

**Molecules and organisms** (`src/work`, `src/person`, `src/agents`, `src/settings`, `src/help`, `src/app`)
- Ported: `StoryStream`'s reading (root’s words on the sunken ground, the agent named with maker and model, a burst as
  one counted line, labelled step rules, the dashed read mark) as `transcript`; `ToolCard`'s line anatomy (kind glyph, title,
  path, status) inside `fold`; `SessionRow`'s anatomy as `side-item` and `SessionList`'s group heads as `side-list`;
  `Composer`'s box, its queued-words row and its rule that finish and stop are never one button; `InlineConfirm`'s contract
  (an act hears done or refused, the refusal is said whole where pressed, focus returns) into `row-acts`; `frame.tsx`'s
  activity bar and status bar item anatomy, and its app strip as `title-strip` (three groups with the middle centred, the mark alone
  with no name, the caption room the window paints, the caption press: a drag only past 4px so a double-click arrives, a top
  sliver, the system menu), `CommandCenter` (where you are, the shortcut printed, the glyph alone when narrow) and `LayoutToggles`
  (pressed is shown); `RightDock` and the session panel (Passage, Running, Made) as `rail`; the palette's box and keys; `GetStarted`'s ordered
  steps; Ask Daoris's place in the dock, its starters and the palette's *Ask: "…"* line, as the Daoris assistant; `SettingsView` and
  `DomainList`'s list-and-page layout, `AppearanceDomain`.
- **The account flow, ported in what root sees; slice 5 built the steps and the card, and the rest has a place**: `AddAccount`'s three steps (signing back in? use its row; the
  tool's own sign-in; *Signed in as …, its name, Done*), `SignInSteps` (the phases *Starting*, *Waiting on your browser*,
  *Checking who signed in* (the step reads *Checking the sign-in*: who signed in is the card's own fact, read from the agent's profile once it is signed in), *Joining the lists*; copy link, the device code and its expiry, the code box, *Try again*, *Use a
  device code*, the tool's own output one disclosure away), `AccountRow`'s card and its allowance bar (thin, square, never
  wider than the share). Built in slice 5: the three steps of adding (the agent, the name, which home), the line *Signing back in? Use Sign in on its card.*, the phases with their times, the card with its state and acts, and the switch off and on. Where each cut piece lands: the plan and the allowance windows came in slice 15, after the adapters were measured; rename and the grouping by agent come later, with the Studio's board. The sign-in's link and device code came with the first-use pass (§4 item 3), and with it the name box's default became its placeholder (the agent's name, sent when the box is left empty) and the card's *Signed in as* line (the name, the address and the organisation from Claude's own profile; none for Codex, which keeps them only in its credential).
- Replaced, and this is where the old flow's complexity was: `agents.ts`, `harnessRuns.tsx`, `SignIn.tsx`'s console hook and
  the reading of link, code and prompt "from the tool's lines by their shape" (about 1,100 lines of page judgement): Agents
  does it in C# and sends phase rows. Likewise `groups.ts`, `useSessionGroups`, `attention.ts`, `AttentionRow`,
  `AttentionBand`, `person/Confirmations` (about 2,800 lines choosing what needs root and wording it by kind): Home's
  sections and the one decision card over rows. `useCommands` and the menus (the page knowing what is true now): the core's
  command rows. `useWords`, `useBoxWords`, `conversation.ts` (the page holding a conversation's state): story rows. The strip's
  application menus, its workspace scope and its bell: the palette, one repository list and the strip's count. `AgentsView`, `AgentPage`, roles, setup places, workflow, map, knowledge,
  plugins, sync, sweep, logs, the browser, the monitor window, terminals, the diff pane: not ported now (§8).

**Catalogues** (`src/locales/en`, `zh`; 113 files each, about 11,700 lines)
- Ported, both languages together, keys renamed to the page's prefixes and the arguments to the page's `translate`: `views.place.*`
  (Views' own `Words.json`) for the places (总览 becomes 首页; 会话, 设置; `nav.waiting`, `nav.underWay`), `palette.*`, `status.*`, `common.*`, `time.*` and
  `duration.*` with `format.ts`'s relative times, `phase.state.*`, `sessionState.*` for the state words, the composer's
  placeholders and endings from `work.composer.*`, `signin.*` (all 28), `agents.add.*` and the account acts and state words
  from `agents.json`, the appearance and language entries of `settings.json`, and `glossary.json` as the authority for each
  term's Chinese (工作室 for the Studio is added there).
- Replaced: words for anything C# judges live in their unit's `Words.json` (the sign-in phases are Agents'), so those entries
  are ported **there**, not into the page; entries for surfaces not built are not ported; `react-i18next` is not used.

## 6. Key interactions

- **Asking.** Home's composer has focus when the window opens. Root picks a repository chip (labelled, and the last used stays picked),
  types, presses Enter. The press carries `{ repo, words }` on the composer row; a refusal is said under the box and the words
  stay (with no account ready the refusal says so and links to Settings, Accounts). Accepted, the words clear and the pick stays, a new item arrives at the top of *Running* and the window goes to its session.
- **Handing over.** A line's *Hand over* is a menu of the other agents with an account ready now, one item each (*To codex-acp*); none ready, no menu.
- **Following a line.** A press on a sidebar item opens `#session/<id>` at its newest entry; while root is at the foot the
  transcript follows new rows, and once they scroll up it holds its place and a *Newest* press appears. Tool bursts stay
  folded. The delivery run updates in place, one requirement line at a time. Back returns to the place and scroll before.
- **Answering.** A decision card says what it is (a permission card, in one headline: who wants what, where) and, for a judgement, what each answer does and where to look; a permission
  card carries the chip of when it is denied unanswered, and Enter (the first, limited answer) and Esc (No) answer it with the focus in the card; each act is a button named for its
  verb, the first primary. One press answers. An act the row marks `Confirm` (irreversible) reads *Hold to …*: pointer or
  Space or Enter held for one second while the button fills; letting go early does nothing; no dialog follows. The card then
  settles to *You answered: …* and leaves *Needs you* when the core removes it. A row that moved under the press is
  refused with its words (`work.refused.version`) and the card redraws. A stale question withdraws itself with a line why.
- **The Daoris assistant acting.** Root types *add the orchard-api folder and sign Codex in*. The assistant answers in the
  transcript and does both through its tools: the repository orchard-api is registered from the folder root named, and the Codex account's own sign-in starts and your browser
  opens (in its ask mode its harness first asks root once, or always). The sign-in's phases then run on the account's card in Settings, Accounts;
- **Keys.** Ctrl+K palette; Ctrl+/ the shortcuts sheet; Ctrl+1…3 the places; Ctrl+B the sidebar and Ctrl+Alt+B the rail (the
  strip's toggles); Ctrl+Alt+I the rail on the assistant, her composer in focus; Alt+Left and Alt+Right back and forward; Esc closes what floats (Ctrl+N new ask comes with the slice that needs it); Tab order follows
  reading order; every press has a focus ring.

## 7. Slices

Each is small, visible in the window, tests first where it has a behaviour, and lands with its area sentences. The page is
1,183 lines today; the ceiling is 8,000. Budgets are production lines added net of what the slice deletes.

| # | Slice | What root sees | Net lines |
|---|---|---|---|
| 1 | **Tokens and shell.** Port the tokens and base rules; atoms restyled; `shell` with the activity bar, the sidebar and the status bar from `place/shell` and region rows; theme by `data-theme`. The CSS check: no value outside `tokens.css`. | The new frame, light and dark, the same places inside it | +700 |
| 2 | **Transcript.** Shapes for story rows; `prose`, `fold`, `said-head`, `transcript`, `landing-card`; follow-the-foot scrolling; `reading` template. | A session reads as a conversation with its landing inline | +800 |
| 3 | **Decision card and acts.** Restyle; the held press's fill; `note`, `toasts`; settled and withdrawn states. | Answering feels finished, on Home and in a session | +300 |
| 4 | **Home and the composer.** One `composer` with `pick`; Home's sections, greeting, *Caught up*; `side-list` with the sections. | Open the window, type, follow | +450 |
| 5 | **Studio and the account flow.** `account-card`, `sign-in`, `phase-list`, repository lines; Agents sends phase rows; a per-account switch (built). The account's plan, windows and *Read again* move to slice 15; rename is built (accounts-v2) and grouping by agent comes later; the link and device code before Codex accounts. | Add an account by picking a provider and watch it sign in (its allowance reading is slice 15) | +850 |
| 6 | **Palette, keys, search.** `palette`, `keys`; the `palette` place in Views; settings found in the palette; side search. | Ctrl+K reaches anything | +420 |
| 7 | **The session rail and narrow.** The `rail` region with Environment, Progress and Changes, the chip; the drawer, the bottom tabs, the sheet; the inspector absorbed. The **Agents** card (slice 11) completed: it also lists Delivery's readers, Work's holders and the Kernel's held processes, with each agent's maker (built but for the maker, which waits for the units to state it; the held processes are a check's). | What a session is and has made, beside it; the window works beside an editor | +650 |
| 8 | **The Daoris assistant** (built). The agent and its tools in C#; *Get started*; the palette's *Ask* line; starters. Built at +27 in the page; the desk itself is C# (Agents' `Desk`, the Host's `DeskTools`). | Set up by saying so, one press per act | +27 |
| 9 | **Settings.** Built: the `pick` chips beside `setting-row` serve every control (`segmented`, `check` and `select` stay unbuilt: no setting needs them), and a section may be a fold showing its values (its row's class `fold` or `fold-open`). Appearance and Language are Views' own preferences (`Preferences`, `preferences.json`; every place carries both rows); the risk policy and the machine's casting numbers are Work's (`SettingRows`: a press on an act proposes through `Propose`, and *Accept* goes to the policy's accept with the policy's own copy of the digest, on the press's own channel and bound to the card by its version). A class the seed holds stricter is not offered, and at equal strictness the record's row beats the seed's. Acts show by their kind as chrome (`work.kind.<kind>`) with the identifier as a faint first part of the line. | Theme, language and policy chosen in the window | +35 |
| 10 | **Asks** (built; the page went in 11B1: an ask is a thread of Home's board, `13-window.md`). Not built: the composer's pick of several repositories. | One ask across repositories | +450 |
| 11 | **The session, pinned and caught up.** The state line (state, cause, age); open waits pinned above the composer; *Since you left*; never-folded rules; stop, finish and *Send now* apart; the limit wait line; the rail's **Agents** card (every actor on the line and its state). | What is true now stays in view; coming back reads in ten seconds | +490 |
| 12 | **Set a repository up** (built; `16-setup.md`). Choices, the plan, Apply, outcome per step; a setting on its thing (`board`). | A repository ready for work without a file edited by hand | +400 |
| 13 | **Announce and survive.** An OS notice, a taskbar count, a toast that stays while a wait is unshown; *page stopped*, *host not answering*. Built but for the OS notice and the taskbar count, which wait for Shenora's release. | A wait reaches root as a toast that stays, and a stopped page or host is said | +370 |
| 14 | **Requests, talk, plugin rows** (built but for a panel card (the bus's slice 4 draws a round as one call, its requests under it) and the waits on a route or on a line's supervisor, which do not name their request yet; `13-window.md`). Every wait on a question names its request (who answers, until when, who is next); the rail's **Calls** card; agents' asks and panels as story rows; a plugin's rows. | Who answers what, and Daoris's own calls, in view | +350 |
| 15 | **What each agent holds** (built; measured 2026-12-02, `02-agents-harvest.md`). The rail's Context, MCP and Usage cards and the ring under the composer; the Agents card's *in a tool* while a `tool_call` of the part is open, and its actor's line (`Actors.Describe`); the account card's plan and windows with resets, from the usage probe (never `auth/status_update`, which carries the email and organisation), and *Read again*. Not built: cost and the `/context` and `/mcp` markdown (rejected, rail table); plugin servers in Context and MCP, which wait for plugins to serve tools. | Context share, servers and tokens per agent part | +200 |
| 16 | **Title strip.** The desktop on Shenora's frameless chrome with the window's own caption buttons; `title-strip` with the mark, back and forward, the command centre, the waits, the toggles and the caption room; the strip's rows in `place/shell`. | The window's own title bar: drag, double-click, Snap Layouts, light and dark | +380 |
| 17 | **The rail on every place** (`19-rail.md`). The rail and its strip toggle on every place; a session's and an ask's rail has two tabs, cards and the Daoris assistant, every other place's the assistant alone; the tab one kept choice; the rail beside the pane only where the reading column fits, else the modal sheet; her send carries the place; Ctrl+Alt+I and the palette's *Ask*; the `#desk` place gone; Settings casts a role at the machine. | The assistant one key away from anywhere | +30 |

Total about +4,430 for slices 5 to 15, near 6,080 with the page at slice 4; the rest of 8,000 stays in reserve. A slice that
would pass its budget redraws its note. Order toward M2: 5, then 12, with 11 beside 5 and 6 beside both (three open at most);
7 follows 11; 8 needs 5 and 7; 9 needs 12; 10 needs 7; 13 runs beside anything; 14 follows the bus's first path; 15 follows
7 and starts with the adapters' measurement.

## 8. Left out

- Window zoom, a second window, a tray; a menu bar in the strip (the palette is the way to every act).
- The canvas, the workflow and map views, roles, connectors, knowledge, plugins beyond their rows in the Studio, sync, logs, terminals, a diff viewer (a changed
  file shows its counts and opens in root’s editor until a slice needs more).
- Attachments and `@` files in the composer.
- Tables and images in `prose`; syntax colouring in code blocks.
- Two densities: one density (row 32) until use asks for a second.
- A web font, an icon library, a styling library, a component library, Storybook: none.
- Any page-side grouping, sorting by rule, counting, state naming or clock reading: the layer check and the review hold it. Two readings of the clock are
  allowed, both for display alone and both in `core`: `short` (the clock for today, else the day) and the age (`core/age.ts`: how long a row has stood where its
  unit says it stands, from its `Since`); neither judges a wait or a deadline.
