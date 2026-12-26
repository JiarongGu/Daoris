// Daoris's background process. It speaks JSON-RPC over its standard input and output, one line a message,
// with the names Orca gives the same actions.
import { DATA, STATE } from './environment.ts'
import { JsonRpcLineTransport } from '@daoris/refs/deepseek-harness'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import type { Worker } from 'node:worker_threads'
import type { Conversations } from './conversations.ts'
import type { openRooms as OpenRooms } from './rooms.ts'

/** What it exits with when another host has the folder. */
const IN_USE = 3
/** How long closing may take, as long as Orca gives its own server, and then how long the threads may. */
const SAVING = 15_000
const LEAVING = 2_000

async function main(): Promise<void> {
  // Loaded only now, after ./environment.ts has said where things are kept.
  const { FolderInUse, holdFolder } = await import('./folder.ts')
  const { agentNamed, openConversations } = await import('./conversations.ts')
  const { openRooms } = await import('./rooms.ts')

  let conversations: Conversations | undefined
  let rooms: ReturnType<typeof OpenRooms> | undefined
  let release = () => {}
  const threads = new Set<Worker>()
  process.on('worker', (thread) => {
    threads.add(thread)
    thread.once('exit', () => threads.delete(thread))
  })
  /** Leaving waits for every thread, and a thread for the programs it started, one of which may never end. This does not. */
  const drop = () => process.kill(process.pid, 'SIGKILL')
  let closing: Promise<void> | undefined
  const close = () => {
    closing ??= end().catch((error) => {
      console.error('closing failed', error)
      drop()
    })
  }
  async function end(): Promise<void> {
    const atMost = (ms: number) => setTimeout(drop, ms)
    atMost(SAVING)
    await rooms?.close()
    await conversations?.close()
    release()
    atMost(LEAVING)
    await Promise.all([...threads].map((thread) => thread.terminate()))
    process.exit(0)
  }
  try {
    release = holdFolder(DATA, close)
  } catch (error) {
    if (!(error instanceof FolderInUse)) throw error
    console.error(error.message)
    process.exit(IN_USE)
  }

  const settings = join(DATA, 'host.json')
  const { commands = {}, computerSignIn = [], ...unknown } = existsSync(settings) ? JSON.parse(readFileSync(settings, 'utf8')) : {}
  // Left out in silence, it would look as if it had been done.
  if (Object.keys(unknown).length) throw new Error(`host.json says ${Object.keys(unknown).join(', ')}, which the host does not know`)
  let computer: string[] = computerSignIn
  conversations = await openConversations({ data: DATA, state: STATE, commands, computer }).catch((error) => {
    throw new Error(`with what host.json says, the host cannot start: ${error.message}`, { cause: error })
  })
  const { subscribe, create, send, cancel, respond, history, list, models, accounts } = conversations
  const window = new JsonRpcLineTransport(process.stdin, process.stdout)
  rooms = openRooms({ data: DATA, conversations, notify: (method, params) => window.notify(method, params) })
  const following = new Map<string, () => void>()
  let accountsFollowed = () => {}
  conversations.onStatus((status) => window.notify('agentSession.status', status))

  const actions: Record<string, (params: any) => unknown> = {
    ...rooms.actions,
    'agentSession.create': create,
    'agentSession.modelCatalog': async (params) => ({ models: await models(params) }),
    'agentSession.send': send,
    'agentSession.cancel': cancel,
    'agentSession.respondToApproval': (params) => respond('approval', params),
    'agentSession.respondToQuestion': (params) => respond('question', params),
    'agentSession.history': history,
    'agentSession.list': list,
    'agentSession.subscribe': async ({ sessionId }) => {
      const end = await subscribe(sessionId, (event, asking) => window.notify('agentSession.event', { sessionId, event, ...asking }))
      following.get(sessionId)?.()
      following.set(sessionId, end)
      return {}
    },
    'agentSession.unsubscribe': ({ sessionId }) => {
      following.get(sessionId)?.()
      following.delete(sessionId)
      return {}
    },
    'agentSession.rewindCheckpoint': conversations.previewRewind,
    'agentSession.rewind': conversations.rewind,
    'agentSession.delete': conversations.remove,
    'agentSession.keepWaiting': conversations.keepWaiting,
    'accounts.list': accounts.list,
    'accounts.refresh': accounts.refresh,
    'accounts.add': accounts.add,
    'accounts.signIn': accounts.signIn,
    'accounts.cancelSignIn': accounts.cancelSignIn,
    'accounts.rename': accounts.rename,
    'accounts.order': accounts.order,
    'accounts.select': accounts.select,
    'accounts.remove': accounts.remove,
    // Which folders the conversations are in follows from this, so it holds from the next start.
    'accounts.useComputer'({ agent, use }) {
      agentNamed(agent)
      const others = computer.filter((one) => one !== agent)
      computer = use ? [...others, agent] : others
      writeFileSync(settings, `${JSON.stringify({ commands, computerSignIn: computer }, null, 2)}\n`)
      return { restart: true }
    },
    'accounts.subscribe'() {
      accountsFollowed()
      accountsFollowed = accounts.subscribe((makers) => window.notify('accounts.event', { makers }))
      return accounts.list()
    },
    'accounts.unsubscribe': () => accountsFollowed()
  }
  window.onRequest(async (method, params) => {
    const action = actions[method]
    if (!action) throw new Error(`no such method: ${method}`)
    return (await action(params)) ?? {}
  })

  // The window going away closes this too: no second background is left behind.
  process.stdin.on('end', close)
  process.stdout.on('error', close)
  process.on('SIGTERM', close)
  process.on('SIGINT', close)
  window.start()
  window.notify('ready', { pid: process.pid })
}

main().catch((error) => {
  console.error(error)
  process.exit(1)
})
