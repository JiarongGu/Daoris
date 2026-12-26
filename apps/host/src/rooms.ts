// The kernel and the character system in this process, and what a window can say to them.
import { openCharacters, type Answer, type Defined, type Owner, type Said, type Seat } from '@daoris/character'
import type { Message } from '@daoris/kernel'
import { existsSync } from 'node:fs'
import { join } from 'node:path'
import type { Conversations } from './conversations.ts'
import { openMemory } from './memory.ts'
import { openTools } from './tools.ts'
import { runTurns, type Waiting } from './turns.ts'

type Notify = (method: string, params: object) => void

const line = ({ seq, at, from, re, body }: Message) => ({ seq, at, from, re, ...(body as Said) })

export function openRooms({ data, conversations, notify }: { data: string; conversations: Conversations; notify: Notify }) {
  const memory = openMemory(join(data, 'memory.db'))
  const tools = openTools(data)
  /** Who waits for an account with room, by seat. */
  const waits = new Map<number, Waiting['waits']>()
  const run = runTurns({
    data,
    conversations,
    tools,
    writing: (what) => notify('room.writing', what),
    waiting(what) {
      if (what.waits) waits.set(what.seat, what.waits)
      else waits.delete(what.seat)
      notify('room.waits', what)
    }
  })
  const characters = openCharacters({ file: join(data, 'daoris.db'), run, memory })
  const { kernel, person } = characters
  const sessionOf = (seat: number) => (kernel.identity(seat).attributes as unknown as Seat).session?.id
  // Whoever speaks to one of them first, its agent is started with a room's tools.
  for (const { id } of kernel.find({ is: 'seat' })) {
    const session = sessionOf(id)
    if (session) conversations.equip(session, tools.tools)
  }

  let waiting = JSON.stringify(characters.waiting())
  const unwatch = kernel.watch(() => {
    const now = characters.waiting()
    if (JSON.stringify(now) === waiting) return
    waiting = JSON.stringify(now)
    notify('person.waiting', { waiting: now })
  })
  /** Each with the conversation its work is in, for whoever wants to see all of it. */
  const seats = (room: number) => characters.seats(room).map((seat) => ({ ...seat, session: sessionOf(seat.id), waits: waits.get(seat.id) }))
  const closing = new AbortController()
  const told = (async () => {
    for (;;) {
      const message = await person.next(closing.signal)
      if (message.kind === 'said') notify('room.said', { room: message.about, message: line(message) })
      person.commit(message)
    }
  })().catch((error) => {
    if (!closing.signal.aborted) throw error
  })

  function mustHaveRepository({ memory: where, folder }: Partial<Defined['project']>): void {
    if (where === 'documents' && folder && !existsSync(join(folder, '.git'))) throw new Error(`${folder} is no repository, so its documents would stay on this computer`)
  }

  /** `what` is all of it, and `given` what the person says of it now. */
  async function check(is: keyof Defined, what: any, given: object): Promise<void> {
    if (is === 'project') mustHaveRepository(what)
    if (is === 'role' && what.model && ('model' in given || 'maker' in given)) await conversations.mustHaveModel(what.maker, what.model)
  }

  const add = (is: keyof Defined) => async (what: any) => {
    await check(is, what, what)
    return { id: characters.add(is, what) }
  }
  const change = (is: keyof Defined) => async ({ id, ...changes }: { id: number } & Record<string, unknown>) => {
    await check(is, { ...characters.list(is).find((one) => one.id === id), ...changes }, changes)
    characters.change(is, id, changes)
    return {}
  }

  return {
    actions: {
      'companion.add': add('companion'),
      'companion.change': change('companion'),
      'role.add': add('role'),
      'role.change': change('role'),
      'project.add': add('project'),
      'project.change': change('project'),
      'cast.list': () => ({
        person: person.id,
        companions: characters.list('companion'),
        roles: characters.list('role'),
        projects: characters.list('project'),
        rooms: characters.list('room')
      }),
      'room.open': (room) => {
        const id = characters.openRoom(room)
        return { id, seats: seats(id) }
      },
      'room.bring': ({ room, ...who }) => ({ seat: characters.bring(room, who) }),
      'room.read': ({ room }) => ({
        seats: seats(room),
        said: kernel.messages(room).filter(({ kind, refused }) => kind === 'said' && !refused).map(line)
      }),
      'room.say': ({ room, text, to }) => ({ seq: characters.say(room, text, to).seq }),
      'room.stop': ({ seat }) => (characters.stop(seat), {}),
      'person.waiting': () => ({ waiting: characters.waiting() }),
      'person.answer': ({ question, ...answer }: { question: number } & Answer) => (characters.answer(question, answer), {}),
      'memory.history': async (owner: Owner) => ({ memories: await memory.history(owner) })
    } satisfies Record<string, (params: any) => unknown>,
    /** Before the conversations close, so that a turn is left to be taken up again and not told as failed. */
    async close() {
      closing.abort()
      unwatch()
      await told
      await characters.close()
      tools.close()
      memory.close()
    }
  }
}
