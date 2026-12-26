// The turns an agent begins by itself, for instance because a command it had left running is done. Whoever is at work in the
// conversation then takes what comes of them. With nobody there, the seat is asked to begin a turn of its own for it.
import type { ConversationEvent, ConversationStatus, Item, TurnState } from '@daoris/refs/orca'
import type { Conversations } from './conversations.ts'

/** What an agent does outside every turn has no end that Orca tells of. It is over once nothing has come for so long: after its
 *  words, of which Orca tells every two seconds while they are written, and after anything else, about which it may think a while. */
const PAUSE = 5_000
const SILENT = 30_000

type Watched = {
  conversations: Pick<Conversations, 'subscribe' | 'onStatus'>
  /** Who in a room works in this conversation. */
  seatOf(sessionId: string): number | undefined
  begins(seat: number, sessionId: string, turnItemId: string): void
}
/** What an agent did outside every turn, without a pause. `seen` is all of it as it last was, and `at` when that changed. Orca has the
 *  words an agent is in the middle of as it has whole ones, so they can go on after a pause: `told` is what the room has of each row,
 *  and what comes after that begins another stretch, which goes on from `before`. */
type Stretch = { id: string; seen: string; at: number; over: boolean; before?: string; rows?: readonly Item[]; told?: ReadonlyMap<string, string> }

const isWork = ({ body: { kind } }: Item) => kind === 'tool-call' || kind === 'diff' || kind === 'approval' || kind === 'question'
const wordsOf = ({ body }: Item) => (body.kind === 'message' && body.role !== 'user' && body.role !== 'system' ? body.blocks.map(({ text }) => text ?? '').join('') : '')
const isSpeech = (item: Item) => wordsOf(item).trim() !== ''
/** What stands in a row beyond the words before. */
const beyond = (item: Item, before = '') => (before && wordsOf(item).startsWith(before) ? wordsOf(item).slice(before.length).trimStart() : wordsOf(item))
/** Whether somebody has yet to answer it. */
export const isAsked = ({ body }: Item): boolean => (body.kind === 'approval' || body.kind === 'question') && body.resolution.state === 'pending'
const isLoose = ({ agentId, turnScope }: Item) => !agentId && !turnScope?.turnItemId
/** Whether it failed or was cut off. */
export const cameToNothing = (body: Item['body'] | undefined): body is { kind: 'turn' } & TurnState =>
  body?.kind === 'turn' && body.state !== 'running' && (body.state !== 'completed' || body.outcome === 'failure')

/** Whether the agent did anything in that turn, beside what it said. */
export const didWork = (rows: readonly Item[], turnItemId: string): boolean => rows.some((row) => row.turnScope?.turnItemId === turnItemId && !row.agentId && isWork(row))

/** Whether an agent did or said this outside every turn. Once `last` came to nothing, Orca begins no other for what the agent goes
 *  into by itself, until somebody speaks to it. A window reads this too. */
export const isOutside = (row: Item, last: Item | undefined): boolean =>
  isLoose(row) && (isWork(row) || isSpeech(row)) && cameToNothing(last?.body) && row.observedAt >= (last.body.completedAt ?? 0)

export function takeRows(items: Map<string, Item>, event: Exclude<ConversationEvent, { type: 'end' }>): void {
  if ('page' in event) items.clear()
  for (const itemId of 'batch' in event ? event.batch.removedItemIds : []) items.delete(itemId)
  for (const item of ('page' in event ? event.page : event.batch).items) items.set(item.itemId, item)
}

export type OwnTurns = ReturnType<typeof followOwnTurns>

