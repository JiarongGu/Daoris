// The person's accounts with the makers that Orca keeps several for: signing in, their order, what is left of each, and
// moving on when one is used up. Orca does all of it. This puts its parts together the way its own server does, without
// its terminals, and says where the accounts are.
import {
  codexEnvironmentOverridesLogin,
  configureWindowsShellPathHydration,
  createHostAccountRecovery,
  createHostAutomaticSwitchAdapters,
  createOrcadAccountServices,
  createProfileStateStoreForStartup,
  getObservedAccountUsage,
  hostSelectionId,
  isCompleteProviderAccountOrder,
  normalizeProviderAccountOrder,
  privateClaudeEnv,
  RuntimeAccountController,
  structuredAgentRuntimeMetadata,
  StructuredAgentAccountHomes,
  usageLimitAccountSources,
  usageLimitAutoContinueSwitchDeps,
  type AccountMaker
} from '@daoris/refs/orca'
import { mkdirSync } from 'node:fs'
import { join } from 'node:path'

const MAKERS = ['claude', 'codex'] as const
export const keepsAccounts = (agent: string): agent is AccountMaker => (MAKERS as readonly string[]).includes(agent)

/** What signs an agent in, or has it pay another way, would win over the account that was chosen. Orca knows which variables do
 *  that to Claude and to Codex, but for the first three. */
const KEYS = ['OPENAI_API_KEY', 'CODEX_API_KEY', 'OPENAI_BASE_URL', 'XAI_API_KEY', 'GEMINI_API_KEY', 'GOOGLE_API_KEY', 'GOOGLE_GENERATIVE_AI_API_KEY',
  'CURSOR_API_KEY', 'COPILOT_GITHUB_TOKEN', 'DEEPSEEK_API_KEY', 'MOONSHOT_API_KEY', 'KIMI_API_KEY', 'DASHSCOPE_API_KEY', 'MISTRAL_API_KEY',
  'GROQ_API_KEY', 'OPENROUTER_API_KEY']
const signsIn = (name: string) => KEYS.includes(name) || name in privateClaudeEnv({ [name]: '' }) || codexEnvironmentOverridesLogin({ [name]: 'set' })

/** One program under two names, whose account is not a folder that one variable names. */
const isOpenCode = (agent: string) => agent === 'opencode' || agent === 'opencode2'

type Options = {
  data: string
  state: string
  commands: Readonly<Record<string, string>>
  /** The makers of one account whose own sign-in on this computer the person lets Daoris use. */
  computer: readonly string[]
}

