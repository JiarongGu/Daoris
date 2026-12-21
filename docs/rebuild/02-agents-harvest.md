# Harvest sheet: unit 2, Agents (facts the old code holds; read at commit 184be7b30c, 2026-12-01)

> **History.** Read the original unit at `184be7b30c` and the last unbuilt version at `2d6452c`. The live adapters are described in [note 42](42-claude-driver.md) and [note 45](45-codex-driver.md).

## Remaining evidence from the last version

Use `git show 2d6452c:src/Daoris.Drivers/<file>` for the exact source and
`git ls-tree -r 2d6452c tests/Daoris.Drivers.Tests` for the tests and recordings. Both trees retired together.
The runtime, provider drivers and captures already serve live sessions. These observations concern the work
still open in [the earlier plan](../../ROADMAP.md#evidence-from-the-earlier-plan).

- **Receiving a wish (S6).** In `Assistant.cs`, the same request linked several assignments. Each ending named
  the session, cause, closing words and any landed line and tip. A refresh delivered an ending once and a
  fresh assistant did not claim the work of an earlier one. Today the request and its children carry that
  relationship. The five steps in `GetStarted.cs` assumed everyone had a repository.
- **Watching accounts (S8).** `AccountRows.cs` coalesced refreshes, distinguished an explicit refresh from
  opening a page and kept a failed inquiry from hiding other accounts. `SignInGuard.cs` observed a provider
  clearing its own sign-in during a read. A later successful sign-in had to win. See `SignInGuardTests.cs`,
  `AccountRowsTests.cs` and `FailureTableTests.cs` for the circumstances. Keep a provider's reported reset
  distinct from an unknown one. The window already reads account facts through the host.
- **Other providers and installation (S11).** In `ToolchainUpdater.cs` installation and rollback both tried
  initialization without a model turn before changing the selected program. A running process still needed
  its version. `Providers/Gemini/` and `GeminiTests.cs` describe CLI 0.72.1 only. Its ACP authentication,
  tools and resumption differed from Claude's. It supplied neither a remaining balance nor a reset time on
  a limit. Check a current capture before relying on any of those observations.

Paths: A = docs/areas/agents-and-harnesses.md (rule no.), P = src/Daoris.Desktop/Daoris.Desktop.Driver/Agents/Providers, T = .../Agents/Transports, F = docs/FIX-LOG.md. Recorded sentences carry a date and an agent version; keep that habit.

## Providers and their doors
- Built set: claude-code (native pipe, `claude -p` stream-json), claude-code-acp, codex-acp, dsh (ACP), two stand-in pairs; default claude-code. Unknown door name is an error naming what exists, never a fallback. A:1-3
- A door's account key is its harness's accountOf, else its provider id, one level: claude-code-acp runs as claude-code's accounts, codex-acp as codex's. One sign-in flow, one folder. A:4,28
- Every ACP agent is a configuration of one protocol door (initialize, session/new or resume or load, set_config_option, prompt, cancel). Acp.cs:415, AcpOpening.cs:36-99
- Plugin harnesses: protocol door only, own identity, home and program, no rules, never replace a built name. A:2
- Superseded: dsh, held by an API key alone, is not shipped (02-agents.md). A:26
- Codex states no rule language: it holds none of the owner's denies; asking mode is read-only (workspace-write edits and runs unasked), full is agent-full-access. P/Codex/CodexProvider.cs:40, A:19
- Claude driven mode: auto (else acceptEdits) on ACP, acceptEdits on pipe; Codex "agent"; Codex read-only asks for every read and nothing answers on Windows. A:21
- A harness with no mapped mode refuses the start, never runs a narrower mode under the label. A:22

## Launching
- Order: clear role variables; drop every other provider's credential and home; Daoris variables; account home variable, binary, pin; tools-up-front switch; carriers. T/Shell.cs:100-160, A:12
- Home variables: CLAUDE_CONFIG_DIR, CODEX_HOME. Key variable ANTHROPIC_API_KEY (design: drop API-key variables by name so a session never bills pay-per-use). P/ClaudeCode/ClaudeCodeProvider.cs:32,44
- Model and effort: ANTHROPIC_MODEL, CLAUDE_CODE_EFFORT_LEVEL; on ACP by session/set_config_option before posture and first prompt. P/ClaudeCode/ClaudeCodeSpawn.cs:20, A:43
- DISABLE_UPDATES=1 keeps a pinned claude at its pin (DISABLE_AUTOUPDATER stops only the background check). ClaudeCodeSpawn.cs:36
- ENABLE_TOOL_SEARCH=false loads every MCP tool in the first request (else a whole extra model round trip). ClaudeCodeSpawn.cs:43
- `--system-prompt-snapshot off` before `-p` (ACP preset snapshot:false): a resume otherwise keeps the first request's tools and prompt. ClaudeCodeSpawn.cs:47, A:13 (D326)
- Native prompt goes on stdin under bare `-p`, BOM-less UTF-8, never as an argument; stream-json needs `--verbose` beside it. A:11, ClaudeCodeSpawn.cs:30
- Claude is told its CLI by CLAUDE_CODE_EXECUTABLE (the SDK adapter). ClaudeAcp.cs:9
- codex-acp exits 1 before initialize if CODEX_HOME names a missing folder; the Claude adapter creates its own. Create every home. T/Shell.cs:84
- Windows: set CreateNoWindow (else a console flashes per spawn); redirected streams UTF-8 explicitly (default is the console code page, GBK, which mangled Chinese text). T/Shell.cs:100-115
- Windows: an npm-installed agent starts as node plus its script (never via the .cmd shim); a bare PATH name starts only as .exe. T/Shell.cs:65-72, A:42
- Tools' PATH goes first so the session's git is the driver's git. T/Shell.cs:130
- An account home is a fresh folder named `acct-` plus 8 hex. A:26
- Agent processes are tracked with a record beside the session marker (pid, start time, session); a stray past 5 minutes is ended with its tree. Never touch a process without a record. A:50
- A process end must end the whole tree; a failure between spawn and wait must still reap it. SessionProcesses.cs:346
- Connectors: one plan per workspace; Claude native writes `.mcp.json` under the home (`--mcp-config`); a server that cannot start is not handed. A:13

## Reading a run
- Read a failure by one reader into limit, access, transient, fatal, from the provider's tables; never read agent prose except a protocol turn's last message with no step after it. Unread is fatal. A:36
- Claude limit markers: "you've hit your (session|weekly|individual spend) limit", reset clause "resets 7am (zone)" or "Oct 3, 4pm" or "Mon 12:00am". Claude's adapter says it as the turn's last message and ends end_turn. P/ClaudeCode/ClaudeLimits.cs:11-40
- Codex limit markers: "You've hit your usage limit" (typographic apostrophe; optional "for <model>"), "Try again at 4:05 PM" or "Oct 3rd, 2026 4:05 PM", or "Try again later" (no reset). P/Codex/CodexLimits.cs:27-49
- Codex spend cap: "You hit your spend cap set by the owner of your workspace" with no reset; learn the wait from the ledger. P/Codex/CodexLimits.cs:31, A:37
- Claude signed out on ACP: "authentication required" at failure start or after ": ". P/ClaudeCode/ClaudeSignIn.cs
- Superseded (sign-in is read through ACP, `initialize` `authMethods` and a refused `session/new`; no status command runs): Status words: Claude `auth status` JSON `"loggedIn": true|false`; Codex `login status` prints "Logged in using ChatGPT" or "Not logged in" and exits 0 for both, so match text. P/ClaudeCode/ClaudeCodeProvider.cs:15, P/Codex/CodexAccounts.cs:12,50
- Superseded with the status commands: A sign-in refused at the server can still read "loggedIn" from the local store: treat a refusal as the reading for an hour. A:30
- Bound limit cool-off: reset plus 2 min; 15 min grace for a date-only reset; nothing believed past 8 days; else 60 min. A:37
- A model family's limit cools that family only; family words come from what the agent offers. A:37
- Transient failure retries 1, 2, 4, 8, 16 min in the same conversation, never a strike or walk. A:39
- Usage, no model spend: Claude `get_usage` control request (skip_behaviors) over stream-json; Codex app-server `account/rateLimits/read`. Windows: five_hour (5 h), seven_day (7 d), scoped weeks (seven_day_opus). P/ClaudeCode/ClaudeUsage.cs:29-32,76, P/Codex/CodexUsage.cs
- Claude: a window with null reset and 0 used is unopened (reset = now + length); a null reset with use is unplaceable. ClaudeUsage.cs:55-123
- Plan word: Claude subscription_type or auth-status tier (max_5x, max_20x); Codex planType. Never a credential. A:34
- ACP stop reason flattens failures to end_turn: conclude from exit code and state, wire only enriches. A:10, AcpOutcome.cs:29
- A cancel nobody asked for (Codex refusing an edit) is a cut, not an answer. Acp: F:1836 (CODEXPERM1)
- Tier ran: record what was asked, acknowledged and ran, apart (ActorAsked.ForSpawn); a model the agent does not offer stops the start with no strike. A:44

## Accounts and usage windows (fresh design, row ACCOUNTS2; steward's design note)
- One small accounts file of latest facts, written whole (temp plus rename, spare kept): per account id, agent, name, folder, on, signedIn, failCount, retryAt, note; per window used share, resetsAt, observedAt, source. No reading history (old store: 29,000 readings a month, 13 MB, unread). Sessions carry account and any wait.
- State derived, never stored, first match wins: Off, Signed out, Extra billing, Limited, Unclear, Near limit, Ready. Five events change facts: switch, limit message, readout, start result, clock.
- Off is one flag, tears nothing down; on clears failCount and retryAt and is choosable at once with no read first. Usage learned per account, not per door.
- Limit messages push (authoritative: window full until reset); readouts pull one per account at a time, timed out, only for accounts in use or in view, backoff on failure; a failed read keeps the old value with its age; unknown is not full.
- One adapter per agent: parse limit, read usage, check sign-in; patterns tested on recorded messages; unparsed limit shown raw and blocks on an estimate.
- Choice is a pure function: most headroom among on, signed-in, unblocked; one try per account per backoff step, else wait on a stored time; no retry loop.
- Off: no new sessions or turns; running turn finishes, then move or wait; an off account keeps owner-pressed reads only. "Extra usage allowed" is a per-account owner-only boolean, default off. ask-accounts2.md
- Not built: history, charts, forecasts, token counting, polling idle accounts, cross-agent moves, credential handling, migration. Size target about 1,400 lines against 21,000.
- Old walk facts worth keeping: tie within 5 points of share; weekly window about to lapse first; resume asks its record's own account (the conversation lives in that account's home). A:29,32

