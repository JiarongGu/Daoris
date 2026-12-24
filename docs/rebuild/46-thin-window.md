# 46. The thin window (D32)

| Message | Sender and result | What orders it | What survives host replacement |
|---|---|---|---|
| `OPEN` | Page first requests `workspace` to restore the place. It opens `settings`, Home with dependency pages by row id or `session/<id>` with a tail and optional anchor. It names the stream and sequence it holds. Host returns status and a snapshot or refusal. The snapshot is the whole place, or only the rows and removed ids after that sequence. | One lock orders opens, folds and paints. Only the newest page request can install a reply. | The page keeps its requested place, pages, tail and reading anchor. On Ready it opens them once. |
| `CHANGE` | Host sends whole rows to upsert and a list of ids to remove. | Within one stream, snapshots and changes share a consecutive sequence starting at 1. | The last complete picture stays frozen until the new snapshot. Discard the old stream's buffered changes. |
| `STATUS` | Host sends readiness, all live asks and restart notices. | A rising revision independent of the watch orders whole replacements, including the status in an open reply. | The feed keeps its revision and last eight notices. The page remembers dismissals. The stream number advances and cards must be taken afresh. |
| `PRESS` | Page sends a row, version, verb, payload and operation id. Host returns a result or refusal. | [Presses](#presses) defines retries. An answer names the displayed take. A task steer names the previewed subtree revision. | Drafts, the folder dialog, pending operations and recorded endings survive. A retry of a card answer still names the original take. |
| `CONTEXT` | Page requests the selected session's current model window from the runtime. | Each expansion reads the runtime fold at the time of the call. | The record rebuilds the window. Reopen the disclosure to read it again. |

## Opening and quitting

[D7](../decisions/D7.md) keeps a single process. The [Windows shell](../../src/Daoris.Desktop/Program.cs)
runs Shenora and embeds the React page. [Desktop](../../src/Daoris.Desktop/ViewsModule.cs) maps the three
routes and emits the two events. The [console](51-surface.md#3-console) uses the same
[feed](../../src/Daoris.Host/WindowFeed.cs) in its own process when the desktop is closed.
[Host](../../src/Daoris.Host/HostRuntime.cs) runs the services,
so the [host tests](../../tests/Daoris.Host.Tests/HostFixture.cs) can use SQLite, fake programs and a
controlled clock. Either seat starts with the same [extensions](../../src/Daoris.Drivers/Installed.cs): [Codex](45-codex-driver.md),
[Claude](42-claude-driver.md), [Grok](74-grok.md), the [programs described for ACP](120-acp-programs.md) and the plugin format. Those a person
installed join them. Host adds [measured admission](50-admission.md), a five-second
ending bound, thirty-second service leases (ten minutes for Copies, Map, Delivery and Plugins and twenty for Work) and a 100 ms retry. The [answer time](39-configuration.md#asks-and-always)
defaults to five minutes.

1. [The Windows platform](../../src/Daoris.Hal.Windows/WindowsPlatform.cs) resolves the home from `DAORIS_HOME`, defaulting to
   `Daoris-Rebuild` under local application data. It determines activation, webview storage
   and window state. A second desktop launch activates the first window. A console and
   a desktop or two consoles contend for the same home lock. Following
   [Orca's profile lock](../entries/orca-index.md#instance-and-profile-locks), hold `host.lock`
   before opening `record.db` and across the gap between stores.
2. **Store compatibility.** The record's versions and the purge rule are [note 36's](36-microkernel.md#store-compatibility).
3. Attach [the charter members](39-configuration.md#rules-and-the-charter) in order. The runtime
   claims and renews outstanding receipts before registering drivers. Its write deadline covers
   starting Hal, configuration, [Records](49-layer-5.md#reading-the-record), admission and the window. None of these reads the record's history. Each open observes the claim's cancellation
   between commits and releases its resources on failure. Join `window.asks` and start taking cards **before**
   [runtime recovery](41-runtime.md#failures), which can itself ask permission. The runtime sets a
   separate write deadline to acquire the [results lease](../../src/Daoris.Runtime/RuntimeService.cs).
   It clears that deadline before replay, which can span many renewals.
   Once the runtime is running, [Plugins](49-layer-5.md#plugins-and-map) folds what it last told from the whole record,
   which can take longer than that write deadline. [Copies](49-layer-5.md#copies) then replays its facts and finishes the returns the last run left.
   [Map](49-layer-5.md#map) restores the latest snapshots and corrections and watches the registered lines.
   [Delivery](49-layer-5.md#delivery) recovers pending proofs. [Work](49-layer-5.md#work)
   then rebuilds the board and follows the runtime's sessions. Start the window history
   watch when recovery finishes. Startup failure, expiry or quit releases the claim.
4. A service returning before quit faults the host. On
   [`RestartRequired`](47-run-settlement.md#5-shutdown-and-restart-checks), report the session
   and cause, drain as below and reopen unless quitting. A loss discovered during explicit quit
   goes to the caller. A terminal fault reaches the native dialog or the console's standard
   error after both host and listener finish, even if one was cancelled.

**Drain in this order.** Stop accepting presses. Interrupted callers hear *quitting* or *restarting*.
Committed replies stand. Keep Hal reporting exits and the window taking and renewing cards while
the runtime stops. Detach the window, Work, Map, Records, Delivery, Plugins, configuration, Copies, admission and Hal, then join their readers. Keep the runtime
and started-work handles attached until kernel shutdown so their receipts survive. Close the store last.
Quitting sends no Stop.

## First Codex turn

Run `npm ci` in `src/Daoris.Page` before building `Daoris.Rebuild.slnx`. In Settings open Accounts,
add a dedicated home and tool path, save and sign in. Without them the account is [the sign-in and the program
you already have](197-independent-desktop.md). In Roles cast `builder` to a model that
account offers. In Permissions set `hand_back` to Ask for `builder`. Every role already has
`hand_back` and `status`, allowed unless a setting asks for or refuses them and replaced by a file's own
declaration ([`BuiltIn.json`](../../src/Daoris.Configuration/BuiltIn.json),
[`Profile.BuiltInDoors`](../../src/Daoris.Configuration/Profile.cs)), so declare no built-in door.
[Hal](45-codex-driver.md#the-launch) offers `SystemRoot` on Windows (its `RequiredEnvironment`, which the
service building a start adds). An agent gets its account's `env` over that and, where no setting names a `PATH`,
[the person's own](197-independent-desktop.md). Nothing else of the desktop's environment reaches it.
The [signed-in run](48-first-use.md#signed-in-result) used only `hand_back`. Other tools an agent runs may
need additional variables there. The programs the repository or the person declares (Copies' setup, Delivery's
checks and landing command, plugins and the terminal) get, over Hal's, the host's own `PATH` and the profile
and program folders it was started with (`USERPROFILE`, `APPDATA`, `LOCALAPPDATA`, `ProgramData`, `ProgramFiles`,
`ProgramFiles(x86)`, `HOME` where set; `ProgramEnvironment` in `Daoris.Hal.Protocol`, D41): without them
`dotnet restore` fails, so this repository's `copies.setup` could not staff a task. The terminal lays the
account's `env` over them, so a `PATH` the account sets is the one it uses. The Git that Copies and Map run
themselves gets the host's `PATH` alone, so no global Git configuration of the person's reaches it.
The image behind the startup colour warning in that run is not a Daoris asset.

After Accounts, Roles and that Permissions step, `settings/machine.json` holds this. Replace the three
placeholders to write the same by hand. Use absolute paths with forward slashes. Give `CODEX_HOME` a dedicated
signed-in account and put the directory containing native `codex.exe` on `PATH`. Separate tool directories
with semicolons.

```json
{
  "version": 1,
  "accounts": {
    "codex": [{ "name": "day", "env": { "CODEX_HOME": "<signed-in home>", "PATH": "<tool directories>" } }]
  },
  "roles": {
    "builder": {
      "cast": { "provider": "codex", "model": "<available model id>", "effort": "high" },
      "doors": { "hand_back": "ask" }
    }
  }
}
```

Pick a folder, enter `builder`, preview and start with a brief. Saved edits reload. Preview again
to see them. [Prepared attempts](44-limits.md#which-account-runs) retain their cast and account.
Configuration checks a discovered model list. Without a reading Codex checks the explicit model.
Show fill alone until Codex reports
capacity for that model. The runtime keeps each provider's measurements separate
and subtracts its reserve from the [model's own
window](41-runtime.md#context) when known.

## One stream of rows

The [Host reader](../../src/Daoris.Host/WindowReader.cs) declares a watch from the start for the
kinds in Views' `RecordWatch`. Its group name includes the hash of the sorted distinct kinds. It reads through the declaration position, calls `CaughtUp` there and
continues live. Both reads on the same handle name their group. Only `window.asks` takes cards.
Direct requests and other groups remain available to their own readers. A failed callback detaches the handle
and drains its holds. Give each reader a fresh [ViewService](../../src/Daoris.Views/ViewService.cs).
Its `Ready` signals the caught-up position. The first snapshot waits for the seat's first open.

Views shares `SessionFact.Watched`, `SessionFact.Read` and [the runtime fold](../../src/Daoris.Runtime/Session.cs)
with replay. The record is the only session database. Open returns shell, list and current page together.
Keep the current header, latest entry and pending inputs per session. Leave fragments and
transcript history in the record. Switching sessions reads admitted broadcasts in position
order through the watch boundary, including helper starts that affected the parent. Fold those
facts and then live changes into the open transcript. A longer tail reuses it.
Move a header to the front on session activity. [Navigation edits](51-surface.md#session-navigation-slice-1)
keep the activity order. Paint only headers touched since the last picture.
A missing place consumes no sequence. The default tail holds 50 transcript rows. *Earlier* reports
the omitted count and asks for a longer tail. The [Host feed](../../src/Daoris.Host/WindowFeed.cs)
waits for a change, gathers 16 ms of facts and joins visible fragments once. It checks the window's
closing token immediately before sending. An empty paint costs no sequence.

Sparse watch positions version rows, even when they return to the tail. A queued session
also advances its header version for a live [room reading](50-admission.md). The next
fact advances past that version. Evidence names the original
kernel sequence. The [page store](../../src/Daoris.Page/src/core/store.ts) holds one stream and sequence.
It applies the change that follows at once, ignores one it already has and opens again after a gap.
A new ready status that overtakes an open can call for a fresh snapshot. If the host keeps answering from the old
stream, the page holds the last complete view until a new status arrives or the person retries.
A change further ahead waits for an open already in flight. After a failed open the reader decides when
to ask again. Each [part of the page](../../src/Daoris.Page/src/core/view.ts) redraws when a value it read changes. Coalesce renders per animation frame.

| Row | What the person can inspect |
|---|---|
| Terminal | One live session command, its arguments, output tail and exit. Stop, input and end of input address the current operation. Host replacement drains the program and drops the output. The window remembers accepted Run keys through replacement. |
| Usage | Home groups completed turns by UTC day, provider, account, repository, role and observed model. Each report retains its own time and amount. The machine reading is a row, sent only while an open of Home asks for it. Disk readings travel in query replies. [Controls and bounds](51-surface.md#commands-machine-and-usage-slice-8). |
| Dependencies | On Home expand a registered repository for paged uses, users, unmatched consumes, ambiguous candidates and coverage. Distinguish pending and failed reads from zero counts. Disclose each edge for pages of locations, freshness and correction history. Refresh, add, pin, reject and restore through [Map](49-layer-5.md#map). The gallery's `dependencies` fixture shows both languages and the narrow layout. |
| Task | Home folds Work and Delivery facts into one board across repositories. A change brings the tree to the front. Children stay beneath their parent in split order. Titles show the same task ids as predecessor and wait labels. Each row names its repository, role, status and holding session. Expand for the brief, candidate commit, landings, requirements in declaration order, attributed notes and steering. Give each role scope its own row. Translate states, verdicts and the fall-back explanation. Preserve check names, roles, scopes, output, findings and diagnostics verbatim. Expand a reading for the reader session, model, effort, family and findings. With automatic landing off, Ready to land requires passing checks and a fresh confirmation of the tip. |
| Task history | Expand the record to page through dated changes in admission order, including evidence from replaced candidates. Follow a [retrospective](49-layer-5.md#running-a-retrospective) to its proposal task and back to the source. Its brief gives the source query. |
| Landing | Show the latest attempt and keep earlier attempts in history. Translate waiting, running, stopped, referral and proof outcomes. Name the destination. Expand for the candidate, observed destination head, checked tree, paths, diagnostic and proof by ancestry or equivalent content. A proven landing settles as Done when Copies accepts the return. |
| Session | Display name, brief, folder, parent, state, latest entry, navigation preferences, read position and inputs beyond the tail. Ignore shortened copies made by compaction. A work run updates the cast. A summary leaves it alone. |
| Attempt and run | Effective hashes on [opening](41-runtime.md#following-one-session), cast, pin, launch and exit. A work run keeps its last turn's fill across close. It shows the opening estimate when no measurement matches the model, after compaction or when a turn ends without a fresh fill. A directly opened helper has no separate hashes. A move shows the combined settings. Parking clears the resident opening from the header. |
| Turn | Requested cast and [observed provider, model, effort and usage](45-codex-driver.md#reading-the-stream). Missing observations read *Unreported*. |
| Conversation | First appearance orders entries. Completed or partial text replaces the first fragment in place. A stopped summary drops its stream. Trimming [context](41-runtime.md#context) leaves the transcript intact. |
| Delivery | Each entry keeps its [delivery receipt](#delivery-receipts) through compaction. Messages show the same author in the transcript, queue and context. Only an explicit `person` stamp reads as “You”, or as “Console” when it [came through the console](53-press-seat.md). |
| Act | Intent and outcome by session, run, turn and act id. Show input, result, kept reference or *Effect unknown*. A helper start links parent act and child together. A seen act offers no approval. |
| Limit | [Account readings, wait and move](44-limits.md#moving-and-measuring). Exit wait takes priority on the session and named run. Hide the next attempt until settlement and keep the limit in evidence. |

## The page contract

[Views.Generator](../../src/Daoris.Views.Generator/TypeGenerator.cs) follows the five
[wire records](../../src/Daoris.Views/Messages.cs) and their replies through each nested type.
Use `Messages.Json` throughout. Omit null properties and keep nullable elements and dictionary values
at their own depth. Only the verb payload is opaque. After a record change run
`dotnet run --project src/Daoris.Views.Generator -- --write` and commit [the generated types](../../src/Daoris.Page/src/gen/views.ts).
Use `--check` to compare bytes. The page imports this contract alone.
Translate chrome and known field values with the [English](../../src/Daoris.Page/locales/en.json)
and [Chinese](../../src/Daoris.Page/locales/zh-Hans.json) catalogues. Authored text and provider
reasons stay as written even when they spell catalogue keys.

## Presses

The window or the [explicit console](51-surface.md#3-console) judges the press once at entry
as root. Neither names an actor in a request. Agents publish through their session consumer.
[Each new press](../../src/Daoris.Page/src/core/press.ts) has a fresh operation id.
[Host](../../src/Daoris.Host/Presses.cs) uses it as the [bus request key](43-once.md#one-key-for-the-life-of-a-request).
Both seats check new presses against the current offer in Views. The seat binds an operation id
to its row and verb across host replacements, including local controls and calls still in flight.
Draft impact previews check for a conflicting id but leave no binding.
Each settled draft edit reads fresh data.
Each message a press sends names the [seat](53-press-seat.md) the entry started, never one its payload names.
For a committed id, Host compares the original request, with its own seat, before asking the kernel for its
ending. A different act receives a refusal. A matching retry can retrieve the original
ending even after the control disappears.
The page keeps operations by id. A row displays feedback while the runtime judges the call.
Success or a non-retryable refusal settles the operation. Remove finished feedback when the
row advances or disappears. Settings keeps save feedback across a reload until the next edit.
[Task workflows](../../src/Daoris.Page/src/core/tasks.ts) group related operations and keep
[control feedback](51-surface.md#task-controls-slice-5) until the next edit or act
on that task, including a refusal that arrives after the board has changed. [Start work](64-initiative.md)
sends one opening and selects the new task if the person stays on Home with the same filter.
A manual claim can visit its session even if the opening reply comes back later.
Reading history keeps its own result.
A missing row or control leaves an unresolved operation intact.
The page waits up to 30 seconds per call. Choosing a folder, Stop, Interrupt and Resume
wait for Host to finish or the bridge to detach.
When the bridge rejects a [query](../../src/Daoris.Page/src/core/press.ts), Page reports
the reading as unavailable and retains the diagnostic.
A timeout or retryable failure on an action leaves its outcome uncertain.
If the row or control is gone, Home shows the operation once as **Not confirmed**
with **Try again** and **Discard**. Retry uses the original key, version and payload to rejoin
the request or retrieve its recorded ending. A late definite reply can still settle that key.

A Send keeps its draft through hand-back. Seeing its operation id on a message entry in a
snapshot or change confirms recording, even if the bridge never replies. Confirmation
clears what was submitted and leaves what was typed since. Discard keeps the words because the Send
may never have reached the host, and lets go of the page's key. A reload keeps the key and asks what became of it
([note 92](92-writing.md)). After Discard the message may still appear. Sending the words again uses a new key and can repeat them.
Session Stop and Resume replace each other's displayed feedback. Send and Interrupt wait independently.

- **Settings** reads the selected scope through `config.read@1` on the first snapshot, a scope switch,
  reload, refusal or recovery. Only the newest read can supply the [editor](51-surface.md#scoped-settings-slice-2)
  and General. A refused switch shows the reason and keeps the last successful scope and workspace
  for refresh. Language changes update open transcript entries and their evidence in place.
  Every Settings write carries the draft's original disk hash and revision. The editor shows
  protected sources separately and Configuration restores them from disk when saving. A settled write reads
  the scope again, including when a stale hash beat the watch.
- **Choose folder** opens one Shenora picker. A new choice can join the open dialog. Only its current
  key retains the result. While waiting, Retry asks for that key again in case the reply was lost.
  The first definite answer for the key settles the choice. The desktop converts the native path
  through Hal before checking the folder and returning its printed name to the page.
  The picker waits for the person. Cancelling silently keeps the draft. Detach ends the
  bridge wait.
- **Preview** asks [configuration](39-configuration.md#the-settings) for `config.explain@1`. Show
  all doors, which would ask, answer time, account pin, cast, harness, limit steps, missing settings and
  launch support. Show fallback agents, queues, compaction and origins under Settings and origins.
  Installed plugins groups tools by plugin and source with the authored description, argument schema
  and gate decision for this role. Rules in force lists each kind or glob, permission and source.
  This opens no run and checks no credentials. A raw folder uses machine settings.
  Replacing a preview retires it even if the reply is pending or timed out. Home
  offers no retry for the superseded settings.
- **Affected repositories** beside Start and Open task uses the window's existing Map fold.
  The `impact` press reads matches for the repository, workspace and draft brief without
  recording draft edits. Only a reply for the current brief and Map revision appears.
- **Start** sends the brief, role, trimmed folder and optional workspace with either repository or room.
  The host converts native separators on a direct Start so the runtime sees the same `/` as from the picker.
  When Start or Resume finds the folder held, show the holding session in the window's language.
  If the resuming session itself holds the folder, say that it is still settling and suggest trying again shortly.
  Helpers inherit the recorded folder. The reply names a session before preparation can fail. Visit it
  when its row arrives. Another Start supersedes that destination. Leaving Home cancels the visit,
  including on a later retry.
- **Session controls** come from [the runtime's refusal rule](41-runtime.md#the-persons-verbs).
  Views removes Send and Interrupt while a live card covers the session and repaints
  when the last card closes. Interrupt appears only beside Send. Keep Stop or Resume
  in the header when an ask replaces the draft. Send wakes a
  [limit wait](44-limits.md#hold-and-wake-once). A pending hand-back bars Send, Stop and Interrupt.

### Delivery receipts

Send shows **Message recorded** / **消息已记录** or **Message refused** / **消息被拒绝** with
the refusal reason. The entry separately shows the [runtime's delivery outcome](41-runtime.md#mid-turn-offers).
Show the latest outcome even when several changes arrived before the next paint.

| Entry | English | 中文 |
|---|---|---|
| Offered | Waiting for the current turn to accept | 等待本轮接收 |
| Accepted | Accepted by the current turn | 本轮已接收 |
| Unconfirmed | Delivery unconfirmed | 送达未确认 |
| Queued | Queued for the next turn | 已排队，等待下一轮 |
| Delivered later | Delivered in a later turn | 已在后续轮次送达 |
| Undelivered | Not delivered · session ended | 未送达 · 会话已结束 |

### Permission answers

The [window](../../src/Daoris.Configuration/WindowAsks.cs) takes and renews each card at half lease.
[Configuration](39-configuration.md#asks-and-always) holds the gate ask while the window answers.
Bind the answer to its sequence and unique take receipt. Withdrawal closes the card.
A failed write keeps the choice, refusal sentence and failure visible while the take is live.
If that take disappears, a retry still carries its original version. The host refuses a stale take.
Replay supplies evidence alone. Offer a refusal sentence only when the driver delivers it.

Views names the concrete action and card number on both card and receipt, for example **Hand back #28**.
Translate the three runtime doors. List matching rules separately with their declarations, even for a
wildcard. When a grant no longer matches, show the earlier declaration beside the new ask.
Expand for the subject, session, gate, held input and deadline. Allowing a hand-back finishes
the session. Refusal lets the agent continue.

[Receipts](../../src/Daoris.Views/PermissionReceipts.cs) fold the [card and gate endings](40-bus.md#requests-answers-and-notices)
in either order. A kernel word settles its card. Otherwise show the choice pending rejudgment.
An interrupted window take can lead to a fresh card. Show the old card's own ending time and
kernel word. Only a gate ending supplies the verdict time. The new card keeps its gate link.
If restart interrupts the gate after Always, show the choice and the gate ending with
[no recorded grant effect](39-configuration.md#asks-and-always).
Show the actual verdict, including another ask or denial after Once. The separate grant records scope
and whether reload confirmed it in force, even on withdrawal. Show an unconfirmed effect when
that check fails. A late reply advances evidence without reordering
endings. Home shows the latest receipt. A session shows pending answers and eight resolutions,
newest beside the draft and all of them under Session evidence in the Context pane. Settings opens the latest fifty
receipts across sessions. Earlier extends that history by fifty at a time.

## What appears where

Follow [Orca's session list and conversation](../entries/orca-index.md#sessions-feeds-and-in-chat-switching).
Home puts live asks above the new session form. Every place shows live asks, including during replay.
The [sidebar](51-surface.md#session-navigation-slice-1) owns the session list. After pins, the default
groups are Needs you, Active and Earlier. A limit wait stays active. Stopped, failed and done sessions
go under Earlier. A session that stopped because [nothing here can run its cast](41-runtime.md#failures)
says so on its row and what brings it back. Its mark is at rest, as after a person's stop. Only a failed session has the
failure mark. Its evidence, a refused Resume and the role preview name the obstacle in the same catalogue words. A
provider's own words stay as written. Follow the transcript foot until the reader scrolls away. [Note 94](94-reading.md)
says how a conversation reads. Dock the queue above the draft and show reset and next
attempt or probe to the second. Keep refused drafts and clear only the submitted edit on success.

The [component check](../../src/Daoris.Page/check-css.ts) reserves token definitions to `tokens.css`.
Surfaces select their own structural Box regions. Box owns typed layouts and treatments. The shell
uses window and pane widths to place the sidebar and sheet. Commands share button and Enter
handling. Ignore repeats and IME composition. Shift+Enter inserts a line in a draft.
[MainForm](../../src/Daoris.Desktop/MainForm.cs) temporarily copies ground and edge colours and caption
sizes until Shenora carries them.

Run `npm run dev` in `src/Daoris.Page` for the [gallery](http://localhost:3920/gallery.html), which
[opens on a window to try](98-gallery.md).
`npm run capture` refreshes both languages, both themes and the narrow frame under
`_fixtures/gallery/captures/`. See [first use and the slice record](48-first-use.md).
Settings has a scoped editor with [Accounts and Roles](51-surface.md#accounts-and-roles-slice-3)
and [Permissions and history](51-surface.md#permissions-and-history-slice-4). Tasks show
[delivery evidence](51-surface.md#delivery-evidence-slice-6), Map's selection and paged history.
Sessions and tasks have one [desk](51-surface.md#session-inspection-slice-7) for results,
materials, files, changes and plans.
