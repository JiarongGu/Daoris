// The turns an agent begins by itself, for instance because a command it had left running is done. Whoever is at work in the
// conversation then takes what comes of them. With nobody there, the seat is asked to begin a turn of its own for it.
import type { ConversationEvent, ConversationStatus, Item, TurnState } from '@daoris/refs/orca'
import type { Conversations } from './conversations.ts'

type Watched = {
  conversations: Pick<Conversations, 'subscribe' | 'onStatus'>
  /** Who in a room works in this conversation. */
  seatOf(sessionId: string): number | undefined
  begins(seat: number, turnItemId: string): void
}

const isIn = (turnItemId: string) => ({ turnScope, agentId }: Item) => turnScope?.turnItemId === turnItemId && !agentId
const isWork = ({ body: { kind } }: Item) => kind === 'tool-call' || kind === 'diff' || kind === 'approval' || kind === 'question'
const isSpeech = ({ body }: Item) => body.kind === 'message' && body.role !== 'user' && body.role !== 'system' && body.blocks.some(({ text }) => text?.trim())

/** Whether the agent did anything in that turn, beside what it said. */
export const didWork = (rows: readonly Item[], turnItemId: string): boolean => rows.filter(isIn(turnItemId)).some(isWork)

/** Orca has the row of such a turn name itself as what opened it. An agent also takes note of things in one, and nothing comes of
 *  that: it is told of nowhere. */
const ownTurns = (rows: readonly Item[]): Item[] =>
  rows.filter(({ itemId, body, agentId }) => body.kind === 'turn' && !agentId && (body as TurnState).userItemId === itemId && rows.filter(isIn(itemId)).some((row) => isWork(row) || isSpeech(row)))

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
  /** The conversations somebody is at work in for a room. */
  const attended = new Set<string>()
  const watched = new Map<string, () => void>()
  const statuses = new Map<string, ConversationStatus['status']>()
  const isBusy = (sessionId: string) => ['working', 'attention'].includes(statuses.get(sessionId) ?? '')
  const untaken = (items: ReadonlyMap<string, Item>) => ownTurns([...items.values()]).flatMap(({ itemId, observedAt }) => (observedAt >= since && !taken.has(itemId) ? itemId : []))

  function watch(sessionId: string): void {
    const seat = seatOf(sessionId)
    if (seat === undefined || attended.has(sessionId) || watched.has(sessionId) || !isBusy(sessionId)) return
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
        const begun = untaken(items).find((itemId) => !calledFor.has(itemId))
        if (begun !== undefined) {
          stop()
          calledFor.add(begun)
          begins(seat, begun)
        } else if (!isBusy(sessionId)) stop()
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
        if (isBusy(sessionId)) watch(sessionId)
        // The last that came of a turn can be told after that it is over.
        else if (watched.has(sessionId)) setTimeout(() => isBusy(sessionId) || watched.get(sessionId)?.(), 1000).unref()
      })
    },
    untaken,
    /** Says whether it is still to be had: nothing is told twice. */
    take: (turnItemId: string): boolean => !taken.has(turnItemId) && Boolean(taken.add(turnItemId)),
    attend(sessionId: string): () => void {
      attended.add(sessionId)
      watched.get(sessionId)?.()
      return () => {
        attended.delete(sessionId)
        watch(sessionId)
      }
    },
    close() {
      unfollow()
      for (const stop of [...watched.values()]) stop()
    }
  }
}