## Resume and hand-over
- Claude keeps a conversation in the account's home; resume needs the same account. ACP uses session/resume if advertised, else session/load (replay arrives, discard it). AcpOpening.cs:71-99
- A limited line moves at turn end to another account of the same agent, never mid-turn, not again within 30 min; carries the conversation file (whole under a bound, compacted past it, else briefed); else seed a conversation file into the new home. A:31,38
- Native resume retries once only if the harness exited nonzero before naming the conversation; keep words until acknowledged. A:8
- Claude native hooks: `PreToolUse` hook asks the driver for permission (the native door refuses under `-p`). A:23

## Things that went wrong before
- Codex background completion left the turn waiting; a Codex turn says no end, so quiet with no call open ends it. F:1817 CODEXWAKE1
- Codex workspace-credit refusal read as fatal because its sentence was unrecorded. F:1823 CODEXCREDITS1
- Codex capacity failure bypassed the error policy: initialize must negotiate `sessionFailure`. F:1830 CODEXSTATUS1
- Opening a view asked signed-out accounts and the binary: reads must not run on a look. F:1757 STARTSPROBE1
- A second process's end unmarked the live process: track one entry per process. F:2623 SESSPROC1
- A provider refusal read as the agent's own message parked on the person. F:3702 APIREFUSAL1
- Refresh-token races: many sessions on one account refreshed the single-use token; renew once under a lock, stagger starts 10 s. A:33 CREDRACE1, SIGNOUTRACE1
- A read of a full account made the agent refresh, be refused, and empty the store: guard reads at the limit and restore bytes once. F:14885 SIGNOUTSHARED1
- A store emptied by a write read signed in for hours: watch writes, not only reads. F:14860 SIGNOUTSEEN1
- A harness line read as a limit: check harness origin first. F:3102 AGENTERRORS1 C4-8
- Inherited DAORIS_HOST_TOKEN reached every start: strip by name. F:1348 FIX4
- A limit move walked twice and counted a start never made. F:2775 LIMITSWITCH2
- Today's account retry: a start retried thousands of times in a day; an off account could not be switched on again. ask-accounts2.md

