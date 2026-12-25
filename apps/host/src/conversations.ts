// Conversations with any maker's agent, on Orca's session host running inside this process.
import {
  AGENT_CHAT_PERMISSION_MODE_OPTION_ID,
  chatAsksNoApprovals,
  computeAgentSessionPayloadFingerprint,
  createNodeServiceEnvironment,
  createStructuredAgentSessionOperationId,
  describeToolInput,
  ensureStructuredAgentSessionHost,
  resolveStructuredAgentCommandAsync,
  setAppEnvironment,
  stopStructuredAgentSessionRuntime,
  structuredAgentRuntimeMetadata,
  structuredAgentSessionSendBody,
  toolCallHasSideEffects,
  type Answer,
  type ConversationEvent,
  type Envelope,
  type PermissionMode
} from '@daoris/refs/orca'
import { randomUUID } from 'node:crypto'
import { mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

const LOCAL = 'local'
const CALLER = { callerKey: 'daoris' }

export type OpenOptions = {
  data: string
  state: string
  /** The program of an agent that is not simply on PATH. */
  commands: Readonly<Record<string, string>>
}

export async function openConversations({ data, state, commands }: OpenOptions) {
  const { environment, runQuitHandlers } = createNodeServiceEnvironment({
    getPath: (name) => (name === 'userData' ? state : join(state, name)),
    getAppPath: () => fileURLToPath(new URL('.', import.meta.url)),
    getVersion: () => '0.0.0',
    // A packaged Orca fetches rules, policies and updates by itself. This is not one.
    isPackaged: () => false
  })
  setAppEnvironment(environment)
  const programs = { agentCmdOverrides: commands }
  const host = await ensureStructuredAgentSessionHost({
    stateDirectory: state,
    hostId: LOCAL,
    claimKeyId: 'daoris',
    teammateHomeBots: () => [],
    logger: console,
    // A workspace is a folder, named by its path.
    resolveWorkspacePath: async (workspace) => workspace,
    resolveLaunchArgs: () => [],
    resolveClaudeAuthPolicy: () => ({ account: 'system' }),
    resolveEnvironment: async () => process.env,
    resolveAgentCommandSettings: () => programs,
    resolveCodexCommand: (options) => resolveStructuredAgentCommandAsync('codex', programs, options),
    resolveClaudeCommand: (options) => resolveStructuredAgentCommandAsync('claude', programs, options)
  })

  const envelope = (sessionId: string, method: string, fields: Record<string, unknown>): Envelope => ({
    sessionId,
    clientOperationId: createStructuredAgentSessionOperationId(randomUUID),
    expectedRuntimeFence: host.deps.store.getConversation(sessionId)?.currentFence ?? null,
    payloadFingerprint: computeAgentSessionPayloadFingerprint({ method, sessionId, fields })
  })

  return {
    async create(input: { agent: string; workspace: string; permission?: PermissionMode; account?: string }) {
      const { agent, workspace, permission = 'ask' } = input
      const metadata = structuredAgentRuntimeMetadata(agent)
      if (!metadata) throw new Error(`no agent is called ${agent}`)
      // Orca would take the mode and it would change nothing.
      if (permission !== 'full-access' && chatAsksNoApprovals(agent)) {
        throw new Error(`${agent} never asks before it acts, so it can only be opened with full access`)
      }
      // Unless one is named, an agent signs in under the host's own data, never in the person's own folders.
      const account = input.account ?? join(data, 'accounts', agent)
      mkdirSync(account, { recursive: true })
      const variable = metadata.definition.accountHomeVariable
      const accountHome = variable
        ? { variable, path: account }
        : // An agent whose account is not one folder (OpenCode) finds it its own way.
          await metadata.resolveAccountHome(
            { launchEnv: process.env, location: null, purpose: 'read', workspacePath: null },
            { stateDirectory: state, launchArgs: () => [] }
          )
      const sessionId = randomUUID()
      const options = { [AGENT_CHAT_PERMISSION_MODE_OPTION_ID]: permission }
      return value(
        await host.create(CALLER, {
          envelope: envelope(sessionId, 'agentSession.create', { worktree: workspace, agent, options }),
          location: { executionHostId: LOCAL, wslDistro: null, workspaceId: workspace, workspaceKind: 'folder' },
          provider: agent,
          agent,
          accountHome,
          runtimeKind: 'native',
          options
        })
      )
    },
    async send({ sessionId, text }: { sessionId: string; text: string }) {
      const body = structuredAgentSessionSendBody(text, [])
      return value(await host.send(CALLER, { envelope: envelope(sessionId, 'agentSession.send', { body }), body }))
    },
    async cancel({ sessionId }: { sessionId: string }) {
      return value(await host.cancel(CALLER, { envelope: envelope(sessionId, 'agentSession.cancel', {}) }))
    },
    async respond(
      kind: 'approval' | 'question',
      { sessionId, ...fields }: { sessionId: string; itemId: string; expectedRevision: number } & Record<string, unknown>
    ) {
      return value(
        await host.respondToPrompt(CALLER, {
          ...fields,
          kind,
          envelope: envelope(sessionId, `agentSession.respondTo:${kind}`, fields)
        })
      )
    },
    async history({ sessionId, limit }: { sessionId: string; limit?: number }) {
      return (await host.history({ sessionId, direction: 'tail', ...(limit ? { limit } : {}) })).page
    },
    list: () =>
      host.deps.store.listConversations().map(({ sessionId, provider, location }) => ({
        sessionId,
        agent: provider,
        workspace: location.workspaceId
      })),
    /** `mayChange` names the questions in the event that are about a call that may change something. */
    subscribe: (sessionId: string, emit: (event: ConversationEvent, mayChange: string[]) => void) =>
      host.subscribe({ id: `daoris:${sessionId}`, sessionId, emit: (event) => emit(event, askingToChange(event)) }),
    async close() {
      await stopStructuredAgentSessionRuntime({ trigger: 'quit' })
      runQuitHandlers()
    }
  }
}

export type Conversations = Awaited<ReturnType<typeof openConversations>>

/** By Orca's reading of the command. It knows what only reads; everything else may change something. */
function askingToChange(event: ConversationEvent): string[] {
  const items = event.type === 'end' ? [] : 'page' in event ? event.page.items : event.batch.items
  return items.flatMap(({ itemId, body }) => {
    if (body.kind !== 'approval') return []
    const command = body.detail === null ? body.title : describeToolInput(body.detail)
    return toolCallHasSideEffects(body.toolName ?? 'Bash', { command }) ? itemId : []
  })
}

function value<T>(answer: Answer<T>): T {
  if (answer.ok) return answer.value
  throw new Error(`${answer.refusal.code}: ${answer.refusal.message}`)
}
