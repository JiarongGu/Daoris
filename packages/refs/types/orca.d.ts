// What Daoris relies on in ../src/orca.ts, written by hand so a type check never reads refs/.
// Only the parts we touch are named; Orca's own declarations say the rest.
import type { Stats } from 'node:fs'
import type { FileHandle } from 'node:fs/promises'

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
/** A picture is named by its path on this computer. */
export type SendBody = { kind: 'message'; role: 'user'; blocks: readonly { type: string; text?: string; path?: string }[] }

/** `intent` is missing from what neither allows nor refuses the one thing asked, such as stopping the turn. */
export type PromptOption = {
  id: string
  label: string
  intent?: 'allow_once' | 'allow_always' | 'reject_once' | 'reject_always'
}
type Prompt = { options: readonly PromptOption[]; resolution: { state: string; selectedOptionId?: string | null; answers?: readonly { questionId: string; optionIds: readonly string[]; other?: string }[]; feedback?: string; resolvedAt?: number | null } }
export type Approval = {
  kind: 'approval'
  title: string
  toolName?: string
  /** A few words on what it is about, such as the name of the file. */
  description?: string
  /** Why the agent may not do it without asking. */
  decisionReason?: string
  /** What it was given, as text, and cut when it is long. Some agents give nothing here. */
  detail: string | null
  /** No agent may answer it. */
  personOnly?: true
  /** A refusal can say why. */
  declineFeedback?: true
} & Prompt
export type Choice = { id: string; question: string; options: readonly PromptOption[]; freeTextQuestionId?: string }
/** Several come together in `questions`; one alone may come as the row itself. */
export type Question = { kind: 'question'; question: string; questions?: readonly Choice[]; freeTextQuestionId?: string } & Prompt
/** `steered` is one that was ended only to take the words that came next. `userItemId` is what opened it, and its own row where
 *  the agent went to work without having been told anything. */
export type TurnState = { state: 'running' | 'completed' | 'interrupted' | 'unverifiable'; outcome?: string; steered?: true; userItemId?: string; startedAt?: number; completedAt?: number; contextUsage?: Filling }
/** How much of what a model can hold at once is taken, as its maker last said. A maker says one of these, or nothing. */
export type Filling = {
  window?: { tokens: number }
  used?:
    | { kind: 'report'; model: string; usedTokens: number; windowTokens: number; autoCompactAtTokens?: number; categories: { id?: string; name: string; tokens: number; deferred?: true }[] }
    | { kind: 'estimate'; usage: { inputTokens: number; cacheCreationInputTokens: number; cacheReadInputTokens: number } }
    | { kind: 'percentage'; percentage: number }
    | { kind: 'unknown' }
}
/** What an agent has going beside its turn: a command left running, a helper it sent off. `providerId` is what stops it. */
export type ChildWork = {
  id: string
  providerId?: string
  kind: 'agent' | 'workflow' | 'command' | 'monitor' | 'unknown'
  name?: string
  description?: string
  agentType?: string
  model?: string
  state: 'working' | 'monitoring' | 'waiting' | 'blocked' | 'done' | 'idle' | 'unverifiable'
  outcome?: 'succeeded' | 'failed' | 'cancelled' | 'unknown'
  /** What it does right now, and the last it said. */
  operation?: { toolName: string; input?: string }
  lastMessage?: string
  firstObservedAt: number
  settledAt?: number
  stoppable: boolean
  /** The tool call it came of. */
  invocation: { invocationId: string }
}
/** `incomplete` where more is going than is listed. */
export type Beside = { children?: ChildWork[]; finishedRuns?: ChildWork[]; supportsTaskStop?: boolean; incomplete?: true }
/** `head` is where a text that is too long for a window was cut. */
type Payload = { head: string; byteLength: number; truncated: boolean }
/** One row of a conversation. Kinds we do not name still arrive. */
export type ItemBody =
  | { kind: 'message'; role: string; blocks: readonly { type: string; text?: string }[]; completedAt?: number }
  | { kind: 'tool-call'; name: string; callId?: string; input: unknown; state: 'running' | 'completed' | 'failed'; endedAs?: string; output?: Payload; editPatch?: unknown }
  | Approval
  | Question
  | ({ kind: 'turn' } & TurnState)
  | { kind: 'diff'; path: string; patch: Payload }
  | { kind: 'status'; text: string; failure?: object; providerFrame?: object }
