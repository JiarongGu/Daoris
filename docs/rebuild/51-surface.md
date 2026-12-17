# 51. Running the company from a session

Layer 6 completes [the thin window](46-thin-window.md) over [layer 5](49-layer-5.md).
[D37](../decisions/D37.md) records the five choices. The slices below say when each part arrives.

## 1. The window

A session is the unit of navigation. A repository, task, role and account describe it. Home answers
three questions. What needs me? What is moving? What has shipped?

```text
 ☰  道衍   ‹ ›       Search sessions, work and commands       ◆ 3   ◧
─────────────────────────────────────────────────────────────────────
 + New session       Fix the importer · Working            Changes ▾
 Home                garden / builder · Codex · day        ──────────
 Search              ────────────────────────────────      4 files
                     Conversation                         +81 −23
 ▾ Pinned            Agent, actual model and effort        ▸ parser
 ▾ Needs you         ▸ Read three files                    ▸ fixtures
 ▾ Active            ▸ 2 checks passed · 1 reading left
 ▾ Earlier           …
                     ┌──────────────────────────────┐
 Accounts            │ Send a message               │
 Settings            └──────────────────────────────┘
─────────────────────────────────────────────────────────────────────
 Ready   8 working · 2 queued    Machine    Usage    English
```

Keep the native caption, 280px sidebar and centred 46rem reading column. Tables take the available
width. The resizable right pane starts at 400px. Collapse the sidebar to a drawer first, then the
pane to a sheet when the column would fall below 320px. Keep selection, drafts, scroll anchors and
pane choice across visits.

**Sidebar.** One searchable list holds builders, helpers, readers and stopped sessions. Group by
attention, repository, role or named group. Pin, rename for display, mark unread or mute notifications.
Show title, last words, repository, agent, state and time. Follow Orca's
[thread row](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/components/activity/thread-list/activity-thread-row.tsx)
and [attention policy](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/attention/agent-attention-policy.ts).
Views records local preferences and the last visible record position per session. A focused, visible
completion clears unread. Reading never resolves an ask. Ctrl+K finds sessions, tasks, settings and
offered commands.

**Home.** Outstanding decisions come first, earliest deadline first. Follow with a compact company-wide
task tree, Dependencies, Machine and Usage. Filter by repository, state, role or holder. A first-use
checklist leads through provider, account, repository, role and first brief. Keep New session at hand.

**Start.** Choose a folder or registered repository, workspace or room, role, provider, model, effort
and automatic or pinned account. Preview through `config.explain@1` and driver cards. Automatic selection
is provisional until Runtime reserves the account. Session calls `session.start@1`. Task calls Work's
`act.open@1` then `act.claim@1`. Keep an opened task available if staffing fails. A configured front
desk uses the same composer.

**Conversation.** Stream text, reported thoughts, compact tool sentences and expandable evidence.
Link helpers, questions, answers, task updates and delivery attempts in place. Distinguish requested,
resolved and observed tiers. Keep `session.context`, `say`, `interrupt`, `stop`, `resume`, delivery
receipts and the queue. At a limit show exclusions, destination, reset and probe times. Send wakes
the wait. `session.limit` changes the order while waiting.

**Decisions.** Every place exposes live asks, even during recovery. In the affected session the
[card](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/components/native-chat/prompts/NativeChatApprovalCard.tsx)
takes the composer's place and keeps its draft. Show action, input, requester, matching rules, scope
and deadline. Offer exactly Configuration's Once, Refuse and Always choices through `config.answer`.
The [receipt](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/components/native-chat/prompts/NativeChatResolutionReceipt.tsx)
distinguishes choice, gate verdict and grant effect. Observed acts have no approval controls.

### One right-hand pane

| Pane | What opens there |
|---|---|
| Diff | Files, hunks, candidate and destination. A read-only Copies door compares working and committed changes. Send selected lines as a message. |
| File | Browse the session folder through Hal read leases. Open evidence at its path and line. |
| Terminal | Follow output. Run a supervised local command through Admission's program runner and Hal streams with input, stop and exit status. |
| Tasks | Show the selected tree, holders, helpers, readers, requirements and landing evidence with Home's rows. |
| Plan | Put the brief, split order and waits beside explicitly reported steps. Add typed driver reports where available. |
| Preview | Render supported local documents and images from Hal. Open application links externally. |
| Artifacts | Index retained results, hand-backs, patches and reported outputs by producing turn. Open their evidence. |

An unavailable source says why. Changing panes leaves running work alone.

### The company's work

**Board.** Show id, title, repository, role, holder, state, predecessor, outstanding waits, requirement
totals and destination. Expand in split order. Use Work's `act.board`, `status`, `claim`, `note`,
`split`, `wait`, `redirect` and `stop`, including ordered siblings and explicit subtree selection.
Link each blocker and holding session.

**Delivery.** Show checks in declaration order, scoped readings, actual family and fallback, verdicts,
findings, failed output, fix attempts, candidate, checked tree, destination head and landing proof.
Follow Delivery facts and Copies returns through cleanup. Explain Ready to land and referrals with
paths. Offer reclaim, redirect or abandonment as Work permits. Respect the committed landing declaration.
Read earlier attempts through `act.record` and start a documents proposal through `act.retrospective`.