export async function openAccounts({ data, state, commands, computer }: Options) {
  const folder = (name: string) => {
    const path = join(data, 'accounts', name)
    mkdirSync(path, { recursive: true })
    return path
  }
  // Left in the host's environment, every agent and every sign-in would get them.
  const keys = Object.fromEntries(Object.entries(process.env).filter(([name]) => signsIn(name.toUpperCase()))) as Record<string, string>
  for (const name of [...Object.keys(keys), 'CLAUDE_SECURESTORAGE_CONFIG_DIR', 'CODEX_SQLITE_HOME']) delete process.env[name]
  // Orca would start the person's PowerShell, whose profile may name another folder again.
  configureWindowsShellPathHydration('cmd.exe')
  // Orca has one account of each maker that it calls the system's, and all others share their conversations with its folder. Here
  // that is a folder of the host's own, which nobody signs in to, and never the person's.
  Object.assign(process.env, { CLAUDE_CONFIG_DIR: folder('.claude'), CODEX_HOME: folder('.codex'), DAORIS_CODEX_PARENT: folder('.') })

  /** What an agent gets on top of the host's environment. */
  const environmentOf = (agent: string): Record<string, string> => {
    if (keepsAccounts(agent)) return {}
    // It may sign in with any maker's key.
    if (computer.includes(agent)) return keys
    if (isOpenCode(agent)) {
      // The variables Orca sets for an OpenCode account it keeps itself.
      return { XDG_DATA_HOME: join(folder('opencode'), 'data'), XDG_STATE_HOME: join(folder('opencode'), 'state'), OPENCODE_DB: 'opencode.db', OPENCODE_AUTH_CONTENT: '' }
    }
    const variable = structuredAgentRuntimeMetadata(agent)?.definition.accountHomeVariable
    return variable ? { [variable]: folder(agent) } : {}
  }

  const { store } = await createProfileStateStoreForStartup({
    dataFile: join(state, 'settings.json'),
    databaseFile: join(state, 'settings.db'),
    profileId: 'daoris',
    runtime: 'orcad',
    storageAuthority: 'runtime',
    leaveUsageSharingUnset: true
  })
  // Orca's hooks report what agents in its terminals do. There are none here, and they would be written into the folders.
  // Its trust in a workspace is written into the person's own Codex settings too, whichever account is used.
  const settings = () => store.getSettings()
  const { sourceControlAi } = settings()
  store.updateSettings({
    agentCmdOverrides: commands, agentStatusHooksEnabled: false, agentWorkspaceTrustEnabled: false, automaticAccountSwitching: true,
    // Orca asks for a title in English and does not say in which language it is to be.
    sourceControlAi: { ...sourceControlAi, actions: { ...sourceControlAi?.actions, conversationName: { commandInputTemplate: '{basePrompt}\n\nWrite the title in the language of the first request.' } } }
  })

  const controller = new RuntimeAccountController()
  const cleanups: (() => void)[] = []
  const services = createOrcadAccountServices({
    store,
    setClaudeStatusLineListener: () => {},
    registerCleanup: (cleanup) => cleanups.push(cleanup),
    clientCodexHomes: { selectLaunchHome: () => null, readLaunchHome: () => null },
    isWslHost: () => false
  })
  services.attachToRuntime({
    setAccountServices: (made) => controller.setServices(made),
    setCommitMessageAgentEnvironmentResolvers: () => {},
    getAutomaticSwitchRuntime: () => ({ adapters })
  })
  const limits = controller.usageRateLimits()
  // It would read the person's sign-ins with every other maker too.
  limits.setProviderUsagePolicyResolver((maker) => (keepsAccounts(maker) ? 'enabled' : 'disabled'))

  const homes = new StructuredAgentAccountHomes({
    getAccounts: () => controller,
    getCodexLaunchPreparer: () => services.runtimeDeps.prepareCodexStructuredLaunch,
    getCodexLaunchHomeReader: () => services.runtimeDeps.resolveCodexStructuredLaunchHome,
    requireStore: () => store,
    launchEnv: environmentOf,
    resolveWorktreePath: async (workspace) => workspace
  })

  const recovery = createHostAccountRecovery(settings, environmentOf, controller)
  const sources = usageLimitAccountSources({
    rateLimits: () => limits,
    settings,
    shellEnvironment: async () => process.env,
    shellEnvironmentRevision: () => 0,
    claudeLaunchEnv: () => environmentOf('claude')
  })
  const adapters = createHostAutomaticSwitchAdapters({
    settings,
    isAgyHost: () => false,
    stateKey: (maker, now, extra = '') => `${sources.accountWitness(maker)}:${recovery.activeCooldownKeys(maker, now).join()}${extra}`,
    hostAccountSelection: (maker) => controller.hostAccountSelection(maker),
    usageRateLimits: () => limits,
    hasRecoveredAfter: recovery.hasRecoveredAfter,
    structuredAgentLaunchEnv: environmentOf,
    launchHome: (record) => homes.resolveForRecord(record, 'identity'),
    hostLaunchHome: (agent) => homes.resolve(agent, 'read'),
    resolveWorkspacePath: async (workspace) => workspace,
    requireStore: () => store,
    terminalRuntime: {
      ptysById: new Map(), handleByPtyId: new Map(), restartedClaudePanes: new Map(), agyTerminalNotes: new Map(),
      accounts: controller, store: () => store, getClaudeSelectionEpoch: () => 0, claudeAgentTeams: { holdsHandle: () => false },
      listClaudePanes: () => [], snapshotAgyHostPtys: () => []
    }
  })

  const maker = (agent: string) => {
    if (!keepsAccounts(agent)) throw new Error(`${agent} has one account here`)
    return { agent, own: controller.hostAccountSelection(agent), saved: () => settings()[`${agent}ManagedAccounts`] }
  }
  const selected = (agent: AccountMaker) => hostSelectionId(agent, settings())
  /** There is one in use whenever any is signed in: the first of those, in order. */
  async function choose(agent: AccountMaker): Promise<void> {
    const { own, saved } = maker(agent)
    for (const { id } of normalizeProviderAccountOrder(saved(), settings().providerAccountOrder?.[agent])) {
      if (selected(agent) !== null) return
      // Orca refuses one that is signed out.
      await own.selectAccount(id).catch((error) => console.error(`an account of ${agent} was passed over`, error))
    }
  }
  /**
   * Orca takes a person's change of account as a wish that what a limit stopped before it stays stopped. Here it is to go
   * on, on whichever account there is now.
   */
  async function goingOn(change: () => Promise<unknown>): Promise<void> {
    const { automaticAccountSwitchFloors = {} } = settings()
    await change()
    store.updateSettings({ automaticAccountSwitchFloors })
  }
  /** A person's change is saved before it is answered. */
  const saving = <Given, Done>(change: (given: Given) => Promise<Done>) => async (given: Given) => {
    const done = await change(given)
    await store.flushPendingOrThrowAsync()
    return done
  }

  async function list() {
    const snapshot = await controller.getSnapshot()
    return MAKERS.map((agent) => {
      const { accounts, activeAccountId } = snapshot[agent]
      const read = limits.cachedAccountUsage(agent, true)
      return {
        agent,
        accounts: normalizeProviderAccountOrder(accounts, settings().providerAccountOrder?.[agent]).map(
          ({ id, email, displayName, organizationName, workspaceLabel, needsSignIn }) => {
            const seen = getObservedAccountUsage(read, { accountId: id, runtime: 'host', wslDistro: null })
            const { status, updatedAt, error, planType, session, weekly, monthly, fableWeekly } = seen ?? {}
            /** By what was read or said of it; undefined when it is not used up. */
            const until = adapters.get(agent)?.targetHold?.(id, undefined, Date.now())
            return {
              accountId: id,
              email,
              name: displayName ?? null,
              workspace: organizationName ?? workspaceLabel ?? null,
              needsSignIn: needsSignIn ?? false,
              selected: id === activeAccountId,
              ...(until === undefined ? {} : { usedUp: { until } }),
              limits: seen && { status, updatedAt, error, planType, session, weekly, monthly, fableWeekly }
            }
          }
        )
      }
    })
  }

  return {
    environmentOf,
    homes,
    /** Orca's settings. */
    store,
    waiting: {
      ...usageLimitAutoContinueSwitchDeps(settings, () => limits, (change) => store.updateSettings(change), recovery.options),
      ...sources,
      isAccountSwitchingEnabled: () => true,
      subscribe: (changed: () => void) => store.onSettingsChanged(changed),
      isWorkspaceAsleep: () => false,
      automaticSwitchAdapters: adapters
    },
    bindLimits: (home: string, accountId: string | null) => limits.bindClaudeRateLimits(home, accountId),
    /** Whose account it is. */
    emailOf: (agent: string, accountId: string) => (keepsAccounts(agent) ? maker(agent).saved().find(({ id }) => id === accountId)?.email : undefined),

    list,
    /** Opens the maker's own sign-in and waits for the person to finish it there. */
    add: saving(async ({ agent }: { agent: string }) => {
      const { agent: name, own, saved } = maker(agent)
      const before = selected(name)
      const had = new Set(saved().map(({ id }) => id))
      await goingOn(async () => {
        await own.addAccount({ runtime: 'host' })
        // Orca goes over to a new account of Codex's at once, and never to one of Claude's. Here it waits its turn, and is
        // found when that comes, as any other. Choosing the one before again makes Orca forget that it may be used up.
        if (before === null || selected(name) === before) return choose(name)
        const { accountCooldowns = {}, accountFallbackCooldowns = {} } = settings()
        await own.selectAccount(before)
        store.updateSettings({ accountCooldowns, accountFallbackCooldowns })
      })
      return { accountId: saved().find(({ id }) => !had.has(id))!.id }
    }),
    signIn: saving(async ({ agent, accountId }: { agent: string; accountId: string }) => {
      const { agent: name, own } = maker(agent)
      await goingOn(async () => {
        await own.reauthenticateAccount(accountId)
        await choose(name)
      })
    }),
    cancelSignIn: ({ agent }: { agent: string }) => ({ cancelled: maker(agent).own.cancelPendingLogin() }),
    rename: saving(async ({ agent, accountId, name }: { agent: string; accountId: string; name: string | null }) => {
      await controller.renameAccount(maker(agent).agent, accountId, name)
    }),
    order: saving(async ({ agent, accountIds }: { agent: string; accountIds: string[] }) => {
      const { agent: name, saved } = maker(agent)
      if (!isCompleteProviderAccountOrder(saved(), accountIds)) throw new Error(`an order names every account of ${agent} once`)
      store.updateSettings({ providerAccountOrder: { ...settings().providerAccountOrder, [name]: accountIds } }, { notifyListeners: true })
    }),
    select: saving(async ({ agent, accountId }: { agent: string; accountId: string }) => {
      const { own, saved } = maker(agent)
      // Given none, Orca would go over to the folder that nobody signs in to.
      if (!saved().some(({ id }) => id === accountId)) throw new Error(`no account of ${agent} has the id ${accountId}`)
      await goingOn(() => own.selectAccount(accountId))
    }),
    remove: saving(async ({ agent, accountId }: { agent: string; accountId: string }) => {
      const { agent: name, own } = maker(agent)
      await goingOn(async () => {
        await own.removeAccount(accountId)
        await choose(name)
      })
    }),
    /** Limits are read while someone looks, as often as Orca does. */
    subscribe(tell: (makers: Awaited<ReturnType<typeof list>>) => void) {
      // One after the other, so that what is told last is the newest.
      let telling = Promise.resolve()
      const changed = () => {
        telling = telling.then(list).then(tell).catch((error) => console.error('the accounts could not be read', error))
      }
      const stops = [limits.addUsageViewer(), limits.onUsageRevision(changed), store.onSettingsChanged(changed)]
      void Promise.allSettled([limits.refreshIfStale(), limits.fetchInactiveClaudeAccountsOnOpen(), limits.fetchInactiveCodexAccountsOnOpen()])
      return () => stops.forEach((stop) => stop())
    },
    async refresh() {
      await Promise.allSettled([limits.refresh(MAKERS), limits.fetchInactiveClaudeAccountsOnOpen(false, true), limits.fetchInactiveCodexAccountsOnOpen(true)])
      return list()
    },
    async close() {
      for (const cleanup of cleanups) cleanup()
      await store.flushFinalOrThrowAsync()
      await store.freezeWritesAsync()
    }
  }
}

export type Accounts = Awaited<ReturnType<typeof openAccounts>>
