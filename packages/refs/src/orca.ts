// Everything Daoris uses from Orca (refs/orca), and where it comes from.
// Its types as Daoris sees them are in ../types/orca.d.ts.

/** The conversations: every maker's agents, their records, history and questions. */
export {
  ensureStructuredAgentSessionHost,
  stopStructuredAgentSessionRuntime
} from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-session-runtime'
/** Which agents there are, and which variable names each one's account folder. */
export { structuredAgentRuntimeMetadata } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-runtime-metadata'
/** Finds an agent's program: the one the person names, or the one installed. */
export { resolveStructuredAgentCommandAsync } from '../../../refs/orca/src/main/native-chat/agent-launch/structured-agent-command-resolution'
/** What every request to a conversation carries, checked before it acts. */
export { computeAgentSessionPayloadFingerprint } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/agent-session-mutation-envelope'
export { createStructuredAgentSessionOperationId } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/structured-agent-session-mutation'
export { structuredAgentSessionSendBody } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-send-mutation'

/** Reads a tool call, a shell command line included, and says whether it may change something. */
export { toolCallHasSideEffects } from '../../../refs/orca/src/shared/agent-session/requests/tool-call-side-effects'
/** Finds the command, file or address in what an agent shows of a call, whichever way its maker wraps it. */
export { describeToolInput } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-summary'
/** Whether an agent acts without ever asking, whatever its permission mode says. */
export { chatAsksNoApprovals } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-support'
/** The option that keeps a conversation's permission mode. */
export { AGENT_CHAT_PERMISSION_MODE_OPTION_ID } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-mode-option-id'

/** One host for a data folder, and nothing it starts outliving it. */
export { acquireOrcadInstanceLock } from '../../../refs/orca/src/main/orcad/instance-lock/orcad-instance-lock'
export { assignHostProcessToKillOnCloseJobWithNative } from '../../../refs/orca/src/main/windows/windows-host-job'
/** Where its code finds the application's data folder. */
export { setAppEnvironment } from '../../../refs/orca/src/shared/app-lifecycle/app-environment'
export { createNodeServiceEnvironment } from '../../../refs/orca/src/main/backend/node-service-environment'