**Dependencies.** Keep Map's paged uses, users, coverage, unresolved candidates, sources, freshness
and corrections. Show the brief's affected repositories beside Start and the submission. Use
`act.read_dependencies`, `refresh_dependencies` and `correct_dependency`.

**Machine and Usage.** Extend Admission's live reading with holders, queued programs and sessions,
measured headroom, reservations and shortfalls. Show `copies.usage`, saves and pending cleanup.
Aggregate final turn usage by day, repository, role, model and account. Show quota windows, overage
and reading age. Drivers report amounts and currency where the provider supplies them. Missing cost
stays unknown.

### Settings

One searchable editor shows scope, effective value, origin, override, reset and validation together.

- **General** holds language, theme, layout and notifications.
- **Accounts** registers both drivers. The provider signs the person in through its driver. Daoris
  never holds a credential. Support cancellation, identity and model discovery. Follow Orca's
  [Codex](https://github.com/stablyai/orca/blob/94436098b37/src/main/codex-accounts/login/codex-login-session.ts)
  and [Claude](https://github.com/stablyai/orca/blob/94436098b37/src/main/claude-accounts/sign-in/claude-login-session.ts)
  flows. Show phase, link or code, readiness, enabled order and usage in the accounts menu.
- **Roles** edits instructions, casts, fallback order, harness, environment, queues and compaction.
- **Permissions** edits door cells, declarations, answer time and grants. History follows asks through
  verdicts and revocation. Show outside constraints and sources.
- **Repositories and Plugins** bind folders, workspaces and lines, configure installations, inspect
  schemas and explain effective tool access. Repository-authored edits enter ordinary work.

Add `config.read@1` for editable scope text and disk hashes. Use `config.write` with `replaces`.
Keep conflicting drafts and distinguish saved from in force.

## 2. Keep, change and retire

Keep note 46's in-process Host, home lock, recovery, generated contract, ordered snapshots and changes,
independent status, keyed retries and exact ask receipts. Extend Views for new places and projections.
Retire Home's duplicate Latest, free-text-only casting and unbounded inline task history.

| Carry | Disposition |
|---|---|
| 7y | Select the group before committing a window take. An unrelated direct request can otherwise expire silently. Keep navigation cancellation, shared runtime vocabulary, queue-glob coverage, corrected snapshot tests, asynchronous launch hold and isolated Vite caches. |
| 7z | Keep observed-model capacity, gate-derived preview, documented `file.stat` and Unreported on silent turns. Current permissions govern, so drop the withdrawn-door guard. Keep folder identity lookup for Copies. Fold relative stat presentation into File. |
| 8a | Keep the four first-use fixes and signed-in evidence. Drop the colour warning as the asset belongs elsewhere. |
| 8b | Keep concrete headings, keyed picker retry, harness checks, early metadata handling, default doors, percentage formatting, corrected wording and native-picker quit coverage. These have implementation or evidence. |

## 3. Console

Restore `daoris-host serve --seat console` under [D8](../decisions/D8.md). This explicit seat replaces
the desktop for that home. Share Host, Views and the press dispatcher. Support readable commands and
JSON lines for snapshots, watch, context, evidence, queries and each offered act. Accept paths in
place of native pickers. Return operation ids, receipts and refusal reasons. Leave stdin inactive
without the flag. Quit drains the host.

## 4. Component specification

Extend Page's atomic library and gallery together as each slice needs them. Share the base piece
when two surfaces need it. Add combobox, menu, tabs, treegrid, splitter, sheet, command palette,
setting row, account phases, usage meter, diff, output viewer and evidence timeline. Specify keyboard
navigation, focus restoration, IME, reduced motion, 28px compact controls and loading, empty, stale,
refused and retry states. Keep cool neutrals, blue actions, amber attention, labelled state marks,
English and Chinese catalogues and authored words as written.

## 5. Slices

Write failing Views model tests first throughout. Unit tests use in-memory stand-ins. Main-window
tests start the desktop only under `--e2e` or at a layer's end under `--all`. Only a person starts
the real run in slice 10. No suite starts it.

| Slice | What a person can do | Proof |
|---|---|---|
| 1 | Navigate, pin and find sessions | Replay, unread positions, take selection and narrow navigation |
| 2 | Read and edit scoped settings | Origin, inheritance, conflicting writes and reload refusal |
| 3 | Sign in and cast either provider | Scripted login, cancellation, account selection and unavailable models |
| 4 | Edit permissions and inspect history | Wildcard requests, stale receipts and grant reversal |
| 5 | Open, staff, split, wait and steer tasks | Cycles, partial staffing and subtree races |
| 6 | Inspect checks, fixes, landings and retrospectives | Candidate replacement, drift, referrals and cursor continuation |
| 7 | Inspect files, changes, plans, artifacts and previews | Missing evidence and changed checkouts |
| 8 | Run commands and inspect machine, costs and limits | Shutdown, missing readings and shared resets |
| 9 | Operate headlessly | The same journeys over console input, restart and replay |
| 10 | Complete a real repository change with a real provider from sign-in through another-family review and proven landing | The person-started layer-end check, both languages and themes |
