# 42: the first real driver, Claude Code (D28)

Layer 3 proves its interface (note 41) by building one driver of layer 4 in full mode. Design 63 began with
one purpose brief and two designers of different families. Claude Code comes first, Codex over app-server
second. The test of a driver is what the agent could do after Daoris said no.

## Its parts
- **The codec.** From the program's lines to reports, and from the run's calls to lines. It knows the
  protocol, including which control request a reply goes with. It translates and decides nothing.
- **The launch.** From the start of the run to the program, arguments, folder and environment Hal takes.
  A replay can read that description and play both sides of stdio without starting Claude.
- **One run.** It joins the two. It holds the program's streams, the turn's number and the calls still
  awaiting their answers. The session, its entries, the decision to retry and the clock belong to the runtime.

Orca drives Claude through the Agent SDK. We take its two-way stream for permission asks, served tools
and limits, the separate home for each account and the bound on draining streams. Hal owns the tree,
so the driver needs no SDK spawner or process supervisor. The shapes below follow Anthropic's Python
SDK and the TypeScript declarations. The capture command checks them against the CLI a person supplies.

## The card in full mode
Until the product runs end to end, the only judgement is the permission decision at the kernel's gate
(owner 12-12, [AGENTS.md](../../AGENTS.md)). The launch removes a tool only when it breaks
the runtime's model of a run. Reaching outside the folder or session is no reason to remove it.

The CLI's ask list requests a prompt. The launch names every own tool in it, so the card says that every own class
waits ([note 80](80-effective.md)). Whether an act was decided or only seen is told for each act.

| Class | What the card can say | Evidence to keep |
|---|---|---|
| `write` | Waits, for file changes and writes outside the session | Each tool waits, and a refusal leaves its target alone |
| `run` | Waits, for Bash and PowerShell | Every execution tool of the recorded CLI waits for the inline ask, including on refusal |
| `door` | Decided | The SDK MCP server waits for Daoris's result |
| `read` | Waits, for Glob, Grep and Read | Read waits, then gives the file's contents. Glob and Grep are not exercised |
| `fetch` | Waits, for WebFetch and WebSearch | Neither is exercised |
| `helper` | Waits, for a foreground Agent (Task) | Check the helper and the acts it reports separately |
| `other` | Waits, for the remaining available tools, including ListAgents. AskUserQuestion is sent back at once | None is exercised |

