// What Daoris relies on in ../src/orca.ts, written by hand so a type check never reads refs/.
// Only the parts we touch are named; Orca's own declarations say the rest.

/** What an agent may do without asking. An agent offers some of these. */
export type PermissionMode = 'ask' | 'accept-edits' | 'auto' | 'full-access'

export type Refusal = { code: string; message: string }
export type Answer<T> = { ok: true; value: T } | { ok: false; refusal: Refusal }

/** Names one request once, so a repeat is answered and not done again. */
export type Envelope = {
  sessionId: string
  clientOperationId: string
  expectedRuntimeFence: number | null
  payloadFingerprint: string
}
export type AccountHome = { variable: string; path: string } | { kind: string }
export type Location = {
  executionHostId: string
  wslDistro: string | null
  workspaceId: string
  workspaceKind: 'git-worktree' | 'folder'
}
export type SendBody = { kind: 'message'; role: 'user'; blocks: readonly unknown[] }

type Prompt = {
  options: readonly { id: string; label: string }[]
  resolution: { state: string }
}
/** One row of a conversation. Kinds we do not name still arrive. */
export type ItemBody =
  | { kind: 'message'; role: string; blocks: readonly { type: string; text?: string }[] }
  | { kind: 'tool-call'; name: string; input: unknown; state: string }
  | ({ kind: 'approval'; title: string; toolName?: string; detail: string | null } & Prompt)
  | ({ kind: 'question'; question: string; questions?: readonly unknown[]; freeTextQuestionId?: string } & Prompt)
  | { kind: 'turn'; state: string }
  | { kind: 'diff'; path: string }
/** Rows of one turn share its id. */
export type Item = { itemId: string; revision: number; body: ItemBody; turnScope?: { turnItemId?: string } }
/** What is new, and what is gone since the last. */
type Rows = { items: readonly Item[]; removedItemIds: readonly string[] }
export type HistoryPage = Rows & { hasOlder: boolean }

export type ConversationEvent =
  | { type: 'snapshot' | 'reset'; sessionId: string; page: HistoryPage }
  | { type: 'batch'; sessionId: string; batch: Rows }
  | { type: 'end' }

export type ConversationRecord = {
  sessionId: string
  provider: string
  location: Location
  currentFence: number
}

type Caller = { callerKey: string }
export interface ConversationHost {
  readonly deps: {
    store: {
      getConversation(sessionId: string): ConversationRecord | null
      listConversations(): ConversationRecord[]
    }
  }
  create(
    caller: Caller,
    params: {
      envelope: Envelope
      location: Location
      provider: string
      agent: string
      accountHome: AccountHome
      runtimeKind: 'native'
      options: Readonly<Record<string, string>>
    }
  ): Promise<Answer<{ sessionId: string }>>
  send(caller: Caller, params: { envelope: Envelope; body: SendBody }): Promise<Answer<unknown>>
  cancel(caller: Caller, params: { envelope: Envelope }): Promise<Answer<unknown>>
  respondToPrompt(
    caller: Caller,
    params: { envelope: Envelope; kind: 'approval' | 'question'; itemId: string; expectedRevision: number } & Record<string, unknown>
  ): Promise<Answer<unknown>>
  subscribe(input: {
    id: string
    sessionId: string
    emit(event: ConversationEvent): void
  }): Promise<() => void>
  /** Not `ok` when the caller's place in the conversation is gone; the page is the newest either way. */
  history(request: { sessionId: string; direction: 'tail'; limit?: number }): Promise<{ ok: boolean; page: HistoryPage }>
}

/** The program each agent is started with, where the person names one. */
export type CommandSettings = { agentCmdOverrides: Readonly<Record<string, string>> }
type SearchOptions = { pathEnv?: string | null; homePath?: string; signal?: AbortSignal }
type Command = { command: string; prefixArgs: string[] }
export declare function resolveStructuredAgentCommandAsync(
  agent: string,
  settings: CommandSettings,
  options?: SearchOptions
): Promise<Command>

type Logger = Record<'warn' | 'error', (message: string, details?: unknown) => void>
export declare function ensureStructuredAgentSessionHost(deps: {
  stateDirectory: string
  hostId: string
  claimKeyId: string
  teammateHomeBots: () => readonly never[]
  logger: Logger
  resolveWorkspacePath(workspaceId: string): Promise<string>
  resolveLaunchArgs(agent: string): string[]
  resolveClaudeAuthPolicy(): { account: 'system' }
  resolveEnvironment(): Promise<NodeJS.ProcessEnv>
  /** Laid over that environment for one maker's agents. */
  resolveAgentLaunchEnv(agent: string): Record<string, string>
  resolveAgentCommandSettings(): CommandSettings
  /** Without these two, Codex and Claude ignore the settings above and start what is installed. */
  resolveCodexCommand(options?: SearchOptions): Promise<Command>
  resolveClaudeCommand(options?: SearchOptions): Promise<Command>
}): Promise<ConversationHost>
export declare function stopStructuredAgentSessionRuntime(options?: { trigger?: 'quit' }): Promise<void>

export declare function structuredAgentRuntimeMetadata(agent: string): {
  /** The variable is missing for OpenCode, whose account is not one folder. */
  definition: { agent: string; accountHomeVariable?: string }
  resolveAccountHome(
    request: { launchEnv: NodeJS.ProcessEnv; location: null; purpose: 'read'; workspacePath: null },
    services: { stateDirectory: string; launchArgs(agent: string): readonly string[] }
  ): Promise<AccountHome>
} | null

export declare function computeAgentSessionPayloadFingerprint(input: {
  method: string
  sessionId: string
  fields: Record<string, unknown>
}): string
export declare function createStructuredAgentSessionOperationId(randomUuid: () => string): string
export declare function structuredAgentSessionSendBody(text: string, attachments: readonly never[]): SendBody

export declare function toolCallHasSideEffects(name: string, input: unknown): boolean
/** The object in a text that is JSON; anything else as it is. */
export declare function normalizeToolInput(input: unknown): unknown
/** Null for an agent that never asks. */
export declare function agentChatPermissionModes(agent: string): { modes: readonly PermissionMode[] } | null
export declare const AGENT_CHAT_PERMISSION_MODE_OPTION_ID: string

/** Throws an error whose `code` is `orcad_instance_lock_held` while another process holds the folder. */
export declare function acquireOrcadInstanceLock(
  folder: string,
  hooks: { version(): string; enforcePrivateDataRoot: boolean; onExclusivityLost(): void }
): { release(): void }
/** Does nothing off Windows, and says so with false. */
export declare function assignHostProcessToKillOnCloseJobWithNative(loadNative: () => null): boolean

type AppEnvironment = {
  getPath(name: string): string
  getAppPath(): string
  getVersion(): string
  isPackaged(): boolean
}
export declare function createNodeServiceEnvironment(host: AppEnvironment): {
  environment: AppEnvironment
  runQuitHandlers(): void
}
export declare function setAppEnvironment(environment: AppEnvironment): void
