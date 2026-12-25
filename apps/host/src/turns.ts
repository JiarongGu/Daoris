// A turn in a room, run in a conversation with an agent of the role's maker.
import { Stopped, type Answer as Settled, type Line, type Option, type Reply, type RunTurn, type Turn } from '@daoris/character'
import {
  agentSessionSendBodyFingerprint,
  structuredAgentSessionRefusalLine,
  structuredAgentSessionSendBody,
  structuredAgentSessionSendTurn,
  structuredAgentSessionTurnFailureLine,
  structuredAgentSessionTurnReply,
  type Approval,
  type ConversationEvent,
  type Item,
  type PermissionMode,
  type PromptOption,
  type Question,
  type Submission
} from '@daoris/refs/orca'
import { mkdirSync } from 'node:fs'
import { join } from 'node:path'
import type { Conversations } from './conversations.ts'
import type { Asking } from './questions.ts'
import { isOwnTool, type openTools } from './tools.ts'

/** An agent told to stop gets this long to say that it has. */
const STOPPING = 10_000

export type Writing = { room: number; seat: number; session: string; text: string }

type Rooms = {
  data: string
  conversations: Pick<Conversations, 'create' | 'send' | 'respond' | 'cancel' | 'subscribe'>
  tools: ReturnType<typeof openTools>
  writing(what: Writing): void
}

export function runTurns({ data, conversations, tools, writing }: Rooms): RunTurn {
  return async (turn, hands) => {
    if (turn.model) throw new Error(`${turn.maker} cannot be told which model to use yet`)
    const sessionId = turn.session ?? (await open(turn))
    if (turn.session === undefined) hands.session(sessionId)

    /** The turns that were over before this one began. */
    let past: Set<string> | undefined
    const items = new Map<string, Item>()
    const submissions = new Map<string, Submission>()
    let about: Asking = { mayChange: [], commands: {} }
    const asking = new Map<string, AbortController>()
    const sent: { clientMessageId: string; fingerprint: string }[] = []
    let sending = 0
    const { promise: over, resolve, reject } = Promise.withResolvers<Reply>()
    // It may be over before anything waits for it.
    over.catch(() => {})

    const unsubscribe = await conversations.subscribe(sessionId, (event, asking) => {
      about = asking
      take(event)
    })
    const release = tools.lend(sessionId, { turn, hands })
    const onAbort = () => {
      if (!(turn.signal.reason instanceof Stopped)) return reject(turn.signal.reason)
      conversations.cancel({ sessionId }).catch((error) => console.error('stopping an agent failed', error))
      setTimeout(() => resolve({ text: written().join('\n\n') }), STOPPING).unref()
    }
    try {
      turn.signal.throwIfAborted()
      turn.signal.addEventListener('abort', onAbort, { once: true })
      await say(wordsFor(turn))
      hands.listen((lines) => say(spoken(lines)))
      return await over
    } finally {
      turn.signal.removeEventListener('abort', onAbort)
      for (const question of asking.values()) question.abort()
      unsubscribe()
      release()
    }

    async function say(text: string): Promise<void> {
      sending++
      try {
        const { clientMessageId } = await conversations.send({ sessionId, text })
        sent.push({ clientMessageId, fingerprint: agentSessionSendBodyFingerprint(sessionId, structuredAgentSessionSendBody(text, [])) })
      } finally {
        sending--
        settle()
      }
    }

    function take(event: ConversationEvent): void {
      if (event.type === 'end') return reject(new Error('the conversation was closed'))
      if ('page' in event) {
        items.clear()
        submissions.clear()
      }
      const told = 'page' in event ? event.page : event.batch
      for (const itemId of 'batch' in event ? event.batch.removedItemIds : []) items.delete(itemId)
      for (const item of told.items) items.set(item.itemId, item)
      for (const submission of told.submissions) submissions.set(submission.clientMessageId, submission)
      if (!past) {
        past = new Set(told.items.flatMap(({ itemId, body }) => (body.kind === 'turn' && body.state !== 'running' ? itemId : [])))
        // Words that still waited when Daoris was closed go out after ours, and their answer belongs to this turn.
        for (const { messageId, body, state, paused } of event.queuedMessages ?? []) {
          if (state === 'waiting' && !paused) sent.push({ clientMessageId: messageId, fingerprint: agentSessionSendBodyFingerprint(sessionId, body) })
        }
      }
      hands.sign([...items.values()].some(({ body }) => body.kind === 'tool-call' && body.state === 'running'))
      for (const item of told.items) {
        if (item.body.kind === 'approval' || item.body.kind === 'question') prompted(item, item.body)
      }
      const text = written().join('\n\n')
      if (text) writing({ room: turn.room, seat: turn.seat, session: sessionId, text })
      settle()
    }

    /** Over once every message sent here was answered: in one turn or in several, as the agent takes them. */
    function settle(): void {
      if (sending || !sent.length) return
      const rows = [...items.values()]
      const journal = { items: rows, submissions: [...submissions.values()] }
      const stopped = turn.signal.aborted
      let open = rows.some(({ body }) => body.kind === 'turn' && body.state === 'running')
      let answered = false
      for (const send of sent) {
        const placed = structuredAgentSessionSendTurn(journal, send)
        if (placed.kind === 'refused') return reject(new Error(structuredAgentSessionRefusalLine(placed.rejection, turn.maker) ?? `${turn.maker} refused the message`))
        // What still waits behind a stopped turn goes out with whatever is said next.
        if (placed.kind === 'pending' || (placed.kind === 'unsent' && !stopped)) open = true
        const row = placed.kind === 'turn' ? placed : placed.kind === 'shared' ? placed.turn : undefined
        if (!row || row.turn.state === 'running') continue
        answered = true
        const cut = row.turn.state !== 'completed' && !row.turn.steered
        if (stopped || !(cut || row.turn.outcome === 'failure')) continue
        return reject(new Error(structuredAgentSessionTurnFailureLine(rows, row.itemId) ?? `${turn.maker} ${cut ? 'was cut short' : 'could not finish'}`))
      }
      if (open) return
      if (!answered && !stopped) return reject(new Error(`${turn.maker} took the message back`))
      const words = written()
      resolve({ text: words.join('\n\n'), choice: chosen(words.at(-1) ?? '', turn.question?.options) })
    }

    /** What each turn since this one began has said. */
    function written(): string[] {
      const rows = [...items.values()]
      return rows.flatMap(({ itemId, body }) => (body.kind === 'turn' && !past?.has(itemId) && structuredAgentSessionTurnReply(rows, itemId).prose) || [])
    }

    function prompted(item: Item, body: Approval | Question): void {
      if (body.resolution.state !== 'pending') return asking.get(item.itemId)?.abort()
      if (asking.has(item.itemId)) return
      const withdrawn = new AbortController()
      asking.set(item.itemId, withdrawn)
      const settled = body.kind === 'approval' ? approve(item.itemId, body, withdrawn.signal) : choose(body, withdrawn.signal)
      settled
        .then((fields) => conversations.respond(body.kind, { sessionId, itemId: item.itemId, expectedRevision: items.get(item.itemId)!.revision, ...fields }))
        .catch((error) => {
          if (!withdrawn.signal.aborted && !turn.signal.aborted) console.error('an answer did not reach the agent', error)
        })
    }

    async function approve(itemId: string, { title, toolName, options, personOnly, declineFeedback }: Approval, signal: AbortSignal) {
      const once = (intent: PromptOption['intent']) => options.find((option) => option.intent === intent)?.id
      // What these tools may do is decided where they are carried out.
      if (isOwnTool(toolName)) return { optionId: once('allow_once') }
      const command = about.commands[itemId]
      const { choice, text } = await hands.raise(
        {
          text: command === undefined || command === title ? title : `${title} ${command}`,
          detail: { tool: toolName, command, mayChange: about.mayChange.includes(itemId) },
          options: options.map(({ id, label, intent }) => ({ id, label, ...(intent === 'allow_once' || intent === 'reject_once' ? {} : { lasting: true as const }) })),
          personOnly
        },
        signal
      )
      // Words instead of a choice are no permission.
      const optionId = choice ?? once('reject_once')
      return { optionId, ...(text && declineFeedback && optionId === once('reject_once') ? { feedback: text } : {}) }
    }

    async function choose({ question, questions, options, freeTextQuestionId }: Question, signal: AbortSignal) {
      const asked = questions ?? [{ id: 'q1', question, options, freeTextQuestionId }]
      const answers = []
      for (const one of asked) {
        const wanted = { text: one.question, ...(one.options.length ? { options: one.options.map(({ id, label }) => ({ id, label })) } : {}) }
        let settled: Settled
        // Where the agent takes only what it offered, words of one's own are no answer to it.
        do settled = await hands.raise(wanted, signal)
        while (settled.choice === undefined && !(settled.text && one.freeTextQuestionId))
        answers.push({ questionId: one.id, ...(settled.choice === undefined ? { optionIds: [], other: settled.text } : { optionIds: [settled.choice] }) })
      }
      return { answers }
    }
  }

  async function open({ maker, folder, room, permissions }: Turn): Promise<string> {
    const workspace = folder ?? join(data, 'rooms', String(room))
    mkdirSync(workspace, { recursive: true })
    const { sessionId } = await tools.whileOpening(() =>
      conversations.create({ agent: maker, workspace, ...(permissions === undefined ? {} : { permission: permissions as PermissionMode }) })
    )
    return sessionId
  }
}

