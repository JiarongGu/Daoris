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

Orca drives Claude through the Agent SDK. We take the use of its two-way stream for permission asks,
served tools and limits, and the separate home for each account. Hal starts the program. The control
protocol is described through the SDKs. Read it in Anthropic's Python SDK source, then settle it on the
wire. The shapes below are what to try until the recordings prove them.

## The card in full mode
The provider's own tools stay on except where they can start turns. The settings can hold a class where its every tool asks before acting.
One tool that goes ahead on its own is enough to lose that claim for the class.

| Class | What the card can say | Evidence to keep |
|---|---|---|
| `write` | Decided through inline `permissions.ask` | Each write tool waits, and a refusal leaves its target alone |
| `run` | Seen until proved decided | Every execution tool of the recorded CLI waits for the inline ask, including on refusal |
| `door` | Decided | The SDK MCP server waits for Daoris's result |
| `read` | Seen | A read and its result pass without a decision |
| `fetch`, `helper`, `other` | Settle each separately | Put its tools on the ask list and prove the hold, or declare the class seen |

Capture compares the tools in `system/init` with the classified set. An unknown tool fails the capture.
There is no `Catch.Mixed`. A class is held as a whole or seen. The card also says whether a refusal's
reason reaches the agent natively. Try a distinctive sentence and look for it on the agent's side.

Each act id is used once in a turn. An ask on the provider's own tool becomes an `ActProposed` and waits for
`Decide`. On allow, the result becomes `ActDone`, even on tool error. On refusal the runtime already
has the outcome. In 6c `Decide` marks the use refused so the reader consumes the denial without a
second outcome. An explicit success after refusal is malformed.
A seen act goes by without waiting. The gate judges the session's publish in each decided case (note 41).

## The launch
The session's consumer asks Hal through `IMachine`. Run `claude -p` in the place's folder, with these givens.