export function followOwnTurns({ conversations, seatOf, begins }: Watched) {
  // What came before is told of already, or was cut off, and then its seat takes it up again.
  const since = Date.now()
  const calledFor = new Set<string>()
  const taken = new Set<string>()
  /** By each of its rows. */
  const outside = new Map<string, Stretch>()
  /** The conversations somebody is at work in for a room. */
  const attended = new Set<string>()
  /** Those whose last turn came to nothing. Orca says of none of them that it is at work again. */
  const stranded = new Set<string>()
  const watched = new Map<string, () => void>()
  const statuses = new Map<string, ConversationStatus['status']>()
  /** As Orca has it, which can be before there is anything of it to see. */
  const isAtWork = (sessionId: string) => ['working', 'attention'].includes(statuses.get(sessionId) ?? '')
  const isFollowed = (sessionId: string) => stranded.has(sessionId) || isAtWork(sessionId)

  /** The rows of a conversation, where what the agent did outside every turn is in one of its own as well. */
  function rowsOf(items: ReadonlyMap<string, Item>): Item[] {
    const rows: Item[] = []
    const stretches = new Map<Stretch, { at: number; inside: Item[] }>()
    let turn: Item | undefined
    let last: Stretch | undefined
    for (const item of items.values()) {
      if (item.body.kind === 'turn' && !item.agentId) {
        if (last) last.over = true
        turn = item
        last = undefined
      }
      const on = last?.over ? undefined : last
      // Why it came to nothing again belongs to it.
      if (!isOutside(item, turn) && !(on && item.body.kind === 'status' && isLoose(item))) {
        rows.push(item)
        continue
      }
      const was = outside.get(item.itemId)
      const told = was?.told?.get(item.itemId)
      last = told !== undefined && beyond(item, told).trim() ? { id: `outside:${item.itemId}:${told.length}`, seen: '', at: 0, over: false, before: told } : (was ?? on ?? { id: `outside:${item.itemId}`, seen: '', at: 0, over: false })
      outside.set(item.itemId, last)
      const its = stretches.get(last) ?? { at: rows.push(item) - 1, inside: [] }
      stretches.set(last, its)
      const goesOn = last.before !== undefined && !its.inside.length && item.body.kind === 'message'
      its.inside.push(item)
      rows.push({ ...item, turnScope: { kind: 'turn', turnItemId: last.id }, ...(goesOn ? { body: { ...item.body, blocks: [{ type: 'text', text: beyond(item, last.before) }] } as Item['body'] } : {}) })
    }
    for (const [stretch, { at, inside }] of stretches) rows[at] = turnOf(stretch, inside)
    return rows
  }

  function turnOf(stretch: Stretch, inside: readonly Item[]): Item {
    const seen = inside.map(({ itemId, revision }) => `${itemId}/${revision}`).join()
    if (seen !== stretch.seen) Object.assign(stretch, { seen, at: Date.now() })
    stretch.rows = inside
    const isSaid = ({ body }: Item) => body.kind === 'message' && body.role === 'assistant'
    const end = inside.at(-1)!
    // It speaks on once a step is done, so what it began before its last words is no more under way.
    const isAtWork = inside.some(isAsked) || inside.slice(inside.findLastIndex(isSaid) + 1).some(({ body }) => body.kind === 'tool-call' && body.state === 'running')
    stretch.over ||= !isAtWork && Date.now() - stretch.at >= (isSaid(end) || end.body.kind === 'status' ? PAUSE : SILENT)
    const failed = inside.some(({ body }) => body.kind === 'status' && body.failure)
    const state = stretch.over ? { state: 'completed' as const, ...(failed ? { outcome: 'failure' } : {}) } : { state: 'running' as const }
    const { sequence, observedAt } = inside[0]!
    return { itemId: stretch.id, revision: 0, sequence, observedAt, body: { kind: 'turn', userItemId: stretch.id, startedAt: observedAt, ...state } }
  }

  /** Orca has the row of a turn that an agent began name itself as what opened it. */
  const untaken = (rows: readonly Item[]): string[] =>
    rows.flatMap(({ itemId, body, agentId, observedAt }) => (body.kind === 'turn' && !agentId && body.userItemId === itemId && observedAt >= since && !taken.has(itemId) ? itemId : []))

  /** Has the seat take a turn for it, once it is done with what it is at. */
  function call(seat: number, sessionId: string, turnItemId: string): void {
    if (calledFor.has(turnItemId)) return
    calledFor.add(turnItemId)
    begins(seat, sessionId, turnItemId)
  }

  function watch(sessionId: string): void {
    const seat = seatOf(sessionId)
    if (seat === undefined || attended.has(sessionId) || watched.has(sessionId) || !isFollowed(sessionId)) return
    const items = new Map<string, Item>()
    let unsubscribe: (() => void) | undefined
    const stop = () => {
      if (watched.get(sessionId) === stop) watched.delete(sessionId)
      unsubscribe?.()
    }
    const isOn = () => watched.get(sessionId) === stop
    watched.set(sessionId, stop)
    conversations
      .subscribe(sessionId, (event) => {
        if (!isOn()) return
        if (event.type === 'end') return stop()
        takeRows(items, event)
        const begun = untaken(rowsOf(items)).find((itemId) => !calledFor.has(itemId))
        if (begun !== undefined) {
          stop()
          call(seat, sessionId, begun)
        } else if (!isFollowed(sessionId)) stop()
      })
      .then((end) => (isOn() ? (unsubscribe = end) : end()))
      .catch((error) => {
        stop()
        console.error('what an agent does by itself is not followed', error)
      })
  }

  let unfollow = () => {}
  return {
    /** Once the seats are there. */
    follow() {
      unfollow = conversations.onStatus(({ sessionId, status }) => {
        statuses.set(sessionId, status)
        if (isFollowed(sessionId)) watch(sessionId)
        // The last that came of a turn can be told after that it is over.
        else if (watched.has(sessionId)) setTimeout(() => isFollowed(sessionId) || watched.get(sessionId)?.(), 1000).unref()
      })
    },
    isAtWork,
    rowsOf,
    untaken,
    call,
    /** What came of it is in the room, or on its way there. */
    told(turnItemId: string): void {
      const stretch = [...outside.values()].find(({ id }) => id === turnItemId)
      if (stretch) stretch.told = new Map(stretch.rows?.map((row) => [row.itemId, wordsOf(row)]))
    },
    /** Says whether it is still to be had: nothing is told twice. */
    take: (turnItemId: string): boolean => !taken.has(turnItemId) && Boolean(taken.add(turnItemId)),
    /** What this gives back is called with the rows as they are once nobody is at work there any more. */
    attend(sessionId: string): (items: ReadonlyMap<string, Item>) => void {
      attended.add(sessionId)
      stranded.delete(sessionId)
      watched.get(sessionId)?.()
      return (items) => {
        attended.delete(sessionId)
        if (cameToNothing([...items.values()].findLast(({ body, agentId }) => body.kind === 'turn' && !agentId)?.body)) stranded.add(sessionId)
        watch(sessionId)
      }
    },
    close() {
      unfollow()
      for (const stop of [...watched.values()]) stop()
    }
  }
}
