/*!
 * Orca, https://github.com/stablyai/orca
 * Copyright (c) 2026 Lovecast Inc.
 * MIT License, in full in refs/orca/LICENSE, and in licenses/orca.txt of every build.
 * Used by reference at the commit pinned in refs/: nothing of it is copied or changed.
 */

/** Conversations with every maker's agents: their records, history and questions. */
export { ensureStructuredAgentSessionHost, stopStructuredAgentSessionRuntime } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-session-runtime'
/** The MCP servers an agent is started with, given the way its maker takes them and with the token out of sight. */
export { SessionMcpTools } from '../../../refs/orca/src/main/mcp-servers/session-mcp-tools'
/** Under which name a maker's models are listed. */
export { optionCatalogAgent } from '../../../refs/orca/src/shared/agent-session/options/option-catalog-agent'
/** The models a list names, once it is whole. */
export { finishedListingIds } from '../../../refs/orca/src/shared/agent-session/options/model-catalog/structured-agent-session-listing-verified-ids'
/** Which of them a person means, who may use one of a maker's shorter names. */
export { matchListedModel } from '../../../refs/orca/src/main/native-chat/agent-model-catalog/listed-model-match'
/** What each agent is called. */
export { tuiAgentDisplayName } from '../../../refs/orca/src/shared/agent-launch/catalog/tui-agent-display-names'
/** Which agents there are, and which variable names each one's account folder. */
export { STRUCTURED_AGENT_RUNTIME_METADATA, structuredAgentRuntimeMetadata } from '../../../refs/orca/src/main/runtime/agent-session/installation/structured-agent-runtime-metadata'
/** An agent's program: the one the person names, or the one installed. */
export { resolveStructuredAgentCommandAsync } from '../../../refs/orca/src/main/native-chat/agent-launch/structured-agent-command-resolution'
/** The mark a request to a conversation carries, checked before it acts. */
export { computeAgentSessionPayloadFingerprint } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/agent-session-mutation-envelope'
/** The id a request to a conversation carries, so that a repeat is not done again. */
export { createStructuredAgentSessionOperationId } from '../../../refs/orca/src/shared/agent-session/lifecycle/operations/structured-agent-session-mutation'
/** A message in the form a conversation takes, and the mark it carries. */
export { agentSessionSendBodyFingerprint, structuredAgentSessionSendBody } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-send-mutation'
/** Where files that come with a message are kept, each under a folder of its own that the agents may read. */
export { getAgentSessionAttachmentStore } from '../../../refs/orca/src/main/native-chat/agent-session-attachments/agent-session-attachment-store-registry'
/** Has a conversation's agent, started once more for this alone, say in a few words what it is about. */
export { structuredChatNamingDeps } from '../../../refs/orca/src/main/runtime/agent-session/naming/structured-chat-naming-runtime'
/** Keeps what every agent has going beside its turn, such as a command left running or a helper. The server is never started here. */
export { agentHookServer } from '../../../refs/orca/src/main/agent-hooks/server/agent-hook-server'
export { agentHookRuntimeDeps } from '../../../refs/orca/src/main/agent-hooks/runtime/agent-hook-runtime-deps'
/** What was sent and still waits in a conversation's queue is taken back with these two. */
export { getStructuredAgentSessionHost } from '../../../refs/orca/src/main/native-chat/agent-session-wire/host/structured-agent-session-registry'
export { withdrawUnsettledQueuedMessages } from '../../../refs/orca/src/main/native-chat/agent-session-wire/delivery/structured-agent-session-queued-stop'
/** Which turn answers one thing that was sent. */
export { structuredAgentSessionSendTurn } from '../../../refs/orca/src/shared/structured-agent-session-send-turn'
/** What a turn said in the end. */
export { structuredAgentSessionTurnReply } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-turn-reply'
/** What Orca tells an agent when a turn that a limit ended goes on, and the row a message has in its conversation. */
export { NATIVE_CHAT_USAGE_LIMIT_CONTINUE_MESSAGE } from '../../../refs/orca/src/shared/native-chat/transcript/continuation/native-chat-usage-limit-cut'
export { agentJournalSubmissionKey } from '../../../refs/orca/src/shared/agent-session/journal/agent-session-journal-item-key'
/** The limit that ended a conversation's last turn, and whether Orca would go on once it can. */
export { readSavedUsageLimitCut } from '../../../refs/orca/src/main/native-chat/agent-session-wire/recovery/structured-agent-session-usage-limit-chain'
export { usageLimitCutContinuable } from '../../../refs/orca/src/main/native-chat/agent-session-wire/recovery/structured-agent-session-usage-limit-disposition'
/** Why a turn failed, or why a message was refused before any. */
export { structuredAgentSessionRefusalLine, structuredAgentSessionTurnFailure, structuredAgentSessionTurnFailureLine } from '../../../refs/orca/src/shared/agent-session/requests/structured-agent-session-turn-failure'
/** What such a refusal is about. */
export { readAgentSessionFailureFact } from '../../../refs/orca/src/shared/agent-session/failures/agent-session-failure'
/** Whether a tool call may change something, read from its shell command where it has one. */
export { toolCallHasSideEffects } from '../../../refs/orca/src/shared/agent-session/requests/tool-call-side-effects'
/** Opens a file only if it is one, and reads no more of it than is allowed. */
export { openLocalRegularFile, readLocalFileBounded } from '../../../refs/orca/src/main/filesystem/local-file-io/local-regular-file-read'
export { readFileHandleRange } from '../../../refs/orca/src/main/filesystem/local-file-io/local-file-range-read'
/** What a tool was given, out of the text some makers wrap it in, and the file that is about. */
export { normalizeToolInput, toolFilePath } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-summary'
/** The permission modes each agent has, and which agents never ask. */
export { agentChatPermissionModes } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-support'
export { accessRank } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-values'
/** The option that keeps a conversation's permission mode. */
export { AGENT_CHAT_PERMISSION_MODE_OPTION_ID } from '../../../refs/orca/src/shared/agent-launch/permissions/agent-chat-permission-mode-option-id'
/** Its settings, which hold the accounts, their order and who is used up until when. */
export { createProfileStateStoreForStartup } from '../../../refs/orca/src/main/persistence/profile-state/startup/profile-state-startup-authority'
/** Claude's and Codex's accounts: signing in, the folder of each, what is left of each. */
export { createOrcadAccountServices } from '../../../refs/orca/src/main/orcad/account-launch/orcad-account-services'
/** Those services behind one face. */
export { RuntimeAccountController } from '../../../refs/orca/src/main/runtime/agent-session/environment/runtime-account-controller'
/** The account folder a conversation is opened or taken up under. */
export { StructuredAgentAccountHomes } from '../../../refs/orca/src/main/runtime/session-tabs/chat/structured-session-account-home'
/** The account chosen for a maker's conversations. */
export { hostSelectionId } from '../../../refs/orca/src/main/providers/accounts/host-account-mutation-queue'
/** Moves on to the next account when one is used up. */
export { createHostAutomaticSwitchAdapters } from '../../../refs/orca/src/main/runtime/agent-session/installation/automatic-switch-host-adapters'
/** Notices that a used up account has room again. */
export { createHostAccountRecovery } from '../../../refs/orca/src/main/runtime/agent-session/installation/account-recovery-turn-feed'
/** What a conversation stopped by a limit waits for, and goes on by. */
export { usageLimitAccountSources, usageLimitAutoContinueSwitchDeps } from '../../../refs/orca/src/main/runtime/agent-session/installation/usage-limit-account-usage'
/** The limits read for one account, out of all that were read. */
export { getObservedAccountUsage } from '../../../refs/orca/src/shared/agent-usage/rate-limits/account-usage-observations'
/** The person's order of accounts. */
export { isCompleteProviderAccountOrder, normalizeProviderAccountOrder } from '../../../refs/orca/src/shared/agent-accounts/provider-account-order'
/** The variables that sign Claude in or have it pay another way, and whether one does that to Codex. */
export { privateClaudeEnv } from '../../../refs/orca/src/main/claude-accounts/profiles/setup/claude-profile-private-settings'
export { codexEnvironmentOverridesLogin } from '../../../refs/orca/src/main/codex/structured/launch/codex-configured-launch-defaults'
/** Which shell Orca starts to learn what the person's profile sets. */
export { configureWindowsShellPathHydration } from '../../../refs/orca/src/main/startup/shell-environment/hydrate-shell-path'
/** Finds the point saved before a turn. */
export { rewindCheckpointStorage } from '../../../refs/orca/src/main/native-chat/checkpoints/rewind-checkpoint-storage'
/** Where a conversation's points are kept in the project's git. */
export { checkpointScopeRefPrefix } from '../../../refs/orca/src/main/native-chat/checkpoints/rewind-checkpoint-budget'
/** Saves the workspace as it is, touching neither its files nor what is staged. */
export { captureGitCheckpoint } from '../../../refs/orca/src/main/native-chat/checkpoints/git-checkpoint-capture'
/** The submodules a point includes. */
export { listPopulatedSubmodules } from '../../../refs/orca/src/main/native-chat/checkpoints/git-checkpoint-restore-inspect'
/** Git, run as it runs it for these points. */
export { runCheckpointGit } from '../../../refs/orca/src/main/native-chat/checkpoints/git-checkpoint-env'
/** Deletes a conversation: its agent, its rows, its files and its points. */
export { deleteOrcaChat } from '../../../refs/orca/src/main/native-chat/chat-deletion/orca-chat-delete'
/** One host for a data folder. */
export { acquireOrcadInstanceLock } from '../../../refs/orca/src/main/orcad/instance-lock/orcad-instance-lock'
/** On Windows, nothing the host starts outlives it. */
export { assignHostProcessToKillOnCloseJobWithNative } from '../../../refs/orca/src/main/windows/windows-host-job'
/** Where its code finds the application it runs in. */
export { setAppEnvironment } from '../../../refs/orca/src/shared/app-lifecycle/app-environment'
/** That application, for a plain Node process. */
export { createNodeServiceEnvironment } from '../../../refs/orca/src/main/backend/node-service-environment'