- Stream-json in and out, partial messages included.
- `--permission-mode manual --permission-prompt-tool stdio` and inline settings with the write and execution
  tools in `permissions.ask`. The installed Claude Code 2.1.346 lists `manual` among the modes in
  `claude --help` (also in the [CLI reference](https://code.claude.com/docs/en/cli-reference#cli-flags)).
- `--setting-sources ""`, `--strict-mcp-config` and the inline MCP configuration. Check in capture that no
  `CLAUDE.md` or settings file was read.
- The model and effort of the cast, and either `--session-id` with a fresh UUID or `--resume` with the mark.
- Exactly Hal's environment plus the givens, including `CLAUDE_CONFIG_DIR` for the account's dedicated home.
- In 6c set [`CLAUDE_CODE_DISABLE_BACKGROUND_TASKS=1`](https://code.claude.com/docs/en/env-vars).
  Bash, PowerShell and subagents lose background runs, as do forked skills. Timed-out commands stop.
  Long MCP calls and subagents stay in the foreground. Two exceptions remain. Remove Monitor with
  [`--disallowedTools Monitor`](https://code.claude.com/docs/en/cli-reference#cli-flags).
  Set [`CLAUDE_CODE_DISABLE_MCP_TASK_BACKGROUND=1`](https://code.claude.com/docs/en/mcp#what-a-call-needs-to-become-an-mcp-task)
  and offer only the Daoris SDK server, with no task capability. Turn off background sessions separately
  with `CLAUDE_CODE_DISABLE_AGENT_VIEW=1` and scheduled prompts with `CLAUDE_CODE_DISABLE_CRON=1`.

An interrupt ends a turn and keeps the run. To end the run, interrupt work still going on, close stdin,
ask Hal to stop the tree and finally to kill it if it still lives. Each wait has a bound. Report the end
once with the reason, exit when known and last lines. Give Hal's tree name in `Ready` for `run.opened`.
`IMachine.EndedAsync` supplies its exit code. Recovery ends that tree in 6f.

## The window and its mark
A cold run gets the plain rendering of note 41. Try a `client_composed` user envelope with `shouldQuery:false`
so seeding the conversation starts no turn. **Inferred until captured.** If the CLI cannot do this, put the
rendering before the first turn's input. In either case the brief goes once.

The session UUID is the resume mark. The runtime checks the cast and the exact prefix. Before launch the
driver checks for the transcript under this account's home. A missing transcript refuses the mark. A warm
launch that exits before `init` also refuses it, without reporting a death or spending a retry. The runtime
opens cold once. A successful `--resume <uuid>` gets just the suffix. Advance coverage only on confirmed
delivery. **Inferred until captured.** Set `Ready.Seeded` only on confirmation at open. Report `Ran`
only from provider output confirming the turn input and any seed sent with it.

### Who queues a message
In 6c set `MidTurn = false`. The runtime keeps messages for the next `Turn`. If called with a late
`Say`, return `SayNotTaken` without writing a user frame. [Claude Code can fold queued text into
the turn between tool rounds or send it automatically after the turn](https://code.claude.com/docs/en/interactive-mode#queue-messages-while-claude-works).
The [0.3.346 declarations](https://unpkg.com/@anthropic-ai/claude-agent-sdk@0.3.346/sdk.d.ts)
say `cancel_async_message` can miss a message already dequeued (4447–4451). By the result,
`queued_turn_count` can already promise another turn (6709–6711). A read cannot prevent that turn.
Enable mid-turn writes only with a proven way to bind a send to the open turn or decline it.

For replay, give each offer its own UUID. A stamped assistant, stream event or result confirms the
offers it names once, including on interruption or failure. The list can stop at 64 inputs
(`types.py:2011–2018`), so never rely on it for more. The SDK marks `completed`, `cancelled` and
`discarded` on `command_lifecycle` and ignores other states. At idle return marked offers still
unconfirmed. At the turn's result count receipts first, then return **all** remaining offers in entry
order before `TurnEnded`. No offer crosses a turn here. See `query.py:521–574,1513–1533`.

An [interrupt receipt](https://code.claude.com/docs/en/agent-sdk/typescript#sdkcontrolinterruptresponse)
is stronger. `still_queued` survives the interrupt. With `interrupt_cancel_queued_v1`, 6c can send
`cancel_queued:true` to withdraw queued prompts on interrupt. Its explicit `cancelled` list confirms
withdrawal even mid-fold (`sdk.d.ts:5400–5432`), so report `SayNotTaken` at once for those offers.

## Doors
Give Claude the doors in `RunStart` alone, each with its description and input schema. Start with
`hand_back(result)`. Try a server of type `sdk` in `--mcp-config`, answering the `mcp_message` control
requests. A call becomes a door proposal. The driver waits for `Result` and returns the answer, including
a refusal, through the server. The service behind the door does the work. In 6c the launch allows
`mcp__daoris__*` to answer a door's own `can_use_tool`. Only the MCP call asks Daoris for the act.
For `notifications/initialized` and `notifications/cancelled`, acknowledge the enclosing control
request with an empty MCP result and no JSON-RPC id (`query.py:976–980`).

## The recordings and the contract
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

## Slices
Each lands alone.

1. **6a. The interface and its suite.** Built 2026-12-14 in the runtime and its tests. The scripted driver
   passes the suite. The life can take a stop while the driver is opening.
2. **6b. Reading.** Built 2026-12-14 in `Daoris.Driver.Claude`. `Codec.Read` takes a `Protocol` and one
   stdout line (`null` at end). The run supplies the turn number and its input UUID, offered doors, message UUIDs and control
   requests awaiting replies. A read gives back the next state, ordered reports and any control reply
   or incoming request. A malformed request with an id still needs an error answer. The reader keeps
   its kind and JSON-RPC id for 6c. A repeated live request id leaves its first owner in place and
   returns the second refusal on the read. Only the pending request names the tool use it serves.
   Cancellation frees the request id. The use remembers a proposal even after cancellation.
   The table in `CodecTests` cites the [Python SDK](https://github.com/anthropics/claude-agent-sdk-python/tree/fbab8c5abe4a/src/claude_agent_sdk)
   and the Claude Code 2.1.346 documentation. Its inferred rows await capture.
   - Only the runtime's `Turn(number, input)` opens a turn. Top-level replies that name inputs must
     include that input UUID in `user_message_uuid` or `user_message_uuids`. A result ends the turn
     even if it names none (interruption, error or an older CLI). An unstamped result alone cannot
     confirm delivery. A nonhuman `origin` on a user frame or result identifies an injected turn
     even when it took in our prompt (`query.py:134–143`, `types.py:1991–1997`). That, a foreign reply,
     a change of session or turn traffic while idle proves a broken launch. Report `Malformed` with
     the line and `RunEnded` once. Route nothing more. Rate limits belong to the run and never open a turn.
   - A warm launch gives the reader a `ResumeMark`. Only a matching `system/init` confirms the opening.
     The shared protocol lists clear, plan exit, fresh session and onboarding resets
     (`sdk.d.ts:6058–6069`). [In a query only `/clear` and its aliases produce a reset](https://code.claude.com/docs/en/agent-sdk/typescript#sdkconversationresetmessage).
     Daoris sends no commands. A `conversation_reset` proves a broken launch. No later output can
     extend coverage on the old mark. Automatic compaction keeps the conversation.
     The first init and EOF are facts on the read. At EOF report any unasked acts in order before
     handing the run its EOF fact. Preserve the mark, offers and requests for close. In 6c and 6f the run combines these facts with Hal's
     tree, exit and last lines to report `Ready` and `RunEnded`.
   - The inventory recognises [the init spelling `Task` for `Agent`](https://code.claude.com/docs/en/agent-sdk/typescript#builtin_tool_names-and-legacy_tool_name_aliases).
     The remaining built-ins and aliases in `@anthropic-ai/claude-agent-sdk` 0.3.346 count as known
     even in `other`. Match Daoris tools to the offered doors. An unknown name or missing door
     makes the whole init line `Malformed`. Server-side blocks need
     no local act. The reader consumes mirror errors without ending the run.
   - The reader keeps an open tool use until its ask or result shows whether it waited. A permission ask
     proposes a provider tool once, with the ask's input even if the CLI normalised it. Keep the ask's
     `agent_id` and the observation's `parent_tool_use_id` distinct. Their presence must agree on whether the
     caller is a child. A seen act is proposed beside its result or, if that never comes, before
     the turn ends. Capture can then detect a decided class that ran without asking. Only the MCP call proposes
     a door, using `RunDoor.ReadInput`. Capture must check the call's `_meta["claudecode/toolUseId"]`.
     A child's tools count, but its text, model and turn end stay out of the parent conversation.
   - For a repeated message UUID the envelope and earlier blocks must agree before any added blocks
     count. Release the turn's frames at its result. Keep just that result to recognise a repeat.
   - Settle offers as above. Treat `blocking_limit` and `five_hour_line_reached` as limited turns.
     The reader uses typed limit evidence and leaves wording, retries and clocks
     outside the codec. Turn usage comes from `result.usage`. Fill requires a live context reading.
3. **6c. Writing.** The other half, the launch description and a replay machine.
4. **6d. Capture.** Build the tool. With the person's go-ahead a person runs it on a real account. Keep the
   first recordings and correct the codec by them.
5. **6e. Acts.** The holds, the doors and the truth of the card, class by class.
6. **6f. Through Hal.** Wire the launch, the exit in `RunEnded` and the end of a lost tree on recovery.
   A person checks one real turn from the desktop.
7. **6g. The remaining recordings.** Seed, resume, interrupt, a limit, compaction and malformed input.

## Left out, and to whom
Codex settles the late proposal of a seen act at its completion. Restricted mode comes with the other
drivers. The runtime decides trimming and compaction in slice 9, and what to do at a limit in slice 10.
Account setup and sign-in stay with the account work. No provider code or capture belongs to 6a.
