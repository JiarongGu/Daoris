// The two tools an agent in a room has: ask a colleague, and keep something in mind. An MCP server in this process, on the
// loopback address. Orca hands its address and token to each maker's program.
import type { Hands, Turn } from '@daoris/character'
import { normalizeToolInput, SessionMcpTools, type Approval, type Item } from '@daoris/refs/orca'
import { Server } from '@modelcontextprotocol/sdk/server/index.js'
import { StreamableHTTPServerTransport } from '@modelcontextprotocol/sdk/server/streamableHttp.js'
import { CallToolRequestSchema, ListToolsRequestSchema } from '@modelcontextprotocol/sdk/types.js'
import { randomUUID } from 'node:crypto'
import { once } from 'node:events'
import { createServer } from 'node:http'
import type { AddressInfo } from 'node:net'
import { setTimeout as delay } from 'node:timers/promises'
import { isDeepStrictEqual } from 'node:util'
import type { Tools } from './conversations.ts'

const NAME = 'daoris'
/** Codex gives a tool a minute. A colleague may need longer, so before that the agent is told to ask on. */
const PATIENCE = 45_000

const TOOLS = [
  {
    name: 'ask_colleague',
    description:
      'Ask somebody in the room for their view, or for help with something you cannot do. They work with another model and other experience than yours. Comes back with their answer. Asked again in the same words it goes on waiting for it, also when it was cut off, and does not ask them twice.',
    inputSchema: {
      type: 'object' as const,
      properties: {
        colleague: { type: 'string', description: 'Their name, or their number where two share a name.' },
        question: { type: 'string', description: 'The whole question. They see what was said in the room, and nothing of your work.' }
      },
      required: ['colleague', 'question']
    },
    annotations: { readOnlyHint: true, destructiveHint: false, openWorldHint: false }
  },
  {
    name: 'remember',
    description:
      'Keep something in mind for later work: a convention you were told, or what you learned. Say it in one sentence that can be understood alone.',
    inputSchema: {
      type: 'object' as const,
      properties: {
        text: { type: 'string' },
        whose: {
          type: 'string',
          enum: ['mine', 'project'],
          description: 'mine: your own way of working, which goes with you to every project. project: what everybody who works on this project should know.'
        },
        always: { type: 'boolean', description: 'True for what holds every time, such as a convention. Otherwise it is found when it comes up.' },
        replaces: {
          type: 'array',
          items: { type: 'integer' },
          description: 'The numbers of what this takes the place of, or an empty list where it stands beside what you were shown.'
        }
      },
      required: ['text', 'whose']
    },
    annotations: { readOnlyHint: false, destructiveHint: false, openWorldHint: false }
  }
]

const record = (value: unknown) => (typeof value === 'object' && value !== null ? value : {}) as Record<string, unknown>

/** Whether a call is of one of these. A maker writes the server and the tool as one name, each in its own way, and Grok calls
 *  every server's tools through one of its own. Some let the agent put a title for the name, so the input has to fit as well. */
export function isOwnCall(name: string, input: unknown): boolean {
  const through = name === 'use_tool' ? record(input) : undefined
  const given = Object.keys(record(through ? through.arguments : input))
  return TOOLS.some(({ name: tool, inputSchema: { properties, required } }) => {
    const names = through ? [`${NAME}__${tool}`] : [`mcp__${NAME}__${tool}`, `${NAME}/${tool}`, `${NAME}_${tool}`]
    return names.includes(String(through ? through.tool_name : name)) && given.every((key) => key in properties) && required.every((key) => given.includes(key))
  })
}

/** Whether an agent asks leave to use one of these, whatever other servers call their tools. Claude names the tool in its
 *  question. The others' is told by the calls running in the same turn that have what the question shows, a name or an input:
 *  all of them must be of these. */
export function isAboutOwnTool({ turnScope, body }: Item & { body: Approval }, items: Iterable<Item>): boolean {
  const input = normalizeToolInput(body.detail)
  if (body.toolName && isOwnCall(body.toolName, input)) return true
  const shown = [...items].flatMap(({ turnScope: at, body: call }) => {
    if (call.kind !== 'tool-call' || call.state !== 'running' || at?.turnItemId !== turnScope?.turnItemId) return []
    return call.name === (body.toolName ?? body.title) || (body.detail !== null && isDeepStrictEqual(call.input, input)) ? [call] : []
  })
  return shown.length > 0 && shown.every(({ name, input }) => isOwnCall(name, input))
}

