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
The provider's own tools stay on except where they can start turns or act outside the run as listed below.
The settings can hold a class where its every tool asks before acting.
One tool that goes ahead on its own is enough to lose that claim for the class.

| Class | What the card can say | Evidence to keep |
|---|---|---|
| `write` | Decided through inline `permissions.ask` | Each write tool waits, and a refusal leaves its target alone |
| `run` | Seen until proved decided. Excluded outside capture | Every execution tool of the recorded CLI waits for the inline ask, including on refusal |
| `door` | Decided | The SDK MCP server waits for Daoris's result |
| `read` | Seen | A read and its result pass without a decision |
| `fetch`, `helper`, `other` | Seen. Web tools excluded | Prove the hold separately for each class before changing its card |

For a completed probe, capture compares the tools in `system/init` with the classified set.
An unknown tool fails the check.
There is no `Catch.Mixed`. A class is held as a whole or seen. The card also says whether a refusal's
reason reaches the agent natively. Leave this false until a distinctive sentence turns up on the agent's
side. The replay checks the sentence at stdin. The wiring gives `ClaudeDriver` its models, windows
and the runtime's `TimeProvider` for the handshake and shutdown bounds.

Each act id is used once in a turn. An ask for an excluded tool breaks the launch.
An ask on an available provider tool becomes an `ActProposed`. Only a decided class waits for `Decide`.
In full mode an ask on an available seen class gets its input back
as allowed at once, since the runtime never sends it a decision. Only the recording command holds
those asks for a decision too. Otherwise it could never test a refused execution. The public card
and the runtime's answers stay as they were. On allow, the result becomes
`ActDone`, even on tool error. On refusal the runtime already
has the outcome. `Decide` marks the use refused so the reader consumes the denial without a
second outcome. An explicit success after refusal is malformed.
A seen act goes by without waiting. The gate judges the session's publish in each decided case (note 41).

## The launch
The session's consumer asks Hal through `IMachine`. `Launch.For` builds a value with the program, arguments,
folder, environment, session UUID and doors. Run `claude -p --verbose` in the place's folder with these givens.

