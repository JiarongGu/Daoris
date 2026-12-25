// Daoris's background process. It speaks JSON-RPC over its standard input and output, one line a message,
// with the names Orca gives the same actions.
import { DATA, STATE } from './environment.ts'
import { JsonRpcLineTransport } from '@daoris/refs/deepseek-harness'
import { existsSync, readFileSync } from 'node:fs'
import { join } from 'node:path'

async function main(): Promise<void> {
  const settings = join(DATA, 'host.json')
  const { commands = {} } = existsSync(settings) ? JSON.parse(readFileSync(settings, 'utf8')) : {}
  // Loaded only now, after ./environment.ts has said where things are kept.
  const { openConversations } = await import('./conversations.ts')
  const conversations = await openConversations({ data: DATA, state: STATE, commands })
  const window = new JsonRpcLineTransport(process.stdin, process.stdout)
  const following = new Map<string, () => void>()

  const actions: Record<string, (params: any) => unknown> = {
    'agentSession.create': conversations.create,
    'agentSession.send': conversations.send,
    'agentSession.cancel': conversations.cancel,
    'agentSession.respondToApproval': (params) => conversations.respond('approval', params),
    'agentSession.respondToQuestion': (params) => conversations.respond('question', params),
    'agentSession.history': conversations.history,
    'agentSession.list': conversations.list,
    'agentSession.subscribe': async ({ sessionId }) => {
      following.get(sessionId)?.()
      following.set(
        sessionId,
        await conversations.subscribe(sessionId, (event, mayChange) =>
          window.notify('agentSession.event', { sessionId, event, mayChange })
        )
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

  let closing: Promise<void> | undefined
  const close = () => {
    closing ??= conversations.close().then(
      () => process.exit(0),
      (error) => {
        console.error('closing failed', error)
        process.exit(1)
      }
    )
  }
  // The window going away closes this too: no second background is left behind.
  process.stdin.on('end', close)
  process.on('SIGTERM', close)
  process.on('SIGINT', close)
  window.start()
  window.notify('ready', { pid: process.pid })
}

main().catch((error) => {
  console.error(error)
  process.exit(1)
})