/** Rows of one turn share its id. They stand in the order of `sequence`, and those of one write in that of `sequenceIndex`. A row
 *  with an `agentId` is that helper's own. */
export type Item = { itemId: string; revision: number; body: ItemBody; sequence: number; sequenceIndex?: number; observedAt: number; turnScope?: { kind?: string; turnItemId?: string }; agentId?: string; providerParentRef?: string }
/** What became of one thing sent. */
export type Submission = {
  clientMessageId: string
  payloadFingerprint: string
  dispatchState: string
  /** What it was sent as, where it had to wait in the queue first. */
  queuedMessageId?: string
  /** When Orca gave it to the agent, which may read it later. */
  handedOverAt?: number
  /** What the agent calls it, once it has taken it. The turn that it opened has this for its `userItemId`. */
  providerItemId?: string | null
}
export type Journal = { items: readonly Item[]; submissions: readonly Submission[] }
/** What is new, and what is gone since the last. */
type Rows = Journal & { removedItemIds: readonly string[] }
export type HistoryPage = Rows & { epoch: string; hasOlder: boolean }

/** Something sent that waits for the turn before it to end. A `returned` one waits for a person, and so does all that waits
 *  when an agent was stopped or its turn failed. */
type Queued = { messageId: string; body: SendBody; state: 'waiting' | 'returned'; paused?: true; queuePaused?: boolean }
/** Each whole, and missing where it is as it was. */
type Queue = { queuedMessages?: readonly Queued[] | null; backgroundTasks?: Beside | null }

export type ConversationEvent =
  | ({ type: 'snapshot' | 'reset'; sessionId: string; page: HistoryPage } & Queue)
  | ({ type: 'batch'; sessionId: string; batch: Rows; contextUsage?: Filling | null } & Queue)
  | { type: 'end' }

export type ConversationRecord = {
  sessionId: string
  provider: string
  location: Location
  currentFence: number
  /** The account its agent was last started under. */
  launchedAccount?: { accountId?: string }
}

/** What a conversation stopped by a limit waits for. Times are in milliseconds since 1970. */
export type LimitWait = {
  turnItemId: string
  resetsAt: number
  /** When it goes on, where that is not `resetsAt`. */
  continueAt?: number
  /** When another account has room again, where that is sooner. */
  switchResetAt?: number
  state: 'scheduled' | 'cancelled' | 'failed' | 'off'
}
export type ConversationStatus = { sessionId: string; agent: string; status: 'working' | 'attention' | 'idle' | null; usageLimitContinue?: LimitWait }
export type StatusEvent =
  | { type: 'snapshot'; sessions: readonly ConversationStatus[] }
  | { type: 'status'; session: ConversationStatus }
  | { type: 'removed'; sessionIds: readonly string[] }
  | { type: 'end' }

/** `effortsKnown` is false where the maker does not say how hard this one can be made to think. */
export type Model = { id: string; label: string; description?: string; isDefault: boolean; efforts?: readonly { value: string; label: string; description?: string }[]; effortsKnown?: false; defaultEffort?: string }
/** What a conversation runs on from its next turn. */
export type SessionOptions = {
  contextUsage?: { current: Filling }
  current: { model?: string; fallbackModel?: string; effort?: string; permissionMode?: string }
}
export type ModelList = { origin: 'unknown' } | { origin: 'live-session' | 'probe'; models: readonly Model[] }