- Stream-json in and out, partial messages included.
- `--permission-mode manual --permission-prompt-tool stdio` and inline settings with the write tools
  in `permissions.ask`. Capture adds the execution tools to that list.
  The installed Claude Code 2.1.346 lists `manual` among the modes in
  `claude --help` (also in the [CLI reference](https://code.claude.com/docs/en/cli-reference#cli-flags)).
- `--setting-sources ""`, `--strict-mcp-config` and the inline MCP configuration. Proving that no
  `CLAUDE.md` or settings file was read requires a dedicated home during capture.
- The model and effort of the cast, and either `--session-id` with a fresh UUID or `--resume` with the mark.
- Start with Hal's required environment and the account home supplied to the driver. Overlay the givens,
  including `CLAUDE_CONFIG_DIR` when the attempt names its own account home. Apply the turn settings below last.
  Use no ambient environment. The model is already resolved by the runtime. Omit an unset effort.
- Set [`client_composed:true`](https://code.claude.com/docs/en/agent-sdk/typescript#sdkusermessage)
  on every user frame so initial slashes stay text (`sdk.d.ts:7520–7523`). Choose no main agent
  with its own [`initialPrompt`](https://code.claude.com/docs/en/agent-sdk/typescript#agentdefinition).
  Pass no channel or remote control flags.

### Keep the runtime the only source of turns
The launch sets these [environment variables](https://code.claude.com/docs/en/env-vars) and inline settings.
Remove `Monitor`, `CronCreate`, `ScheduleWakeup`, `SetGoal`, `RemoteTrigger`, `Workflow` and the exclusions below with
[`--disallowedTools`](https://code.claude.com/docs/en/cli-reference#cli-flags).

- Set `CLAUDE_CODE_DISABLE_BACKGROUND_TASKS=1` for Bash, PowerShell, subagents and forked skills.
  Leave `CLAUDE_AUTO_BACKGROUND_TASKS` unset and set `CLAUDE_CODE_DISABLE_AGENT_VIEW=1` for
  background sessions. Set [`CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS=0`](https://code.claude.com/docs/en/agent-teams)
  so a named helper cannot launch a teammate in another session.
  [Monitor](https://code.claude.com/docs/en/tools-reference#monitor-tool)
  runs separately and can wake the agent for each event.
- Set [`CLAUDE_CODE_MCP_AUTO_BACKGROUND_MS=0`](https://code.claude.com/docs/en/mcp#automatic-backgrounding-of-long-tool-calls).
  Offer only the Daoris SDK server, without task capability. [Stream-json MCP tasks](https://code.claude.com/docs/en/mcp#what-a-call-needs-to-become-an-mcp-task)
  also need automatic backgrounding enabled. The environment reference scopes
  `CLAUDE_CODE_DISABLE_MCP_TASK_BACKGROUND` to interactive terminals.
- Set [`CLAUDE_CODE_DISABLE_CRON=1`](https://code.claude.com/docs/en/scheduled-tasks#disable-scheduled-tasks)
  to stop existing schedules, `CronCreate` and `/loop`. `ScheduleWakeup` reschedules a loop.
  [`RemoteTrigger`](https://code.claude.com/docs/en/tools-reference) can start a separate cloud task.
  Set [`CLAUDE_CODE_DISABLE_WORKFLOWS=1`](https://code.claude.com/docs/en/workflows#turn-workflows-off).
- Set [`crossSessionInbound: "refuse"`](https://code.claude.com/docs/en/cross-session-messaging#non-interactive-sessions).
  Even `-p` can receive messages from another session. Refuse outbound messaging too (below).
  Use no [channels](https://code.claude.com/docs/en/channels).
- Empty setting sources alone leave managed and plugin hooks possible. Supply no plugins or SDK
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
from the related features and the limited work this run offers. The inventory proves presence alone.

| Tool on the wire | Class | Current launch and reason |
|---|---|---|
| [Task](https://code.claude.com/docs/en/agent-sdk/typescript#builtin_tool_names-and-legacy_tool_name_aliases) | helper | Foreground Agent. Disable teams and disallow [`Agent(isolation:worktree)`](https://code.claude.com/docs/en/permissions#match-by-input-parameter) so a helper cannot start a teammate or create a separate checkout. |
| AskUserQuestion | other | In-session question |
| Bash, PowerShell | run | Disallow outside capture. Commands can change files elsewhere or contact services. D28 requires proof that both shells wait. Only capture asks for them and accepts just the specified local echo. |
| [DesignSync](https://code.claude.com/docs/en/commands)\* | other | Disallow. Publishing a design system uploads project content. |
| Edit, NotebookEdit, Write | write | The runtime decides the requested file change, including any outside path, because it changes persistent content. The holds still need capture. |
| EnterPlanMode, ExitPlanMode | other | In-session planning |
| [EnterWorktree](https://code.claude.com/docs/en/tools-reference#enterworktree-tool-behavior) | other | Disallow. Daoris picks the working copy. Claude cannot create or switch to another. |
| ExitWorktree | other | Disallow. Leaving or removing a copy belongs to Daoris. |
| Glob, Grep, Read | read | Seen in the folder. Disallow outside reads with [`permissions.blockReadsOutsideWorkingDirectories`](https://code.claude.com/docs/en/permissions#block-file-tool-reads-and-writes-outside-the-working-directories) because the runtime cannot hold them. Claude Code exempts files it needs itself. |
| ListAgents | other | Disallow. Enumerating other sessions serves no purpose without messaging. |
| [McpTaskCheck](https://code.claude.com/docs/en/mcp#mcp-tasks-that-run-on-the-server)\* | other | Disallow. The one SDK server offers no asynchronous tasks to check. |
| [PublishPlugin](https://code.claude.com/docs/en/plugins/publish)\* | other | Disallow. Distributing a plugin is outside the run. |
| PushNotification | other | Disallow. Daoris decides when to notify the owner. Claude could reach another device. |
| ReportFindings | other | Structured review output in the session |
| [SendMessage](https://code.claude.com/docs/en/cross-session-messaging) | other | Disallow. A message can start a recipient's turn and an idle notice can wake the sender. |
| ShareOnboardingGuide | other | Disallow. It uploads a guide and creates a share link outside the session. |
| Skill | other | Run a skill in the conversation. Its tool calls have their own classes. |
| TaskStop | other | Stop a session task. Teams and background tasks are disabled. |
| ToolSearch | other | Discover tools in this session. |
| WebFetch, WebSearch | fetch | Disallow. URLs and queries go to outside services and the runtime cannot hold this class. |
| [mcp__daoris__hand_back](https://code.claude.com/docs/en/agent-sdk/custom-tools) | door | The runtime decides the registered MCP call because handing back a result ends the session. |

An outside action in a seen class would be auto-allowed. Exclude it at launch and reject any
permission ask for an excluded tool as a broken launch. Keep recognising the names in inventories
so the original run can replay. A use of an excluded `other` tool or worktree helper breaks the launch.
An unasked shell or web action still counts as seen if reported. The new exclusions still need a
fresh capture. Replay checks that the current capture launch keeps every recorded denial.
It accepts the added outside-read block and a fresh session UUID and checks the other arguments
against the tape.

### The process
`IMachine.StartAsync` gives a `CallResult<ProgramStarted>`. The successful value names the tree and
pid and carries a `ProgramStreams` attachment. If the run cannot be built, the driver asks Hal
to kill the tree, waits for its exit under a bound and releases any attachment before failing.
The run splits Output and Error on LF before decoding each line as UTF-8. A bad stdout line
becomes one `Malformed` with the line's bytes in hexadecimal (`0x…`). Reading continues so
the runtime can decide what to do. Losing stderr only ends diagnostics on that stream.
Calls and reads change the protocol under one lock. One writer sends their queued lines
to Input in order, with LF and no BOM. A minute bounds the initialize handshake.

An accepted interrupt ends a turn and keeps the run. On disposal interrupt work still going on,
except when capture closes on a rejected limit. Disposal, EOF,
a broken launch and cancellation during opening share one close. Finish stdin, ask Hal to stop the tree,
wait for `IMachine.EndedAsync` and ask for a kill if it still lives. Allow two seconds per shutdown
step, including the final drain. Release the attachment once. Give Hal's tree name in `Ready` for
`run.opened`. An exception while routing a line, including while delivering a report, or while
writing stdin ends the run with its reason. The run reports one end with the reason, the exit
when known and the last 16 lines of stdout and stderr together. The same lock decides readiness,
timeout and cancellation. Cancellation that wins before `Ready` reports nothing. Once `Ready`
wins, `Open` hands over the run and the sink gets one `RunEnded` even if opening was cancelled.
Recovery ends a lost tree in 6f.

## The window and its mark
A cold run gets the plain rendering of note 41. Put the rendering and a blank line before the first
input in one user frame. A separate `shouldQuery:false` seed has no confirmed receipt yet and risks
starting a turn. Leave `Ready.Seeded` false. Only provider output can confirm that frame.

The session UUID is the resume mark. The runtime checks the cast and the exact prefix. Before launch the
driver checks for `projects/<project>/<uuid>.jsonl` under this account's home. Use the given folder
with each non-ASCII-alphanumeric character replaced by a hyphen and the
[SDK project suffix](https://github.com/anthropics/claude-agent-sdk-python/blob/fbab8c5abe4a/src/claude_agent_sdk/_internal/sessions.py)
past 200 Unicode code points. Capture tests the supplied folder. Whether the CLI uses the SDK's
realpath and NFC for a linked folder or a decomposed name remains open. The driver uses the supplied spelling
because `IMachine` cannot resolve links. A missing transcript refuses the mark.
A warm launch that loses stdout before the `initialize` reply or receives an initialization error
also refuses the mark, without reporting a death or spending a retry. If stdin breaks first, stop
taking calls and give stdout two seconds to deliver buffered reports, including a possible `Ready`.
At EOF or the bound, report any unasked acts and settle the loss. Only a warm opening still
without `Ready` refuses the mark. The runtime
opens cold once. A successful `--resume <uuid>` gets just the suffix. Advance coverage on `Ran`
from provider output confirming the turn input and any seed sent with it. The first capture confirms
delivery of the combined frame. Recall of the seed and the warm path still await capture.

### Who queues a message
The card says `MidTurn = false`. The runtime keeps messages for the next `Turn`. If called with a late
`Say`, return `SayNotTaken` without writing a user frame. [Claude Code can fold queued text into
the turn between tool rounds or send it automatically after the turn](https://code.claude.com/docs/en/interactive-mode#queue-messages-while-claude-works).
The [0.3.346 declarations](https://unpkg.com/@anthropic-ai/claude-agent-sdk@0.3.346/sdk.d.ts)
say `cancel_async_message` can miss a message already dequeued (4447–4451). By the result,
`queued_turn_count` can already promise another turn (6709–6711). A read cannot prevent that turn.
A positive `queued_turn_count` is a broken launch. The driver writes no offers. Consume
[`command_lifecycle`](https://github.com/anthropics/claude-agent-sdk-python/blob/fbab8c5abe4a/src/claude_agent_sdk/_internal/query.py#L1428)
even after the result. With no offers it has no receipt to settle. Enabling offers later needs
a way to bind a send to the open turn or decline it, a UUID per offer and a receipt or a return
for every one, even on interruption. A result can name only 64 inputs (`types.py:2011–2018`).

Send [interrupt](https://code.claude.com/docs/en/agent-sdk/streaming-vs-single-mode#interrupt-claudes-response)
without `cancel_queued` (`query.py:1098–1101`). A matching rejection ends the run with the
provider's reason. Otherwise wait for the result. The
[receipt](https://code.claude.com/docs/en/agent-sdk/typescript#sdkcontrolinterruptresponse)
can list the turn's own input in `still_queued` before the first turn starts. The CLI latches the
interrupt and starts that turn aborted, with a result. A later queued send can still run. A crash
can put the error result before the receipt (`sdk.d.ts:5404–5423`). Keep the interrupted input UUID
with the request until its receipt, even across a turn boundary. A foreign UUID there proves
a broken launch. The SDK's idle exit without a result is between turns with no prompt outstanding
(`client.py:747–753`).

## Doors
Give Claude the doors in `RunStart` alone, each with its description and input schema. Start with
`hand_back(result)`. Offer a server of type `sdk` in `--mcp-config`, answering the `mcp_message` control
requests. A call becomes a door proposal. The driver waits for `Result` and returns the answer, including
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
gets JSON-RPC error `-32601` in `mcp_response`, bad parameters with an id get `-32602`.
The first capture confirms initialization, the initialized notification and listing `hand_back`.
Ping, cancellation, calls, refusals and errors still await capture.

## The recordings and the contract
### Captured on Claude Code 2.1.346
The [first recording](../../tests/Daoris.Driver.Claude.Tests/Captures/7617d79d-2e2a-4da7-854c-3eb5c0deb058.json)
keeps the original arguments and report, including failures from the old reader. Line numbers count both
directions and exit. `Recordings.FirstLimit` replays the file through the driver.

| Lines | Captured evidence |
|---|---|
| 1–4 | After the driver's initialize, MCP `initialize` and its answer precede the control reply. The scrubbed reply body has only `claude_code_version`. The old example had `commands`. |
| 5–7, 9–10 | The first `client_composed` user frame contains seed and prompt. Only then come `notifications/initialized` and `tools/list` with the offered schema. The old examples placed both before readiness. |
| 8, 11, 17 | Three routine lifecycle frames, the last after the result. The first scrub lost `state` and `command_uuid`. Their values are unknown. |
| 12 and launch arguments | All six turn starters in the recorded `--disallowedTools` are absent from init. `Recordings.TurnStarters` reads those arguments and replay checks them against the inventory. |
| 12–13 | `system/init` and `system/status` (`requesting`) both name the input in `user_message_uuids`. Either stamp confirms delivery once. Init names the selected `claude-sonnet-5-5`. No model execution was established. |
| 14–18 | `rate_limit_event` rejects the limit and overage with reset 1797660000. A synthetic assistant `rate_limit` error follows. The `result` says `subtype: success` with `is_error: true`, `terminal_reason: api_error` and `api_error_status: 429`. One `LimitHit`, zero usage, `limited`, then exit 1. |

The old reader rejected the lifecycle frames and missed `DesignSync`, `McpTaskCheck` and `PublishPlugin`
in the inventory. It also missed the delivery stamps on init and requesting status.
No tool ran. The tape establishes neither permission holds nor model recall.

### Replay
Keep the CLI version with every recording. Capture both directions so replay can check what the driver sent,
what it reported, what the agent heard and whether the act happened. An unknown line or control subtype
becomes `Malformed` with its raw text. Never infer an act from it. The first evidence of what ran comes
first in a turn. Later evidence can refine the model, account or effort. Usage is the turn's totals.
Fill carries both tokens used and the live window. A provider failure can end just the turn.

Every driver runs `DriverContract`. Its fixture supplies the driver, a machine and the provider's side of
each case. Observe the launch and registered doors at the provider. Cancel a stalled launch after it
starts and check the program is gone when the call ends. For a decided class of the provider's own,
refuse the first proposal and allow the second. Match completions to outstanding proposals in order
and check the effects independently. The runtime's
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
`$session`, `$open`, `$input1` and `$stop1`. Keep provider ids as recorded. The table lets a broken
line stay raw and lets several cases share a handshake.

`Replay` implements `IMachine` over `FakeProcesses`. It checks each stdin line as JSON before
releasing the next rows and checks buffered input at exit. A mismatch gives the row's source
and both lines. Replay observes the tools and refusal text in replies. Beside the tape, each
observed effect gives its run, turn and tool use id and the number of lines that preceded it.
This checks ordering and translation. Only capture can prove a tool waited or a
refusal left its target alone. `ClaudeContract` links the same suite as the scripted driver. It
exercises all seven classes (including synthetic observations of unasked shell and web actions),
malformed output then death, a refused mark, two interrupted turns
and cancellation before Ready. The suite omits restricted execution on a full-only card.

### How to take a recording
The command composes the driver with Hal for one account on Windows. The runtime's `RunMachine`
requires a live session consumer, its bus and its lease. The desktop path comes in 6f. Here a
one-tree `IMachine` passes the driver's launch to Hal's `IProcesses` and uses its `ITree` for the
streams, stop, kill and exit. The same path takes `FakeProcesses` in tests. Hal supplies the required
environment. Give it the program and shell search paths, point HOME, USERPROFILE and temp at
the disposable parent of the empty working folder under `_fixtures/`, and name the person's
account with `CLAUDE_CONFIG_DIR`. Only the disposable tree is removed. Claude keeps the transcript
in the account home for resume.

Seven prompts do one job each. The cold seed gives a word. Allow Write, refuse Write, allow
an echo to a file, refuse an echo to a different file, then Read the allowed command's file.
Use Bash, or PowerShell when only it is offered. The refusal asks the agent to quote the reason
without giving it the sentence. Resume the same mark and ask for the remembered word through
`hand_back`. Return a receipt to repeat. Interrupt the last prompt on the first evidence it ran.
The seven are runtime inputs. A tool round can take more than one model request.

Observe stdin at the driver's write and both output streams at its line reader. Hold an ask for
400 ms before replying. Check the targets at line boundaries and at exit. Record the first
observation beside the tape, including an effect before permission or after refusal. Verify the
allowed files' contents after exit. A refusal reason counts only in the assistant's text after
the denial result. For Read the observation is the returned contents, for the door the answer
sent. Only an allow and a refusal
that both held for **every** tool of a class in the inventory establish that class. List untested
tools separately. An unknown or exercised but unlisted tool fails the check. Cite the lines for
the inferred controls, input, tool and result order and any malformed frames. A contradiction
can still make a useful tape. An incomplete cold run, a protocol or settings failure or a
refused mark can leave just the first run. A missed refusal quote still lets resume be tested.

Stop the probes on the driver's first `LimitHit`, even without a result. A rejection held during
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
`--dedicated-home` watch the account's instructions and settings, the working folder and its ancestors (including
`.claude/`), and the managed files under Program Files. A Windows
[level-one oplock](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_request_oplock_level_1)
on each existing file breaks on another data open. Release it immediately. A break or a file we
cannot monitor fails this dedicated check. Check absent paths again
at the end. This evidence covers those locations, with no claim about a file created and
removed between checks or a policy delivered some other way.

Take the CLI version from `system/init.claude_code_version`. If a limit intervenes before init,
take it from the matching initialize reply. Without a version report the limit and write no tape.
Keep the actual arguments, driver
and provider ids, wire order and observed model. Keep protocol fields and the probe's words,
replace working and account paths by `$work` and `$home`, and discard account metadata,
free prose and diagnostic contents. Scrub in memory with a field allow-list. Keep lifecycle
`state` and `command_uuid`, context counts and tool isolation in their wire contexts. Report
each distinct field name removed, including nested fields, without its value. Check the names
as identifiers before reporting them. Run Doctrine's shapes and the expressions
in the list declared by `daoris.json` over the fields and the finished JSON before writing either
run. A remaining match names the field and withholds both runs. Review the file before committing.
The capture tests play committed recordings through the driver with `Replay`. The driver tests
also check the first recording's reports through exit, including any unexpected `Malformed`.

## Slices
Each lands alone.

1. **6a. The interface and its suite.** Built 2026-12-14 in the runtime and its tests. The scripted driver
   passes the suite. The life can take a stop while the driver is opening.
2. **6b. Reading.** Built 2026-12-14 in `Daoris.Driver.Claude`. `Codec.Read` takes a `Protocol` and one
   stdout line (`null` at end). The run supplies the turn number and its input UUID, offered doors and control
   requests awaiting replies. A read gives back the next state, ordered reports and any control reply
   or incoming request. A malformed request with an id still needs an error answer. The reader keeps
   its kind and JSON-RPC id for the writer. A repeated live request id leaves its first owner in place and
   returns the second refusal on the read. Only the pending request names the tool use it serves.
   Cancellation frees the request id. The use remembers a proposal even after cancellation.
   The table in `CodecTests` cites the [Python SDK](https://github.com/anthropics/claude-agent-sdk-python/tree/fbab8c5abe4a/src/claude_agent_sdk)
   and the Claude Code 2.1.346 documentation. The first recording supplies the captured rows above.
   - Only the runtime's `Turn(number, input)` opens a turn. Top-level replies can name only
     that input UUID in `user_message_uuid` or `user_message_uuids`, including on init and requesting
     status. A result ends the turn
     even if it names none (interruption, error or an older CLI). An unstamped result alone cannot
     confirm delivery. A nonhuman `origin` on a user frame or result identifies an injected turn
     even when it took in our prompt (`query.py:134–143`, `types.py:1991–1997`). That, a foreign reply,
     a change of session or turn traffic while idle proves a broken launch. Report `Malformed` with
     the line and `RunEnded` once. Route nothing more. During opening the run holds diagnostics until
     `Ready` or puts the lines on `RunEnded` if the run dies first (note 41). Rate limits belong
     to the run and never open a turn.
   - Give the reader the session UUID chosen for `--session-id` or `--resume`. A successful reply to
     the outstanding `initialize` request gives the run that mark for `Ready` (`query.py:612–657`,
     `client.py:259–275`). The [reply](https://code.claude.com/docs/en/agent-sdk/typescript#sdkcontrolinitializeresponse)
     need not name the session. `system/init` opens each turn (`query.py:118–131`, `sdk.d.ts:7050`).
     Check the session and inventory on the first and every later init. Never wait for it to send
     the first input. Init while idle proves a broken launch.
     The shared protocol lists clear, plan exit, fresh session and onboarding resets
     (`sdk.d.ts:6058–6069`). [In a query only `/clear` and its aliases produce a reset](https://code.claude.com/docs/en/agent-sdk/typescript#sdkconversationresetmessage).
     Daoris sends no commands. A `conversation_reset` proves a broken launch. No later output can
     extend coverage on the old mark. Automatic compaction keeps the conversation.
     Initialization and EOF are facts on the read. At EOF report any unasked acts in order before
     handing the run its EOF fact. Preserve the mark and requests for close. The run combines these facts with Hal's
     tree, exit and last lines to report `Ready` and `RunEnded`.
   - Any of the six turn starters in init, an ask or a use proves a broken launch.
     Check the legacy spelling `ProposeGoal` for `SetGoal` too (`sdk.mjs`, `LEGACY_TOOL_NAME_ALIASES`).
     The inventory recognises [the init spelling `Task` for `Agent`](https://code.claude.com/docs/en/agent-sdk/typescript#builtin_tool_names-and-legacy_tool_name_aliases).
     The remaining built-ins and aliases in `@anthropic-ai/claude-agent-sdk` 0.3.346 count as known
     even in `other`. Match Daoris tools to the offered doors. An unknown name or missing door
     makes the whole init line `Malformed`. Server-side blocks need
     no local act. The reader consumes mirror errors without ending the run.
   - The reader keeps an open tool use until its ask or result shows whether it waited. A permission ask
     proposes a provider tool once, with the ask's input even if the CLI normalised it. Keep the ask's
     `agent_id` and the observation's `parent_tool_use_id` distinct. Their presence must agree on whether the
     caller is a child. The SDK parses `tool_result` in both user and assistant messages
     (`message_parser.py:124–131,151–193`). A seen act is proposed beside its result or, if that never comes, before
     the turn ends. Capture can then detect a decided class that ran without asking. Only the MCP call proposes
     a door, using `RunDoor.ReadInput`. Capture must check the call's `_meta["claudecode/toolUseId"]`.
     A child's tools count, but its text, model and turn end stay out of the parent conversation.
   - For a repeated message UUID the envelope and earlier blocks must agree before any added blocks
     count. Keep only the UUIDs of streamed text deltas to suppress repeated partials. Release
     the turn's messages and delta IDs at its result. Keep the last result if it has a UUID. Only
     an exact repeat can reuse that result ID. A conflicting result proves a broken launch.
   - Treat `blocking_limit` and `five_hour_line_reached` as limited turns.
     A result with an unknown `subtype` or `terminal_reason` still ends the turn. Report
     `Malformed` and end it with `providerFailed` naming the unknown value.
     The reader uses typed limit evidence and leaves wording, retries and clocks
     outside the codec. Turn usage comes from `result.usage`. Fill requires a live context reading.
3. **6c. Writing.** Built 2026-12-14 in `Daoris.Driver.Claude` and its tests. The codec writes the
   lines. `ClaudeDriver` opens a `ClaudeRun` from `Launch` through the existing machine and streams.
   The hand-written recordings still run without an account. No provider is wired into the desktop.
4. **6d. Capture.** Tool built and tested with a fake on 2026-12-14. The first real capture above
   stopped at a limit on turn one. The other probes need an account with allowance.
   On Windows with .NET 10, Claude Code and its shell on PATH, the repository's private
   list and a signed-in account home, the person runs
   `dotnet run --project src/Daoris.Claude.Capture -- "<account-home>" "<model>"`
   at the repository root. Substitute the account folder and a model the account can use.
   Append `--dedicated-home` only when the home is set aside for this capture. Allow
   a few minutes for seven turns, at most two minutes per turn and ten minutes overall plus cleanup.
   Review each scrubbed recording and its report before keeping it and correcting the codec by it.
5. **6e. Acts.** The holds, the doors and the truth of the card, class by class.
6. **6f. Through Hal.** Wire the driver to Hal's real program, check the exit in `RunEnded` and end a lost tree on recovery.
   A person checks one real turn from the desktop.
7. **6g. The remaining recordings.** Outstanding seed recall, resume and interrupt cases,
   compaction and malformed input.

## Left out, and to whom
Codex settles the late proposal of a seen act at its completion. Restricted mode comes with the other
drivers. The runtime decides trimming and compaction in slice 9, and what to do at a limit in slice 10.
Account setup and sign-in stay with the account work. No provider code or capture belongs to 6a.