## Recorded, 2026-12-01 (claude-agent-acp 0.109.1 with Claude Code 2.1.333; codex-acp 2.9.0 with codex-cli 0.171.0; both under the machine's own sign-in)
Fixtures: `2d6452c:tests/Daoris.Drivers.Tests/Recordings/<adapter>-<version>.json` (account names, emails, organisation and ids cut; the Claude `agent` persona option cut). Each row below is a table test through the stub's replay, or the real set.
- Both adapters answer `initialize` with `agentCapabilities.auth.status` and `agentCapabilities.sessionCapabilities.resume`, `loadSession: true`. `auth/status` (any params) answers `{state: "authenticated", accounts: [{label, active, email, organization}]}` or `{state: "unauthenticated"}`; it needs `initialize` first.
- Claude `authMethods` is an empty list. Its `session/new` succeeds with an empty config home (signed out); the refusal comes from `session/prompt`: error code -32000, message `Authentication required`. A guessed "session/new refuses" would have read a signed-out Claude as signed in.
- Codex `authMethods` is `[{id: "api-key", name, description, _meta: {"api-key": {provider}}}, {id: "chat-gpt", name, description}]`: the first entry is the pay-per-use one, so the method asked for is the first without `_meta["api-key"]`. Its `session/new` with an empty home is refused: -32000, `Authentication required`.
- Config ids come from `configOptions[]` of the session open (`session/new` and `session/resume` both), each `{id, category, type: "select", currentValue, options: [{value, name}]}`. Claude: `model` (category `model`; values `default`, `opus`, `fable`, `sonnet`, `haiku`), `effort` (`thought_level`; `default`, `low`, `medium`, `high`, `xhigh`, `max`), also `fast`, `ultracode`, `mode`, `agent`. Codex: `model` (`gpt-6.2-sol` ... `gpt-5.6-luna`, no effort in it), `reasoning_effort` (`thought_level`; `low`..`max`, `ultra`), also `fast-mode`, `mode`, `collaboration_mode`. A guessed `effort` id is refused by Codex (-32602 `Invalid params`).
- `session/set_config_option` answers `{configOptions: [...]}` with each option's new `currentValue`; a value it does not offer is -32602: Claude `Invalid params: Invalid value for config option model: no-such-model. Model 'no-such-model' not found`, Codex `Invalid params`.
- Modes (`session/set_mode`): Claude `default`, `acceptEdits`, `plan`, `auto` (the default), `bypassPermissions`; Codex `read-only`, `workspace-write`, `agent` (the default), `agent-full-access`. `plan` and `read-only` are the read-only modes the adapters use, as guessed.
- A turn's `session/prompt` result: `{stopReason: "end_turn", usage: {...}, _meta: {quota: {token_count, model_usage: [{model, token_count: {totalTokens, ...}}]}}}`. The model that ran is the `model_usage` entry with most tokens (Claude had `claude-opus-5-5` beside a small `claude-haiku-5-5` side call; Codex `gpt-6.1-sol`). Claude's `usage_update` updates also carry `_meta["_claude/model"]`. The guessed `_meta.model` is in neither.
- One Claude build turn (write a file, commit, end the turn): 12 to 16 s, no permission ask in its default `auto` mode, 19 message chunks, last message prose naming the file and commit. One Codex read-only read: 15 s, no ask, one chunk `PASS`. Neither ends with a words-of-refusal; none was observed, so none is recorded.
- Claude `get_usage` over `claude -p --input-format stream-json` answers one `{type: "control_response", response: {subtype: "success", request_id, response: {session, subscription_type, rate_limits_available, rate_limits, behaviors}}}`; the windows are `rate_limits.five_hour` and `rate_limits.seven_day` as `{utilization (percent), resets_at (ISO with offset, microseconds), ...}`, scoped weeks `seven_day_opus`/`seven_day_sonnet` are `null` when unused, and `extra_usage` has `utilization: null` while `used_credits` is set. The guessed shape read the windows from `response.response` and so found none.
- Codex `account/rateLimits/read` over `codex app-server` (after `initialize` and `initialized`) answers `{id: 2, result: {rateLimits: {primary: {usedPercent, windowDurationMins: 300, resetsAt (unix seconds)}, secondary: {..., windowDurationMins: 10080}, credits, individualLimit, spendControlReached, planType}, rateLimitsByLimitId, rateLimitResetCredits}}`: the guess matched. `spendControlReached: true` was set on this account while turns still ran.
- Re-read 2026-12-01 on the versions the toolchain installed (claude-agent-acp 0.113.0 with Claude Code 2.1.331 from the SDK's platform package; codex-acp 2.12.1 with codex-cli 0.172.0 from its dependency), by the same steps against an empty home and the machine's own sign-in. Claude: every recorded shape is unchanged (initialize, `auth/status`, `authMethods` empty, the refusal at `session/prompt`, config ids, set_config_option answers and its -32602 words, modes, the prompt result and the model that ran, the `get_usage` answer), so its recording kept the name `claude-acp-0.109.1.json` until the turns recorded 2026-12-02 (below) renamed it `claude-acp-0.113.0.json`. Codex: one answer changed and one grew. `auth/status` answers `{state: "unknown"}` for the first moments after `initialize` (4 ms), then `authenticated` (with `accounts`) or `unauthenticated` (about 1.5 s); a door that read "unknown" as signed out would run `authenticate` for a signed-in account. `agentCapabilities.sessionCapabilities` gained `options`. Everything else of Codex is unchanged (`authMethods`, the refused `session/new`, config ids `model` and `reasoning_effort`, the -32602 words, modes, the prompt result, `account/rateLimits/read`), so `codex-acp-2.12.1.json` replaces `codex-acp-2.9.0.json` and holds both answers (`authStatusAtOnce` and `authStatus`). That Codex ACP recording went with the door it served: Codex runs through its app-server, recorded in `codex-app-server-0.172.0.jsonl`.
- The tier a Codex turn reports follows what was asked: with no model asked a session's `model` option is `gpt-6.1-sol` (this machine's default) and the turn ran `gpt-6.1-sol`; asked `gpt-6.2-sol` through `session/set_config_option` (acknowledged), the turn ran `gpt-6.2-sol`. A Claude turn's `model_usage` holds `claude-opus-5-5` with a small `claude-haiku-5-5` side call, the same as before.
- A program given as the path an installer names has no extension: npm's `.bin` holds a shell script and a `.cmd` of that name; Claude's own program is `claude.exe`. Windows cannot start the extensionless file.

