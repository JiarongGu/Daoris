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
  removeDirectoryLink,
  RuntimeAccountController,
  shareClaudeProfileHistory,
  structuredAgentRuntimeMetadata,
  StructuredAgentAccountHomes,
  usageLimitAccountSources,
  usageLimitAutoContinueSwitchDeps,
  writeSharedSqliteHome,
  type AccountMaker
} from '@daoris/refs/orca'
import { existsSync, globSync, mkdirSync, readdirSync, readFileSync, readlinkSync, rmSync, statSync } from 'node:fs'
import { homedir } from 'node:os'
import { dirname, isAbsolute, join, relative, resolve } from 'node:path'

const MAKERS = ['claude', 'codex'] as const
export const keepsAccounts = (agent: string): agent is AccountMaker => (MAKERS as readonly string[]).includes(agent)

/** What signs an agent in, or has it pay another way, would win over the account that was chosen. Orca knows which variables do
 *  that to Claude and to Codex, but for these. */
const CODEX = ['OPENAI_API_KEY', 'CODEX_API_KEY', 'OPENAI_BASE_URL']
const OTHERS = ['XAI_API_KEY', 'GEMINI_API_KEY', 'GOOGLE_API_KEY', 'GOOGLE_GENERATIVE_AI_API_KEY', 'CURSOR_API_KEY', 'COPILOT_GITHUB_TOKEN',
  'DEEPSEEK_API_KEY', 'MOONSHOT_API_KEY', 'KIMI_API_KEY', 'DASHSCOPE_API_KEY', 'MISTRAL_API_KEY', 'GROQ_API_KEY', 'OPENROUTER_API_KEY']
/** Takes them out of the host's environment, where every agent and every sign-in would get all of them. */
function take(is: (name: string) => boolean): Record<string, string> {
  const found = Object.entries(process.env).filter(([name]) => is(name.toUpperCase())) as [string, string][]
  for (const [name] of found) delete process.env[name]
  return Object.fromEntries(found)
}

/** While the sign-in of the computer may be used, Orca links the folders of a maker's accounts to the person's own, so that both
 *  find every conversation. Once it may not be any more, what is written here has to stay here. The links go, and nothing of
 *  what they lead to. */
async function cutOff(data: string, homes: readonly string[]): Promise<void> {
  const leadsOut = (path: string) => {
    const way = relative(data, resolve(dirname(path), readlinkSync(path)))
    return way.startsWith('..') || isAbsolute(way)
  }
  const links = homes.flatMap((home) => {
    const entries = readdirSync(home, { withFileTypes: true })
    // A folder of skills can be the account's own, with the person's linked into it one by one.
    if (entries.some((entry) => entry.name === 'skills' && entry.isDirectory())) entries.push(...readdirSync(join(home, 'skills'), { withFileTypes: true }))
    return entries.filter((entry) => entry.isSymbolicLink()).map((entry) => join(entry.parentPath, entry.name)).filter(leadsOut)
  })
  if (!links.length) return
  for (const home of homes) {
    // One file under several names, the person's among them. This takes away the name it has here.
    const typed = join(home, 'history.jsonl')
    if ((statSync(typed, { throwIfNoEntry: false })?.nlink ?? 0) > 1) rmSync(typed)
    // Orca's way to have Claude read the person's own.
    const memory = join(home, 'CLAUDE.md')
    if (existsSync(memory) && /^@~\S*\s*$/.test(readFileSync(memory, 'utf8'))) rmSync(memory)
    // Codex would go on using the person's databases.
    await writeSharedSqliteHome(home, null)
  }
  for (const link of links) await removeDirectoryLink(link)
}

/** One program under two names, whose account is not a folder that one variable names. */
const isOpenCode = (agent: string) => agent === 'opencode' || agent === 'opencode2'

type Options = {
  data: string
  state: string
  commands: Readonly<Record<string, string>>
  /** The agents whose own sign-in on this computer the person lets Daoris use. */
  computer: readonly string[]
}