/** What is said in the middle of a turn joins it, or the agent takes it only once Orca has cancelled the turn. */
type Steering = 'inject' | 'queue'
type Caller = { callerKey: string }
/** Where Orca keeps conversations and the points before their turns. */
export type JournalDatabase = { readonly journal: unique symbol }
export interface ConversationHost {
  readonly deps: {
    journalDatabase: JournalDatabase
    /** As the running agent has it, where only that tells. */
    adapter: {
      steeringMode?(sessionId: string): Steering | undefined
      /** Interrupts the agent, if the turn it is told of is one. The host's own `cancel` ends in this. */
      cancelTurn(input: { sessionId: string; fence: number; resolveLiveTurnId(): Promise<string | null> }): Promise<{ cancelled: boolean }>
    }
    agents: { capabilities(agent: string): { steering: Steering; imagePrompts: boolean } | undefined }
    store: {
      getConversation(sessionId: string): ConversationRecord | null
      getRecord(sessionId: string): SessionRecord | null
      listConversations(): ConversationRecord[]
    }
  }
  subscribeStatus(input: { id: string; emit(event: StatusEvent): void }): () => void
  /** Starts the maker's agent for it where nothing is known, and waits up to half a minute. */
  readModelCatalog(request: { agent: string; workspacePath?: string; waitForListing: true; progress: false }): Promise<ModelList>
  readonly usageLimitContinue: {
    /** Whether another account takes over a turn that a limit ended. Answers once that is decided, and null where none could. */
    awaitLimitSwitch(sessionId: string, turnItemId: string): Promise<'moved' | 'stays' | null>
    /** Whether such a turn still goes on by itself, now or later. */
    disposition(sessionId: string, turnItemId: string): Promise<'pending' | 'ended' | 'ambiguous'>
    cancel(cut: { sessionId: string; turnItemId: string; resetsAt: number }): Promise<void>
    resume(cut: { sessionId: string; turnItemId: string; resetsAt: number }): Promise<void>
  }
  checkRewindCheckpoint(sessionId: string, itemId: string): Promise<{ canRestoreFiles: true } | { canRestoreFiles: false; reason: string }>
  rewind(
    caller: Caller,
    params: { envelope: Envelope; itemId: string; expectedEpoch: string; restoreFiles: boolean }
  ): Promise<Answer<{ itemId: string; epoch: string; filesRestored?: boolean; filesPartlyRestored?: { folder: string; backupDir: string } }>>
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
  /** In the middle of a turn it goes into that turn, however the agent takes it. After a stop nothing that waits goes out
   *  until something is sent as a person's. */
  send(caller: Caller, params: { envelope: Envelope; body: SendBody; userSend?: true }): Promise<Answer<{ clientMessageId: string }>>
  /** Ends the turn, and what a limit keeps from going on does not go on by itself any more. With a scope it ends only what goes on
   *  beside the turn, one thing or all of it. */
  /** The turn, one thing beside it, or all of these where no `taskId` is given. Or a `prompt`, which is refused with that. */
  cancel(caller: Caller, params: { envelope: Envelope; turnId?: string; scope?: 'background-tasks'; taskId?: string; prompt?: { itemId: string; expectedRevision: number } }): Promise<Answer<{ cancelled: boolean }>>
  /** Ends the agent of a conversation and all it has going, and rejects where that cannot be proven. The conversation stays, and the
   *  next words to it start an agent again. `evictedBy` is only for the log. */
  close(sessionId: string, cause: 'evict', options: { evictedBy: 'agent-switch' }): Promise<void>
  /** Holds from the next turn. Answers with all that is chosen now, for one choice can end another. */
  setOption(caller: Caller, params: { envelope: Envelope; key: string; value: string }): Promise<Answer<{ options?: Readonly<Record<string, string>> }>>
  readOptions(sessionId: string): Promise<SessionOptions>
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

/** The one that is open. */
export declare function getStructuredAgentSessionHost(): ConversationHost | null
/** Takes back, for good, what waits in a conversation's queue and matches, and says what that was. */
export declare function withdrawUnsettledQueuedMessages(
  host: ConversationHost,
  sessionId: string,
  options: { matches(waiting: Queued): boolean }
): Promise<Queued[]>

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
  bindClaudeRateLimits(folder: string, accountId: string | null): unknown
  /** The account a conversation would be taken up under now. */
  launchAccountHome(record: ConversationRecord, purpose?: 'read' | 'identity'): Promise<AccountHome | null>
  prepareLaunchAccountHome: StructuredAgentAccountHomes['prepareForRecord']
  /** The account a maker's models are listed under. Without it nothing is listed. */
  resolveAgentAccountHome(agent: string): Promise<AccountHome>
  usageLimitAutoContinue: LimitWaiting
  /** Which files that came with messages are still wanted, beside those of its own conversations. Null keeps them all. */
  owedItemAttachmentUploads(): Promise<null>
  /** Without it nothing is known of what goes on beside a turn. */
  statusSink: StatusSink
  /** Asked every time an agent is started. */
  resolveSessionToolServers(record: ConversationRecord): Promise<SessionMcpTools>
}): Promise<ConversationHost>
export declare function stopStructuredAgentSessionRuntime(options?: { trigger?: 'quit' }): Promise<void>

