// Daoris's background process. It speaks JSON-RPC over its standard input and output, one line a message,
// with the names Orca gives the same actions.
import { DATA, STATE } from './environment.ts'
import { JsonRpcLineTransport } from '@daoris/refs/deepseek-harness'
import { existsSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import type { Conversations } from './conversations.ts'
import type { openRooms as OpenRooms } from './rooms.ts'

/** What it exits with when another host has the folder. */
const IN_USE = 3

async function main(): Promise<void> {
  // Loaded only now, after ./environment.ts has said where things are kept.
  const { FolderInUse, holdFolder } = await import('./folder.ts')
  const { openConversations } = await import('./conversations.ts')
  const { openRooms, shareSubscriptions } = await import('./rooms.ts')

  let conversations: Conversations | undefined
  let rooms: ReturnType<typeof OpenRooms> | undefined
  let release = () => {}
  let closing: Promise<void> | undefined
  const close = () => {
    closing ??= Promise.resolve(rooms?.close()).then(() => conversations?.close()).then(
      () => {
        release()
        process.exit(0)
      },
      (error) => {
        console.error('closing failed', error)
        process.exit(1)
      }
    )
  }
  try {
    release = holdFolder(DATA, close)
  } catch (error) {
    if (!(error instanceof FolderInUse)) throw error
    console.error(error.message)
    process.exit(IN_USE)
  }

  const settings = join(DATA, 'host.json')
  const { commands = {} } = existsSync(settings) ? JSON.parse(readFileSync(settings, 'utf8')) : {}
  conversations = await openConversations({ data: DATA, state: STATE, commands })
  const { create, send, cancel, respond, history, list } = conversations
  const subscribe = shareSubscriptions(conversations.subscribe)
  const window = new JsonRpcLineTransport(process.stdin, process.stdout)
  rooms = openRooms({ data: DATA, conversations: { ...conversations, subscribe }, notify: (method, params) => window.notify(method, params) })
  const following = new Map<string, () => void>()

  const actions: Record<string, (params: any) => unknown> = {
    ...rooms.actions,
    'agentSession.create': create,
    'agentSession.send': send,
    'agentSession.cancel': cancel,
    'agentSession.respondToApproval': (params) => respond('approval', params),
    'agentSession.respondToQuestion': (params) => respond('question', params),
    'agentSession.history': history,
    'agentSession.list': list,
    'agentSession.subscribe': async ({ sessionId }) => {
      following.get(sessionId)?.()
      following.set(
        sessionId,
        await subscribe(sessionId, (event, asking) => window.notify('agentSession.event', { sessionId, event, ...asking }))
      )
      return {}
    },
    'agentSession.unsubscribe': ({ sessionId }) => {
      following.get(sessionId)?.()
      following.delete(sessionId)
      return {}
    }
  }
  window.onRequest(async (method, params) => {
    const action = actions[method]
    if (!action) throw new Error(`no such method: ${method}`)
    return action(params)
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
