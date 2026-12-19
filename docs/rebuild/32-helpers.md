Read at 3c52428.

# Helpers: a helper is the session (kernel route, slice 10)

> **History (2026-12-19).** The old design of a helper as the session, over adapters that are not in the solution. Current truth: [note 39](39-configuration.md).

Purpose: a sub-agent that an agent starts (Claude Code's Agent/Task tool, Codex's `spawnAgent`) is the session. It acts
with the session's permissions, nothing is narrowed for it and nothing is decided by who opened it. Where the agent's
messages name the opener, Daoris records it for tracing only (owner, 2026-12-04).

## What the adapters do (read in the built toolchains, not run)

- **Claude** (`@agentclientprotocol/claude-agent-acp` 0.114.0). Daoris declares no `clientCapabilities.subagents`
  (`AcpTransport.Hello`), so a sub-agent's updates arrive in the parent session. `sdk-to-acp.js:9` `stampParentToolUseId`
  puts `_meta.claudeCode.parentToolUseId` (the Agent/Task call's id) on `agent_message_chunk`, `tool_call` and
  `tool_call_update` alike (`:169`, `:276`, `:463`, `:507`, `:602`); `v1/acp-agent.js:2072-2078` says the stamped chunks
  "never reach the top-level feed as the turn's answer". A permission ask carries it on
  `toolCall._meta.claudeCode.parentToolUseId` (`permissions/presentation.js:112-120`; not for an AIR client, which Daoris
  is not).
- **Codex** (`@agentclientprotocol/codex-acp` 2.13.0, `dist/index.js`). Without the capability the protocol is
  `hidden` (`subagentProtocol`, `:50829`): a child thread's notifications are never dispatched as updates (`:44395`);
  only its approval and elicitation requests are enqueued, re-attributed to the root session (`rootAttributed`,
  `:44461`; `interactionSessionId`, `:44458`). A child's words therefore never reach the root as the root's words, and
  its asks arrive as the root's, with no mark. The `spawnAgent` call itself is a root tool call (`CollabAgentReporter`,
  `:37762`). Nothing changes for Codex; its helper asks carry no opener.

## The rule

- The transport (`AcpTransport.Update`) reads `AcpShapes.Opener(update)`. An update with an opener is a helper's: its text is not
  appended to the last message and is not a `Said`, and its tool call does not end the session's message
  (`MessageEnded`). Its calls are traced as `ToolCalled` and nothing more.
- `ToolCalled.Opener` is the parent call id, null for the session's own. `PermissionAsk.Opener` carries it on an ask,
  and the line's `Called` record keeps it. Nothing reads it for a decision: the same judge, the same rules.

## Rejected

- **Reporting a helper's words as a `Said` that names its opener.** Nothing reads them: the window has no place for a
  helper's transcript, and every reader of `Said` (assistant, inquiry, line) would have to learn to skip it, or a miss would
  put a helper's words into the answer again. A field on a new fact is cheap to add when a view needs it; until then a
  helper's words are not kept.
- **Declaring `subagents` to get helpers as sessions of their own.** It makes each a second session to open, admit and
  judge, which is the opposite of the rule, and Codex's `standard` mode costs the same.
- **Narrowing a helper's permissions, or asking differently for it.** The owner's decision: it is the session.

No decision file: the owner's decision is recorded in the brief, and no alternative here needs defending later.
