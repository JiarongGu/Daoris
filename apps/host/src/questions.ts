// What an agent's open questions are about. A question holds what its maker shows a person, which may be no more than a
// title in the agent's own words. The command itself is in the row of the call, which Orca does not tie to the question.
import { normalizeToolInput, toolCallHasSideEffects, type ConversationEvent, type Item, type ItemBody } from '@daoris/refs/orca'

export type Asking = {
  /** The open questions about a call that may change something, or whose call cannot be told. */
  mayChange: string[]
  /** The whole command of each open question, where it is known. */
  commands: Record<string, string>
}
type Row<Kind extends ItemBody['kind']> = Item & { body: Extract<ItemBody, { kind: Kind }> }
type Call = { turn?: string; name: string; input: Record<string, unknown> }

/** Follows the events of one conversation, and says after each what is being asked. */
export function followQuestions(): (event: ConversationEvent) => Asking {
  const calls = new Map<string, Row<'tool-call'>>()
  const questions = new Map<string, Row<'approval'>>()
  return (event) => {
    if ('page' in event) for (const rows of [calls, questions]) rows.clear()
    const { items, removedItemIds } = 'page' in event ? event.page : 'batch' in event ? event.batch : { items: [], removedItemIds: [] }
    for (const id of [...removedItemIds, ...items.map(({ itemId }) => itemId)]) for (const rows of [calls, questions]) rows.delete(id)
    for (const item of items) {
      if (item.body.kind === 'tool-call' && item.body.state === 'running') calls.set(item.itemId, item as Row<'tool-call'>)
      if (item.body.kind === 'approval' && item.body.resolution.state === 'pending') questions.set(item.itemId, item as Row<'approval'>)
    }
    const running = [...calls.values()].map(({ turnScope, body }) => ({ turn: turnScope?.turnItemId, name: body.name, input: record(body.input) }))
    const asking: Asking = { mayChange: [], commands: {} }
    for (const [id, question] of questions) {
      const { mayChange, command } = about(question, running)
      if (mayChange) asking.mayChange.push(id)
      if (command !== undefined) asking.commands[id] = command
    }
    return asking
  }
}

function about({ turnScope, body }: Row<'approval'>, running: Call[]): { mayChange: boolean; command?: string } {
  const said = normalizeToolInput(body.detail)
  // Claude's question names the tool and holds all it is given, unless that is too long.
  if (body.toolName && typeof said === 'object' && said !== null) {
    return { mayChange: toolCallHasSideEffects(body.toolName, said), command: commandOf(record(said)) }
  }
  const inTurn = running.filter(({ turn }) => turn === turnScope?.turnItemId)
  // The call is known when what the question shows is, to the letter, the command or the file one was given.
  const shown = body.detail ?? body.title
  const known = inTurn.filter(({ input }) => Object.values(input).includes(shown))
  // Not known, it can still be the only one there is. That is enough to show its command, not to call it harmless.
  const commands = new Set((known.length ? known : inTurn).map(({ input }) => commandOf(input)))
  return {
    mayChange: !known.length || known.some(({ name, input }) => toolCallHasSideEffects(input.command === shown ? 'Bash' : name, input)),
    command: commands.size === 1 ? [...commands][0] : undefined
  }
}

/** What leave is asked for: the call, with all it was given. Where that cannot be told for certain, each it can be. */
export function callAskedAbout({ turnScope, body }: Row<'approval'>, items: Iterable<Item>): { certain: boolean; calls: { name: string; input: unknown }[] } {
  const calls = [...items].flatMap(({ turnScope: at, body: call }) =>
    call.kind === 'tool-call' && call.state === 'running' && at?.turnItemId === turnScope?.turnItemId ? [{ name: call.name, input: call.input ?? null }] : []
  )
  // Claude and Codex show the input as text, which Claude cuts when it is long. For a change of files Codex names each of
  // them, and the others show no more than the command or the file.
  const shown = body.detail ?? body.title
  const known = calls.filter(({ input }) => {
    const { changes } = record(input)
    return (
      Object.values(record(input)).includes(shown) ||
      [JSON.stringify(input), JSON.stringify(input, null, 2)].some((text) => text.startsWith(shown.replace(/…$/, ''))) ||
      (Array.isArray(changes) && changes.some(({ path }) => shown.includes(path)))
    )
  })
  return { certain: known.length === 1, calls: known.length ? known : calls }
}

const record = (value: unknown) => (typeof value === 'object' && value !== null ? value : {}) as Record<string, unknown>
const commandOf = ({ command }: Record<string, unknown>) => (typeof command === 'string' ? command : undefined)
