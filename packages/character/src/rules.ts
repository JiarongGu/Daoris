import type { Gate, Identity, Kernel } from '@daoris/kernel'
import { get, waitsFor, type Seat } from './cast.ts'
import type { Asked } from './outside.ts'

const isPerson = ({ attributes }: Identity): boolean => attributes.is === 'person'
const shareRoom = (one: Identity, topic: Identity): boolean =>
  topic.id === one.attributes.room || topic.attributes.is === 'seat' && topic.attributes.room === one.attributes.room

/** The person reads and speaks anywhere, everybody else in the room they are in. */
export function roomRules(kernel: () => Kernel): Gate {
  return {
    mayRead: (reader, topic) => !topic || isPerson(reader) || topic.id === reader.attributes.room,
    maySend: (sender, _, topic) => !topic || isPerson(sender) || shareRoom(sender, topic),
    whoAnswers(asker, { body }, asked) {
      const { room, role } = asker.attributes as unknown as Seat
      const { askFirst } = get(kernel(), 'role', role)
      const first = askFirst === undefined || (body as Asked).personOnly ? undefined
        : kernel().find({ is: 'seat', room }).find(({ id, attributes }) => id !== asker.id && (attributes.companion === askFirst || attributes.role === askFirst))?.id
      if (first !== undefined && !asked.includes(first) && !waitsFor(kernel(), first, asker.id)) return first
      const person = kernel().find({ is: 'person' })[0]!.id
      return asked.includes(person) ? undefined : person
    },
  }
}
