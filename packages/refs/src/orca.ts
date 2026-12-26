/*!
 * Orca, https://github.com/stablyai/orca
 * Copyright (c) 2026 Lovecast Inc.
 * MIT License, in full in refs/orca/LICENSE, and in licenses/orca.txt of every build.
 * Used by reference at the commit pinned in refs/: nothing of it is copied or changed.
 */

/** Conversations with every maker's agents: their records, history and questions. */
import { ensureStructuredAgentSessionHost as openSessionHost } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-session-runtime'
export { stopStructuredAgentSessionRuntime } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-session-runtime'
/** The MCP servers an agent is started with, given the way its maker takes them and with the token out of sight. */
import { SessionMcpTools } from '../../../refs/orca/src/main/mcp-servers/session-mcp-tools'
export { SessionMcpTools }
/** Orca is told who names those servers only as its host opens. So that is said here, and whoever opens the host need not know. */
let toolsOf
export const giveSessionTools = (resolve) => (toolsOf = resolve)
export const ensureStructuredAgentSessionHost = (deps) =>
  openSessionHost({ ...deps, resolveSessionToolServers: async (record) => (await toolsOf?.(record)) ?? SessionMcpTools.none })
/** Which agents there are, and which variable names each one's account folder. */
export { structuredAgentRuntimeMetadata } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-runtime-metadata'
/** An agent's program: the one the person names, or the one installed. */
export { resolveStructuredAgentCommandAsync } from '../../../refs/orca/src/main/native-chat/agent-launch/structured-agent-command-resolution'
/** The mark a request to a conversation carries, checked before it acts. */
export { computeAgentSessionPayloadFingerprint } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/agent-session-mutation-envelope'
/** The id a request to a conversation carries, so that a repeat is not done again. */
export { createStructuredAgentSessionOperationId } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/structured-agent-session-mutation'
/** A message in the form a conversation takes, and the mark it carries. */
export { agentSessionSendBodyFingerprint, structuredAgentSessionSendBody } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-send-mutation'
/** What was sent and still waits in a conversation's queue is taken back with these two. */
export { getStructuredAgentSessionHost } from '../../../refs/orca/src/main/native-chat/agent-session-wire/host/structured-agent-session-registry'
export { withdrawUnsettledQueuedMessages } from '../../../refs/orca/src/main/native-chat/agent-session-wire/delivery/structured-agent-session-queued-stop'
/** Which turn answers one thing that was sent. */
export { structuredAgentSessionSendTurn } from '../../../refs/orca/src/shared/structured-agent-session-send-turn'
/** What a turn said in the end. */
export { structuredAgentSessionTurnReply } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-turn-reply'
/** Why a turn failed, or why a message was refused before any. */
export { structuredAgentSessionRefusalLine, structuredAgentSessionTurnFailureLine } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-turn-failure'
/** Whether a tool call may change something, read from its shell command where it has one. */
export { toolCallHasSideEffects } from '../../../refs/orca/src/shared/agent-session/requests/tool-call-side-effects'
/** What a tool was given, out of the text some makers wrap it in. */
export { normalizeToolInput } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-summary'
/** The permission modes each agent has, and which agents never ask. */
export { agentChatPermissionModes } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-support'
/** The option that keeps a conversation's permission mode. */
export { AGENT_CHAT_PERMISSION_MODE_OPTION_ID } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-mode-option-id'
/** One host for a data folder. */
export { acquireOrcadInstanceLock } from '../../../refs/orca/src/main/orcad/instance-lock/orcad-instance-lock'
/** On Windows, nothing the host starts outlives it. */
export { assignHostProcessToKillOnCloseJobWithNative } from '../../../refs/orca/src/main/windows/windows-host-job'
/** Where its code finds the application it runs in. */
export { setAppEnvironment } from '../../../refs/orca/src/shared/app-lifecycle/app-environment'
/** That application, for a plain Node process. */
export { createNodeServiceEnvironment } from '../../../refs/orca/src/main/backend/node-service-environment'
