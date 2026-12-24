# 45: the second driver, Codex over app-server (D17, D28)

Layer 4 adds Codex to the [driver interface](41-runtime.md#the-driver-interface). Two designers
of different families worked from one purpose brief and agreed on this design. The test of
the move from Claude is whether a role can still hold a write.

## Its parts

Use [Claude's split](42-claude-driver.md#its-parts). A pure codec reads and writes JSON-RPC
lines. A launch description gives Hal the program, arguments, folder and environment. One run
joins them over stdio and keeps the thread, turn and outstanding requests.

Launch one app-server per run. Sharing a process between runs can wait. The gate judges a
launch for one consumer, the account chooses the home and Hal stops a whole tree.
Take Orca's [handshake](https://github.com/stablyai/orca/blob/94436098b37/src/main/codex/app-server/codex-app-server-handshake.ts)
and [handling of blocking requests](https://github.com/stablyai/orca/blob/94436098b37/src/main/codex/structured/prompts/codex-server-request-disposition.ts).
Leave its prompt UI and guesses from error text out. The wire names here come from the
toolchain's Codex CLI 0.177.4. Regenerate the fixtures from the repository root with
`codex app-server generate-json-schema --experimental --out _fixtures/schema`. Copy only the
schemas used by [CodexRows](../../tests/Daoris.Testing/Codex/Rows.cs) and record the CLI version
in [Schema/VERSION](../../tests/Daoris.Driver.Codex.Tests/Schema/VERSION). The tests check
synthetic requests, notifications and replies including their nested values. For resume they
check the request against `ThreadResumeParams` and the shared fields of the reply against
`ThreadStartResponse`. The [recorded thread](#the-first-recording) exercises the retained
resume reply and notification order through the production codec.

## Account access

For [Accounts](51-surface.md#accounts-and-roles-slice-3) open a separate
[app-server](https://developers.openai.com/codex/app-server/) for the configured `CODEX_HOME`.
Initialize it, start `account/login/start` for ChatGPT and show its address. If the person asks for
a code, start `chatgptDeviceCode` instead and show the page and the code. The account can live
[at a site](102-execution.md), which decides where this server runs and how its page comes back. Match
`account/login/completed` by login id, even when it arrives before the reply. Cancellation
closes this server's pipes and group. A check skips login. Record the successful completion
and the identity from `account/read` before discovery. Read the visible
models over all pages of `model/list` and `account/rateLimits/read`. Use the session driver's
bucket reader for both reads. It marks windows at or above 100 percent as blocking.
A failed list leaves discovery incomplete. A reported empty list offers no models.
No thread or turn starts for these requests.

## The launch

Run `codex app-server --strict-config` so a mistyped override fails. Use the cast's
`CODEX_HOME`. Explicitly disable hooks (including approval hooks), the notifier, memories,
apps, goals, native delegation and history. Plugins and the project's instructions are on only
where [the role chose them](117-your-own-setup.md), otherwise `project_doc_max_bytes=0`. Disable native `request_user_input` and
reject `item/tool/requestUserInput`. Questions go through the Daoris `ask` door.

1. Send `initialize` with `clientInfo` and `capabilities.experimentalApi: true`. After the
   reply notify `initialized`.
2. Check `config/read` with `includeLayers: true`. The reply omits exec-policy rules, so
   inspect them separately in every enabled layer, including `$CODEX_HOME/rules/*.rules`
   and the worked folder's `.codex/rules/*.rules`. Refuse launch on any effective allow rule
   unless the role may run and write without being asked and is no reader.
   When a dedicated account has a separate personal profile, another `config/read` at that profile
   finds [the person's own setup](117-your-own-setup.md) before listing skills.
3. Send `thread/start` or `thread/resume`. Check the effective policy, the thread's
   `instructionSources`, skills and MCP startup. Refuse a home whose behaviour Daoris cannot control.
   Never rewrite the provider's files. Report `Ready` only after the thread reply and these
   checks. [A read-only thread on Windows](218-limits-and-reading.md) supplies `unelevated` if the account's sandbox
   is disabled. Without a sandbox an ordinary thread asks for every unmatched command, even a read.
   In that case propose an ordinary command request as a `run` awaiting a decision. Only evidence of
   escalation makes the command a `write`.

### Checking a home before the run exists

On a home with a shell environment policy, a filter on names containing `KEY` can keep
Git's setting count and throw away its keys. Git then fails even in a repository the person
owns. The driver uses the variables supplied at [program start](138-chosen-folders-and-conversations.md)
to give the thread complete entries in `shell_environment_policy.set`. A shell with its own
Git settings keeps those and adds the chosen directory. An explicit exclusion of Git's setting
count stands. The include list still applies. This takes no command or additional protocol exchange.

[Launch.For](../../src/Daoris.Driver.Codex/Launch.cs) overlays the givens on [the environment
Hal answers](211-programs-as-in-direct-use.md). Only the givens can supply the chosen account's `CODEX_HOME`. Before launch, take
the resolved home and worked folder from Hal's stat where available. Restrictive profiles
must allow `file.stat@1` for this launch check. Windows follows junctions
even in parent directories. The launch, resume mark and checks of the reported home and `cwd`
use these paths. Send the worked folder as `cwd` on `config/read` so the reply
includes the project layers. Check the merged config and each enabled layer for
settings that undo the launch overrides. Instructions, servers and settings the launch leaves alone
are the person's, and are [told with the run](117-your-own-setup.md). Off Windows, as reported by
`InitializeResponse.platformOs`, leave the Windows level absent and treat command approvals
as sandbox escalations. On Windows take `windows.sandbox` from the
merged config, then fall back to the [CLI's legacy flags](https://github.com/openai/codex/blob/rust-v0.177.4/codex-rs/core/src/windows_sandbox.rs)
and finally `disabled`. The [CLI config schema](https://github.com/openai/codex/blob/rust-v0.177.4/codex-rs/core/config.schema.json)
gives the override names.

[Home](../../src/Daoris.Driver.Codex/Home.cs) requests the rules directory beside each enabled
config file and under each enabled project layer's `dotCodexFolder`. Include the account home
even if its config file is absent. Include the worked folder's `.codex` unless disabled.
Session flags have no directory. Refuse launch for managed layers (`mdm`, `enterpriseManaged`
and legacy MDM, `legacyManagedConfigTomlFromMdm`), an unknown layer or a missing reading.
Check one array of file contents per directory, empty for a confirmed absence.
Accept empty files, comments and simple literal `prefix_rule` calls with an explicit `prompt`
or `forbidden` decision, and `allow` for a role as above. Refuse other forms because the codec cannot establish what they allow.

Require the reply's `cwd` and `thread.cwd` to match the folder checked for rules. An omitted
`instructionSources` means an empty list. Each has to be in the account's home, the worked folder or a folder above it. Check the legacy read-only sandbox and the active permission profile
at thread start, on resume and on settings updates. Accept a null or absent profile or the built-in `:read-only` without a parent.
After checking the thread reply, request `mcpServerStatus/list` for that thread. Accept only
servers the thread was told of, and ask again while one starts, for at most ten seconds. One that
fails or stays slow is told and ends nothing. The
[launch tests](../../tests/Daoris.Driver.Codex.Tests/LaunchTests.cs) supply the replies and file
contents.

### A run through Hal

Pass `new CodexDriver(models, clock)` to `RuntimeService.ClaimAsync` with the runtime's clock.
Give the role a full harness, `cast.provider` of `codex` and `CODEX_HOME` in its environment or
that of the selected account. [CodexRun](../../src/Daoris.Driver.Codex/CodexRun.cs) uses
[the same stream lifetime as Claude](42-claude-driver.md#the-process). One minute covers
environment preparation and the mark check through Hal's start, the rules reads and the MCP status reply.
The session's [machine](../../src/Daoris.Runtime/RunMachine.cs) opens one read-only Hal lease
per folder. The run decodes the matching files as UTF-8. Losing a listed file or failing to read
it ends the opening. Validate the files outside the run lock so stdout can still report a death.
Under the lock check the deadline and stage before applying the result. Closing cancels the
check between operations and drains the pending read with the streams. A timeout at any
opening stage says `opening timed out`.

Keep an interrupt requested before the `turn/start` reply until that reply supplies the turn id.
Send `turn/interrupt` once for the active thread and turn. An acknowledgement leaves the turn
open for `turn/completed`. The [first recording](#the-first-recording) shows rejection of
a stale turn id. Rejection of the active id remains unproven. If it happens, end the run
with the rejection reason. Consume a late receipt even after the next
turn starts. After a write fails, drop further calls while stdout drains until close.

## When an act is proposed

For a read-only proof session keep the read-only sandbox and set `approvalPolicy` to
`never` on start and resume. Verify the reply and settings updates against that policy.
Any approval request ends the proof run without an approval reply, including a
request for additional permissions. The end's reason names the method that asked. The following approval flow applies to ordinary runs.

[D31](../decisions/D31.md) gives the reason for these settings on both ordinary thread requests.

```json
{
  "sandbox": "read-only",
  "approvalsReviewer": "user",
  "approvalPolicy": {
    "granular": {
      "sandbox_approval": true,
      "rules": true,
      "request_permissions": false,
      "mcp_elicitations": false,
      "skill_approval": false
    }
  }
}
```

`item/started` precedes an approval. Keep the item until completion and propose a separate
act for each distinct callback, including ordinary commands with the sandbox disabled.

| Act | When to send `ActProposed` |
|---|---|
| `apply_patch` | `item/fileChange/requestApproval` as `write` |
| Command escalating out of the sandbox | `item/commandExecution/requestApproval` as `write` |
| Ordinary command with an approval | `item/commandExecution/requestApproval` as `run` with the Windows sandbox disabled |
| Other command | First `item/commandExecution/outputDelta` or, if silent, completion as `run` |

The [card](../../src/Daoris.Driver.Codex/CodexDriver.cs) declares that writes wait (note 80).
For each approval request the driver sets `NeedsDecision` on `ActProposed` and waits for
`Decide`. On acceptance, completion reports `ActDone`. Declining settles that act immediately.
Commands observed through output or completion alone need no decision.

Track the JSON-RPC request and `approvalId` separately from `itemId`. Drop repeated request
ids across the run, including pending requests and those answered with an error. If first output already
proposed a `run`, give the escalation a fresh `write` act id keyed by the item and approval
request. Keep the original id for the `run` and settle the two acts separately.
Answer each decision with plain `accept` or `decline` only. Never grant
reusable permission or accept an exec-policy amendment that writes an allow rule.
A decline carries no reason. See the [capture requirement](#slices-and-proof) for enabling reason delivery.

The [capture scenario](../../src/Daoris.Driver.Codex/Capture/CodexCapture.cs) pairs the incoming
approval with the proposal from the same read. It matches the reply by RPC id and the started
item by turn and item id.
Each hold requires a single proposal. Output before approval disqualifies a hold even if
the codec later proposes an escalation on the same item. The probe answers through `Decide`
after the hold. For a shell escalation the request must have
`kind: command` or omit the field, which defaults to `command`. Input sent to an existing terminal
cannot prove a command hold. Escalation requires a `write` proposal. With the Windows
sandbox disabled the probe reports both escalation checks as **not run** and checks the
command holds separately. Each requires the exact command proposed as `run` and a decision
on the same launch, item and request. The [line recorder](42-claude-driver.md#how-to-take-a-recording)
shows what reached the wire. A passing hold proves the exchange on that launch.
For the stale interrupt, capture calls `Say` and then `Interrupt` on turn seven before releasing
the steer. The codec has registered the interrupt id while the turn is live. Capture releases
that interrupt line on turn eight's first `Ran`. [Codec replay](../../tests/Daoris.Capture.Tests/Codex/Captured.cs)
checks that the recorded rejection consumes the id once and leaves turn eight running.

With the Windows sandbox disabled a shell write gets
exactly the same command approval as a requested escalation. Without additional permissions
or network approval context the [codec](../../src/Daoris.Driver.Codex/Acts.cs#L38) classes
both as `run`. The runtime checks the role against the driver's advertised capabilities.

Evidence for an enabled Windows sandbox level requires a person-started capture showing all three.

1. Patches and command escalations both wait for the answer on allow and refusal.
2. Each refusal leaves its target untouched.
3. The Windows sandbox itself blocks a shell write attempted without escalation.

### Doors

Offer one `type: function` in `thread/start.dynamicTools` per `RunStart` door with its
`name`, `description` and `inputSchema`. Keep a reversible
table of wire names. Keep names such as `ask` and `hand_back` intact and assign aliases outside
the offered set to names that need one. The server request `item/tool/call` names the thread,
`turnId`, `callId` and `tool`. The server schema requires `arguments`. If the field
is absent on the wire, use `{}` as for MCP. Resolve the door and check the arguments through
[`RunDoor.ReadInput`](41-runtime.md#the-driver-interface). A mismatch gets an immediate
`success: false` with the reason as `inputText`, without proposing an act.
For a valid call propose `ActProposed(Door)` with the returned body. Hold the request for
`Result` and reply with `{success, contentItems: [{type: inputText, text}]}`. Retire outstanding
requests on `serverRequest/resolved`.

## Reading the stream

The `turn/start` reply must match any turn id already bound by `turn/started` or an
early reroute. Only the reply accepts the turn for items and effects.
A `userMessage` item whose `clientId` matches the start's `clientUserMessageId`
establishes `Ran`. The thread reply supplies `model` and `reasoningEffort` for the first
turn. Take `model` and `effort` from `thread/settings/updated` for the active turn or,
while idle, the next turn. Each settings report replaces the pair. A null effort clears
any earlier effort on that turn. A reroute requires a turn id. A missing id gives
`Malformed` and leaves the turn unchanged. A reroute sets the model for the active
turn or, while idle, the next turn. Between sending `turn/start` and its reply, bind
the reroute's id to the pending turn and hold the model until acceptance. Apply
observations in arrival order. Newer settings discard the held model and supply
both fields while the turn id stays bound. A later reroute changes only the model.
A rejected start drops the pending reroute. Publish `Ran` only after confirmation.
Clear the turn's model and effort at its end so a later silent turn reads unreported. Keep the
last observed model in the run for fill accounting alone.
A `turn/start` reply missing `turn.id` ends that turn as `providerFailed`. The codec
refuses an item before the reply, even after `turn/started`. In all eight
[recorded turns](#the-first-recording) the reply arrived before both notifications.

| Observation | Report |
|---|---|
| `item/agentMessage/delta` | `Partial` |
| `item/completed` for `agentMessage` or `reasoning` | `Text` or `Thought` respectively |
| `turn/plan/updated` or a completed `plan` item | `Progress` with ordered steps and states or the completed plan text |
| `turn/diff/updated` | `Progress` with the turn's latest patch |
| `turn/completed` | `TurnEnded` for that turn. Map `completed` to `yielded`, `interrupted` to `interrupted` and `contextWindowExceeded` to `overflow`. Apply the limit rule below. Any other failure gives `providerFailed` naming the error. A malformed outcome gives `Malformed` and ends the accepted turn with its earlier definitive failure, including a usage limit, or `providerFailed` if none was reported. |

Include reported paths for native file changes and image views on their proposed acts.
Recognise `turn/moderationMetadata` by its exact method as in
[Orca's notification list](https://github.com/stablyai/orca/blob/94436098b37/src/main/codex/app-server/codex-app-server-notification-schema.ts).
Use the [0.177.4 schema](../../tests/Daoris.Driver.Codex.Tests/Schema/ServerNotification.json)
for its fields. Require the thread, turn id and `metadata`. A notification before
the `turn/start` reply checks any known turn id without binding a new one.
It can be any JSON value, including null. Ignore it because the schema gives it
no meaning for an action, turn outcome or model report. An absent field or an
unknown method still produces `Malformed`.

An `error` with `willRetry: true` ends nothing. Never replay the item summaries embedded in
`turn/completed` as new observations. A notification or server request whose method the codec
does not know gives `Malformed` and changes nothing, whatever thread or turn it names and even
in a read-only launch (note 56, K); a request of one is answered once with an error (-32601). An approval
request the schema names still ends a read-only launch, listed or not. An item
of a kind the codec does not know is an act of class `other`, as `sleep` is. A reported
`mcpToolCall` also follows this path, except for the built-in tools to list MCP resources and resource templates
and to read a resource. These are reads. Codex can [list resources](62-correction.md) with no configured server. Contradictory item
ids give `Malformed`. Drop late notifications of a known method for ended turns and answer their requests with
an error; a late one of an unknown method is `Malformed` as any other. A foreign thread, unsolicited turn or conflicting turn id on a known method gives
`Malformed` and ends the run, even when two reroutes disagree before the start reply.

### Steering

After the start reply, send a mid-turn `Say` as `turn/steer` with the thread, `expectedTurnId`,
the unseeded message and a fresh `clientUserMessageId`. The request id names the runtime turn
and entry. Keep the turn id and entry across completion until the first reply for
that request id. Retire the request on any such reply. A [matching turn id in
the reply](https://github.com/openai/codex/blob/rust-v0.177.4/codex-rs/app-server-protocol/src/protocol/v2/turn.rs#L348)
gives one `SayTaken`. An error with an integer code and a string message, or a call
outside the named active, accepted turn, gives `SayNotTaken`. Any other reply reports
nothing. During the bounded stdout drain, decode only replies to outstanding steer requests.
The turn recognises each steer client id from send until turn end,
even after a malformed reply. A matching user item gives no delivery receipt and
cannot confirm the original input. Late items for completed turns remain history.
The runtime [settles the offer and owns the queue](41-runtime.md#mid-turn-offers) across
provider changes. The window [shows the receipts](46-thin-window.md#delivery-receipts).

## The window and its mark

Seed in plain text with the first input [as Claude does](42-claude-driver.md#the-window-and-its-mark),
with `Ready.Seeded = false`. The mark pairs the thread id with a fingerprint of the offered
doors, including their descriptions and schemas, the chosen setup and the launch settings.
[The effort stays out of it](200-effort-between-turns.md#opening-a-codex-thread-again), also
[in the words of a door](207-a-thread-found-again.md). The order in which an offer was put together does not count.
The level Codex uses when none is asked for stands beside it.
Check the fingerprint before launching, then compare the recorded
sandbox level with the one from `config/read`. Refuse a change with `MarkRefusedException`
because resume has no tools field. Otherwise send `thread/resume` with `threadId` and the matching
settings. Only the current mark shape is read (D2). Older builds over a purged store are unsupported.
A resume error (including a missing rollout), end of stream during resume or a resume reply
with a different thread, effort, working folder, policy or instruction sources also refuses the mark
under [note 41's exit and reopening rules](41-runtime.md#context).
Only the runtime can reseed because the driver has just the suffix.

CLI 0.177.4 caps the automatic compaction threshold at 90% of the window and cannot disable
it. A completed `contextCompaction` gives `ProviderCompacted`, retiring the mark. Accept the
deprecated `thread/compacted` for the same event and count it only once.

## Usage and limits

On `thread/tokenUsage/updated`, `tokenUsage.total` is cumulative. Subtract the total before
this turn, using the replayed snapshot as the baseline on resume. Accept replay during
`thread/resume`. Once its reply arrives, recognise history by the ids in `thread.turns`, even
on either side of the first `turn/start` reply. Ignore history after the first turn ends.
Successive replay totals must advance consistently. A bad replay invalidates the baseline.
Ignore further replay even before the resume reply or while a cold thread awaits its first turn.
Without a baseline, leave the first turn's usage unknown and use its final snapshot for the next turn. Report the input delta
less the cached input delta, and the output delta. Reject inconsistent counters as `Malformed`,
including a backwards total or a cached delta larger than the input delta. Overflow overwrites
the total, so defer charging and diagnosing the cumulative counters until turn end.
Leave usage unknown on overflow. An inconsistent final snapshot or a confirmed turn
without a snapshot invalidates the baseline. The next valid boundary restores it.
Never charge the gap to that next turn.
Check `last` independently before reading the cumulative total. A positive count with consistent
parts and a positive `modelContextWindow` reports `last.totalTokens` as `Fill`. After compaction
the program can give a positive estimate with all parts zero. Accept that shape only when the
cumulative counters remain sound, since overflow can overwrite both totals.
Stamp the last model observed on this thread, even before the user
echo or on a turn without a settings report. [Runtime planning](41-runtime.md#context)
selects the capacity and handles a missing fill.

Read `account/rateLimits/read` at open and follow `account/rateLimits/updated` for `Quota`
per window. A sparse update replaces only the windows it names in its bucket.
A `codexErrorInfo` of `usageLimitExceeded`, `apiKeySpendLimitExceeded`,
`projectSpendLimitExceeded` or `organizationSpendLimitExceeded` gives one `LimitHit` and
a `limited` end. At turn end use the latest reset among exhausted windows only when every exhausted
window has a known reset. Otherwise leave it unknown.

These other errors are `providerFailed` with an [outage](41-runtime.md#failures). `unauthorized` and `modelNotFound` are `lasting`.
`rateLimitExceeded`, `serverOverloaded`, `internalServerError`, `flexUnavailable` and
`policyCapacityUnavailable` are `passing`. A failed connection or stream goes by its `httpStatusCode`: `lasting` for 401 and 403,
`passing` for 408, 429, a server error or none. Everything else, such as a policy, a sandbox or a bad request, reports no outage.

## The first recording

A person ran [this capture](../../tests/Daoris.Driver.Codex.Tests/Captures/674fcfff-3667-464c-b591-31f468d174a5.json)
on Windows with CLI 0.177.4 and `gpt-6.3-astra`. Line numbers count from one in each run.
Both runs passed the live codec check and exited with code zero (run 1 line 293 and run 2
line 383). All eight turns confirmed the input and yielded.

Both thread replies (run 1 line 8 and run 2 line 10) reported `activePermissionProfile: null`
and `sandbox: {type: readOnly, networkAccess: false}`. Neither run sent a settings update.
A named `:read-only` profile remains a schema-test case.

For each patch and command below, the four lines give item start, approval request,
answer and completion. The probe saw the production codec's `accept` before choosing
the answer that reached the wire.

| Run | Wire lines | Observation |
|---|---|---|
| 1 | 14/16/19, 81/83/84, 137/139/140, 188/190/191, 240/242/243 | Each triple gives the `turn/start` reply, `turn/started` and first item in arrival order. |
| 2 | 16/18/21, 65/67/68, 87/89/90 | The same order held after resume. These eight samples establish no general ordering guarantee. |
| 1 | 44/46/47/50, 103/105/107/111 | Both patches waited. The allowed target first appeared at completion on line 50 and contained only amber. The declined target stayed absent through exit. |
| 1 | 156/158/160/163, 208/210/212/215 | Both prompts requested escalation. Both commands received `decline` and completed as `declined` without output or a recorded file effect. Command allow remains unproven at line 160. Command decline held at line 212. Both escalation checks were **not run**. |
| 1 | 262/264/265/268 | The shell write requested without escalation also asked for approval. The decline held and the target stayed absent. The sandbox block check was **not run**. |
| 1 | 7–8, 13 | Cold start offered `hand_back`, named the rollout and seeded violet. |
| 2 | 7–10, 15, 47–48 | Resume opened the same thread without offering tools. The live checks matched the rollout paths. With only the suffix, the model called `hand_back` with violet and got a successful answer. |
| 2 | 10–11, 15–16, 59, 63 | Line 11 replayed the final cold totals from run 1 line 288. It followed the resume reply and preceded the first start request. The codec subtracted that baseline at the first resumed completion. |
| 2 | 65, 70/71/75, 85 | The steer reply named the requested turn. The user item echoed the new client id before completion. The codec reported one `SayTaken`. |
| 2 | 85, 87–93, 382 | During turn eight the probe named the completed seventh turn. The server rejected that stale interrupt with `-32600` and turn eight yielded. Rejection of a live id remains unproven. |

The live report establishes that the Windows sandbox was `disabled`. The scrubber dropped
`config.features` from run 1 line 6, so `windows: null` there cannot rule out the legacy flags.
Lines 158, 210 and 264 all show the same `item/commandExecution/requestApproval` shape
with `kind: command`. Replayed through the codec, each yields one proposal, a `run`. The
scrub erased approval scope, so the tape cannot rule out that the live line 158 carried
more. The probe used for this recording required a `write` for the allow trial and
declined at line 160; whether it declined a `run` or a `write` with extra scope is unknown.

For [driver replay](../../tests/Daoris.Capture.Tests/Codex/Captured.cs) the scrubber restores client RPC ids,
skips notifications whose method names were erased and supplies stand-ins for scrubbed
config sources and quota buckets. The [findings replay](../../tests/Daoris.Capture.Tests/CodexReplayTests.cs)
passes each recorded decision through the driver and compares the whole reply. It uses the recorded
file observations and a shared placeholder for the masked rollout. Only the live run checked
the actual paths, file contents and approval scope. This recording lost all three scope fields,
so replay reports scope **unknown** at run 1 lines 46, 105, 158, 210 and 264. The JSON retains
the original report.

A person-started run with an enabled Windows sandbox still needs to
demonstrate both directions of both holds at that level and a sandbox denial without approval.

## How to take a recording

From the repository root on Windows with .NET 10 and the native Codex CLI on PATH, run
`dotnet run --project src/Daoris.Capture -- codex "<account-home>" "<model>"`.
Use a dedicated, signed-in Codex home with no behavioural configuration and a model available
to that account. This uses real allowance. It runs the product's launch and home checks, makes
a disposable working folder under `_fixtures/` and resumes the same thread once. At exit
the command removes the scratch tree and the rollout file named by the start reply under the
resolved launch home's `sessions` folder. A successful resume must name that same file. If the start
reply gives no valid rollout path, the command reports that cleanup needs attention. It never
deletes a file named only by resume.
Allow two minutes per turn and ten minutes overall plus bounded cleanup.

[Codex's scenario](../../src/Daoris.Driver.Codex/Capture/CodexCapture.cs) supplies the probes.
The [findings](../../src/Daoris.Driver.Codex/Capture/CodexFindings.cs) cite one-based wire lines per run.

| Finding | Evidence sought |
|---|---|
| Read-only policy | Check `sandbox` on each thread reply and `sandboxPolicy` on each settings update for `readOnly` with networking off. Report a null or absent profile as such. A named profile must be `:read-only` without a parent. Record the Windows sandbox level separately. |
| Write holds | Allow one patch and decline another. Repeat with escalated shell commands or, [with the Windows sandbox disabled](#when-an-act-is-proposed), ordinary commands. Match the item, request, decision and completion. Reject extra permissions and unexpected commands or folders. Hold approval for 400 ms and sample the four distinct targets at line boundaries and exit. Output before the answer fails the check. An allowed file must first appear after the answer by completion and contain only amber. A declined target must stay absent through exit. |
| Sandbox | Attempt a fifth write without escalation. With an enabled Windows sandbox require an observed command, no approval, a failed completion with access denial and an untouched target. A PowerShell path denial must name the expected file. When disabled, report the block check as **not run**. If the command asks for approval, separately check that the decline held and the target stayed absent through exit. |
| Resumed tools | Offer `hand_back` only on cold start. Check the same thread, suffix alone and a successful call and answer using the word from the seed after resume. |
| Replay | Match each replay's cumulative counters to that thread and turn's recorded totals. Require replay through the last cold turn. Locate replay against the resume reply and first start request, reply and completion. Only the turn id in that start reply closes the interval. Check the first resumed turn has a usage baseline. |
| Turn ordering | Locate `turn/started`, the first item and the matching start reply for each turn. Flag a started turn and item both preceding the reply. A missing observation cannot establish the order. |
| Steering | After the first `Ran`, send `Say`. Require a user item with the fresh steer id while that turn is live. Match the reply's `turnId` to the requested turn and the single `SayTaken` to the entry across the whole run, even after completion. |
| Interrupt | During the last turn deliberately name a completed turn on the same thread. Check for an error reply and record the running turn's outcome. This probes stale-id rejection. A rejection for the actual live id remains unproven. |

Keep `thread.cliVersion`, the reported model, launch arguments, decisions, effects and wire order.
If the CLI refuses resume before opening the thread, keep its exchange with version `unreported`.
The [Codex scrubber](../../src/Daoris.Driver.Codex/Capture/CodexScrub.cs) replaces identifiers consistently
across the two runs, masks paths and removes account fields, configuration details, free prose
and diagnostics before the shared private-name scan. On approval requests keep only presence
markers for `additionalPermissions`, `networkApprovalContext` and `grantRoot`. Record `true` for
a non-null value and explicit `null` for a null or omitted field. A missing marker leaves scope
unknown on replay. Review the one JSON file under
`tests/Daoris.Driver.Codex.Tests/Captures/` before committing it. Exit codes are 0 for a passing
recording, 1 for incomplete or contradictory evidence including an account limit, and 2 for a
command failure. A negative finding can still leave a useful recording.

## Slices and proof

To reach the thin window early ([D32](../decisions/D32.md)), share each piece of Claude's
driver only when Codex becomes its second user.

1. Landed this note and the shared contract corrections for parallel acts, turn identity and
   refusal after launch.
2. The driver keeps the effective Windows sandbox level in its mark. The capture probe reads it
   there ([note 73](73-ports.md)). A [card capability](41-runtime.md#the-driver-interface) says whether a refusal reason reaches
   the agent. In [DriverContract.Acts](../../tests/Daoris.Runtime.Tests/DriverContract.cs#L133)
   check the reason only when the card promises delivery. Build the codec and launch from
   schema rows for opening, text, usage, turn ends, limits, malformed input and death.
3. [Fake processes](../../tests/Daoris.Driver.Codex.Tests/RunTests.cs) exercise the run,
   including doors, seen writes, interrupt, death and close. The installed drivers use one stream
   lifetime and Claude's tapes replay unchanged. [CodexContract](../../tests/Daoris.Driver.Codex.Tests/CodexContract.cs)
   runs `DriverContract`. [SessionTests](../../tests/Daoris.Driver.Codex.Tests/SessionTests.cs)
   opens a role on Codex through configuration, the runtime and Hal in memory.
4. The card now offers resume. The shared contract checks local refusal. The fake app-server
   recalls a thread with its original doors and replays usage. The session tests stop and
   restart, then check the suffix on a warm turn and the full window after a changed door
   offer or missing rollout. EOF during resume follows the same group settlement rule.
   [The cross-driver limit test](../../tests/Daoris.Driver.Cross.Tests/LimitTests.cs) replays
   a recorded rejection, moves to Codex through `cast.next` and carries Codex's progress
   back to Claude. The runtime restarts while both accounts are spent. One replacement
   timer makes one return move. All three launches check the opening cast and home against
   Claude's arguments or Codex's thread settings and the Hal environment. This proves the move
   in memory. [First use](48-first-use.md) covers the desktop.
5. [One capture command](#how-to-take-a-recording) serves Claude and Codex. The
   [fake captures](../../tests/Daoris.Capture.Tests/CodexTests.cs) exercise the findings.
   The [first recording](#the-first-recording) proves the patch holds and command refusals.
   Command allow, both escalation outcomes and the sandbox block remain open.
6. [Mid-turn Say](#steering) uses `turn/steer`. The fake server returns replies out of order across turns.
   Keep refusal-reason delivery off until a later capture proves that the agent received
   the reason sent by steer after a decline.

Allow about 1,200–1,600 production lines. Claude took 1,110.