const spoken = (lines: readonly Line[]): string =>
  lines.map(({ from, to, text }) => `${from}${to ? ` (to ${to.join(', ')})` : ''}: ${text}`).join('\n\n')

function wordsFor({ session, instructions, remembered, resumed, lines, question }: Turn): string {
  return [
    session === undefined && instructions,
    resumed && 'Daoris was closed in the middle of what follows. Go on where you stopped, and do nothing again that is done.',
    remembered.length > 0 && `What you remember, each with its number:\n${remembered.map(({ id, text }) => `[${id}] ${text}`).join('\n')}`,
    spoken(lines),
    question && asked(question)
  ].filter(Boolean).join('\n\n')
}

function asked({ from, text, options }: NonNullable<Turn['question']>): string {
  const words = `${from} asks you: ${text}`
  if (!options) return words
  const open = options.filter(({ lasting }) => !lasting).map(({ label }) => label)
  return `${words}\n\nThis is yours to decide. Begin with a line that is nothing but one of these: ${open.join(' / ')}. Then say why. If the person should decide it, say why without such a line.`
}

/** The option the first line names, and only if it says nothing else. */
function chosen(text: string, options: readonly Option[] | undefined): string | undefined {
  const plain = (words: string) => words.replace(/[*_`"'.。:：]/g, '').trim().toLowerCase()
  const first = plain(text.trim().split('\n', 1)[0]!)
  return options?.find(({ id, label }) => plain(label) === first || plain(id) === first)?.id
}