/** `spokenTo` settles when the person has something to say to the agent, which then no longer waits for a colleague. */
type Lent = { turn: Turn; hands: Hands; spokenTo(): Promise<void> }

export function openTools(folder: string) {
  const tokens = new Map<string, string>()
  const lent = new Map<string, Lent>()
  let address: Promise<string> | undefined

  const http = createServer((request, response) => {
    const sessionId = tokens.get((request.headers.authorization ?? '').replace(/^Bearer /, ''))
    if (!sessionId) return void response.writeHead(401).end()
    // Each request stands alone, so there is no stream to keep open and nothing to lose at a restart.
    if (request.method !== 'POST') return void response.writeHead(405).end()
    const server = new Server({ name: NAME, version: '0.0.0' }, { capabilities: { tools: {} } })
    server.setRequestHandler(ListToolsRequestSchema, () => ({ tools: TOOLS }))
    server.setRequestHandler(CallToolRequestSchema, async ({ params }) => {
      const said = (text: string, isError = false) => ({ content: [{ type: 'text' as const, text }], isError })
      try {
        const at = lent.get(sessionId)
        if (!at) throw new Error('you are not at work in a room just now')
        return said(await use(params.name, params.arguments ?? {}, at))
      } catch (error) {
        return said(error instanceof Error ? error.message : String(error), true)
      }
    })
    const transport = new StreamableHTTPServerTransport({ sessionIdGenerator: undefined, enableJsonResponse: true })
    response.on('close', () => void server.close())
    server
      .connect(transport as Parameters<Server['connect']>[0])
      .then(() => transport.handleRequest(request, response))
      .catch((error) => console.error('a tool call failed', error))
  })

  const listening = () =>
    (address ??= once(http.listen(0, '127.0.0.1').unref(), 'listening').then(() => `http://127.0.0.1:${(http.address() as AddressInfo).port}`))

  /** For a room's conversations. */
  const tools: Tools = async ({ sessionId, provider }) => {
    const grant = async () => {
      const token = randomUUID()
      tokens.set(token, sessionId)
      return { origin: await listening(), token }
    }
    const servers = [{ name: NAME, url: await listening(), transport: 'http' as const, credential: 'daoris-tools' }]
    return SessionMcpTools.for({ grant }, { bot: null, agent: provider }, { host: { folder, servers } })
  }

  return {
    tools,
    /** What the conversation's tools do from now on, until the turn is over. */
    lend(sessionId: string, to: Lent): () => void {
      lent.set(sessionId, to)
      return () => void lent.delete(sessionId)
    },
    close: () => http.close()
  }
}

async function use(tool: string, input: Record<string, unknown>, { turn, hands, spokenTo }: Lent): Promise<string> {
  if (tool === 'ask_colleague') {
    const wanted = String(input.colleague).trim()
    const named = turn.colleagues.filter(({ id, name }) => name === wanted || String(id) === wanted)
    if (named.length !== 1) {
      throw new Error(`${named.length ? 'Say which by number' : `Nobody here is called ${wanted}`}. There is: ${turn.colleagues.map(({ id, name, role }) => `${name} (${id}), ${role}`).join('; ')}`)
    }
    const { text, choice } = await Promise.race([
      hands.ask(named[0]!.id, String(input.question)),
      Promise.race([delay(PATIENCE, undefined, { ref: false }), spokenTo()]).then(() => ({
        text: `${named[0]!.name} is still working on it. Ask again in the same words to go on waiting.`,
        choice: undefined
      }))
    ])
    return text ?? choice ?? ''
  }
  if (tool === 'remember') {
    const { text, whose, always, replaces } = input as Parameters<Hands['remember']>[0]
    const kept = await hands.remember({ text, whose, always, replaces })
    if ('kept' in kept) return `Kept as ${kept.kept}.`
    return `Not kept yet. These hold now:\n${kept.mayReplace.map(({ id, text }) => `[${id}] ${text}`).join('\n')}\nCall again with the numbers yours takes the place of in \`replaces\`, or with an empty list if it stands beside them.`
  }
  throw new Error(`there is no tool called ${tool}`)
}
