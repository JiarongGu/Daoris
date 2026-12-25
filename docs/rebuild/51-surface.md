# 51. Seeing and stepping into the agents' work from a session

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
 Ready   8 working · 2 queued    Accounts    Machine    Costs and limits
```

Keep the native caption, 280px sidebar and default centred 46rem reading column. General can widen it. Tables take the available
width. Both columns [can be resized and put away](93-desktop.md). The list goes to a drawer first, then the
right one covers the page under 660px. Keep selection, drafts, scroll anchors and
pane choice across visits.

**Sidebar.** One searchable list holds builders, helpers, readers and stopped sessions. Group by
attention, repository, role or named group. Pin, rename for display, mark unread or mute notifications.
Show the [task or conversation title](69-whole.md), latest unpinned words,
role and maker, project, state and time. A standalone session with no project
name shows its folder. Other folders remain in the tooltip. Follow Orca's
[thread row](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/components/activity/thread-list/activity-thread-row.tsx)
and [attention policy](https://github.com/stablyai/orca/blob/94436098b37/src/renderer/src/attention/agent-attention-policy.ts).
Views records local preferences and the last visible record position per session. A focused, visible
completion clears unread. Reading never resolves an ask. Ctrl+K finds sessions, tasks, settings,
offered commands and [every line on record](91-history.md).

**Home.** Outstanding decisions come first, earliest deadline first. Follow with a compact task tree across
all work, Dependencies and the two views from the foot of the list, **Machine** and **Costs and limits**.
Filter by title, repository, state, role or holder. Keep New session at hand.
The [team can set up a local project](65-origin.md) when a request calls for one.
This is why Home dropped its first-use checklist on 2026-12-19 ([ROADMAP S6](../../ROADMAP.md#s6-the-door-for-a-wish)).

**Start.** For a task, give the request in words. For a direct session, choose a folder or registered
repository, workspace or room, role, provider, model, effort
and automatic or pinned account. Preview through `config.explain@1` and driver cards. Automatic selection
is provisional until Runtime reserves the account. Session calls `session.start@1`. Open task calls Work's
`act.open@1`. For a registered repository the person's Start work press carries the start on that same opening.
Keep an opened task available if staffing fails. An ordinary request goes to the configured
[writer](64-initiative.md), who can enlist colleagues for parts of the request.

**Conversation.** Stream text, reported thoughts, compact tool sentences and expandable evidence.
Link helpers, questions, answers, task updates and delivery attempts in place. Distinguish requested,
resolved and observed tiers. Keep `session.context`, `say`, `interrupt`, `stop`, `resume`, `move`, `compact`, delivery
receipts and the queue. At a limit show exclusions, destination, reset and probe times. Send wakes
the wait. `session.limit` changes the order while waiting.

**Another model.** The menu of the conversation and the line under its box lead to one window that says who
may go on, what goes along and what happened before ([note 173](173-another-model.md)). Its press (`move`,
`session.move@1` with the session as subject) is open exactly when `Machine.Refusal` accepts the verb, as
for interrupt. Otherwise the window says what is in the way. Without a target the runtime picks the next different cast the role's `next` allows. A press can
[name one](194-directed-move.md) instead. The window does not judge candidates. The refusal distinguishes a role with no alternative from one whose alternatives are
unavailable. The conversation keeps one row per move. It says whether the agent handed over the work,
the person asked for another model, a usage limit was reached or the one before failed. While the next model has not started,
the header says whom it waits for. A failed preparation names the
reason for returning on the same row that showed the pending move. Each successful move shows
the maker and model the last turn reported before the move,
then, once the new run reports, the model that actually took over (cast names stand in only until a
report arrives).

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
| Results | Lead with what was handed back, written and changed. Fold what was only read and what actions answered. Open the evidence and the line it came from. |

An unavailable source says why. Changing panes leaves running work alone.

### The agents' work

**Board.** Show id, title, repository, role, holder, state, predecessor, outstanding waits, requirement
totals and destination. Expand in split order. Views folds the board from Work's facts.
Use the offered `claim`, `note`, `split`, `wait`, `pause`, `resume`, `redirect` and `stop` controls,
including ordered siblings and explicit subtree selection. Only `abandon` sends Work a status
change, with the displayed task revision.
Link each blocker and holding session. A task, even after return, also shows the project's
[guidance and the role's experience](61-learning.md), with the source and use of each version.
Add a lesson, replace it or withdraw it for subsequent assignments.

**Delivery.** Show checks in declaration order, scoped readings, actual family and fallback, verdicts,
findings, program output, fix attempts, candidate, checked tree, destination head and landing proof.
Follow Delivery facts and Copies returns through cleanup. Explain Ready to land and referrals with
paths. Offer reclaim, redirect or abandonment as Work permits. Respect the committed landing declaration.
Read earlier attempts through `act.record` and start a documents proposal through `act.retrospective`.

**Dependencies.** Keep Map's paged uses, users, coverage, unresolved candidates, sources, freshness
and corrections. Show the brief's affected repositories beside Start and the submission. Use
`act.read_dependencies`, `refresh_dependencies` and `correct_dependency`.

**[Machine](#commands-machine-and-usage-slice-8).** Extend Admission's live reading with holders, queued programs and sessions,
measured headroom, reservations and shortfalls. Show `copies.usage`, saves and pending cleanup.

**Costs and limits.** Aggregate final turn usage by day, repository, role, model and account. Show quota windows, overage
and reading age. Drivers report amounts and currency where the provider supplies them. Missing cost
stays unknown.

### Settings

One searchable editor shows scope, effective value, origin, override, reset and validation together.

- **General** holds language, theme, layout and notifications.
- **Accounts** registers the installed drivers. The provider signs the person in through its driver. Daoris
  never holds a credential. Support cancellation, identity and model discovery. Follow Orca's
  [Codex](https://github.com/stablyai/orca/blob/94436098b37/src/main/codex-accounts/login/codex-login-session.ts)
  and [Claude](https://github.com/stablyai/orca/blob/94436098b37/src/main/claude-accounts/sign-in/claude-login-session.ts)
  flows. Show the link or code on the sign-in card. Share phase, readiness, enabled order and usage with the accounts menu.
- **Roles** edits instructions, casts, fallback order, harness, environment, queues and compaction.
- **Permissions** edits door cells, declarations, answer time and grants. History follows asks through
  verdicts and revocation. Show outside constraints and sources.
- **Repositories and Plugins** are managed in Settings. Register an existing repository with its
  `repositoryFolder` in Settings or through the console. To let a role commission new work within a
  workspace, edit its [delegates](65-origin.md). Repository-authored edits enter ordinary work.

The [scoped editor](#scoped-settings-slice-2) reads the editable text and disk hash through
`config.read@1` and uses `config.write@1` with `replaces`. It keeps conflicting drafts and
distinguishes saved from in force. [Accounts and Roles](#accounts-and-roles-slice-3) and
[Permissions](#permissions-and-history-slice-4) use the same editor.

## 2. Keep, change and retire

Keep note 46's in-process Host, home lock, recovery, generated contract, ordered snapshots and changes,
independent status, keyed retries and exact ask receipts. Extend Views for new places and projections.
Home uses the session list, role suggestions and [paged task history](#delivery-evidence-slice-6).

| Carry | Disposition |
|---|---|
| 7y | Select the group before committing a window take. An unrelated direct request can otherwise expire silently. Keep navigation cancellation, shared runtime vocabulary, queue-glob coverage, corrected snapshot tests, asynchronous launch hold and isolated Vite caches. |
| 7z | Keep observed-model capacity, gate-derived preview, documented `file.stat` and Unreported on silent turns. Current permissions govern, so drop the withdrawn-door guard. Keep folder identity lookup for Copies. Fold relative stat presentation into File. |
| 8a | Keep the four first-use fixes and signed-in evidence. Drop the colour warning as the asset belongs elsewhere. |
| 8b | Keep concrete headings, keyed picker retry, harness checks, early metadata handling, default doors, percentage formatting, corrected wording and native-picker quit coverage. These have implementation or evidence. |

## 3. Console

Close the desktop and run `daoris-host serve --seat console` with the same `DAORIS_HOME`.
The Windows archive has it as `.\daoris-host.exe` beside the desktop. From a checkout use
`dotnet run --project src/Daoris.Drivers -- serve --seat console`.
Only this invocation opens standard input for presses ([D8](../decisions/D8.md)).
The [entry](../../src/Daoris.Host/ConsoleSeat.cs) judges a press once as root with every act.
The channel establishes the actor. No command names one.

The console has three limits ([D8](../decisions/D8.md)). It is root: the launch alone is its authority, the charter
allows that consumer every act and no rule the person sets can refuse or ask it, so goal 7 does not cover what an agent
there does. It takes turns with the window: a second host cannot take the home lock, so the window must be closed while
it runs and the person cannot look while an agent operates (goal 6). A change of seat stops all work, as the host is
stopped and started in the other seat. It is the test door and, for now, the seat a stand-in uses to start work; the
lasting way for an agent to open, staff and steer work is [Work's doors](../../src/Daoris.Work/Doors.json), reached
through the agent's own driver (ROADMAP's S6).

Both seats use the same [Host](46-thin-window.md#opening-and-quitting), including the
[per-home lock](../entries/orca-index.md#instance-and-profile-locks), drivers and recovery.
One [feed](../../src/Daoris.Host/WindowFeed.cs) connects either seat to Views and the
[press dispatcher](../../src/Daoris.Host/HostWindow.cs). There is no extra reader of the record
or permission cards. `quit`, Ctrl+C and end of input drain the host. Wait for exit before
switching seats. Exit 0 means a clean close, 1 a failure reported on standard error and
2 a usage error. The next seat replays the same sessions, choices, receipts and board.
As in the desktop, quitting drains live terminal programs and their output ends with the stream.

### At the terminal

Enter one command per line. Start with `help`. Use `language en` or `language zh-Hans`
for this terminal. The [catalogues](46-thin-window.md#the-page-contract) translate labels,
outcomes and refusals. Command names, identifiers and authored text stay as written.

```text
watch home
press home folder path="C:/work/garden"
press home preview role=builder
press home start role=builder folder="C:/work/garden" text="Explain the failing test"
open session/7
press session/7 select
context 7
evidence session/7 100
press session/7 inspect mode=file path=README.md
press session/7 send text="Show the change"
press session/7 move provider=grok effort=low
unwatch
quit
```

Use an existing folder, a configured role and the session id returned by Start. Wait for its
row before opening it. `open` prints a summary and `evidence` prints the full snapshot.
Both take a place and an optional tail count. Use `home`, `settings`, `session/<id>` or
`workspace` to restore the saved place. Omit the arguments to reread the current place. To name an anchor
or dependency pages, give the open fields as a JSON object after the command. Opening is a
read. Use `select` to save a place or `seen` with the displayed navigation position to mark it read.
For a manual unread mark, copy the full `seen` command from the session summary.
It carries the exact mark as a JSON number.

`watch` opens the same way and follows the latest open until `unwatch`. `status` lists
live asks even during replay. Use the displayed answer command with its exact take version.
The first scripted open, context or press waits for readiness or a live card. A watch
started during a recovery ask keeps the place, tail, pages and anchor. It sends the
snapshot when replay finishes. After Host replacement the watch reports the restart
and opens the place again on the new stream.

`press <row> <verb> [@version] [#operationId]` accepts string fields as `name=value`.
Double or single quotes keep spaces together. For lists, numbers, booleans and multiline text
use one JSON object in place of the fields. The folder command requires an absolute path
as text. Hal checks that the folder exists. A press prints its id and any record sequence,
outcome and reason. After a timeout or retryable refusal repeat the same press with its
original id, version and payload.
Omit the id for a new press. Reusing a bound id for a different action gives a refusal.
The `home impact` read checks existing bindings and leaves its own id free.
You can answer a permission card or run another command while waiting. Stop, Interrupt,
Resume and Move wait for Host to settle the run. Quit or end of input detaches these waits.
You can retrieve a committed result with the same press on the next seat. Ordinary calls
have a 30-second reply bound.

| Job | Commands and inputs |
|---|---|
| Sessions | Use the row's offered acts, including `send`, `interrupt`, `stop`, `resume`, `move` (hand over) and `compact`. `move` alone asks for the next in the role's order. With a `provider`, and a `model`, `effort` or `account` beside it, it [names who goes on](219-a-model-named-at-the-console.md). Press `pin`, `rename`, `mute` or `group` on that row. Use `press sessions groupBy text=role` for grouping. |
| Settings and permissions | `press settings read scope=machine permissionRole=builder`. Send `write` with the scope, original `hash` as `replaces`, `revision` and new `text`. For a row edit include `source` and a `path` array. Read receipts with `evidence settings`. |
| Accounts | `press accounts inspect` checks unread accounts. Give `login` or `refresh` a provider and account. Follow the prompt on the watch. For `cancel` include the displayed `operation`. Use `casting` with the scope and draft `value`. |
| Tasks | `press home open brief="Draft a two-sentence invitation for Saturday's book club"` starts work immediately. For a repository change use `press home open repository=lib brief="Fix the test" start=true`. Omit `start` to register the task and `claim` it later. Use the task row for notes, splits, waits, steering and retrospectives. Pass the shown task revision as `@version` for steering, abandonment, history and landing. |
| Checks and landings | `press home requirements repository=lib branch=next folder=C:/work/lib` previews checks. `evidence home` includes output and proof. Use `record` on the task with its repository and optional cursor. An offered `land` asks Work to resubmit through Delivery, which lands it once its checks pass even with `autoLand` false. A ready task's row names its hold. |
| Dependencies | `press home impact repository=lib text="Change the parser"` previews a brief. Press the offered refresh and correction verbs on Map rows. |
| Inspection and programs | Open the session before `inspect`. Give a relative `path` or `path=""` and a mode from `file`, `changes`, `committed`, `preview`, `save`, `plan`, `index`, `materials` or `artifact`. For an artifact use its sequence as the path. `press terminal/7 run text="git status"` starts a command. Address `input`, `eof` and `cancel` with its `operation`. |
| Machine and usage | `open {"place":"home","machine":true}` asks Host to sample the machine every two seconds until the next open. `press home disk` reads the disk once. `evidence home` includes completed turns, reported amounts and account limits. |

### JSON lines

Send one UTF-8 object per line. The `command` selects the route. Use the fields of
[OpenRequest, ContextRequest or PressRequest](../../src/Daoris.Views/Messages.cs) alongside
it. Both `open` and `evidence` return all rows. A JSON watch keeps its events in JSON.

```jsonl
{"command":"watch","place":"home"}
{"command":"press","row":"home","verb":"folder","payload":{"path":"C:/work/garden"}}
{"command":"press","row":"settings","verb":"read","operationId":"read-1","payload":{"scope":"machine"}}
{"command":"open","place":"session/7","tail":100}
{"command":"context","session":"7"}
{"command":"press","row":"ask/28","version":31,"verb":"answer","operationId":"answer-1","payload":{"answer":"once"}}
{"command":"unwatch"}
{"command":"quit"}
```

Each line gets one `reply` naming the command, with the Views result in `data` and the
`operationId` alongside it for presses. Read `data.refusal.words.key`, its arguments and
any `text` together. Replies can arrive out of order. Use a distinct `operationId` for
each concurrent press. A malformed command, including a JSON scalar, gets an `error`
reply and the next line still runs.
Watch messages have `event` in place of `reply`. A `status` replaces all cards by revision.
An `open` event supplies the replacement stream's snapshot. Within a stream, apply each
`change` in sequence after the snapshot, replacing rows by id and removing the listed ids.
Events can precede the reply that caused them. The [stream tests](../../tests/Daoris.Host.Tests/ConsoleTests.cs)
exercise this ordering, a live take, replay and switching seats with fake programs and a scripted driver.

## 4. Component specification

Extend Page's atomic library and gallery together as each slice needs them. Share the base piece
when two surfaces need it. Add combobox, menu, tabs, treegrid, splitter, sheet, command palette,
setting row, account phases, usage meter, diff, output viewer and evidence timeline. Specify keyboard
navigation, focus restoration, IME, reduced motion, 28px compact controls and loading, empty, stale,
refused and retry states. Keep cool neutrals, blue actions, amber attention, labelled state marks,
English and Chinese catalogues and authored words as written.

### Session navigation (slice 1)

Use the [navigation gallery entry](../../src/Daoris.Page/src/gallery/frames.ts) in all five frames.
It shows a pin, an unread reply, a muted session and earlier work. The [gallery check](../../src/Daoris.Page/src/gallery/interactions.ts)
uses the same sidebar and transcript as the desktop.

| Piece | Behaviour |
|---|---|
| Sidebar | Keep one list, 280px until the person resizes it. Where the page would lose its room it opens over the page with the page underneath inert. The caption button opens it at the current entry. Escape or pressing outside returns focus. Choosing a session closes the drawer and focuses its editor, or the line a search result led to. New session focuses the brief. |
| Search | Ctrl+K opens the [search panel](91-history.md) over any place, including from a draft, and closes it again. Match every word across the displayed name, last words, folder, repository, role, cast (including effort and missing provider) and translated status, plus the original brief, workspace and group. Up and Down move among results while the focus stays in the field. Enter visits the one marked. Ignore composing keys and keep held Enter from activating the destination. Escape closes the panel and returns the focus. |
| Work and commands | The same field finds tasks by title and id, role preview and origins, scoped settings, Start controls and the open session's offered commands. Expand the task on Home or focus the control. The person still presses it. When a card covers the draft, hide its commands here too. |
| Groups | Pinned leads the visible groups. The archive starts collapsed and follows them. Archived sessions with a live ask move to Needs you until answered. An idle conversation stays in the archive. Each session appears once, newest activity first within a group. A live ask brings an unpinned session to Needs you in the attention grouping. A writer waiting for a task or an answer from another agent stays in Active with the team wait visible. A raw folder stands for a missing repository. Unnamed sessions share Ungrouped. Group headings collapse their rows. A group draws its first 30 rows and the open one, then more on request. |
| Row options | A labelled button beside the title opens the controls by pointer or keyboard. Escape closes them. Clear and save a name to remove it. A display name leaves the brief intact. Archive and Unarchive preserve pin, group and reading position. Muting removes the session from the caption's live unread count. Its unread mark and outstanding asks stay visible. |
| States | Show replay until the first list, keep the last picture during recovery, distinguish no matches from no sessions and keep the existing refusal, retry and discard controls. Use Field and Choice, Button at the compact size and Box treatments. Reduced motion uses the existing zero duration. |
| Quiet work | After ten minutes (`ViewService.QuietAfter`) without signs of progress, a session starting or working with no outstanding act, helper, question, limit, exit or room wait shows “No recent progress”. The session time points to its last progress. Usage and context readings do not reset the clock. The session stays active with its usual commands and its task shows the same reason. Fresh progress clears the notice. Ending a session clears it too. |

Take the row's last words, metadata, grouping and on-screen reading from
[Orca](../entries/orca-index.md#sessions-feeds-and-in-chat-switching). Keep the options visible
to keyboard users. Daoris follows sessions across copies, so each session owns its preferences and
its own unread position. A helper remains a session in its own right.

**The watch on quiet work.** [Views](../../src/Daoris.Views/ViewService.cs) sets one timer on the window's time provider for the earliest account reset or session that would turn quiet. It refreshes any due account readings and marks quiet rows changed, so an open window, a console `watch` and a session's task hear of it without a new message or a refresh. It writes nothing and starts no process. The time comes from the record, so a restarted window shows the same silence at once. The console prints the time of the last progress after the words.

**Replay.** Either seat publishes keyed `window.navigation@1` facts through the same press
dispatcher. [Views](../../src/Daoris.Views/Navigation.cs) folds them in the same watch as session facts.
Record each changed preference separately. Preserve the header's time and evidence and the list's
activity order. The first `OPEN workspace` restores the selected place, initially Home. Record the
new place only after the newest open succeeds, even when Home supersedes the initial replay.
Use the [caption arrows](87-return.md) or Alt+Left and Alt+Right to revisit places within this window.
Within a visit to the desktop, keep each draft and
the first visible row and offset when leaving a conversation. Extend a returning tail through that
row if necessary. Restart restores the place, preferences and read positions from the local record.

**Unread.** A turn ending, close, wait for the person or terminal state supplies a completion
position. At the foot of a focused, visible transcript, report the displayed session position.
Ignore hidden, covered and replaying views. Coalesce streamed fragments. Reading can only advance
through the reported position, even when a room reading has advanced the header version. A manual
mark survives a late read of the old picture. Mark read or a fresh visit can clear that exact mark.
While a report is in flight, retain the newest reading for that session and send it when the reply
arrives. Retry a transient failure under the same key until the watch confirms it, a newer reading
supersedes it or the person discards it. Show the failure and recovery controls outside row options.
No read spends a permission receipt.

### Scoped settings (slice 2)

Open Settings at the foot of the sidebar. The [gallery](../../src/Daoris.Page/src/gallery/frames.ts)
shows `settings`, `settings-conflict` and `settings-rejected` in all five frames. The
[gallery check](../../src/Daoris.Page/src/gallery/interactions.ts) exercises keyboard scope changes, IME,
focus restoration and finding a value beneath an override.

| Piece | Behaviour |
|---|---|
| Search | Search settings and Ctrl+K use the same [rows](../../src/Daoris.Page/src/core/settings.ts) in the selected scope. Match every word across name, group, value, origin and earlier values. Try `@modified`, Language or 语言. Escape clears the field. Show No matches for an empty result. Ctrl+K opens and focuses the selected row. |
| Scope tabs | Person is the machine file. Workspace, Repository and Room offer known names and a field for a new scope. Choose a workspace for a repository or room, including one with only grants. A registered repository supplies its workspace by default. A refused switch keeps the previous selection for refresh. Left and Right wrap. Home and End jump to the ends. Tab enters the panel. Ignore composing keys. |
| Setting row | Show the effective value and the files and paths behind it. Distinguish overrides, removals, ignored grants, unions and independent outside rules. A blue edge and Modified mark a key in the selected file, even when another source wins. Outside files are read only. Edit, Add here or Override starts a draft. Reset stages removal from this file. |
| General | Use Choice for language, theme, column width and notifications under Person. Apply the values in force to the whole window. Notifications cover the count in the title bar and the reminder outside the window. Turning them off keeps unread marks and live asks visible. |
| JSON and saves | Edit a scoped value as JSON or use Edit file to add keys and repair refused values. Show the source of each excluded outside reference and plugin rule. Change them in their source files. A repository scope's `repositoryFolder`, `mainLine` and `workspace` are ordinary keys: saving a new scope that names a folder registers the repository. Fix unparseable JSON there too, since the editor cannot separate protected values. Keep line breaks in Field. Save and Discard restore focus to the originating row or file button. Keep the draft across navigation. Show permission cards above the editor. |
| Loading and recovery | Keep the last reading while loading. Show the service's reason on refusal. A reload refusal keeps the last good values. A conflicting save shows the editable disk text beside the draft. Only an explicit choice changes its base within the same revision. A changed revision requires a fresh draft. Distinguish saved on disk from saved and loaded. Keep failed session switches visible until resolved. Retry an uncertain save under its original operation id. |

[Configuration](39-configuration.md#the-settings) supplies the scope choices, effective values and
contributions. [Views](../../src/Daoris.Views/SettingsView.cs) passes Configuration's resolved settings
through the generated contract, omitting the duplicate winner and separating protected text.
The [editor](../../src/Daoris.Page/src/core/settings.ts) keeps the draft through watch updates
and refreshes the last accepted scope after each settled save, including refusals that leave the
revision unchanged. [SettingsEdit](../../src/Daoris.Views/SettingsEdit.cs) assembles row edits
against the draft's original text, retaining exact numbers in unrelated schemas. Only
Configuration reads or writes settings files. Repository declarations stay in ordinary work.

### Accounts and roles (slice 3)

Settings and the foot of the list share [one account row](../../src/Daoris.Views/Accounts.cs) on every
open. Views joins the drivers' current readings with replay and live `account.usage` from each
session by provider and [prepared account fingerprint](44-limits.md#which-account-runs), including sessions
outside the list. The row wakes at a reported login expiry or quota reset. Each driver says whether
its quota blocks use. Configuration resolves the account environment at the selected scope and role.
Runtime supplies each home's own model names and whether it can connect. It judges the primary
and fallbacks for both saved roles and drafts against [the launch candidates](44-limits.md#which-account-runs).
Only Roles needs the combined model list with reasons for unavailable choices. On the same provider,
an omitted fallback account inherits the primary pin. A new reading affects subsequent
choices, leaving [prepared attempts](44-limits.md#which-account-runs) intact.

| Piece | Behaviour |
|---|---|
| Accounts | Person lists the installed drivers even before the first account. Add a name, [where it runs](102-execution.md) if the computer has another system, a dedicated home and tool search path. Enable, disable, remove or move an account earlier or later. Save the ordered list with the scoped editor. Show the configured position, identity, readiness, available model ids and last check. A missing driver or home explains the disabled actions. |
| Account phases | Opening Accounts, Roles or the menu checks unread accounts. Distinguish Not checked, Signed out, Signing in, Signed in, Expired and Limited in words. Sign in shows the provider's selectable link and optional code. Offer the code as its own choice where the driver has one. If the page has to come back to a program at a site, take the address of a last page that did not open. Cancel addresses just that attempt. Refresh checks without signing in. A reported sign-out stands. Expiry requires a provider report or a reached login deadline. |
| Usage meter | Give each reported window its own label, status, value and accessible meter. Keep Codex used percent and Claude utilization in their respective forms. Show overage, reset and reading time when present. Without a value or a reading hatch the bar and show Unreported. After the reset keep the last figure in grey and say that nothing was read since. Never combine allowances or infer a price. |
| Account menu | Open from the foot of the list by click, Enter or an arrow. Focus Manage accounts, then offer Refresh for each enabled account alongside its summary. Up and Down wrap among available commands. Home and End jump. Escape closes and returns focus to the button. Leaving the menu closes it. Ignore composing keys. |
| Roles | Choose defaults or a named role at the selected scope. Edit provider, automatic or pinned account, model and effort together. Save requires a provider and an explicit model for every entry, even if the driver has a default. Show the reason Save is disabled alongside any account problem. List whole fallback casts in order with compact Add, Earlier, Later and Remove actions. Keep an unavailable selection visible alongside the reason. When discovery is incomplete, label it and accept an explicit model. Tab through native choices and fields. Save or discard returns focus to the panel button. |

Take the provider-owned browser flow and cancellable prompt from
[Orca](../entries/orca-index.md#accounts-sign-in-limits-and-switching). Use the
[Codex app-server](45-codex-driver.md#account-access) completion and
[Claude CLI](42-claude-driver.md#account-access) exit so Daoris never reads a credential file.
[The account book](145-accounts.md) bounds sign-in at ten minutes and a check at one.
If login completes but the identity reply is lost, recheck status alone for up to 15 seconds.
After authentication, a cancellation, timeout or failed discovery shows the new identity when known
and the reason the check stopped. Drop the previous models and withhold readiness and casting until
refresh succeeds. A failed check before any new evidence keeps the prior reading with its age.
Changing the account's environment or removing it retires its operation. Closing drains these programs
through [Admission](50-admission.md) with the other local work.

The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) includes `settings-accounts`,
`settings-roles` and `account-menu`. Its [interaction checks](../../src/Daoris.Page/src/gallery/interactions.ts)
exercise menu focus and check the saved model on the primary and its fallback before and after changing the pin.
The offline gallery scripts Runtime replies for those edits and for clearing and restoring a
fallback model. It checks Save and the explanation. Host asks Runtime to judge conflicting pins.
[Views](../../tests/Daoris.Views.Tests/AccountsTests.cs), [Host](../../tests/Daoris.Host.Tests/AccountsTests.cs)
and [Desktop](../../tests/Daoris.Desktop.Tests/AccountTests.cs) use scripted replies and the stub program.

### Permissions and history (slice 4)

Open Permissions from Settings or Ctrl+K. Use the [scope tabs](#scoped-settings-slice-2) for Person,
Workspace, Repository or Room. Choose session defaults, an existing role or enter a new role name.
Opening a name previews inheritance. Saving creates the override. Keep live requests above the editor.

| Piece | Behaviour |
|---|---|
| Door rules | Show the declaration, its source, the effective cell and the gate's verdict separately. Edit opens the local Allow, Ask or Deny choice even when another rule decides. Reset removes the local cell. Show the answer time in seconds. A new wait applies to future asks. |
| Declaration | Add a name or edit the declaration shared by roles in this scope. Enter the request kind or glob, type, description and optional JSON input schema. Use an own rule for a class of native acts. Reset reveals the wider declaration. Keep outside constraints and sources read only. |
| Explain request | Enter a kind and press Enter or Explain request. Show the returned kind, verdict and each deciding rule with its source. Identify charter rules, full harness, missing allows and restricted refusals. A tool has a concrete publication even under a wildcard. For a native glob, enter a sample kind. |
| Standing grants | Open the companion file at the same scope and workspace. Choose a named role. Show each saved declaration even when ignored or superseded. Grant the current declaration or revoke the saved one. Confirm the scope and declaration in the draft before saving. The next request uses the rules installed for its session. |
| Permission history | Show the latest fifty receipts across roles and scopes. Earlier extends the list. Search by card, translated action, kind, role, session, input or outcome. Expand a receipt for the request, author and answer time, choice, verdict or card ending, grant and deadline. Show each session that retains a removed grant and the reason. Once the last releases it, keep the revoked door, record number and time beside the original result. |
| Keyboard and recovery | Use the shared compact buttons and native fields. Skip composing Enter. Focus the draft on edit and restore the originating control or row on return. Keep the last picture during refresh. Show empty, no matches, the service's refusal or the keyed retry as in scoped settings. A changed revision keeps the draft visible and requires review of the new rules before a fresh edit. |

[Configuration](39-configuration.md#the-settings) supplies the same gate explanation for the scoped
read and role preview. A request containing wildcard characters goes to the gate as entered. The
window never expands it. Permissions, All, Roles and Edit file use the same draft with the
displayed revision and disk hash. This applies the [Orca revision check](../entries/orca-index.md#permissions-asks-and-approvals)
to edits across scopes. Daoris keeps its own gate and scoped standing approvals.
Views keeps exact schema numbers through edits and joins [grant evidence](39-configuration.md#what-the-record-shows)
to the existing [receipts](46-thin-window.md#permission-answers). Home, sessions and permission
history all take their receipts in ending order from the [store](../../src/Daoris.Page/src/core/store.ts).

The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) shows `settings-permissions`,
`settings-grants` and `settings-history` in all five frames. The [interaction check](../../src/Daoris.Page/src/gallery/interactions.ts)
opens an asking cell under an outside denial, checks the read-only source and focus return, and
opens the saved grant for revocation.

### Task controls (slice 5)

From Home choose **New task**. Write the request and, if useful, add one or more
[files](103-materials.md) of any kind. Each appears by name and can be removed. Choose
**Start work**. The [ordinary request](57-renewal.md) starts immediately. The task row
shows the result, who wrote it, who read it and the judgement. The writer's last turn and the
reader's report give the models and effort shown beside their sessions. An unreported value stays
unreported even when the person asked for a specific model or effort. Expand **Task settings (optional)**
to name a title, workspace, repository or role. Role suggestions come from the loaded settings.
The task shows each supplied file and its current version. Select a file of the same name
when changing direction to replace it. The result can be downloaded as plain text.

For a change to a repository, select or name the registered repository. An omitted role uses
`builder` there and `writer` for ordinary work. Both role settings can be changed.
The folder and line come from its registration in Settings. Preview the role in the task's scope.
Preview requirements calls Work's `act.requirements@1`. Copies reads the committed destination
and Delivery expands each declared reading. Changing the destination hides the old preview.
If a request failed and can be retried, keep Retry and Discard beside the original repository,
folder and branch. A new destination can be previewed independently.
Delivery reads the declaration again when checking a submission.

| Piece | Behaviour |
|---|---|
| Start work | An ordinary request starts on open. For a repository, Open task leaves the task ready. [Start work](64-initiative.md) opens and starts it in one request. The window selects the new task unless the person has moved on. The board shows who takes the work or why it could not start. |
| Treegrid | Follow Work's root and split order. Keep the ancestors of each match. [The filter and quick search](67-recall.md) share the same task fields, including the request, materials, current result and visible notes alongside the title, workspace, repository, state, role and holder. Up and Down move by visible row, Home and End go to the ends. Left collapses children or visits the parent. Right expands or enters the first child. Enter toggles details. Tab reaches links and compact actions. Leave composing keys and field navigation alone. Use the shared reduced-motion timing. |
| Links | Show the destination, checks passed and total, predecessor, holder and resolved cast. Follow a blocker to its task, decision or session. Ctrl+K and the session's board link reveal the row even under a collapsed parent or filter. A released session retains its task link. A failed start keeps its explanation beside the role. |
| Split and wait | Add or remove children in the desired order. Choose independent or ordered siblings. Each child may also wait for existing tasks. A cyclic split keeps the whole draft and creates no children. For an existing task select named waits or leave the list empty for all direct children. A wake removes the satisfied blockers. |
| Steer | Choose Pause, Resume, Stop task or Update request. Stop task carries its own label because a session's Stop only ends that session, which for a writer releases the task. Review the effect and choose one task or the subtree with the affected count before Confirm. Escape cancels and returns focus. A changed tree invalidates the preview. A race leaves the winning notes and the current state visible. Choose Update request again to refresh the preview while keeping the words and scope. |
| Recovery | During replay and refresh keep the last picture. Distinguish an empty board, no matches, a pending act, a refusal and an uncertain reply. Retry with the original operation id. Keep the draft on refusal. |

The [board](../../src/Packages/Daoris.Work.Facts/Controls.cs) supplies available acts and the same wait targets
Work accepts for a split or a named wait. It shows when helpers still hold the checkout.
Views links unanswered cards and uses the [session header](../../src/Daoris.Views/SessionHeader.cs)
for the holder's wait, including exit and capacity updates between task facts.
The [overview](122-overview-beside.md), session plan and history use the
same wait labels and links from Work. The board and plan follow changes while a session is
quiet. History shows the waits recorded at each change, even after the task wakes.
Apply the [revision check](../entries/orca-index.md#permissions-asks-and-approvals) to the selected
tree in Work. Its ordered facts already supply both the revision and the result. The
[steering rules](49-layer-5.md#splits-waits-and-steering) explain how an interrupted writer restarts.

The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) shows `board`, `task-open`, `task-split`
and `task-steer`. Its [checks](../../src/Daoris.Page/src/gallery/interactions.ts) exercise keyboard
selection, focus return, a blocker link, a changed destination, a refused split and a competing steer.

### Delivery evidence (slice 6)

Open a task to see the candidate under review, the latest attempt to land it and the three
most recent notes. Expand **Task history** to follow the work from its opening. Keep program
output and authored findings as written. Translate the states, evidence labels and actions.

| Piece | Behaviour |
|---|---|
| Candidate and requirements | Show the commit, tree, destination head and declared landing command even when disabled. Delivery identifies a prepared merge. Label carried results with the source tree and reason in both the task and its history. Expand a requirement for the exact commit and tree it judged, command or reading scope, state, round and reason. A reading links to the reader and shows verdict, findings, patch, revision and actual provider, model, family, effort and fallback. |
| Drift and fixes | Work retires the old checks when work resumes or Delivery replaces the candidate. Keep the previous tree marked replaced. Mark earlier evidence in history by the candidate's sequence, even when a tree recurs. A fix names the requirements Delivery returned, or a landing problem. Follow the writer session and compare the original and submitted commits and trees. |
| Output viewer | Distinguish an empty log from a check without output. Preserve whitespace and wrap long lines within a bounded, labelled region. Tab into the output to scroll with the keyboard or select text for copying. |
| Landing | Expand the latest attempt for the destination, candidate, head, checked tree, paths, diagnostic and proof by ancestry or equivalent content. Keep waits, stops and referrals visible. On a held ready task, request another submission through Work. A changed revision or tip stops the request. Delivery reads the committed policy again and alone starts Land. A missing command or disabled landing leaves an explanation. |
| Evidence timeline | Opening the fold asks Records for one page in admission order. Show the time, sequence and claim beside each change. Continue with the returned cursor even after an empty page. Previous uses saved cursors and the original first page. New activity marks the page until Refresh starts a new query. Keep the last page during a read or refusal. Retry the same request independently of task controls. Keep focus on the paging group while buttons change. |
| Retrospective | On a settled task supply a title and role for a retrospective. Follow the proposal as an ordinary task with its own staffing and evidence. Link back to the source task. |
| Affected repositories | Beside Start and the task opening controls, show Map's affected repositories and coverage for the draft brief. Update on edits and Map changes. On the task distinguish the recorded selection and coverage from current matches. Expand an edge for the consumer and provider locations, commits, blobs, freshness and corrections. Page through edges and locations. Views supplies the same coverage labels for the draft, repository, recorded task and live matches. A failed refresh shows the diagnostic even when the last completed scan still provides evidence. |

The [timeline and output viewer](../../src/Daoris.Page/src/atoms/timeline.tsx) use the shared
compact layout, with no animation or keyboard shortcuts of their own. The task keeps tree
navigation outside the controls. Use [expandable evidence](../entries/orca-index.md#sessions-feeds-and-in-chat-switching)
to keep the task summary short. The [record reader](49-layer-5.md#reading-the-record) already
fixes the upper boundary and supplies both the current and next cursors. On each successful
page read, Host records the visit with the window's navigation edits. Views alone folds the visits
into a cursor trail and restores it on restart. It gives Page the current and previous addresses,
page size and original task revision. Page pairs each reply with its matching visit before
enabling navigation. Opening history reads the saved page again through Records. If the watch
advances but the reply is lost, Discard rereads the saved page while history is open. Retry
keeps the original operation and cursor. Previous can reach the original first page even if new
events arrived while the window was closed. Refresh starts a new trail.

The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) includes `task-output`, `task-timeline`,
`task-landing` and `task-proposal`. Exercise output focus, Map evidence, history controls and
proposal links in [interactions](../../src/Daoris.Page/src/gallery/interactions.ts).

### Session inspection (slice 7)

Use **Results & files** or Ctrl+Shift+E in a session or a task. One [desk](../../src/Daoris.Page/src/organisms/inspector.tsx)
opens on the right. Choose Results, Materials, Files, Changes, Plan or Terminal with the same tabs as
Settings. A task has the first two. [The desk](90-results-desk.md) says how each is read, compared and taken. Switching sessions remembers the choice and path for each visit in this window.
Opening a path keeps focus in the pane. Escape anywhere in the window, the close button
or the shortcut closes it. Return to the control that held focus
before the shortcut, falling back to that button. Ignore composing keys and held shortcuts.

| Piece | Behaviour |
|---|---|
| [Column](../../src/Daoris.Page/src/atoms/pane.tsx) | Start at 400px. Drag the separator or use Left and Right in 16px steps. Home and End reach the 300px minimum and the available maximum. Move the sidebar into its drawer first. Under 660px of window, cover the session with a sheet. Focus the selected tab, wrap Tab inside the sheet and dismiss on the backdrop. Keep the composer mounted with its draft, queue and transcript anchor. It slides, and stands still with reduced motion. |
| Files | Open a folder, move up, enter a relative path or follow an action's path and line. Show the snapshot time, modification time and byte count. Distinguish an empty folder, empty file, absent line, missing source, link and unsupported format. |
| [Diff](../../src/Daoris.Page/src/atoms/diff.tsx) | Choose all changes or committed only. Show the base, candidate, destination and its head when known. Mark untracked paths. Open a path for the unified patch or go to its file. Preserve hunk headers, whitespace and addition and deletion signs. Step through the changes and open the file at the line in view. Pick a run of lines by dragging over their numbers or with Shift and the arrows, add or remove others with Ctrl, then copy them. When Send is available, send its path and text as one message. Keep any draft. |
| Plan | Put the session brief beside the task and its children in split order. Show waits and link to the board. Display the latest reported steps in order, with their states. Say when none were reported. |
| Results | Gather what came up more than once under one name, with its newest time. Lead with hand-backs, written files and patches. Open a result by its recorded sequence or a file by its location. Distinguish a failed save from a result that has since disappeared. |
| [Document](../../src/Daoris.Page/src/atoms/document.tsx) | Lay out Markdown, tables, code, static single-page HTML in a sandbox, SVG, and PNG, JPEG, WebP and GIF up to 2 MiB. Any text can be read as it was written. Show longer HTML as source. Follow an HTTP or HTTPS link in the system browser. |

[Copies](49-layer-5.md#copies) supplies snapshots on demand. Show loading while changing pages.
Keep focus on the paging controls and use saved offsets for Previous. Both directions keep
the query stamp after a refusal. Refresh starts over. Check the source version on continuation
and on window focus. Replace missing or changed evidence with an explanation
and offer a fresh read. Warn when a file is newer than the session's recorded read or when
the session has advanced. Ignore replies for a pane or session that has since closed.

The [runtime](41-runtime.md) supplies reports even outside the displayed transcript tail.
Views reads only the requested projection. A plan follows the reported steps and every
displayed task revision, even when only a child changes. Walk its snapshot outside the watch
lock. Show 50 artifacts per page with short excerpts. Open recorded text in pages of
up to 65,536 UTF-16 units and retained files [on the window's own lease](49-layer-5.md#copies) against the recorded blob ID.
A changed index requires
a fresh first page. The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) includes
`inspect-file`, `inspect-changes`, `inspect-plan`, `inspect-artifacts`, `inspect-materials`, `inspect-preview`
and `inspect-changed`. Exercise the sheet, splitter, draft, selection and focus in
[interactions](../../src/Daoris.Page/src/gallery/interactions.ts).

### Commands, machine and usage (slice 8)

Choose Terminal in Inspect. The foot of the list opens Machine or Costs and limits on Home and
focuses the corresponding button. The two Home buttons also switch or collapse the section.
Follow the pane's keyboard and focus rules. Keep output and amounts selectable and avoid
animated scrolling. A fresh stream replaces readings and clears terminal output.

| Piece | Behaviour |
|---|---|
| [Terminal](../../src/Daoris.Page/src/molecules/terminal.tsx) | Show the session folder. Enter or Run submits the draft in a live writable session. A single program uses the same argument parsing as checks. A script, including a multiline draft, goes intact to the session system's shell. Show the actual invocation on the permission card and terminal. Explain unfinished quotes and missing programs. Keep the draft across tabs. Show permission, queue, start, running, refused, stopped, timed out, failed or exited with the code. Stop remains available from the permission wait through execution. |
| [Output viewer](../../src/Daoris.Page/src/atoms/timeline.tsx) | Share the scrollable, focusable text region with task output. Join standard output and error as chunks arrive. Preserve line breaks. Follow the end while the reader stays there. Label truncation beyond the latest 65,536 UTF-16 units. Send a line with Enter or Send line, or close input. Ignore composing and repeated Enter. Leaving the pane keeps the command running. |
| [Machine](../../src/Daoris.Page/src/organisms/monitor.tsx) | While open, Host takes another sample two seconds after each reading. Show time, available and total memory, idle and total processors, remaining capacity, estimates, outstanding reservations, waits and holders. Match live groups to program trees. Include process id, start, end and status for live programs and the last fifty exits. Show missing, loading, empty and failed readings explicitly. Read copy bytes, budget, saves and pending cleanup separately on opening and Refresh to avoid walking the copies on every sample. |
| [Usage meter](../../src/Daoris.Page/src/molecules/account.tsx) | Reuse the account meter in Settings, the status menu and Costs and limits. Name the provider, account and quota window. Include the exact reading time and age. Show each shared reset once per provider and instant. List the affected windows once per account identity, even when two logins have the same display name. Only driver readings supply meters. Show a limited turn and its time separately, even when there is no reading. A fresh reading can update readiness while the outcome remains until a successful yield on that account. Keep independent session reports separate from configured homes. Without a value hatch the bar and show Unreported. Distinguish a reported zero and an absent reset. |
| [Completed turns](../../src/Daoris.Views/TurnUsage.cs) | Show what the [ledger](145-accounts.md#what-the-turns-used) counted. Sum final reported token counts by UTC completion day, repository, role, observed model and [account scope](44-limits.md#moving-and-measuring). A rename keeps the total under the latest observed name. Mark partial groups. Expand for the session, turn, observation time and individual amounts. A missing time, token count or cost reads Unreported. Provider totals can span turns, so retain each amount and currency without summing, converting or pricing tokens. |

[Runtime](../../src/Daoris.Runtime/TerminalCommand.cs) sends the command and folder through the
session's Run permission once, then requests an admitted program where the session's account lives.
[An interactive command has no fixed lifetime](210-a-moment-of-trouble.md). Checks and other budgeted programs keep their own limits.
Accepting EOF immediately removes the input and EOF controls. Stop
remains available while previously accepted lines drain into the program.
Stop the Hal group before returning a session's copy or closing the host.
Keep accepted command keys for the seat's lifetime because a lost reply can be retried after
a different command or a new stream. Record version 29 added the provider amount and currency
to usage and permitted missing token counts ([note 36](36-microkernel.md#store-compatibility)). Older builds over a purged store are unsupported.

The [gallery](../../src/Daoris.Page/src/gallery/frames.ts) includes `inspect-terminal`,
`machine` and `usage` in all five frames. Its [checks](../../src/Daoris.Page/src/gallery/interactions.ts)
cover output focus, input across tabs, disk refresh and a shared reset beside a missing
reading. [Host tests](../../tests/Daoris.Host.Tests/TerminalTests.cs) use the fake clock and
program door to exercise asks, retries, both streams, admission, exit and shutdown.

## 5. Slices

Write failing Views model tests first throughout. Unit tests use in-memory stand-ins. Main-window
tests start the desktop only under `--e2e` or at a layer's end under `--all`. Only a person starts
the real run in slice 10. No suite starts it.

| Slice | What a person can do | Proof |
|---|---|---|
| 1 | Navigate, pin and find sessions | Replay, unread positions, take selection and narrow navigation |
| 2 | Read and edit scoped settings | Origin, inheritance, conflicting writes and reload refusal |
| 3 | Sign in and cast either provider | Scripted login, cancellation, account selection and unavailable models |
| 4 | [Edit permissions and inspect history](#permissions-and-history-slice-4) | Wildcard requests, stale receipts and grant reversal |
| 5 | [Open, staff, split, wait and steer tasks](#task-controls-slice-5) | Cycles, partial staffing and subtree races |
| 6 | [Inspect checks, fixes, landings and retrospectives](#delivery-evidence-slice-6) | Candidate replacement, drift, referrals and cursor continuation |
| 7 | [Inspect results, materials, files, changes and plans](#session-inspection-slice-7) | Missing evidence and changed checkouts |
| 8 | [Run commands and inspect machine, costs and limits](#commands-machine-and-usage-slice-8) | Shutdown, missing readings and shared resets |
| 9 | [Operate headlessly](#3-console) | The same journeys over console input, restart and replay |
| 10 | Complete a real repository change with a real provider from sign-in through another-family review and proven landing | The person-started layer-end check, both languages and themes |

## 6. What the window is

The window shows, translates and sends presses; it judges nothing. Its places are Home (what waits on you, the machine
and the composer) and Settings (General, Accounts, Roles, and Permissions with its History); Repositories and Plugins
have no pages ([Settings](#settings)). The sessions stand in the side list and each opens its own page.

A views service folds the layers' facts into rows. Each carries its id, kind and version, its words as catalogue keys
with arguments (authored text as written), its judged state with what it waits on, since when and its deadline, the
acts it offers, its evidence (how it is known, as of when, the tier that ran) and its children in served order. One
stream sends a snapshot and then changed rows. A press is a row, a verb and a payload, answered by a new row or a
refusal with its words; the host records the [seat](53-press-seat.md) it came through. The page's types are generated
from the .NET records, so no parity test exists, and the page's
layer check holds that no page file judges a state, a wait or an act. The [thin window](46-thin-window.md) ran on
layers 0-4 before layer 5 ([D32](../decisions/D32.md)); this note completes the surface and shares the window's presses
with the [console](#3-console).