type StatusSink = { readonly sink: unique symbol }
type HookServer = { readonly server: unique symbol }
export declare const agentHookServer: HookServer
export declare function agentHookRuntimeDeps(server: HookServer, panes: { read(): null }, settings: () => Settings): { structuredAgentStatusSink: StatusSink }

type AgentMetadata = {
  /** The variable is missing for OpenCode, whose account is not one folder. */
  definition: { agent: string; accountHomeVariable?: string }
}
export declare const STRUCTURED_AGENT_RUNTIME_METADATA: readonly AgentMetadata[]
export declare function structuredAgentRuntimeMetadata(agent: string): AgentMetadata | null
export declare function tuiAgentDisplayName(agent: string): string | null

export declare function computeAgentSessionPayloadFingerprint(input: {
  method: string
  sessionId: string
  fields: Record<string, unknown>
}): string
export declare function createStructuredAgentSessionOperationId(randomUuid: () => string): string
export declare function structuredAgentSessionSendBody(text: string, pictures: readonly { path: string }[]): SendBody

/** Keeps the bytes under this name and says where. */
export declare function getAgentSessionAttachmentStore(): { storeFile(name: string, bytes: Buffer): Promise<string> } | null
/** What a conversation was told to run on. Orca fills in what nobody chose with what it ran on. */
type SessionRecord = { readonly record: unique symbol; options?: Readonly<Record<string, string>>; permissionMode?: PermissionMode }
export declare function structuredChatNamingDeps(
  store: () => SettingsStore,
  runtime: {
    resolveWorkspace(workspace: string): Promise<{ path: string; executionHostId: string }>
    resolveNamingEnvironment(agent: string): Promise<Record<string, string>>
    getAgentEnvResolvers(): undefined
    workerTaskTitle(): null
    retitleOpenTab(): void
  },
  logger: Logger
): { generate(record: SessionRecord, firstWords: string): Promise<{ name: string } | { error: string } | null> }

export declare function agentSessionSendBodyFingerprint(sessionId: string, body: SendBody): string

type TurnRow = { itemId: string; turn: TurnState }
export declare function structuredAgentSessionSendTurn(
  journal: Journal,
  send: { clientMessageId: string; fingerprint: string }
):
  | { kind: 'unsent' | 'edited' | 'pending' | 'none' }
  | ({ kind: 'turn' } & TurnRow)
  | { kind: 'shared'; turn?: TurnRow }
  | { kind: 'refused'; rejection?: unknown }