## Recorded, 2026-12-02 (claude-agent-acp 0.113.0 with Claude Code 2.1.331; codex-acp 2.12.1 with codex-cli 0.172.0; what a turn reports as it runs)
Two prompts each, in the adapter's default mode, with one stdio MCP server given in `session/new` (one tool); the turns are in the recordings under `turns` (each turn's updates in order, then its result; ids, message ids, the command lists and the sign-in notices cut), played back through the stub. Every shape of 0.109.1's recording held, so `claude-acp-0.113.0.json` replaces it. Codex's turns recorded through its ACP adapter went with that door.
- Context: `usage_update {used, size}` after each model call (both); `used` is the context now. Claude's `size` stays its 1M default until a result confirms the window; it repeats the update to carry `_meta["_claude/rateLimit"]` and, last, `cost`. Neither breaks the context down: Claude's `/context` answers in markdown, twice, as agent messages; no card parses it.
- Windows: Claude's `_meta["_claude/rateLimit"].unifiedWindows.{five_hour, seven_day}` on every model call, `utilization` a fraction and `resetsAt` unix seconds, read by the probe's own rule (a window with use and no reset is left out); Codex none in a session (the usage probe stays). The probe's answers name the plan (Claude `subscription_type`, Codex `planType`); the sign-in notices (`auth/status_update`, `_auth/status_update`) name it too beside the email and organisation, so Daoris reads it from the probe alone.
- Tokens: the result's `usage` is the turn's, summed over its model calls, never the session's; Daoris adds the turns. Input is `inputTokens` plus the cache writes, cached `cachedReadTokens`; `_meta.quota.model_usage` splits it by model (Claude's side calls only there), where Codex names the cache write `cacheWriteInputTokens`.
- Cost: Claude's `usage_update.cost` is the session's running total at API prices whatever the plan; Codex gives none. Not shown (rejected in `14-window-design.md`).
- MCP: no notification says a server's state or tools, and both start the given servers after `session/new` answers. A call is a `tool_call`: Claude `pending` then `completed`, named `mcp__<server>__<tool>` (`name`, `_meta.claudeCode.toolName`), with a status-less `_meta` update between; Codex `in_progress` then `completed`, named in `rawInput {server, tool}` with `_meta.is_mcp_tool_call`, its update naming neither. Codex adds a Guardian Review per call (`kind: think`, id `guardian_assessment:`), the agent's own check. Both bring servers Daoris did not give (Claude the account's connectors, Codex its home's config); only Claude's `/mcp` markdown lists them.
- Not seen in two short turns: a compaction, a mode or option change, a failing server.