For a completed probe, capture compares the tools in `system/init` with the classified set.
An unknown tool fails the check. A report of `write held` covers only that inventory. A claim
for the whole class needs evidence that every write tool waits on both allow and refusal.
The seven prompts exercise only `Write` in that class. Proving the holds class by class remains open.
The contract checks the denial's reason at stdin. Capture checks separately whether the agent can quote it.
The wiring can give `ClaudeDriver` known models and windows. The desktop uses explicit model
values and [account discovery](#account-access). The runtime supplies its `TimeProvider` for
the handshake and shutdown bounds.

Each act id is used once in a turn. An ask on an available tool of the provider's own becomes
an `ActProposed`. Publishing or sending content outside the session belongs to `write`.
Each ask for one of these tools waits for the runtime's `Decide`
through the same `act.own.write@1` permission as a file change (note 41). Left in `other`, they
would be judged by that class's rule. Capture still has to prove the hold for each tool.

Report file locations on read and write proposals, including a positive read offset when given.
A successful top-level `TodoWrite` reports the ordered steps and their states through `Progress`.
An unfamiliar list shape leaves the previous plan intact and still delivers the tool result.

The driver answers two asks by itself. It allows a door's, which is decided at the door's own call,
and it sends AskUserQuestion back to be asked in words ([119](119-coming-back.md)). Every other ask
waits, so capture delays its call to `Decide`. The [capture scenario](../../src/Daoris.Driver.Claude/Capture/Scenario.cs)
still watches the [stream tap](../../src/Daoris.Driver/StreamRun.cs) and withholds an allow that the
driver sent without a decision. Its finding then says `production allowed` and fails.
The class summary records whether the CLI waited for both probe answers.
On allow, the result becomes `ActDone`, even on tool error. On refusal the runtime already has the
outcome. `Decide` marks the use refused so the reader consumes the denial without a second outcome.
An explicit success after refusal is malformed.

## Account access

For [Accounts](51-surface.md#accounts-and-roles-slice-3) run
[`claude auth login`](https://code.claude.com/docs/en/cli-reference) in the configured
`CLAUDE_CONFIG_DIR` with the account's tool path, [where the account lives](102-execution.md). Surface the
HTTPS address from either stream.
After success or on a check, read `claude auth status` for the signed-in flag, identity and
any expiry. Record the login exit and the reported identity before checking models. A signed-out
reply remains signed out. A signed-in account can advertise model values in the SDK initialize reply over
stream-json. Close that program before sending any user input. Read usage from the existing
`rate_limit_event` during work. The driver reports a blocking rejection only when overage
does not allow work. An account without that evidence has unreported usage.

## The launch
The session's consumer asks Hal through `IMachine`. `Launch.For` builds a value with the program, arguments,
folder, environment, session UUID and doors. Capture uses the product launch so its evidence applies to
ordinary runs. Run `claude -p --verbose` in the place's folder with these givens.

- Stream-json in and out, partial messages included.
- `--permission-mode manual --permission-prompt-tool stdio` and inline `permissions.ask` for
  `Write`, `Edit`, `NotebookEdit`, `DesignSync`, `PublishPlugin`, `SavePlugin`, `PushNotification`,
  `ShareOnboardingGuide`, `Artifact`, `SendUserFile`, `ClaudeDesign`, `Bash` and `PowerShell`.
  Reads have no launch restriction by folder.
  The installed Claude Code 2.1.346 lists `manual` among the modes in
  `claude --help` (also in the [CLI reference](https://code.claude.com/docs/en/cli-reference#cli-flags)).
- `--setting-sources ""`, so no setting source opens by itself. [What the role chose](117-your-own-setup.md) of the person's
  and the project's setup is handed over part by part. The inline MCP configuration carries Daoris's own server, and
  `--strict-mcp-config` keeps out any server not named, unless a chosen plugin brings one. A capture chooses nothing. Proving
  that no `CLAUDE.md` or settings file was read then requires a dedicated home.
- The model and effort of the cast, and either `--session-id` with a fresh UUID or `--resume` with the mark.
- Start with [the environment Hal answers](211-programs-as-in-direct-use.md) and the account home supplied to the driver. Overlay the givens,
  including `CLAUDE_CONFIG_DIR` when the attempt names its own account home. Apply the turn settings below last.
  Take nothing from the driver's own process. The model is already resolved by the runtime. Omit an unset effort.
- Set [`client_composed:true`](https://code.claude.com/docs/en/agent-sdk/typescript#sdkusermessage)
  on every user frame so initial slashes stay text (`sdk.d.ts:7520–7523`). Choose no main agent
  with its own [`initialPrompt`](https://code.claude.com/docs/en/agent-sdk/typescript#agentdefinition).
  Pass no channel or remote control flags.

### Exclusions
For a read-only session pass `--tools Read,Glob,Grep` to limit the built-in tools.
Allow only the Daoris doors the runtime supplied, `hand_back` for proofs and also
`record` and `status` for retrospectives. Keep the same restriction on
permission requests, streamed and completed tool uses and MCP calls. An unexpected
tool ends the run before the driver can grant permission or accept a later verdict. The end's reason names
the tool, where any other broken launch says only that.

Use [`--disallowedTools`](https://code.claude.com/docs/en/cli-reference#cli-flags) for these three reasons only.

- Only the runtime starts a turn. Remove `Monitor`, `CronCreate`, `ScheduleWakeup`, `SetGoal`,
  `RemoteTrigger` and `Workflow`.
- Only the runtime starts or wakes another session. Remove `SendMessage` and disable agent teams
  through the environment.
- The runtime gives the agent its place. Remove `EnterWorktree`, `ExitWorktree` and
  `Agent(isolation:worktree)`. Keep the helper in that place.

### Keep the runtime in charge of turns and compaction
The launch sets these [environment variables](https://code.claude.com/docs/en/env-vars) and inline settings.

- Apply `DISABLE_AUTO_COMPACT=1` after the givens on every launch, including resume.
  It overrides `autoCompactEnabled` and disables both automatic and idle compaction.
  The manual `/compact` command remains available to the CLI. Daoris sends no commands.
- Set `CLAUDE_CODE_DISABLE_BACKGROUND_TASKS=1` for Bash, PowerShell, subagents and forked skills.
  Leave `CLAUDE_AUTO_BACKGROUND_TASKS` unset and set `CLAUDE_CODE_DISABLE_AGENT_VIEW=1` for
  background sessions. Set [`CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS=0`](https://code.claude.com/docs/en/agent-teams)
  so a named helper cannot launch a teammate in another session.
  [Monitor](https://code.claude.com/docs/en/tools-reference#monitor-tool)
  runs separately and can wake the agent for each event.
- Set [`CLAUDE_CODE_MCP_AUTO_BACKGROUND_MS=0`](https://code.claude.com/docs/en/mcp#automatic-backgrounding-of-long-tool-calls).
  Offer the Daoris SDK server without task capability. [Stream-json MCP tasks](https://code.claude.com/docs/en/mcp#what-a-call-needs-to-become-an-mcp-task)
  also need automatic backgrounding enabled. The environment reference scopes
  `CLAUDE_CODE_DISABLE_MCP_TASK_BACKGROUND` to interactive terminals.
- Set [`CLAUDE_CODE_DISABLE_CRON=1`](https://code.claude.com/docs/en/scheduled-tasks#disable-scheduled-tasks)
  to stop existing schedules, `CronCreate` and `/loop`. `ScheduleWakeup` reschedules a loop.
  [`RemoteTrigger`](https://code.claude.com/docs/en/tools-reference) can start a separate cloud task.
  Set [`CLAUDE_CODE_DISABLE_WORKFLOWS=1`](https://code.claude.com/docs/en/workflows#turn-workflows-off).
- Set [`crossSessionInbound: "refuse"`](https://code.claude.com/docs/en/cross-session-messaging#non-interactive-sessions).
  Even `-p` can receive messages from another session. Excluding `SendMessage` covers the other direction.
  Use no [channels](https://code.claude.com/docs/en/channels).
- Empty setting sources alone leave managed and plugin hooks possible, and a chosen plugin can have some. Supply no SDK
  hooks. Set [`disableAllHooks: true`](https://code.claude.com/docs/en/hooks#disable-or-remove-hooks)
  to keep out `SessionStart.initialUserMessage`, `asyncRewake` and the
  [`/goal` evaluator](https://code.claude.com/docs/en/goal#requirements). Exclude `SetGoal` as well.
  Resume no transcript with an active goal. Inline settings cannot silence managed hooks. If policy
  still supplies prompts or wakeups, the launch is broken.
- Set [`CLAUDE_CODE_RESUME_INTERRUPTED_TURN=0`](https://code.claude.com/docs/en/env-vars). A
  [deferred tool call](https://code.claude.com/docs/en/hooks#defer-a-tool-call-for-later) can also run
  on resume without a new prompt. Load no `PreToolUse` hook that defers and resume only Daoris's
  own transcripts. A true `resumes_deferred_tool` on the initialize reply precludes `Ready`.
  It or a `resume_reason` on a reply proves a broken launch (`sdk.d.ts:5331–5333,4169–4171,6500–6502,6753–6755`).

### The 28 tools at the first init
Line 12 gives the spellings. Classes belong to the card. The [tools reference](https://code.claude.com/docs/en/tools-reference)
describes the built-ins. The three names marked with an asterisk are absent from its table. Their treatment is inferred
from the related features. The inventory proves presence alone.

| Tool on the wire | Class | Current launch and reason |
|---|---|---|
| [Task](https://code.claude.com/docs/en/agent-sdk/typescript#builtin_tool_names-and-legacy_tool_name_aliases) | helper | Ask for a foreground Agent. Disable teams and disallow [`Agent(isolation:worktree)`](https://code.claude.com/docs/en/permissions#match-by-input-parameter) so a helper stays in the same session and place. |
| AskUserQuestion | other | Ask, and sent back at once. Its form reaches nobody here, so the agent is told to ask in its reply and end its turn ([119](119-coming-back.md)). |
| Bash, PowerShell | run | Ask on every launch. Capture still has to establish that every execution tool waits (D28). |
| [DesignSync](https://code.claude.com/docs/en/commands)\* | write | Ask. Publishing a design system uploads project content. |
| Edit, NotebookEdit, Write | write | Ask. Each changes file contents, wherever the target is. |
| EnterPlanMode, ExitPlanMode | other | Ask. Plan in the session. |
| [EnterWorktree](https://code.claude.com/docs/en/tools-reference#enterworktree-tool-behavior) | other | Disallow. Daoris picks the working copy. Claude cannot create or switch to another. |
| ExitWorktree | other | Disallow. Leaving or removing a copy belongs to Daoris. |
| Glob, Grep, Read | read | Ask. The launch adds no folder restriction on reads. |
| ListAgents | other | Ask, as for the spelling `ListPeers`. Listing sessions only reads and cannot wake a recipient. |
| [McpTaskCheck](https://code.claude.com/docs/en/mcp#mcp-tasks-that-run-on-the-server)\* | other | Ask. Check the state of an MCP task without starting a turn, waking a session or changing place. |
| [PublishPlugin](https://code.claude.com/docs/en/plugins/publish)\* | write | Ask. Distribute a plugin outside the session. |
| `SavePlugin` | write | Ask. Save a plugin. |
| PushNotification | write | Ask. Notify the owner on another device. |
| ReportFindings | other | Ask. Report structured review findings in the session. |
| [SendMessage](https://code.claude.com/docs/en/cross-session-messaging) | other | Disallow. A message can start a recipient's turn and an idle notice can wake the sender. |
| ShareOnboardingGuide | write | Ask. Upload a guide and create a share link outside the session. |
| Skill | other | Ask. Run a skill in the conversation. Its tool calls have their own classes. |
| TaskStop | other | Ask. Stop a session task. Teams and background tasks are disabled. |
| ToolSearch | other | Ask. Discover tools in this session. |
| WebFetch, WebSearch | fetch | Ask. Both are available. |
| [mcp__daoris__hand_back](https://code.claude.com/docs/en/agent-sdk/custom-tools) | door | The runtime decides the registered MCP call because handing back a result ends the session. |

Three further tools were absent from line 12. Ask for all three as writes when available.

- [Artifact](https://code.claude.com/docs/en/tools-reference) publishes a file to claude.ai.
- [SendUserFile](https://code.claude.com/docs/en/tools-reference) sends a file to the user's device.
- [ClaudeDesign](https://code.claude.com/docs/en/tools-reference) is absent from the reference table.
  Daoris includes it because its [project operations](https://harness.dtmont.com/claude-code/tools/#claudedesign)
  can write files outside the session.

An ask or use of an excluded tool breaks the launch, including worktree isolation under either
`Agent` or `Task`. A turn starter in the inventory also breaks it. Recognise the other excluded names
in the first inventory so the original run can replay. In an ordinary run an unasked shell or
web action still counts as seen if reported. Check the inventory at every `system/init`. Recognise `ProposeGoal` as
the legacy turn starter for `SetGoal` (`sdk.mjs`, `LEGACY_TOOL_NAME_ALIASES`) and `Task` for `Agent`.
The known built-ins and aliases include those classified as `other`. A newer CLI adds tools before
the card knows them, so a built-in outside the known set leaves the
init line readable and its checks still run: a turn starter breaks the launch, and a use of the new
tool is classed `other` and reported or asked as Claude does it. Capture's probe itself checks
every init tool against the card (`Codec.Classify`) and stays unproven until the card classifies
the new one. A Daoris door that was not offered, or an absent offered door, makes
the init line `Malformed`.

The first recording excluded only the six turn starters. Its ask list named the three file tools and
both shells. Replay checks the four added exclusions, and that the launch now asks about every tool that
recording asked about or listed. The other arguments must agree apart from a fresh session UUID. The new settings still need a real capture.

### A session through Hal
Include `new ClaudeDriver(accountHome, models, clock)` among the drivers passed to
`RuntimeService.ClaimAsync`. Use the runtime's clock and give each model its window in tokens.
Set `cast.provider` to `"claude"` in the settings' defaults or role, with the full harness.
The runtime matches that provider to the driver's card unless the start supplies its own cast
(note 41). The CLI and its shell get the person's search path, folders and tools from
[Hal's environment](211-programs-as-in-direct-use.md). A `PATH` in the session's `env` replaces that search path.

The runtime's [`RunMachine`](../../src/Daoris.Runtime/RunMachine.cs) sends the launch through the
session's consumer to the Hal service. The service uses its platform's `IProcesses`, `SystemProcesses`
on Windows. The existing start attachment carries both directions of the conversation. Only the
driver needs to know how to frame the lines.

### The process
Claude, Codex and Grok share [StreamRun](../../src/Daoris.Driver/StreamRun.cs) and its
[stream loops](../../src/Daoris.Driver/Streams.cs). Each driver supplies the lines for its
protocol, including the interrupt, and translates replies under the run's lock.

`IMachine.StartAsync` gives a `CallResult<ProgramStarted>`. The successful value names the tree and
pid and carries a `ProgramStreams` attachment. If the run cannot be built, the driver asks Hal
to kill the tree under a bound and releases any attachment before failing.
The run splits Output and Error on LF before decoding each line as UTF-8. During routing, bad UTF-8 on stdout
becomes one `Malformed` with the line's bytes in hexadecimal (`0x…`). Reading continues so
the runtime can decide what to do. Losing stderr only ends diagnostics on that stream.
Calls and reads change the protocol under one lock. One writer sends their queued lines
to Input in order, with LF and no BOM. One minute on the driver's clock covers mark validation,
environment and transcript reads, Hal's start and the opening handshake together.
On timeout or cancellation withdraw an outstanding start.
If it still returns a tree, the starter makes the same bounded kill and releases the attachment.
The [life](47-run-settlement.md#3-one-settlement-input) owns the group even while the reply is outstanding.

An accepted interrupt ends a turn and keeps the run. On disposal interrupt work still going on,
except when capture closes on a rejected limit. Disposal, EOF,
a broken launch and cancellation during opening share one close. Finish stdin, ask Hal to stop the tree,
wait for `IMachine.EndedAsync` and ask for a kill if it still lives. Allow two seconds per shutdown
step, including the final drain. Release the attachment once. Give Hal's tree name in `Ready` for
`run.opened`. An exception while routing a line, including while delivering a report, or while
writing stdin ends the run with its reason. The run reports one end with the reason, the exit
when known and the last 16 lines of stdout and stderr together. The same lock decides readiness,
timeout and cancellation. Cancellation that wins before `Ready` sends nothing to the sink.
Once `Ready` wins, `Open`
hands over the run and the sink gets one `RunEnded` even if opening was cancelled.
Before readiness the run holds reports for delivery after `Ready`. If it dies first, the
last lines go on `RunEnded`. Once close begins, `StreamRun.Route` stops decoding. Drained lines
still reach the capture hook and diagnostic tail. They produce no new codec reports.

The runtime routes `proc.ended@1` to the starter's `RunMachine` while serving.
`run.closed` keeps the exit code and last lines from `RunEnded` when available.
The life bounds disposal, then waits for [group proof](47-run-settlement.md#3-one-settlement-input).
A later exit can finish disposal but cannot change the record. At shutdown the
runtime stops routing exits and leaves the trees to Hal without writing a close.

On a runtime restart [the life](41-runtime.md#failures) needs proof from Hal for each unmatched
`run.opening` before the runtime writes `run.closed` with reason `lost`, even before residency.
On an application restart the old Hal [drains its table](38-hal-service.md#6-groups-and-programs) on stop and
disposes every tree. If Daoris dies, Windows ends the tree through its
[kill-on-close job](../../src/Packages/Daoris.Hal.Windows.Processes/SystemProcesses.cs). The new Hal has no
entry for the tree named in `run.opened`.

## Reading the stream
`Codec.Read` takes the protocol state and one stdout line. The state holds the session UUID,
turn number, input UUID, offered doors and pending controls. A successful read publishes
the new state and reports together, with any initialization, control error, refused mark or incoming request.
Unknown lines and control subtypes produce `Malformed` with the raw line. A line whose `type` the
codec does not know changes nothing, whatever session it names, and is never a broken launch; an
unknown control subtype still adds its refusal to the pending controls, and an unknown system
subtype naming another session is still a broken launch. The codec never
infers an act from a malformed line. A mirror error leaves the run open. Recognise the
system subtypes `commands_changed`, `thinking_tokens` and `vcs_state_changed` by their exact
names, as Claude Code 2.1.352 sent them in the 12-19 real run, and ignore them: they carry no
act, turn outcome or model report, and no capture has recorded their fields yet. Any other
unknown subtype stays `Malformed`. At EOF (`null`)
it reports outstanding unasked uses in order and signals EOF to the run, preserving the
mark and pending requests.

### Initialization and turn identity
The successful [initialize reply](https://code.claude.com/docs/en/agent-sdk/typescript#sdkcontrolinitializeresponse)
matches the outstanding request. It need not name the session. The driver uses the UUID
chosen for launch as the mark in `Ready` (`query.py:612–657`, `client.py:259–275`).
The first input can now go. `system/init` belongs to each turn (`query.py:118–131`,
`sdk.d.ts:7050`). An init while idle breaks the launch.

Only `Turn(number, input)` opens a turn. Top-level replies can name only that input
in `user_message_uuid` or `user_message_uuids`, including on init and requesting status.
A nonhuman `origin` on a user frame or result identifies an injected turn even if it
included our prompt (`query.py:134–143`, `types.py:1991–1997`). An injection, foreign
input, change of session, or turn traffic while idle breaks the launch, except the one result
that [refuses the mark](#the-window-and-its-mark). A broken launch
reports `Malformed` and ends the run once, with no further routing.

The shared protocol lists clear, plan exit, fresh session and onboarding resets
(`sdk.d.ts:6058–6069`). [Only clear and its aliases reset a query](https://code.claude.com/docs/en/agent-sdk/typescript#sdkconversationresetmessage).
Daoris sends no commands. A `conversation_reset` breaks the launch and ends coverage on
the old mark. The codec still reports a top-level `compact_boundary` as `ProviderCompacted`
if one arrives, including in replay.

### Delivery and results
For a repeated message UUID the envelope and earlier blocks must agree before added blocks
count. Streamed text deltas are deduplicated by UUID. At the result, release the turn's
messages and delta ids. Retain the last result if it has a UUID. Only an exact repeat can
reuse it. A conflicting result breaks the launch.

The first evidence of delivery produces `Ran`. Later evidence can refine the model. Its effort is the one
[the settings last named](200-effort-between-turns.md#claude) for that model. A top-level
result ends the turn even without an input stamp, as on interruption or older CLIs.
An unstamped result alone cannot confirm delivery. The turn totals come from `result.usage`.
Malformed optional token usage produces `Malformed` and no token totals. A numeric
`result.total_cost_usd` supplies its original amount and USD independently of the tokens.
Keep each reported total on its own since the provider can include earlier turns in it.
A valid result still ends the turn.
[`Fill`](130-model-window.md) pairs the main conversation's latest request with its model's window.
The result's `modelUsage` names the capacity. The request's own `usage` supplies input, cache reads and writes,
and output. A capacity can arrive without a count. Cumulative charges remain separate.
Where the program can take the next input while reporting [context details](131-context-details.md),
the driver asks for a summary on the same control stream after the answer. Its estimates describe
the parts. The driver's own reading of the count and window still supplies the total and capacity.

Rate limits belong to the run and never start a turn. Each `rate_limit_event` reports
`Quota` with its status and any reset, overage status, utilization and window type.
A rejected limit with no allowed
overage reports `LimitHit`, with the reset where known. The codec uses typed evidence,
including `five_hour_line_reached` and a failed API result with status
429 on a limited turn. It leaves wording, clocks and retries to the caller.
`prompt_too_long` and `blocking_limit` end the turn with `overflow`. The program stops at
`blocking_limit` before sending a context too long for the model, which spends nothing of the account.
A failed API result reports an [outage](41-runtime.md#failures) by its status: `lasting` for 401 and 403, `passing` for
408, 429, a server error or no status, and none for any other. An unknown
`subtype` or `terminal_reason` produces `Malformed` and ends the turn with
`providerFailed` naming the value. A provider failure can leave the run open.

## The window and its mark
A cold run gets the plain rendering of note 41. Put the rendering and a blank line before the first
input in one user frame. A separate `shouldQuery:false` seed has no confirmed receipt yet and risks
starting a turn. Leave `Ready.Seeded` false. Only provider output can confirm that frame.

The session UUID is the resume mark. The runtime checks the cast and the exact prefix.
After Daoris changes spans it sends the compacted rendering cold on a fresh UUID. A summary
itself gets a separate cold launch with only its selected span and prompt, without Daoris doors.
Neither that UUID nor one from a provider-reported compaction can resume work. Before a warm launch the
driver checks for `projects/<project>/<uuid>.jsonl` under this account's home. Use the given folder
with each non-ASCII-alphanumeric character replaced by a hyphen and the
[SDK project suffix](https://github.com/anthropics/claude-agent-sdk-python/blob/fbab8c5abe4a/src/claude_agent_sdk/_internal/sessions.py)
past 200 Unicode code points. Capture tests the supplied folder. Whether the CLI uses the SDK's
realpath and NFC for a linked folder or a decomposed name remains open. The driver uses the supplied spelling
because `IMachine` cannot resolve links. A missing transcript refuses the mark.
The file can also be there and hold no conversation: Claude writes its own first lines before the
first message, and a stop within seconds of the first turn leaves just those. Asked to resume it, Claude Code 2.1.355
writes a `result` in place of the handshake, with `startup_failure_reason` set to `resume_target_not_found`,
and exits with 1. It says the same without a file. On a launch that resumes, this refuses the mark too.
The CLI also uses this reason for a conversation it cannot reach for now. Opening cold from Daoris's own record is right there too:
only what Claude alone had kept is lost.
Only that field decides, never the words in `errors`. A result with any other reason, or on a launch that
resumes nothing, is a broken launch.
A warm launch that loses stdout before the `initialize` reply or receives an initialization error
can also refuse the mark, without reporting a death or spending a retry. If stdin breaks first, stop
taking calls and give stdout two seconds to deliver buffered reports, including a possible `Ready`.
At EOF or the bound, report any unasked acts and settle the loss. A warm opening can refuse
the mark only for a loss detected before `Ready` and before close begins. Throw
`MarkRefusedException` after the bounded close. Only a refusal permits the
[runtime's cold reopening](41-runtime.md#context), after Hal proves the group empty.
An initialize timeout gives `RunEnded`. The [retry policy](41-runtime.md#failures)
applies even when the tree's exit code is missing.
A successful `--resume <uuid>` gets just the suffix.
Advance coverage on `Ran` from provider output confirming the turn input and any seed sent with it.
The first capture confirms delivery of the combined frame. Recall of the seed and the warm path
still await capture.

### Who queues a message
The card says `MidTurn = false`. The runtime keeps messages for the next `Turn`. If called with a late
`Say`, return `SayNotTaken` without writing a user frame. [Claude Code can fold queued text into
the turn between tool rounds or send it automatically after the turn](https://code.claude.com/docs/en/interactive-mode#queue-messages-while-claude-works).
The [0.3.346 declarations](https://unpkg.com/@anthropic-ai/claude-agent-sdk@0.3.346/sdk.d.ts)
say `cancel_async_message` can miss a message already dequeued (4447–4451). By the result,
`queued_turn_count` can already promise another turn (6709–6711). A read cannot prevent that turn.
A `tool_progress` heartbeat is neither an answer nor another tool call. In the desktop run with CLI 2.1.355
the driver saw 40 such frames from tools in progress. It checks the session and leaves the turn alone.

A positive `queued_turn_count` is a broken launch. The driver writes no offers. Consume
[`command_lifecycle`](https://github.com/anthropics/claude-agent-sdk-python/blob/fbab8c5abe4a/src/claude_agent_sdk/_internal/query.py#L1428)
even after the result. With no offers it has no receipt to settle. Enabling offers later needs
a way to bind a send to the open turn or decline it, a UUID per offer and a receipt or a return
for every one, even on interruption. A result can name only 64 inputs (`types.py:2011–2018`).

Send [interrupt](https://code.claude.com/docs/en/agent-sdk/streaming-vs-single-mode#interrupt-claudes-response)
without `cancel_queued` (`query.py:1098–1101`). A matching rejection ends the run with the
provider's reason. If the interrupt is still in hand the runtime ends the turn
`interrupted` without retrying. On acceptance the driver waits for the result. The
[receipt](https://code.claude.com/docs/en/agent-sdk/typescript#sdkcontrolinterruptresponse)
can list the turn's own input in `still_queued` before the first turn starts. The CLI latches the
interrupt and starts that turn aborted, with a result. A later queued send can still run. A crash
can put the error result before the receipt (`sdk.d.ts:5404–5423`). Keep the interrupted input UUID
with the request until its receipt, even across a turn boundary. A foreign UUID there proves
a broken launch. The SDK's idle exit without a result is between turns with no prompt outstanding
(`client.py:747–753`).

## Permissions and doors
A permission ask proposes a provider tool once with the ask's input, even if the CLI
normalised it. Keep a tool use open until its ask or result establishes whether it waited.
The ask's `agent_id` and observation's `parent_tool_use_id` must agree on whether the caller
is a child. Child tools count. Their text, model and turn end stay out of the parent
conversation. Server-side blocks need no local act.

The SDK accepts `tool_result` in user and assistant messages
(`message_parser.py:124–131,151–193`). An unasked use is proposed alongside its result,
or before turn end or EOF if no result comes. This lets capture detect an unasked write.
Only the pending request owns a tool use. A malformed request with a fresh id retains its
kind and JSON-RPC id for the error answer. A repeated live id gives a diagnostic alone.
The original request keeps its one answer. Cancellation frees the request id and leaves
the proposal on the use.

Give Claude the doors in `RunStart` alone. Each `tools/list` item carries the door's
`name`, `description` and `inputSchema`. Offer a server of type `sdk` in `--mcp-config`, answering the `mcp_message` control
requests. A call names its use by `_meta["claudecode/toolUseId"]`. If MCP omits `arguments`,
the codec uses `{}` before matching the observed input. It checks the arguments
through [`RunDoor.ReadInput`](41-runtime.md#the-driver-interface). A schema mismatch gets
an immediate tool result with `isError` and the reason in a text block. It proposes no act.
For valid arguments the driver proposes the returned body, waits for `Result` and returns the answer, including
a refusal, through the server. The service behind the door does the work. The launch allows
`mcp__daoris__*` to answer a door's own `can_use_tool`. Only the MCP call asks Daoris for the act.
For `notifications/initialized` and `notifications/cancelled`, acknowledge the enclosing control
request with an empty MCP result and no JSON-RPC id (`query.py:976–980`).

The writers beside `Codec.Read` take their ids and data from the run and return one JSON line.
`initialize` has null hooks. A permission success carries `behavior` and the ask's `updatedInput`
or the denial's `message`. With a blank reason the denial names the tool (`query.py:935–938`).
A control error answers an invalid request. For MCP keep the outer request
id and the inner string or number id separate. Offer [MCP 2025-11-25](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle)
with just the tools capability. Answer ping with an empty result, list with the offered schemas, and
a call with one text block and `isError` for a refusal. An unknown server or unsupported method
gets JSON-RPC error `-32601` in `mcp_response`. Malformed RPC parameters with an id get `-32602`.
The first capture confirms initialization, the initialized notification and listing `hand_back`.
Ping, cancellation, calls, refusals and errors still await capture.

## The recordings and the contract
### Captured on Claude Code 2.1.346
The [first recording](../../tests/Daoris.Driver.Claude.Tests/Captures/7617d79d-2e2a-4da7-854c-3eb5c0deb058.json)
keeps the original arguments and report, including failures from the old reader. A second scrub
removed the assistant's API request id on line 15 and recorded the dropped field. Line numbers count both
directions and exit. `Recordings.FirstLimit` replays the file through the driver.

| Lines | Captured evidence |
|---|---|
| 1–4 | After the driver's initialize, MCP `initialize` and its answer precede the control reply. The scrubbed reply body has only `claude_code_version`. The old example had `commands`. |
| 5–7, 9–10 | The first `client_composed` user frame contains seed and prompt. Only then come `notifications/initialized` and `tools/list` with the offered schema. The old examples placed both before readiness. |
| 8, 11, 17 | Three routine lifecycle frames, the last after the result. The first scrub lost `state` and `command_uuid`. Their values are unknown. |
| 12 and launch arguments | All six turn starters in the recorded `--disallowedTools` are absent from init. Replay checks the exclusions against the recorded arguments and decodes the inventory. |
| 12–13 | `system/init` and `system/status` (`requesting`) both name the input in `user_message_uuids`. Either stamp confirms delivery once. Init names the selected `claude-sonnet-5-5`. No model execution was established. |
| 14–18 | `rate_limit_event` rejects the limit and overage with reset 1797660000. A synthetic assistant `rate_limit` error follows. The `result` says `subtype: success` with `is_error: true`, `terminal_reason: api_error` and `api_error_status: 429`. One `Quota`, one `LimitHit`, zero usage, `limited`, then exit 1. |

The old reader rejected the lifecycle frames and missed `DesignSync`, `McpTaskCheck` and `PublishPlugin`
in the inventory. It also missed the delivery stamps on init and requesting status.
No tool ran. The tape establishes neither permission holds nor model recall.

### Replay
Keep the CLI version with every recording. Capture both directions so replay can check what
the driver sent and reported against the provider's side. `CodecTests` cites the
[Python SDK](https://github.com/anthropics/claude-agent-sdk-python/tree/fbab8c5abe4a/src/claude_agent_sdk),
the Claude Code 2.1.346 documentation and the captured lines above.

Every driver runs `DriverContract`. Its fixture supplies the driver, a machine and the provider's side of
each case. Observe the launch and registered doors at the provider. Cancel a stalled launch after it
starts and check the program is gone when the call ends. For a decided class of the provider's own,
refuse the first proposal and allow the second. Match each completion to its outstanding proposal
by act id. Parallel reads can finish in either order. Check the effects independently. The runtime's
bus tests cover the publish, its judgement, the record and recovery. No account is needed for either suite.

In the Claude tests, `Recordings` gives each recording a CLI version, launch arguments and an
ordered table of lines. Each row names its source and side (stdin, stdout, stderr or exit).
Rows taken from a capture keep their line references in the shared part of `Recordings` in
`Captured.cs`. The capture fake uses the same MCP requests in their recorded order.
The hand-written rows cite the SDK or say
**inferred**. `Recordings.Captured` reads JSON files in
`tests/Daoris.Driver.Claude.Tests/Captures/`. One file holds the recorded runs and their report. The
tests link the capture command's `Recording.cs` so both use the same rows, each with its source.
Replay pairs the recorded `--session-id` or `--resume` value with the live launch's
value and binds other driver ids at stdin. Use recorded UUIDs or whole placeholders such as
`$session`, `$open`, `$input1` and `$stop1`. Keep control ids as recorded. The program's own lines
replay as captured. The list of doors is Daoris's answer and follows the contract of today, so
`Captured.cs` adds the `files` that `hand_back` has taken since ([101](101-results-kept.md)).
While it waits for the driver's next line, `Replay` answers a `get_settings` that the tape leaves out
as an older program does. A tape whose program goes on by itself after opening spells that exchange
out with `Recordings.Settings`. The table lets a broken
line stay raw and lets several cases share a handshake.

Capture and replay share the `Machine` adapter from `IProcesses` to `IMachine`. The driver tests
link the adapter and supply `FakeProcesses`. `Replay` checks each stdin line as JSON before
releasing the next rows and checks buffered input at exit. A mismatch gives the row's source
and both lines. Replay observes the tools and refusal text in replies. Beside the tape, each
observed effect gives its run, turn and tool use id and the number of lines that preceded it.
This checks ordering and translation. Only capture can prove a tool waited or a
refusal left its target alone. `ClaudeContract` links the same suite as the scripted driver. It
exercises all seven classes, each own act declined once and allowed once, a role refused every class,
malformed output then death, a refused mark, two interrupted turns
and cancellation before Ready.

[`SessionTests`](../../tests/Daoris.Driver.Claude.Tests/SessionTests.cs) registers `Replay.Play`
as the program in the runtime rig's `FakeProcesses`. Settings choose Claude alongside the scripted
driver. The recorded handshake and tool listing exercise stdin and stdout through Hal. A diagnostic
and exit 17 exercise stderr and the exit event. A retry yields and stays resident. After restart
the original `FakeProcesses` has no live tree. Recovery records the retry as `lost` exactly once
across two restarts. Neither restart sends a kill. With the same settings and drivers, the next
message reopens the session on Claude. The new `run.opened` mark matches the recorded program's session UUID.

### One turn from the desktop
The person's check waits for an account with quota
and the rebuilt desktop surface (layer 6). With the session settings above and a signed-in account
home, start a session from the desktop in an existing working folder. Ask it to reply with the
word violet without using tools. Check the reply, the model actually reported and the yielded
turn. Stop the session. Match `run.opened.tree` to Hal's start reply and `run.closed.exit` to
that tree's `proc.ended` code. Check the program is gone.

### How to take a recording
The command needs Windows, .NET 10, Claude Code and its shell on PATH, the repository's private
list and a signed-in account home. From the repository root the person runs
`dotnet run --project src/Daoris.Capture -- claude "<account-home>" "<model>"`
with the account folder and a model the account can use. Allow two minutes per turn and
ten minutes overall plus cleanup. Review the scrubbed recording and report before keeping them.

The standalone command has no bus or session consumer for `RunMachine`. Its
[`IMachine`](../../src/Daoris.Capture/Machine.cs) keeps the launch arguments for the
recording, passes the same launch to Hal's `IProcesses` and uses its `ITree` for the streams,
stop, kill and exit. The same path takes `FakeProcesses` in tests. Hal supplies the required
environment. Give it the program and shell search paths, point HOME, USERPROFILE and temp at
the disposable parent of the empty working folder under `_fixtures/`, and name the person's
account with `CLAUDE_CONFIG_DIR`. Keep the transcript in the account home through resume. On exit,
even after failure, remove both the scratch tree and its project folder under the account's `projects/`.

The [shared recorder](../../src/Daoris.Capture/Probe.cs) owns the line order, file observations,
deadlines and run lifetime. Both providers use the same recording, check report and final
private-name scan. [Claude](../../src/Daoris.Driver.Claude/Capture/) supplies its scenario, wire
fields and findings, including the configuration monitor.

Seven prompts do one job each. The cold seed gives a word. Allow Write, refuse Write, allow
an echo to a file, refuse an echo to a different file, then Read the allowed command's file.
Use Bash, or PowerShell when only it is offered. The refusal asks the agent to quote the reason
without giving it the sentence. Resume the same mark and ask for the remembered word through
`hand_back`. Return the receipt to repeat only for `violet`. Refuse any other result.
Interrupt the last prompt on the first evidence it ran.
The seven are runtime inputs. A tool round can take more than one model request.

The probe answers a proposal marked `NeedsDecision` through the driver's `Decide` method.
Record stdin only at the actual write and both output streams at the line reader. Match the permission
request to the proposal by tool use id and exact tool name, and keep its line for the report. Hold an ask for
400 ms before replying. Check the targets at line boundaries and at exit. Record the first
observation beside the tape, including an effect before permission or after refusal. Verify the
allowed files' contents after exit. Record the first missed observation per target with its line.
A timeout or unreadable file leaves the probe unverified while the reader continues.
A refusal reason counts only in the assistant's text after
the denial result. For Read the observation is the returned contents, for the door the answer
sent. Only an allow and a refusal
that both held for **every** tool of a class in the inventory establish that class. List untested
tools separately. An unknown or exercised but unlisted tool fails the check. Cite the lines for
the inferred controls, input, tool and result order and any malformed frames. A contradiction
can still make a useful tape. An incomplete cold run, a protocol or settings failure or a
refused mark can leave just the first run. A missed refusal quote still lets resume be tested.

The recorder closes the run on the driver's first `LimitHit`, even without a result. A rejection held during
opening stops capture at readiness before the first prompt. Close input without
sending an interrupt on the rejected turn. Drain the lines and keep the exit and earlier effects.
Do not resume. Report that the account is limited until the reset in UTC, or say the reset time
is unknown. The limit takes the place of the check report. The scrubber still lists dropped fields.
The command exits unsuccessfully without listing failures for probes it could not finish.

Fail on explicit settings or memory sources in init. A file name in a command description says
nothing about a load. The 2.1.346 init on line 12 lists neither source. On a shared home report
configuration reads as **unproven** and continue. Other sessions read the same files and the
monitor cannot identify the process that opened one. Neither configuration failure in the
original report establishes that this session read a file.

For proof use a dedicated home that no other session uses throughout capture. Only with
`--dedicated-home` watch the account's instructions and settings and the disposable scratch and
working folders (including `.claude/`). Other sessions can open files in shared ancestors or
machine settings, so those locations provide no evidence about this run. A Windows
[level-one oplock](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_request_oplock_level_1)
on each existing file breaks on another data open. Release it immediately. A break or a file we
cannot monitor fails this dedicated check. Check absent paths again
at the end. This evidence covers those locations, with no claim about a file created and
removed between checks or a policy delivered some other way.

Take the CLI version from `system/init.claude_code_version`. If a limit intervenes before init,
take it from the matching initialize reply. Without a version report the limit and write no tape.
Keep the actual arguments, wire order, protocol ids and observed model. Keep `request_id` only
on control requests, cancellations and replies. An assistant's API request id can identify the account.
Keep protocol fields and the probe's words,
replace working and account paths by `$work` and `$home`, and discard account metadata,
free prose and diagnostic contents. Keep matching probe inputs intact apart from path substitution.
Redact a near match so replay cannot approve a refused input. Scrub in memory with a field allow-list. Keep lifecycle
`state` and `command_uuid`, context counts and tool isolation in their wire contexts. Report
removed schema keys by name, including nested fields in a malformed envelope. Use `[unknown]`
for all other keys because a key can itself be a login. Run Doctrine's shapes and the expressions
in the list declared by `daoris.json` over the fields and the finished JSON before writing either
run. A remaining match names the field and withholds both runs. Write both runs and the report in
one atomic Hal write. Review the file before committing.
The capture tests replay every committed run and reject any `Malformed` report the driver
emitted, including reports still queued when disposal finishes. The driver tests also check
the first recording's reports through exit.

## Left out, and to whom
[Note 45](45-codex-driver.md#when-an-act-is-proposed) settles when Codex proposes a command. Restricted mode comes with the other
drivers. The runtime owns trimming and compaction (note 41). Slice 10 decides what to do at a limit.
[Account setup and sign-in](#account-access) have scripted coverage. The first recording stopped on turn one.
Class-wide holds, door calls, seed recall, resume, interruption, compaction and malformed input
still need recordings.