export declare function structuredAgentSessionTurnReply(items: readonly Item[], turnItemId: string): { prose: string }
type LimitCut = { turnItemId: string; resetsAt?: number }
export declare function readSavedUsageLimitCut(database: JournalDatabase, sessionId: string): Promise<LimitCut | null>
export declare function usageLimitCutContinuable(host: ConversationHost['deps'], sessionId: string, cut: LimitCut): boolean
export declare const NATIVE_CHAT_USAGE_LIMIT_CONTINUE_MESSAGE: string
export declare function agentJournalSubmissionKey(clientMessageId: string): string
export declare function structuredAgentSessionTurnFailure(items: readonly Item[], turnItemId: string): { kind: string } | undefined
export declare function structuredAgentSessionTurnFailureLine(items: readonly Item[], turnItemId: string): string | undefined
export declare function readAgentSessionFailureFact(rejection: unknown): { kind: string } | undefined
export declare function structuredAgentSessionRefusalLine(rejection: unknown, agent: string | undefined): string | undefined

/** `credential` keeps the server behind the address and token `grant` gives. */
type ToolServer = { name: string; url: string; transport: 'http'; credential: string }
export declare class SessionMcpTools {
  private readonly nominal: true
  static readonly none: SessionMcpTools
  static for(
    relay: { grant(): Promise<{ origin: string; token: string }> },
    launch: { bot: null; agent: string },
    sources: { host: { folder: string; servers: readonly ToolServer[] } }
  ): Promise<SessionMcpTools>
}

export declare function optionCatalogAgent(agent: string): string
/** Undefined for a list still being made, or that could not be. */
export declare function finishedListingIds(list: ModelList): string[] | undefined
export declare function matchListedModel(agent: string, model: string, models: readonly Pick<Model, 'id' | 'label' | 'description' | 'isDefault'>[]): object | null

export declare function toolCallHasSideEffects(name: string, input: unknown): boolean
/** The object in a text that is JSON; anything else as it is. */
export declare function normalizeToolInput(input: unknown): unknown
export declare function toolFilePath(input: unknown): string | null
/** Throws for a folder, or anything else that is no file. */
export declare function openLocalRegularFile(path: string): Promise<{ handle: FileHandle; stats: Stats }>
/** Throws once there is more than `limit` bytes. */
export declare function readLocalFileBounded(handle: FileHandle, limit: number, expectedSize?: number): Promise<Buffer>
/** No more than 512 KiB at once. */
export declare function readFileHandleRange(handle: FileHandle, size: number, offset: number, length: number): Promise<{ contentBase64: string; bytesRead: number }>
/** Null for an agent that never asks. */
/** From the one that asks most to the one that asks nothing. */
export declare function agentChatPermissionModes(agent: string): { modes: readonly PermissionMode[] } | null
/** How much a mode allows, against the others. */
export declare function accessRank(mode: PermissionMode): number
export declare const AGENT_CHAT_PERMISSION_MODE_OPTION_ID: string

/** The two makers Orca keeps several accounts for by itself. */
export type AccountMaker = 'claude' | 'codex'
type SavedAccount = { id: string; email: string; displayName?: string; organizationName?: string | null; workspaceLabel?: string | null; needsSignIn?: true }
type AccountsOf = { accounts: readonly SavedAccount[]; activeAccountId: string | null }
export type LimitWindow = { usedPercent: number; windowMinutes: number; resetsAt: number | null }
/** What was last read of an account's limits. */
export type Limits = {
  status: string
  updatedAt: number
  error: string | null
  planType?: string | null
  session: LimitWindow | null
  weekly: LimitWindow | null
  monthly?: LimitWindow | null
  fableWeekly?: LimitWindow | null
}
type ReadLimits = { readonly read: unique symbol }
export declare function getObservedAccountUsage(read: ReadLimits, account: { accountId: string; runtime: 'host'; wslDistro: null }): Limits | null

