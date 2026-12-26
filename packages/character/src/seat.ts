import type { Id, Message } from '@daoris/kernel'
import { get } from './cast.ts'
import { beginTurn, BEGINS, isSaidTo, type RunningTurn, type Workplace } from './turn.ts'

/** Reads for one seat and takes a turn whenever it is called on. What does not call on it, it hears with the next words that do. */
export async function tend(seat: Id, place: Workplace): Promise<void> {
  const { kernel, closing } = place
  const me = kernel.consumer(seat)
  const { turn: cutOff } = get(kernel, 'seat', seat)
  /** What calls on the seat and nobody has dealt with yet, in order. */
  const calls: Message[] = []
  /** When the person stopped the answer to a message, by its number. A stop can be read before that turn is taken up again. */
  const stops = new Map<number, number>()
  let running: RunningTurn | undefined
  const { promise: broken, reject: fail } = Promise.withResolvers<never>()

  /** Once all there is has been read, so that what was said together is heard together. */
  function goOn(): void {
    setImmediate(() => {
      if (running || closing.aborted) return
      if (!calls.length) {
        place.atWork.delete(seat)
        return place.rested(seat)
      }
      try {
        running = beginTurn(seat, calls, cutOff, place)
      } catch (error) {
        return fail(error)
      }
      const stopped = stops.get(running.call)
      if (stopped !== undefined) running.stop(stopped)
      running.over.then(() => {
        running = undefined
        goOn()
      }).catch(fail)
    })
  }

  try {
    for (;;) {
      const message = await Promise.race([me.next(closing), broken])
      if (message.kind === 'stop') {
        const { call } = message.body as { call: number }
        stops.set(call, message.seq)
        if (running?.call === call) running.stop(message.seq)
      } else if (message.kind === BEGINS || (message.asks === undefined ? isSaidTo(kernel, seat, message) : !kernel.question(message.asks).ending)) {
        calls.push(message)
        place.atWork.add(seat)
        running?.hear()
        goOn()
      }
    }
  } catch (error) {
    if (!closing.aborted) throw error
    await running?.over.catch(() => {})
  }
}
