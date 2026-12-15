# 46. The thin window (D32)

Design 67 gives a person one session list and one conversation per session. They can work with
an agent in a folder before Daoris knows how to deliver that work. Layer 5 adds the copy,
changes, checks, reviews and delivery as children and acts of the same session.

## Opening and quitting

Keep [D7](../decisions/D7.md)'s single desktop process. `Daoris.Desktop` runs a Shenora app
(Windows first) with `Daoris.Host` as a library. The React page reaches `Daoris.Views` through
Shenora's typed IPC. Hal owns the provider children. This needs no daemon, HTTP server or CLI.

The [shell](../../src/Daoris.Desktop/Program.cs) builds in `Daoris.Rebuild.slnx`. Install
the page packages with `npm ci` in `src/Daoris.Page` before building. The Windows desktop
registers [Codex](45-codex-driver.md). Its host uses four resident slots, a five-second ending bound,
thirty-second service leases and a 100 ms retry interval. The separate
[answer time](39-configuration.md#asks-and-always) defaults to five minutes.

Keep the lifetime in Host so a test can open the desktop's actual services with fake programs
and a clock it controls. Shenora supplies activation and presentation. Follow
[Orca's profile lock](../entries/orca-index.md#instance-and-profile-locks) after the home
override. Hold the home's lock across runtime restarts, including the gap between stores.
There is no diagnostic bypass or second writer.

1. [`Home.Resolve`](../../src/Daoris.Host/Home.cs) resolves `DAORIS_HOME` or the fresh
   `Daoris-Rebuild` folder under local application data. It gives the desktop a single-instance
   name, webview folder and window-state path. The shell uses them to activate the first window
   on a second launch. [`HostRuntime.RunAsync`](../../src/Daoris.Host/HostRuntime.cs) takes
   `host.lock` before opening `record.db`. It excludes other writers even between stores.
   On Windows a second host can read the holder's process id for its error message.
   On Unix the exclusive lock also excludes readers.
2. Open `SqliteStore` and `Microkernel` with [configuration's charter](39-configuration.md#rules-and-the-charter).
   Refuse a home written by an earlier build before creating the current tables.
   The native error dialog uses the page catalogue in the system language to explain
   that the home must be purged. Attach the members in order. The fourth,
   `service=window`, has the same firm allow.
3. Start Hal on the platform, then configuration. Declare and join `window.asks` on
   `config.ask@1` and start taking and renewing cards **before opening the runtime**.
   Recovery can itself cause an ask. Only the window's history watch waits for recovery.
4. Give the runtime its drivers, clock, policy and leases. It claims the
   [receipts held at open](41-runtime.md#failures) before either watch loads history. The kernel
   [loads a batch of positions per turn](40-bus.md) so the runtime can renew between batches.
   Run the recovered sessions, start the window's watch and give the desktop its window immediately.
   If `RunAsync` faults with `RuntimeService.RestartRequired`, report the session
   and cause to the owner and use the quit order below before reopening. A service loop that
   returns successfully before quit faults the host and identifies the service that stopped.

On quit or restart, stop accepting presses. A press on a card still shown or a call interrupted
by detach gets *the window is quitting* or *the window is restarting*. A committed reply stands.
`HostWindow.Open` returns a snapshot or a catalogue refusal for replay, restart or quit.
If the initial snapshot fails, `Open` throws the original failure. A restart discovered
during drain still says restarting. An explicit quit prevents another open. A loss
discovered then goes to the native caller with its cause. A running page receives
the latest eight restart notices. Dismissing one follows its revision across streams. A terminal
host fault closes the form and reaches one native
dialog after the listener drains, even if the listener was cancelled.
Keep Hal reporting exits and the window joined and renewing
until the [runtime has closed](41-runtime.md#failures). Detaching early can interrupt a pending
ask and leave its replacement unread. Then detach the window, configuration and Hal
and wait for their loops to finish. Detaching during replay interrupts a parked read with
`ObjectDisposedException`. The closing window drains without publishing a partial snapshot.
Keep the runtime handle and any consumer holding
started work attached until the kernel stops. Detaching them earlier interrupts their
receipts. Close the store last. Leave sessions to recovery. Quitting sends no Stop.

The [lifetime tests](../../tests/Daoris.Host.Tests/LifetimeTests.cs) use a temporary SQLite
record, fake clock and fake programs. They advance the clock past a committed stop's opening
lease during replay and check its recorded reply. They answer a question's resume card while
the window's prepare lookup is still blocked. Quitting
with that card still showing leaves the original question for the next open. A fresh
take gives it a fresh card. The expired card cannot answer it.

## First Codex turn

On a fresh Daoris home, create the `settings` folder if missing and make one edit
to `settings/machine.json` under `DAORIS_HOME`
(by default `%LOCALAPPDATA%\Daoris-Rebuild`). Replace the three angle-bracketed values.
Use absolute paths with forward slashes. Give `CODEX_HOME` the directory of an already
signed-in, dedicated account meeting [the launch checks](45-codex-driver.md#the-launch).
Give `PATH` the directory containing the native `codex.exe`. Separate additional
tool directories with semicolons. Hal searches this launch path for `codex`.
It supplies `SystemRoot` on Windows. It does not copy the desktop's environment.
If a turn's tools fail, check those three variables first. The
[signed-in run](46-first-use.md#signed-in-result) used only `hand_back`.
Whether other tools need `TEMP` or more remains open.

```json
{
  "version": 1,
  "accounts": {
    "codex": [{ "name": "day", "env": { "CODEX_HOME": "<signed-in home>" } }]
  },
  "doors": { "hand_back": { "kind": "act.hand_back@1", "is": "tool" } },
  "roles": {
    "builder": {
      "cast": { "provider": "codex", "model": "<available model id>", "effort": "high" },
      "env": { "PATH": "<tool directories>" },
      "doors": { "hand_back": "ask" }
    }
  }
}
```

Pick a folder, enter `builder`, preview the role and start with a brief. Configuration
reloads saved edits. Preview again to see them. Views judges the offered publications
through the kernel gate with the charter and compiled profile. It lists only doors
that would put a question to a person. A deny wins over overlapping asks, and
configuration refuses a restricted session's asks without a card. Views also
checks the resolved model and environment against the runtime's driver card. It can
flag a missing setting without opening a run or checking the account's credentials.
A prepared attempt keeps its account
and cast ([note 44](44-limits.md#which-account-runs)). The desktop supplies no
catalogue. Codex checks the explicit name. The window shows fill alone until capacity
is reported. The runtime then uses that capacity less its reserve for planning.
Model and effort are the [turn's observations](45-codex-driver.md#reading-the-stream).

## One stream of rows

[`WindowAsks.RunAsync`](../../src/Daoris.Configuration/WindowAsks.cs) alone reads the window handle.
Views supplies the kinds it follows in `WindowWatch`. The reader declares `window.watch` from the start,
passes replay rows to `Row` through the declaration's position with `ReadThroughAsync`, then calls
`CaughtUp` with that position. It then feeds live watch rows to the same callback.
A separate read on the same handle takes and offers cards throughout replay and live work.
The desktop's [feed](../../src/Daoris.Desktop/WindowFeed.cs) listens for cards independently
of the first complete snapshot. Each change signal starts one 16 ms paint interval. The
[module](../../src/Daoris.Desktop/ViewsModule.cs) maps `OPEN`, `CONTEXT` and `PRESS`. It sends
`STATUS` and `CHANGE` through Shenora with the same `Messages.Json` as the replies.
If any callback fails, the reader detaches the
handle and waits for all holds to end before reporting the failure.

Views keeps the rows in memory. `SessionFact.Watched`, `SessionFact.Read` and
[`SessionTable.Fold`](../../src/Daoris.Runtime/SessionTable.cs) are the public watch kinds,
decoder and immutable fold used by [runtime replay](../../src/Daoris.Runtime/Replay.cs).
The record is the only session database.

[`ViewService.Watch`](../../src/Daoris.Views/ViewService.cs) goes to the sole reader.
Each service is single-use. After a reader fault or stop, give the next reader a fresh service.
`Ready` gives the caught-up position. Before then an open would show a partial list and is refused.
Each session has one list row and a transcript in order of first appearance. The list row
keeps the resolved cast and attempt hashes even after parking and outside the tail. A work
run updates the cast, a summary run leaves it alone. Waiting for the person needs attention,
a limit wait stays active, and done, failed and stopped sessions go under Earlier. Completed text
takes the first fragment's place and time even if a message arrived in between. The list
previews the latest entry, skipping shortened copies a trim adds to the model window. It shows
an opening while the run is resident. Parking clears it there and leaves the opening and
close together on the run row. The exit wait appears on the session and only the run named
by `run.waiting`. Both clear when the fold ends the wait. A helper start changes the parent's
act and adds the child in the same step.

For a prepared attempt Views uses `IStore.Ending`. It follows
[`Re` on its opening](41-runtime.md#following-one-session) to the hashes in the prepare reply.
A helper opened directly by its parent has no separate hashes. On a helper move the opening
itself carries the hashes of the combined settings. The helper uses the new cast and
environment, keeps its inherited permissions and serves no role queues.
Expanding context calls the runtime's `session.context@1`. A trim changes this answer and
leaves earlier entries in the transcript.

After each fact the fold's waiting and offered inputs read *queued* and *offered*.
Delivery changes an input to *taken*. A returned offer reads *queued* again and keeps the
turn it was offered to. A final close marks outstanding inputs *Not delivered*. Later
compaction leaves those receipts intact.

On a cut, interruption, limit or provider failure the runtime commits unfinished work fragments
as one `partial` entry before `turn.ended`, even when the driver acknowledges an interruption
in time. The same entry replaces the stream live and on replay. Completed text has already
cleared its fragments. A summary ending in `Stopping` drops its stream without a partial.

`Open(place, tail)` returns shell, list and current page together. The tail defaults to 50
transcript rows. *Earlier* gives the omitted count and a new open can request a longer tail.
The same lock orders opens, watch rows and paints. After opening, await `Changed` with the
window's cancellation token and schedule `Paint`. It joins the visible fragments once,
returning a single `CHANGE(seq, upsert, remove)` for all changes since the previous paint or
snapshot. No difference consumes no sequence. The next read can signal during delivery.

Watch positions are sparse. They version rows, including a row returning after removal from
the tail. The kernel sequence in the evidence identifies the original message. Opens and
changes have their own consecutive sequence. The receiving end,
[the page store](../../src/Daoris.Page/src/core/store.ts), buffers changes during every open
and applies them in sequence after the reply. It ignores superseded replies and old versions,
including a removed row's version. A gap or retry reopens the same place and tail.
After a refusal or timeout the last picture stays frozen until a snapshot succeeds.
Replacing the service starts its sequence at zero. The host calls `opened` with a fresh
[`HostWindow`](../../src/Daoris.Host/HostWindow.cs). Listen to `Asks` immediately and await
`Initial` for the first complete snapshot of the last place and tail. End the old listener on
`Closing` and start a fresh receiver with that snapshot. Neither the old sequence nor buffered replies carry over.

The [stream tests](../../tests/Daoris.Views.Tests/StreamTests.cs) commit during replay,
and deliver a burst between paints. The [page tests](../../src/Daoris.Page/window.test.ts)
drop and reorder changes. The [restart test](../../tests/Daoris.Views.Tests/RestartTests.cs)
keeps the window open while the scripted runtime restarts. It compares the changes with
the record in order, then the rows with a fresh replay at `CaughtUp`, before the new
runtime can write recovery facts. Both use the kernel, in-memory SQLite and the fake clock.

Each row carries its id, kind, version, words, times, offered acts, evidence and
ordered child ids. The session's single detail names the exit wait first, the capacity
wait only while waiting on the person, otherwise the current state. A retained wake
remains evidence. Views names known values within their own fields. A provider reason
that spells a verb stays as written. Translate catalogue
keys and arguments for chrome, refusals and receipts in English and Chinese. Keep authored text
as written. The page owns focus, drafts, scrolling and disclosure. The layers below judge acts.

| Row | What the person can inspect |
|---|---|
| Session | Brief, folder, parent, latest entry and [runtime state](41-runtime.md#following-one-session) |
| Attempt and run | Effective hashes from `config.session.prepared` or the helper move's `session.opened`, cast and pin from `run.opened`, opening and exit |
| Turn | The summary names the model and reasoning effort the driver reported. Open it for the requested cast, actual provider, model, effort, usage and end. Each missing field reads *Unreported* |
| Conversation | Entries, questions, answers and offers taken or deferred. Completed text replaces fragments. Interrupted work stays partial. Expanding `session.context` shows the current model window. Compaction leaves the conversation intact |
| Act | Intent and outcome or cut-off by session, run, turn and act id. Show input, result, kept reference or *Effect unknown*. A seen act offers no approval |
| Limit | [Account readings, wait and move](44-limits.md#moving-and-measuring), including the reason and destination |

## The page contract

[`Daoris.Views.Generator`](../../src/Daoris.Views.Generator/TypeGenerator.cs) writes
[`gen/views.ts`](../../src/Daoris.Page/src/gen/views.ts) directly from the
[Views messages](../../src/Daoris.Views/Messages.cs). It follows the open and context requests
and replies, `WindowChange`, `PressRequest` and `PressReply` through every row, removal, refusal and nested
observation. It uses `Messages.Json` for field names, omissions and enum spellings. A null
property is omitted. Nullable list elements and dictionary values keep `| null` at their
own depth, so changing an element's nullability changes the generated contract. Use the
same options at the IPC boundary. `OpenReply` includes the current window status. Status
replaces the live cards as a set, with a revision independent of the watch cursor. Each
change identifies its stream so a late delivery cannot join the next replay. A refusal carries catalogue words and any authored text
separately. Only the verb-specific payload is opaque.

Run `dotnet run --project src/Daoris.Views.Generator -- --write` after changing a record.
Commit the result. `--check` and the [contract tests](../../tests/Daoris.Views.Generator.Tests/ContractTests.cs)
compare the bytes without writing them. Neither needs a desktop build. The page imports
only `gen/views.ts` for the contract. Its translator reads the two JSON catalogues directly.

## Presses

Only the window's IPC entry carries root. `PRESS(row, version, verb, payload, operationId)` crosses it
once and its handle makes the bus call. The page supplies no actor. Agents have no such entry.
The gate judges their publications under the session consumer. Use the operation id as the
[request key](43-once.md#one-key-for-the-life-of-a-request) for retryable presses. After a restart,
retry with the same key to rejoin the window's open request or read its recorded ending.
Return a changed row or refusal words inline, preserving a refused draft. Long operations return a
pending row and complete through the stream.

The [host's request builder](../../src/Daoris.Host/Presses.cs) uses the same vocabulary
as the session header. It leaves state checks to the runtime so a retry can still reach an
ending after the act disappears. Preview returns the effective givens and origins.
Start returns the new session id. The header carries waiting and offered inputs outside
the transcript tail. Its limit card retires when the fold accepts a wake. Show seconds
on full timestamps because the first scheduled attempt can follow a reset by five seconds.

- **Choose folder** opens Shenora's dialog, converts the platform path and checks it with Hal.
  Only this press waits for a person. The page uses Shenora's dialog timeout setting
  (`Infinity`). The desktop still observes bridge disposal and the host's closing token.
  Hal's deadline starts after selection. Stop, Interrupt and Resume can wait on
  settlement and also have no bridge deadline. Detach ends the wait.
  The page has one open dialog across reader replacements. A fresh Choose while it is
  open joins it under a new key. The host keeps only the current key and its dialog.
  Retry returns that key's choice even after the dialog closes and checks it with the current Hal.
  Cancellation keeps the draft and clears the pending line silently.
  **Preview role** uses `config.explain@1`. Show the cast, any account pin, harness,
  doors that ask, answer time, limit steps and any refusal. Under **Settings and origins**
  show fallback agents, queues and compaction overrides alongside the source table.
  Views supplies typed values, including defaults that have no source file. A raw
  folder uses machine settings unless a named scope is selected.
- **Start** sends `session.start@1` with the brief as its body. Its attributes carry `role`,
  the optional logical scopes (`workspace` and either `repository` or `room`) and the chosen
  `folder`. Omit the cast to inherit it. `session.started` supplies the id before preparation
  can fail. The session row's `Folder` and the driver's working folder both come from
  the trimmed choice in `session.requested`. Helpers inherit it and recovery preserves it.
- **Send, Interrupt, Stop and Resume** use [the runtime's verbs](41-runtime.md#the-persons-verbs).
  At open or paint [the session header](../../src/Daoris.Views/SessionHeader.cs) builds `Acts`
  from `send`, `interrupt`, `stop` and `resume` using `Machine.Refusal` on the latest fold.
  Resume can queue during `Stopping` and prepares the next attempt only after `Stopped`.
  A helper's inbox can take Send or Stop from the first appearance of its row.
  A press can still get a refusal if the session has changed or preparation fails.
  Send uses `session.say@1`. Show the person's message as offered, taken or queued.
  During a [limit wait](44-limits.md#hold-and-wake-once) Send stays available and the
  message wakes the session. The window never writes a continuation for the person.

### Permission answers

Only an ask checks the pressed version. Follow Orca's
[approval prompt](https://github.com/stablyai/orca/blob/94436098b37/src/main/runtime/orchestration/workers/approvals/chat-worker-approval-prompt.ts#L133)
and bind the answer to the exact sequence and version shown.
`WindowAsks` uses the live take's unique receipt as that version. It takes other asks while
renewing each at half lease. When `Ended` signals withdrawal the reader releases the take.
`WindowAsk.Closed` tells Views to drop the card. On a stop or fault the kernel
[interrupts every take](../../src/Daoris.Kernel/Waits.cs) and fires `Ended` without a clock tick.
A press after detach gets a denial even before the hold sees that signal.
A stale press cannot answer a replacement. A live card keeps the reason and Retry
after a failed answer write. Replay supplies evidence alone.

Follow `Re` from the card to the gate ask and from there to the held input. Show the deadline,
doors and offered choices. As in Orca, carry the action name from the card to the receipt.
Use the card's own record number for both headings, for example **Hand back #28**.
Translate the runtime's three doors and keep workspace door names as written.
Expand either heading for the kind, subject, session, request links and matching doors.
The `hand_back` card explains that allowing the result finishes the
session. Refusal returns a failed tool call to the agent, which can continue.
`WindowAsks.AnswerAsync` follows [configuration's answer contract](39-configuration.md#asks-and-always).

For the receipt, Views reads the card's own ending first. A kernel word ends that card
even if a replacement eventually answers the same gate ask. Only an answered card
waits for the linked gate ending. Its summary names the outcome in the past tense.
The original choice stays in the details. Show the kernel's `Word` if there was no reply. Otherwise
`Reply.Message.Text` carries the explanation when an edit reduced Always to Once. The gate
reply has no broadcast position, so the watch alone cannot supply that sentence.

If an acknowledgement reaches the kernel on a held receipt after its request ended, the kernel
records a [`late` decision](40-bus.md#requests-answers-and-notices) against the answer's sequence.
The original ending stands. [PermissionReceipts](../../src/Daoris.Views/PermissionReceipts.cs)
uses the read-only request history. The charter reserves `config.ask@1` to configuration.
Configuration refuses role queues matching it. The window can take every card immediately.
Giving back a lookalike after taking it would let a crash interrupt someone else's question.
The configuration card names the session from the level asked, since the act can have
a different subject. Keep pending cards and the latest eight resolutions per session.
Views folds `config.ask@1` alongside session facts on its one watch. Even a card that closed
before the first take appears there. During recovery a live take can reach Views first.
Both paths use the same projection, decoding outside the store lock. A request link wakes
the reader for that card or its gate ending, including a losing take's late answer.
Views keeps the receipts in ending order and updates only the affected session's tail.
Closing drains these reads
under the same lock as opening a place. Receipts travel with the
live cards in `STATUS`. The session puts the latest receipt by the composer and older
ones first under Session evidence, above the session fields. Replay supplies no
buttons for a receipt. The watch's kinds and
the charter's publication rules changed. Purge earlier stores before use. Older builds over a purged
store are unsupported.

## What appears where

As the window gains features, keep more useful information in view and keep the words
short. Give the person enough to scan the work and open the evidence where they need it.
The look and layout can change. Every surface uses the same components and one
specification for tokens, sizes, spacing and states, including keyboard focus. When a
control needs to change, change the shared component. Only `tokens.css` defines or
registers tokens. The [CSS check](../../src/Daoris.Page/check-css.ts) treats every
sheet outside atoms, molecules and the token sheet as a surface, including the
gallery and files at the root. Each surface selector names one structural Box in
its paired component through a literal `region`. Only Box emits `data-region`.
Its root forwards props before setting the attribute. The check rejects spreads on
other elements so a button cannot acquire the same selector. The same layout
properties apply inside media queries. The atoms own the reset and focus treatment.
Box supplies fill, edges, padding, shadow, wrapping and scrolling through its own attributes. Text owns muted type and the resize
handle owns its cursor.

Today a collapsible sidebar sits beside one conversation column. Short attempt, run and
turn summaries share a line where they fit and wrap in record order. Each opens its
own evidence at full column width. Take the following behaviours from
[Orca](../entries/orca-index.md#sessions-feeds-and-in-chat-switching) at `94436098b37`,
leaving its worktree cards, tabs and panes out.

| Place | Behaviour | Orca reference |
|---|---|---|
| Home | Outstanding asks above the new session composer, folder and role picks, resolved cast beneath. Point to a missing setting when Views identifies one for this draft | `SetupGuideSidebarEntryBody` |
| Sessions | Needs you, Active, Earlier. First brief as title, latest words, folder, agent, state and time | `activity-thread-row` |
| Session | Folder, cast, Stop and expandable evidence in the header. Follow the foot in record order until the reader scrolls away | `NativeChatWorkingStatus`, `NativeChatReasoningRow` |
| Acts and asks | One sentence expands to evidence. An ask takes the composer's place, keeps its draft and becomes a receipt | `native-chat-tool-run-sentence`, `NativeChatApprovalCard`, `NativeChatResolutionReceipt` |
| Composer | Queue above the draft. Separate Send and Interrupt. Preserve IME composition | `NativeChatQueuedMessageList`, `NativeChatComposerToolbar` |
| Limit | Dock the card with the provider reset and the runtime's actual next attempt or probe. Keep Send and Stop available | `NativeChatUsageLimitCard` |

Views keeps the flat snapshot and versioned change envelopes. The page owns the
[English](../../src/Daoris.Page/locales/en.json) and [Chinese](../../src/Daoris.Page/locales/zh-Hans.json)
catalogues, including the exit wait shared by the session and run rows.
Views has no IPC dependency. The [page receiver](../../src/Daoris.Page/src/core/store.ts)
buffers changes during every open and schedules a single render per animation frame.
Home shows live cards with the choices each ask offered, even during replay. A receipt
stays visible when the card closes before the first snapshot. Its page row
names the latest session or supplies the empty message after replay. The latest session
shows its recorded choices. Preview resolves the draft's role and optional named scopes
independently.

The [page](../../src/Daoris.Page/src/core/press.ts) keeps drafts and pending presses
by row across navigation and host replacement. Each new press has a fresh key. Only Retry
reuses the submitted payload and key. Stop and Resume supersede one another.
Send and Interrupt have independent waits. A row change can clear finished
feedback. Pending and retryable presses survive version changes while their act
remains offered. Keyboard and button share one busy check and ignore key repeat.
A removed session row loses its presses. An answer expires with its take.
If Start succeeds before its session row arrives, the press keeps the destination.
A new Start replaces it immediately. Leaving Home cancels the visit even before the
reply arrives. Returning keeps the press and Retry without restoring that visit.
A successful submission clears only the edit that was sent. Enter submits outside
IME composition and Shift + Enter inserts a line. The newest permission receipt stays
beside the draft, with older ones under session evidence. The header keeps Stop or
Resume visible when an ask takes the place of the draft.

The [gallery](../../src/Daoris.Page/src/gallery/main.tsx) shows all three surfaces from
the same generated types. Run `npm run dev` in `src/Daoris.Page` and open
`http://localhost:3920/gallery.html`. Each state has English, Chinese, light, dark and narrow frames.
Run `npm run capture` there to refresh `_fixtures/gallery/captures/`.

## Slices to first use

1. Window member, ordered reader and renewable asks against configuration in memory.
2. Public fold, proving continuity from snapshot to live changes.
3. Recorded folder and offered verbs. The [restart test](../../tests/Daoris.Runtime.Tests/HelperTests.cs)
   checks the working folders of both a parent and its helper across kernel restart.
   The [row test](../../tests/Daoris.Views.Tests/SnapshotTests.cs) compares `Acts` with
   `Machine.On` for each state, including a limit wait, an open door and hand-back.
   The request record requires the folder. Purge stores from earlier builds before use.
   Older builds over a purged store are unsupported.
4. Host now composes the services in process and shuts them down on quit or runtime loss.
   The desktop's `Program.CreateHost` supplies drivers, policy, leases and retry span
   for Windows and for the scripted platform.
   The generator supplies the [page contract](#the-page-contract).
5. The desktop shows Home, the grouped list and a live transcript. The
   [desktop tests](../../tests/Daoris.Desktop.Tests/DesktopTests.cs) check all three Shenora replies and both events
   against the generated TypeScript, render a seeded record with fake programs, restore
   the minimized reader from a second process on the same home and check the lock is free
   after quit. The page tests render both languages and [exercise Earlier](../../src/Daoris.Page/capture.test.ts)
   in headless Edge, including a refusal, timeout and retry.
6. Home starts a session. The session offers its acts, permission answers and receipts,
   the input queue and a limit card. The [host tests](../../tests/Daoris.Host.Tests/LifetimeTests.cs)
   press through the window handle with a scripted runtime and fake clock across restarts,
   stops, resumes and reset races. Instructions and brief precede every numbered input,
   including early questions and resets. Replay reclaims every surviving direct take
   in order and respects a Stop across later restarts and Resume. Both languages
   exercise the composer and receipts. Headless Edge
   checks that answering restores a draft, that IME Enter preserves a refused draft
   and that the next Enter submits it.
7. The [desktop host test](../../tests/Daoris.Desktop.Tests/FirstUseTests.cs) uses the
   Codex driver's scripted app-server, the settings example above and a temporary record.
   It checks the selected folder and account, requested and reported tiers, a refused
   `hand_back`, Send, Interrupt without a report, Stop and warm Resume. It reopens the
   same session, sends again, allows the next call once and reopens again to check the
   result and both receipts. The [page tests](../../src/Daoris.Page/window.test.ts)
   check the older refusal under Session evidence. The [signed-in desktop run](46-first-use.md)
   passed with Codex CLI 0.177.4. It confirmed reported usage, the interrupted partial
   reply, warm recall, context capacity, both receipts and clean exits across two reopens.
   The slow picker now survives the page timeout and cancels silently. The driver
   recognises `turn/moderationMetadata`. Typed settings replace the JSON dump and
   action names with card numbers replace the repeated kind and session headings.
   A libpng colour warning at start came from an installed input method, not from Daoris.
   Repeat on Claude when quota permits.

The [Codex driver's shared stream and in-memory work](45-codex-driver.md#slices-and-proof)
precede these slices. Moving the capture tool waits for the capture. Capture and `turn/steer`
follow first use.

Until then hand edits reload. Later Settings at the sidebar foot (`SettingsSidebar`) adds
`config.read` and editing for Accounts, Roles and Permissions. Sign-in belongs to the drivers
([note 44](44-limits.md#which-account-runs)). Defer the machine line on Home, changing limit
order, permission history and coverage, and thought fragments with block identity. Installation,
updates, console, palette, notifications, repositories, plugins and wider usage reporting
belong to the full surface.