export type Settings = {
  agentCmdOverrides: Readonly<Record<string, string>>
  agentStatusHooksEnabled: boolean
  agentWorkspaceTrustEnabled: boolean
  automaticAccountSwitching: boolean
  /** `{basePrompt}` stands for what Orca asks by itself. */
  sourceControlAi?: { actions?: { conversationName?: { commandInputTemplate: string } } }
  /** Until when each account is used up, and what a limit stopped before these times is left alone. */
  accountCooldowns?: object
  accountFallbackCooldowns?: object
  automaticAccountSwitchFloors?: object
  claudeManagedAccounts: readonly { id: string; email: string }[]
  codexManagedAccounts: readonly { id: string; email: string }[]
  providerAccountOrder?: Partial<Record<AccountMaker, readonly string[]>>
}
export interface SettingsStore {
  getSettings(): Settings
  updateSettings(change: Partial<Settings>, options?: { notifyListeners?: boolean }): unknown
  onSettingsChanged(listener: () => void): () => void
  /** A change is saved within a second otherwise. */
  flushPendingOrThrowAsync(): Promise<void>
  flushFinalOrThrowAsync(): Promise<void>
  freezeWritesAsync(): Promise<void>
}
export declare function createProfileStateStoreForStartup(options: {
  dataFile: string
  databaseFile: string
  profileId: string
  runtime: 'orcad'
  storageAuthority: 'runtime'
  leaveUsageSharingUnset: true
}): Promise<{ store: SettingsStore }>

export interface LimitsReader {
  /** Limits are read on a timer only while someone looks. Says how to stop looking. */
  addUsageViewer(): () => void
  setProviderUsagePolicyResolver(policy: (maker: string) => 'enabled' | 'disabled'): void
  onUsageRevision(listener: () => void): () => void
  cachedAccountUsage(maker: AccountMaker, forSwitch: true): ReadLimits
  bindClaudeRateLimits(folder: string, accountId: string | null): unknown
  refreshIfStale(): Promise<unknown>
  refresh(makers?: readonly AccountMaker[]): Promise<unknown>
  fetchInactiveClaudeAccountsOnOpen(preview?: boolean, force?: boolean): Promise<void>
  fetchInactiveCodexAccountsOnOpen(force?: boolean): Promise<void>
}
interface MakerAccounts {
  addAccount(target: { runtime: 'host' }): Promise<unknown>
  reauthenticateAccount(accountId: string): Promise<unknown>
  cancelPendingLogin(): boolean
  removeAccount(accountId: string): Promise<unknown>
  /** Null stands for the account Orca calls the system's. */
  selectAccount(accountId: string): Promise<unknown>
}
type AccountServices = { claudeAccounts: MakerAccounts; codexAccounts: MakerAccounts; rateLimits: LimitsReader }
type CodexLaunch = { readonly codex: unique symbol }
export declare function createOrcadAccountServices(options: {
  store: SettingsStore
  setClaudeStatusLineListener(listener: unknown): void
  registerCleanup(cleanup: () => void): void
  /** For an Orca elsewhere that lends this one its account. */
  clientCodexHomes: { selectLaunchHome(): null; readLaunchHome(): null }
  isWslHost(): false
}): {
  runtimeDeps: { prepareCodexStructuredLaunch: CodexLaunch; resolveCodexStructuredLaunchHome: CodexLaunch }
  attachToRuntime(runtime: {
    setAccountServices(services: AccountServices): void
    setCommitMessageAgentEnvironmentResolvers(): void
    getAutomaticSwitchRuntime(): { adapters: SwitchAdapters }
  }): void
}
export declare class RuntimeAccountController {
  setServices(services: AccountServices): void
  hostAccountSelection(maker: AccountMaker): MakerAccounts
  usageRateLimits(): LimitsReader
  getSnapshot(): Promise<Record<AccountMaker, AccountsOf>>
  renameAccount(maker: AccountMaker, accountId: string, name: string | null): Promise<unknown>
}
export declare class StructuredAgentAccountHomes {
  constructor(host: {
    getAccounts(): RuntimeAccountController
    getCodexLaunchPreparer(): CodexLaunch
    getCodexLaunchHomeReader(): CodexLaunch
    requireStore(): SettingsStore
    launchEnv(agent: string): Record<string, string>
    resolveWorktreePath(workspace: string): Promise<string>
  })
  resolve(agent: string, purpose: 'read' | 'launch', scope?: { launchDirectory?: string }): Promise<AccountHome>
  resolveForRecord(record: ConversationRecord, purpose?: 'read' | 'identity'): Promise<AccountHome | null>
  prepareForRecord(record: ConversationRecord, folder: string, ...more: never[]): Promise<unknown>
}

