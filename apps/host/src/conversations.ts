// Conversations with any maker's agent, on Orca's session host running inside this process.
import {
  accessRank,
  AGENT_CHAT_PERMISSION_MODE_OPTION_ID,
  agentChatPermissionModes,
  agentHookRuntimeDeps,
  agentHookServer,
  computeAgentSessionPayloadFingerprint,
  createNodeServiceEnvironment,
  createStructuredAgentSessionOperationId,
  deleteOrcaChat,
  ensureStructuredAgentSessionHost,
  finishedListingIds,
  getAgentSessionAttachmentStore,
  matchListedModel,
  optionCatalogAgent,
  readSavedUsageLimitCut,
  resolveStructuredAgentCommandAsync,
  SessionMcpTools,
  setAppEnvironment,
  stopStructuredAgentSessionRuntime,
  STRUCTURED_AGENT_RUNTIME_METADATA,
  structuredAgentRuntimeMetadata,
  structuredAgentSessionSendBody,
  structuredChatNamingDeps,
  tuiAgentDisplayName,
  usageLimitCutContinuable,
  type Answer,
  type ConversationEvent,
  type ConversationStatus,
  type Envelope,
  type Model,
  type PermissionMode
} from '@daoris/refs/orca'
import { randomUUID } from 'node:crypto'
import { mkdirSync } from 'node:fs'
import { isAbsolute, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { keepsAccounts, openAccounts } from './accounts.ts'
import { followQuestions, type Asking } from './questions.ts'
import { previewRewind } from './rewind.ts'

const LOCAL = 'local'
const CALLER = { callerKey: 'daoris' }

/** What an agent has beside its own tools. Asked every time the conversation's agent is started. */
export type Tools = (conversation: { sessionId: string; provider: string }) => Promise<SessionMcpTools>

export type OpenOptions = {
  data: string
  state: string
  /** The program of an agent that is not simply on PATH. */
  commands: Readonly<Record<string, string>>
  /** The makers of one account whose own sign-in on this computer may be used. */
  computer: readonly string[]
}

export function agentNamed(agent: string) {
  const metadata = structuredAgentRuntimeMetadata(agent)
  if (!metadata) throw new Error(`no agent is called ${agent}`)
  return metadata
}

/** Whether the sign-in this computer has can be used at all. */
export function onComputer(agent: string): void {
  agentNamed(agent)
  if (keepsAccounts(agent)) throw new Error(`${agent} cannot use the sign-in this computer has: Orca would keep Daoris's conversations in the person's own folder then. Sign in with accounts.add instead, to the same subscription if it is to be that one`)
}

export async function openConversations({ data, state, commands, computer }: OpenOptions) {
  Object.keys(commands).forEach(agentNamed)
  computer.forEach(onComputer)
  const { environment, runQuitHandlers } = createNodeServiceEnvironment({
    getPath: (name) => (name === 'userData' ? state : join(state, name)),
    getAppPath: () => fileURLToPath(new URL('.', import.meta.url)),
    getVersion: () => '0.0.0',
    // A packaged Orca fetches rules, policies and updates by itself. This is not one.
    isPackaged: () => false
  })
  setAppEnvironment(environment)
  const accounts = await openAccounts({ data, state, commands, computer })
  const programs = { agentCmdOverrides: commands }
  const equipped = new Map<string, Tools>()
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
    resolveAgentLaunchEnv: accounts.environmentOf,
    resolveAgentCommandSettings: () => programs,
    resolveCodexCommand: (options) => resolveStructuredAgentCommandAsync('codex', programs, options),
    resolveClaudeCommand: (options) => resolveStructuredAgentCommandAsync('claude', programs, options),
    bindClaudeRateLimits: accounts.bindLimits,
    launchAccountHome: (record, purpose) => accounts.homes.resolveForRecord(record, purpose),
    prepareLaunchAccountHome: (...about) => accounts.homes.prepareForRecord(...about),
    resolveAgentAccountHome: (agent) => accounts.homes.resolve(agent, 'read'),
    usageLimitAutoContinue: accounts.waiting,
    // The rooms go on showing what came with somebody's words, long after no agent needs it.
    owedItemAttachmentUploads: async () => null,
    statusSink: agentHookRuntimeDeps(agentHookServer, { read: () => null }, accounts.store.getSettings).structuredAgentStatusSink,
    resolveSessionToolServers: async (record) => (await equipped.get(record.sessionId)?.(record)) ?? SessionMcpTools.none
  })

  const envelope = (sessionId: string, method: string, fields: Record<string, unknown>): Envelope => ({
    sessionId,
    clientOperationId: createStructuredAgentSessionOperationId(randomUUID),
    expectedRuntimeFence: host.deps.store.getConversation(sessionId)?.currentFence ?? null,
    payloadFingerprint: computeAgentSessionPayloadFingerprint({ method, sessionId, fields })
  })

  /** The models a maker offers in a folder, under the account its conversations use now. None where its agent does not say. */
  async function models({ agent, workspace }: { agent: string; workspace?: string }) {
    agentNamed(agent)
    const list = await host.readModelCatalog({ agent: optionCatalogAgent(agent), waitForListing: true, progress: false, ...(workspace ? { workspacePath: workspace } : {}) })
    return list.origin === 'unknown' || !finishedListingIds(list) ? [] : list.models.map(offer)
  }
  const naming = structuredChatNamingDeps(() => accounts.store, {
    resolveWorkspace: async (path) => ({ path, executionHostId: LOCAL }),
    resolveNamingEnvironment: async (agent) => accounts.environmentOf(agent),
    getAgentEnvResolvers: () => undefined,
    workerTaskTitle: () => null,
    retitleOpenTab() {}
  }, console)
  const takesPictures = (agent: string) => host.deps.agents.capabilities(agent)?.imagePrompts ?? false
  /** What a maker does not say is left for its agent to refuse. */
  async function mustHaveModel(agent: string, model: string, workspace?: string): Promise<void> {
    const offered = await models({ agent, workspace })
    if (offered.length && !matchListedModel(optionCatalogAgent(agent), model, offered)) throw new Error(`${agent} has no model "${model}", only ${offered.map(({ id }) => id).join(', ')}`)
  }

  return {
    /** Every maker whose agent can be used here. `permissions` is empty for one that never asks before it acts, and `pictures` says
     *  whether it can be shown any. */
    makers: () =>
      STRUCTURED_AGENT_RUNTIME_METADATA.map(({ definition: { agent } }) => ({
        agent,
        name: tuiAgentDisplayName(agent) ?? agent,
        permissions: [...(agentChatPermissionModes(agent)?.modes ?? [])],
        accounts: keepsAccounts(agent),
        pictures: takesPictures(agent)
      })),
    models,
    mustHaveModel,
    /** For a conversation that was opened before the host was. */
    equip: (sessionId: string, tools: Tools) => void equipped.set(sessionId, tools),
    async create(input: { agent: string; workspace: string; permission?: PermissionMode; model?: string; effort?: string; account?: string }, tools?: Tools) {
      const { agent, workspace, permission = 'ask', model, effort, account } = input
      const variable = agentNamed(agent).definition.accountHomeVariable
      // Orca would open it all the same, and ask, or never ask, without a word about what was given.
      const modes = agentChatPermissionModes(agent)?.modes
      if (!modes && permission !== 'full-access') throw new Error(`${agent} never asks before it acts, so it can only be opened with full access`)
      if (modes && !modes.includes(permission)) throw new Error(`${agent} has no permission "${permission}", only ${modes.join(', ')}`)
      if (account !== undefined) {
        if (keepsAccounts(agent)) throw new Error(`which account ${agent} uses is chosen for all its conversations, with accounts.select`)
        if (!variable) throw new Error(`${agent} has one account here, and it cannot be given another`)
        if (!isAbsolute(account)) throw new Error('an account is a folder, by its absolute path')
        mkdirSync(account, { recursive: true })
      }
      if (model) await mustHaveModel(agent, model, workspace)
      const accountHome = variable && account ? { variable, path: account } : await accounts.homes.resolve(agent, 'launch', { launchDirectory: workspace })
      const sessionId = randomUUID()
      if (tools) equipped.set(sessionId, tools)
      const options = { [AGENT_CHAT_PERMISSION_MODE_OPTION_ID]: permission, ...(model ? { model } : {}), ...(effort ? { effort } : {}) }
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
    async send({ sessionId, text, pictures = [] }: { sessionId: string; text: string; pictures?: readonly string[] }) {
      const body = structuredAgentSessionSendBody(text, pictures.map((path) => ({ path })))
      return value(await host.send(CALLER, { envelope: envelope(sessionId, 'agentSession.send', { body }), body, userSend: true }))
    },
    async cancel({ sessionId }: { sessionId: string }) {
      return value(await host.cancel(CALLER, { envelope: envelope(sessionId, 'agentSession.cancel', {}) }))
    },
    /** Stops what an agent does outside every turn, called `turnId` here, and what it asks for in it. Orca's own stop does nothing where
     *  it knows of no turn. As with that, what the agent has going beside it ends too. */
    async cancelOutside(sessionId: string, turnId: string, asked: readonly { itemId: string; revision: number }[]) {
      const { currentFence: fence } = host.deps.store.getConversation(sessionId)!
      await host.deps.adapter.cancelTurn({ sessionId, fence, resolveLiveTurnId: async () => turnId })
      const beside = { turnId: 'background-tasks', scope: 'background-tasks' as const }
      for (const fields of [...asked.map(({ itemId, revision }) => ({ prompt: { itemId, expectedRevision: revision } })), beside]) {
        value(await host.cancel(CALLER, { envelope: envelope(sessionId, 'agentSession.cancel', fields), ...fields }))
      }
    },
    has: (sessionId: string) => host.deps.store.getConversation(sessionId) !== null,
    /** Ends the agent of a conversation with all it left running, and has nothing there go on by itself any more. */
    async end(sessionId: string) {
      // It may wait for an account to have room, which goes on after a close.
      await this.cancel({ sessionId }).catch((error) => console.error('an agent may go on by itself', error))
      await host.close(sessionId, 'evict', { evictedBy: 'agent-switch' })
    },
    /** Ends one thing an agent has going beside its turn, and not the turn. */
    async stopTask({ sessionId, taskId }: { sessionId: string; taskId: string }) {
      const fields = { turnId: 'background-tasks', scope: 'background-tasks' as const, taskId }
      const { cancelled } = value(await host.cancel(CALLER, { envelope: envelope(sessionId, 'agentSession.cancel', fields), ...fields }))
      if (!cancelled) throw new Error('it could not be stopped, or was over already')
    },
    /** What a conversation runs on, and how full its model is. */
    async options({ sessionId }: { sessionId: string }) {
      const { current, contextUsage } = await host.readOptions(sessionId)
      return { model: current.fallbackModel ?? current.model, effort: current.effort, permission: current.permissionMode, filling: contextUsage?.current }
    },
    /** Lets it do no more than this, and never more than it may already. */
    async holdTo(sessionId: string, permission: PermissionMode = 'ask') {
      const { permissionMode = 'ask' } = host.deps.store.getRecord(sessionId) ?? {}
      const most = agentChatPermissionModes(host.deps.store.getConversation(sessionId)?.provider ?? '')?.modes.findLast((mode) => accessRank(mode) <= accessRank(permission))
      if (most && accessRank(most) < accessRank(permissionMode)) await this.setOptions(sessionId, { permission: most })
    },
    /** What it runs on from its next turn. A model or an effort that is left out stays as it is. What it may do holds at once, and is
     *  never left over from before: where nobody says, it asks, as a new conversation does. */
    async setOptions(sessionId: string, { model, effort, permission = 'ask' }: { model?: string | undefined; effort?: string | undefined; permission?: PermissionMode | undefined }) {
      const { options = {}, permissionMode } = host.deps.store.getRecord(sessionId) ?? {}
      const { provider = '' } = host.deps.store.getConversation(sessionId) ?? {}
      const may = agentChatPermissionModes(provider) ? permission : undefined
      for (const [key, before, wanted] of [['model', options.model, model], ['effort', options.effort, effort], [AGENT_CHAT_PERMISSION_MODE_OPTION_ID, permissionMode, may]] as const) {
        if (wanted === undefined || wanted === before) continue
        const fields = { key, value: wanted }
        value(await host.setOption(CALLER, { envelope: envelope(sessionId, 'agentSession.setOption', fields), ...fields }))
      }
    },
    /** A few words on what a conversation is about, from its first. None where its maker has no way to be asked beside it. */
    async titleOf(sessionId: string, words: string): Promise<string | undefined> {
      const record = host.deps.store.getRecord(sessionId)
      const made = record && (await naming.generate(record, words))
      return made && 'name' in made ? made.name : undefined
    },
    takesPictures,
    /** Keeps a file that is to come with somebody's words. */
    async keepFile({ name, base64 }: { name: string; base64: string }) {
      return { path: await getAgentSessionAttachmentStore()!.storeFile(name, Buffer.from(base64, 'base64')) }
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
    /** `asking` is about every open question of the conversation, not only the ones in the event. Each subscription is one of
     *  its own: Orca drops an earlier one of the same id. */
    subscribe(sessionId: string, emit: (event: ConversationEvent, asking: Asking) => void) {
      const follow = followQuestions()
      return host.subscribe({ id: `daoris:${sessionId}:${randomUUID()}`, sessionId, emit: (event) => emit(event, follow(event)) })
    },
    accounts,
    /** What every conversation is doing, and what one that a limit stopped waits for. */
    onStatus: (emit: (status: ConversationStatus & { accountId: string | null }) => void) =>
      host.subscribeStatus({
        id: `daoris:${randomUUID()}`,
        emit(event) {
          for (const session of event.type === 'snapshot' ? event.sessions : event.type === 'status' ? [event.session] : []) {
            emit({ ...session, accountId: host.deps.store.getConversation(session.sessionId)?.launchedAccount?.accountId ?? null })
          }
        }
      }),
    /** Whether a turn that a limit ended goes on by itself: now, on another account, or later, once one has room. */
    async goesOn(sessionId: string, turnItemId: string): Promise<'now' | 'later' | 'never'> {
      if ((await host.usageLimitContinue.awaitLimitSwitch(sessionId, turnItemId)) === 'moved') return 'now'
      if ((await host.usageLimitContinue.disposition(sessionId, turnItemId)) === 'pending') return 'later'
      // Where the maker did not say when, there is nothing to wait for but another account, and Orca goes on once there is one.
      const cut = await readSavedUsageLimitCut(host.deps.journalDatabase, sessionId)
      return cut?.turnItemId === turnItemId && cut.resetsAt === undefined && usageLimitCutContinuable(host.deps, sessionId, cut) ? 'later' : 'never'
    },
    /** Whose account the agent of a conversation was last started under, where its maker has several. */
    accountOf(sessionId: string): string | undefined {
      const { provider, launchedAccount } = host.deps.store.getConversation(sessionId) ?? {}
      return provider && launchedAccount?.accountId ? accounts.emailOf(provider, launchedAccount.accountId) : undefined
    },
    /** A person's choice not to go on by itself, and to after all. */
    keepWaiting: ({ on, ...cut }: { on: boolean; sessionId: string; turnItemId: string; resetsAt: number }) => host.usageLimitContinue[on ? 'resume' : 'cancel'](cut),
    previewRewind: ({ sessionId, itemId }: { sessionId: string; itemId: string }) => previewRewind(host, sessionId, itemId),
    async rewind({ sessionId, itemId, restoreFiles = false, seen }: { sessionId: string; itemId: string; restoreFiles?: boolean; seen?: string }) {
      if (restoreFiles) {
        const now = await previewRewind(host, sessionId, itemId)
        if (!now.canRestoreFiles) throw new Error(`the files cannot be put back: ${now.reason}`)
        if (now.seen !== seen) throw new Error('the files are not as they were when it was shown which of them would change')
      }
      const { epoch } = (await host.history({ sessionId, direction: 'tail', limit: 1 })).page
      const fields = { itemId, expectedEpoch: epoch, restoreFiles }
      return value(await host.rewind(CALLER, { envelope: envelope(sessionId, 'agentSession.rewind', fields), ...fields }))
    },
    async remove({ sessionId }: { sessionId: string }) {
      const done = await deleteOrcaChat(WITHOUT_TABS, sessionId)
      if (done.outcome === 'refused') throw new Error(`the conversation was not deleted: ${done.reason}`)
    },
    async close() {
      await stopStructuredAgentSessionRuntime({ trigger: 'quit' })
      await accounts.close()
      runQuitHandlers()
    }
  }
}

/** A model as a window lists it. `efforts` is missing where its maker does not say. */
const offer = ({ id, label, description, isDefault, efforts, effortsKnown, defaultEffort }: Model) => ({
  id, label, description, isDefault, defaultEffort, efforts: effortsKnown === false ? undefined : efforts?.map(({ value: id, label, description }) => ({ id, label, description }))
})

export type Conversations = Awaited<ReturnType<typeof openConversations>>

/** An Orca with no tabs, no bots and no workers, as deleting a conversation needs to see it. */
const WITHOUT_TABS = {
  ensureStructuredAgentSessionHost: async () => {},
  chatTabPeople: () => [],
  closeChatTabs: async () => ({ hostList: true }),
  captureStructuredAgentSessionPresentation: () => ({ raw: null, saved: [] }),
  currentLocalStructuredSessionPresentation: () => null,
  removeCapturedStructuredSessionSavedTabs: () => {},
  reconcileStructuredQuestionAttention: () => {},
  getExistingOrchestrationDb: () => null,
  bots: { list: () => [] }
}

function value<T>(answer: Answer<T>): T {
  if (answer.ok) return answer.value
  throw new Error(`${answer.refusal.code}: ${answer.refusal.message}`)
}
