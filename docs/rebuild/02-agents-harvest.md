# Harvest sheet: unit 2, Agents (facts the old code holds; read at commit 184be7b30c, 2026-12-01)
Paths: A = docs/areas/agents-and-harnesses.md (rule no.), P = src/Daoris.Desktop/Daoris.Desktop.Driver/Agents/Providers, T = .../Agents/Transports, F = docs/FIX-LOG.md. Recorded sentences carry a date and an agent version; keep that habit.

## Providers and their doors
- Built set: claude-code (native pipe, `claude -p` stream-json), claude-code-acp, codex-acp, dsh (ACP), two stand-in pairs; default claude-code. Unknown door name is an error naming what exists, never a fallback. A:1-3
- A door's account key is its harness's accountOf, else its provider id, one level: claude-code-acp runs as claude-code's accounts, codex-acp as codex's. One sign-in flow, one folder. A:4,28
- Every ACP agent is a configuration of one protocol door (initialize, session/new or resume or load, set_config_option, prompt, cancel). Acp.cs:415, AcpOpening.cs:36-99
- Plugin harnesses: protocol door only, own identity, home and program, no rules, never replace a built name. A:2
- Superseded by the OpenAI-compatible kind (02-agents.md): dsh is held by an API key alone: none reads signed out ("no key"); a key never read is checked once by a cheap read. A:26
- Codex states no rule language: it holds none of the owner's denies; asking mode is workspace-write, full is agent-full-access. P/Codex/CodexProvider.cs:40, A:19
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
- An account home is a fresh folder named `acct-` plus 8 hex; API keys sealed (DPAPI) and handed only in the tool variable. A:26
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