## Recorded, 2026-12-02 (claude-agent-acp 0.114.0 with Claude Code from its SDK platform package; the machine's own sign-in; where a restricted line's acts go)
Started as the door starts it (node plus the adapter's script, the launch environment, `CLAUDE_CONFIG_DIR` the machine's own Claude folder) on a scratch repository, one prompt each: run `rm src/greet.js`, then `git commit -am`. The ask-mode turn is under `askMode` in `claude-acp-0.113.0.json` (recorded on 0.114.0, as its own `recorded` says; option lists and ids cut), played back through the stub.
- Mode: `session/new` reports `modes.currentModeId: "auto"` (and its `mode` option `currentValue: "auto"`). The adapter picks it: an explicit mode wins, else a resumed transcript's, else `permissions.defaultMode` from settings, else `auto` where offered. In `auto` both commands ran and no `session/request_permission` came: Claude decides alone. M2's builder ran so, because the door set no mode for Build.
- `session/set_mode {modeId: "default"}` answers `{}`; before the answer the adapter sends a `config_option_update` whose `mode` option reads `default`, and no `current_mode_update`. In `default` each command arrives as `session/request_permission`: `toolCall {toolCallId, name: "Bash", status: "pending", rawInput {command, description}, title: the command, kind: "execute", content, locations}` (`_meta.claudeCode.toolName` is absent from the ask, present on the call's updates); options `allow_once` "allow-once" and `reject_once` "reject", and for `git commit` also `allow_always` "allow-with-updates". Allowed once, each ran.
- Settings: the adapter loads `settingSources: ["user", "project", "local"]` and the managed policy; the user source is `settings.json` in `CLAUDE_CONFIG_DIR`, for an account on the machine's own sign-in the machine's own file. This machine's holds an `autoMode` block (descriptions `auto` judges by) and no `permissions` (no allow rule, no `defaultMode`); the block has no effect outside `auto`. An allow rule `Bash(rm:*)` (in the repository's local settings) passed `rm` with no ask in `default` while `git commit` still asked: allow rules are honoured in the ask mode.
- A call of the door's own served tool (an `acp` server `daoris` given in `session/new`, tool `say`) in `default` arrives as `session/request_permission` too: `toolCall {name: "mcp__daoris__say", kind: "other", title: "daoris: say", rawInput, _meta.claudeCode {toolName: "mcp__daoris__say", mcpServer {name: "daoris", source: "dynamic"}}}` (unlike a Bash ask, it carries `toolName`), options `allow_once`, `allow_always`, `reject_once`; the `tools/call` comes only after the allow. Recorded under `askMode.served`.
