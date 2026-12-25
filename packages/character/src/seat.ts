import type { Id, Message } from '@daoris/kernel'
import { beginTurn, isSaidTo, type RunningTurn, type Workplace } from './turn.ts'

/** Reads for one seat and takes a turn whenever it is called on. What does not call on it is heard with the next words that
 *  do, and what the person says to it during a turn goes into that turn. */
export async function tend(seat: Id, place: Workplace): Promise<void> {
  const { kernel, closing } = place
  const me = kernel.consumer(seat)
  const unheard: Message[] = []
  let running: RunningTurn | undefined
  const { promise: broken, reject: fail } = Promise.withResolvers<never>()

  function goOn(): void {
    const at = unheard.findIndex(message => message.asks !== undefined || isSaidTo(kernel, seat, message))
    if (running || at < 0) return
    running = beginTurn(seat, unheard.splice(0, at + 1), unheard, place)
    running.over.then(() => {
      running = undefined
      goOn()
    }).catch(fail)
  }

  try {
    for (;;) {
      const message = await Promise.race([me.next(closing), broken])
      if (message.kind === 'stop' || message.kind === 'check') {
        if ((message.body as { call: number }).call === running?.call) running[message.kind]()
      } else if (message.asks === undefined || !kernel.question(message.asks).ending) {
        unheard.push(message)
        running?.hear()
        goOn()
      }
    }
  } catch (error) {
    if (!closing.aborted) throw error
    await running?.over.catch(() => {})
  }
}