type SwitchAdapters = ReadonlyMap<string, { targetHold?(accountId: string, model: undefined, now: number): number | null | undefined }>
type Recovery = {
  hasRecoveredAfter(maker: AccountMaker, key: string, since: number, now: number): boolean
  activeCooldownKeys(maker: string, now: number): string[]
  options: { readonly recovery: unique symbol }
}
export declare function createHostAccountRecovery(
  settings: () => Settings,
  launchEnv: (agent: string) => Record<string, string>,
  accounts: RuntimeAccountController
): Recovery
export declare function createHostAutomaticSwitchAdapters(deps: {
  settings(): Settings
  isAgyHost(): false
  stateKey(maker: string, now: number, extra?: string): string
  hostAccountSelection(maker: AccountMaker): MakerAccounts
  usageRateLimits(): LimitsReader
  hasRecoveredAfter: Recovery['hasRecoveredAfter']
  structuredAgentLaunchEnv(agent: string): Record<string, string>
  launchHome(record: ConversationRecord): Promise<AccountHome | null>
  hostLaunchHome(agent: string): Promise<AccountHome | null>
  resolveWorkspacePath(workspace: string): Promise<string>
  requireStore(): SettingsStore
  /** Orca moves agents in its terminals too. */
  terminalRuntime: Readonly<Record<string, unknown>>
}): SwitchAdapters
type LimitWaiting = {
  isEnabled(): boolean
  isAccountSwitchingEnabled(): boolean
  subscribe(changed: () => void): () => void
  isWorkspaceAsleep(): boolean
  automaticSwitchAdapters: SwitchAdapters
}
export declare function usageLimitAccountSources(deps: {
  rateLimits(): LimitsReader
  settings(): Settings
  shellEnvironment(): Promise<NodeJS.ProcessEnv>
  shellEnvironmentRevision(): number
  claudeLaunchEnv(): Record<string, string>
}): { accountWitness(maker: string): string }
export declare function usageLimitAutoContinueSwitchDeps(
  settings: () => Settings,
  limits: () => LimitsReader,
  save: (change: Partial<Settings>) => void,
  recovery: Recovery['options']
): Pick<LimitWaiting, 'isEnabled'>
export declare function isCompleteProviderAccountOrder(accounts: readonly { id: string }[], ids: readonly string[]): boolean
export declare function normalizeProviderAccountOrder<T extends { id: string }>(accounts: readonly T[], ids: readonly string[] | undefined): readonly T[]
/** Null while none is chosen. */
export declare function hostSelectionId(maker: AccountMaker, settings: Settings): string | null
export declare function privateClaudeEnv(env: NodeJS.ProcessEnv): Record<string, unknown>
export declare function codexEnvironmentOverridesLogin(env: NodeJS.ProcessEnv): boolean
/** It starts none for `cmd.exe`, which has no profile. */
export declare function configureWindowsShellPathHydration(shell: string): void

type GitTarget = { cwd: string; wslDistro: string | null }
export declare function rewindCheckpointStorage(database: JournalDatabase): {
  read(operation: { kind: 'lookup'; sessionId: string; itemId: string }): Promise<(GitTarget & { checkpointRef: string }) | null>
}
export declare function checkpointScopeRefPrefix(sessionId: string): string
export declare function captureGitCheckpoint(target: GitTarget, ref: string): Promise<{ commitOid: string }>
export declare function listPopulatedSubmodules(target: GitTarget): Promise<string[]>
export declare function runCheckpointGit(target: GitTarget, args: readonly string[]): Promise<{ stdout: string }>
/** What deleting asks of Orca's runtime. */
export declare function deleteOrcaChat(runtime: Readonly<Record<string, unknown>>, sessionId: string): Promise<{ outcome: 'deleted' } | { outcome: 'refused'; reason: string }>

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