export async function openAccounts({ data, state, commands, computer }: Options) {
  const folder = (name: string) => {
    const path = join(data, 'accounts', name)
    mkdirSync(path, { recursive: true })
    return path
  }
  // Orca has one account it calls the system's, whose folder all others share their conversations with. Unless the person
  // says that is to be the one they use on this computer, it is a folder here that nobody signs in to.
  const shared = { claude: folder('.claude'), codex: folder('.codex') }
  const own = process.env.CLAUDE_CONFIG_DIR
  const claudes = (name: string) => name === 'CLAUDE_SECURESTORAGE_CONFIG_DIR' || name in privateClaudeEnv({ [name]: '' })
  const keys = {
    claude: take(claudes),
    codex: take((name) => CODEX.includes(name) || codexEnvironmentOverridesLogin({ [name]: 'set' })),
    others: take((name) => OTHERS.includes(name))
  }
  // Orca would start the person's PowerShell, whose profile may name another folder again.
  configureWindowsShellPathHydration('cmd.exe')
  if (computer.includes('claude')) {
    if (own) process.env.CLAUDE_CONFIG_DIR = own
    await shareClaudeProfileHistory({ profileHome: shared.claude, userHome: homedir(), userConfigDir: own })
  } else {
    await cutOff(data, [shared.claude, ...globSync(join(state, 'claude-profiles', '*', 'home'))])
    process.env.CLAUDE_CONFIG_DIR = shared.claude
  }
  // Orca takes no other folder than `.codex` in the home folder for the person's own.
  if (computer.includes('codex')) delete process.env.CODEX_HOME
  else {
    await cutOff(data, [shared.codex, ...globSync(join(state, 'codex-accounts', '*', 'home'))])
    delete process.env.CODEX_SQLITE_HOME
    Object.assign(process.env, { CODEX_HOME: shared.codex, DAORIS_CODEX_PARENT: folder('.') })
  }

  /** What an agent gets on top of the host's environment. */
  const environmentOf = (agent: string): Record<string, string> => {
    if (keepsAccounts(agent)) return computer.includes(agent) && hostSelectionId(agent, settings()) === null ? keys[agent] : {}
    // Others may sign in with any maker's key.
    if (computer.includes(agent)) return { ...keys.claude, ...keys.codex, ...keys.others }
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
  store.updateSettings({ agentCmdOverrides: commands, agentStatusHooksEnabled: false, agentWorkspaceTrustEnabled: false, automaticAccountSwitching: true })
  const settings = () => store.getSettings()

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
  /** Until when an account is used up, by what was read or said of it; undefined when it is not. */
  const usedUp = (agent: AccountMaker, accountId: string | null) => adapters.get(agent)?.targetHold?.(accountId, undefined, Date.now())

  /** Without the computer's sign-in there is an account to choose whenever there is one at all: the first in order. */
  async function choose(agent: AccountMaker): Promise<void> {
    const { own, saved } = maker(agent)
    const [first] = normalizeProviderAccountOrder(saved(), settings().providerAccountOrder?.[agent])
    if (first && selected(agent) === null && !computer.includes(agent)) await own.selectAccount(first.id)
  }
  for (const agent of MAKERS) await choose(agent)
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
    const { claude, codex } = await controller.getSnapshot()
    const own = { claude: claude.systemDefaultEmail ?? null, codex: codex.systemDefault?.email ?? null }
    return MAKERS.map((agent) => {
      const { accounts, activeAccountId } = { claude, codex }[agent]
      const read = limits.cachedAccountUsage(agent, true)
      const left = (accountId: string | null) => {
        const seen = getObservedAccountUsage(read, { accountId, runtime: 'host', wslDistro: null })
        const until = usedUp(agent, accountId)
        const { status, updatedAt, error, planType, session, weekly, monthly, fableWeekly } = seen ?? {}
        return {
          selected: accountId === activeAccountId,
          ...(until === undefined ? {} : { usedUp: { until } }),
          limits: seen && { status, updatedAt, error, planType, session, weekly, monthly, fableWeekly }
        }
      }
      return {
        agent,
        accounts: normalizeProviderAccountOrder(accounts, settings().providerAccountOrder?.[agent]).map(
          ({ id, email, displayName, organizationName, workspaceLabel, needsSignIn }) => ({
            accountId: id, email, name: displayName ?? null, workspace: organizationName ?? workspaceLabel ?? null, needsSignIn: needsSignIn ?? false, ...left(id)
          })
        ),
        /** The sign-in this computer has anyway. */
        computer: computer.includes(agent) ? { email: own[agent], ...left(null) } : null
      }
    })
  }

  return {
    environmentOf,
    homes,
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
        if (selected(name) === before || (before === null && !computer.includes(agent))) return choose(name)
        const { accountCooldowns = {}, accountFallbackCooldowns = {} } = settings()
        await own.selectAccount(before)
        store.updateSettings({ accountCooldowns, accountFallbackCooldowns })
      })
      return { accountId: saved().find(({ id }) => !had.has(id))!.id }
    }),
    signIn: saving(async ({ agent, accountId }: { agent: string; accountId: string }) => {
      await maker(agent).own.reauthenticateAccount(accountId)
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
    select: saving(async ({ agent, accountId }: { agent: string; accountId: string | null }) => {
      const { own } = maker(agent)
      if (accountId === null && !computer.includes(agent)) throw new Error(`Daoris was not told that it may use the sign-in ${agent} has on this computer`)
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
