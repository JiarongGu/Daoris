// The kernel and the character system in this process, and what a window can say to them.
import { keepsSession, openCharacters, roleOf, type Answer, type Asked, type Choice, type Defined, type Kinds, type Later, type Owner, type Room, type RunTurn, type Said, type Seat, type Usual } from '@daoris/character'
import type { Message } from '@daoris/kernel'
import type { PermissionMode } from '@daoris/refs/orca'
import { existsSync } from 'node:fs'
import { join } from 'node:path'
import type { Notify } from './actions.ts'
import type { Conversations } from './conversations.ts'
import { openMemory } from './memory.ts'
import { followOwnTurns } from './own-turns.ts'
import { openTools } from './tools.ts'
import { endSessions, roomFolder, runTurns, type Detail, type Waiting } from './turns.ts'

const line = ({ seq, at, from, re, body }: Message) => ({ seq, at, from, re, ...(body as Said) })
export type Line = ReturnType<typeof line>
/** Null takes something away. Left out, it stays as it is. */
type Changes<What> = { [Name in keyof What]?: What[Name] | null } & { id: number }
const given = <What>(changes: object) => Object.fromEntries(Object.entries(changes).map(([name, value]) => [name, value ?? undefined])) as Partial<What>

export type SeatInRoom = {
  id: number
  name: string
  role: number
  companion?: number | undefined
  /** What the person chose for it here, in place of what the role says. */
  choice?: Choice | undefined
  /** The conversation its work is in, for whoever wants to see all of it. */
  session?: string | undefined
  /** Since when it has been at work. */
  since?: number | undefined
  waits?: Waiting['waits'] | undefined
}
/** What a list shows of a room without opening it: how it began, the last that was said, who is at work in it, and where. */
export type RoomInList = Room & { id: number; folder: string; seats: SeatInRoom[]; first?: Line | undefined; last?: Line | undefined }
/** What one in a room asked another there, and until when it was with them. `passed` where they left it to the person, and `leave`
 *  where it was about a step that needs it, which `mark` names in the conversation of whoever asked. */
export type Exchange = { seq: number; at: number; from: number; to: number; text: string; leave?: Leave | undefined; mark?: string | undefined; answer?: string | undefined; passed?: true | undefined; until?: number | undefined }
type Leave = Pick<Extract<Detail, { kind: 'leave' }>, 'tool' | 'command' | 'file'>

export function openRooms({ data, conversations, notify }: { data: string; conversations: Conversations; notify: Notify }) {
  const memory = openMemory(join(data, 'memory.db'))
  const tools = openTools(data)
  /** Who waits for an account with room, and who is at work since when, by seat. */
  const waits = new Map<number, Waiting['waits']>()
  const since = new Map<number, number>()
  const own = followOwnTurns({
    conversations,
    seatOf: (sessionId) => kernel.find({ is: 'seat' }).find(({ id }) => seat(id).session?.id === sessionId)?.id,
    begins: (...what) => characters.begins(...what)
  })
  const turns = runTurns({
    data,
    conversations,
    tools,
    own,
    writing: (what) => notify('room.writing', what),
    waiting(what) {
      if (what.waits) waits.set(what.seat, what.waits)
      else waits.delete(what.seat)
      notify('room.waits', what)
      changed(what.room)
    }
  })
  const run: RunTurn = async (turn, hands) => {
    since.set(turn.seat, Date.now())
    changed(turn.room)
    // Which conversation its work is in is no message in the room. A window follows the work from here on.
    const session = (id: string) => {
      hands.session(id)
      changed(turn.room)
      void entitle(turn.room, id)
    }
    try {
      return await turns(turn, { ...hands, session })
    } finally {
      since.delete(turn.seat)
      changed(turn.room)
    }
  }
  const entitled = new Set<number>()
  /** Until this is done, and where nobody can say, a room goes by how it began. */
  async function entitle(id: number, session: string): Promise<void> {
    const about = characters.list('room').find((room) => room.id === id), { first } = ends.get(id) ?? {}
    if (!first?.text || about?.name || about?.title || entitled.has(id)) return
    entitled.add(id)
    const title = await conversations.titleOf(session, first.text).catch((error) => console.error('a room got no title', error))
    if (!title || closing.signal.aborted) return
    characters.change('room', id, { title })
    changed(id)
  }
  const characters = openCharacters({ file: join(data, 'daoris.db'), run, endSession: endSessions({ conversations, own }), memory })
  const { kernel, person } = characters
  const seat = (id: number) => kernel.identity(id).attributes as unknown as Seat
  own.follow()
  // Whoever speaks to one of them first, its agent is started with a room's tools.
  for (const { id } of kernel.find({ is: 'seat' })) {
    const { session } = seat(id)
    if (session) conversations.equip(session.id, tools.tools)
  }

  const seats = (room: number): SeatInRoom[] =>
    characters.seats(room).map(({ id, name }) => {
      const { role, companion, choice, session } = seat(id)
      return { id, name, role, companion, choice, session: session?.id, since: since.get(id), waits: waits.get(id) }
    })
  const ends = new Map<number, Pick<RoomInList, 'first' | 'last'>>()
  const inList = (room: Room & { id: number }): RoomInList => ({
    ...room,
    folder: characters.list('project').find(({ id }) => id === room.project)?.folder ?? roomFolder(data, room.id),
    seats: seats(room.id),
    ...ends.get(room.id)
  })
  function changed(id: number): void {
    const room = characters.list('room').find((one) => one.id === id)
    if (room) notify('room.changed', inList(room))
  }

  let read = 0
  /** Reads on from where it was, and says in which rooms there is something new. */
  function readOn(): Set<number> {
    const rooms = new Set<number>()
    for (const message of kernel.messages(undefined, read)) {
      read = message.seq
      const [room] = [message.about, message.from].flatMap((id) => {
        const { is, room } = id ? kernel.identity(id).attributes : {}
        return is === 'room' ? id : is === 'seat' ? (room as number) : []
      })
      if (room === undefined || message.refused !== undefined) continue
      rooms.add(room)
      // What ended with the conversation before is only told of on the way to an answer.
      if (message.kind === 'said' && !(message.body as Said).ended) ends.set(room, { first: ends.get(room)?.first ?? line(message), last: line(message) })
    }
    return rooms
  }
  readOn()

  let waiting = JSON.stringify(characters.waiting())
  const unwatch = kernel.watch(() => {
    readOn().forEach(changed)
    const now = characters.waiting()
    if (JSON.stringify(now) === waiting) return
    waiting = JSON.stringify(now)
    notify('person.waiting', { waiting: now })
  })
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

  /** What those in a room asked one another, leave for a step included. */
  const asked = (room: number): Exchange[] =>
    characters
      .seats(room)
      .flatMap(({ id }) => kernel.questions({ from: id }))
      .filter(({ put }) => put[0]!.about !== person.id)
      .map(({ seq, message: { at, from, body }, put, ending }): Exchange => {
        const { text, options, detail, mark } = body as Asked & { detail?: Detail }
        const [{ about: to }, passed] = put as [Message, Message?]
        const { choice, text: words } = (passed ? (passed.body ?? {}) : ending?.kind === 'answer' ? ending.body : {}) as Answer
        // A colleague's words begin with what they chose.
        const answer = words || options?.find(({ id }) => id === choice)?.label
        const leave = detail?.kind === 'leave' ? { tool: detail.tool, command: detail.command, file: detail.file } : undefined
        return { seq, at, from, to, text, leave, mark, ...(answer ? { answer } : {}), ...(passed ? { passed: true } : {}), until: (passed ?? ending)?.at }
      })
      .sort((one, other) => one.seq - other.seq)

  function mustHaveRepository({ memory: where, folder }: Partial<Defined['project']>): void {
    if (where === 'documents' && folder && !existsSync(join(folder, '.git'))) throw new Error(`${folder} is no repository, so its documents would stay on this computer`)
  }

  /** `what` is all of it, and `said` what the person says of it now. */
  async function check(is: keyof Defined, what: any, said: object): Promise<void> {
    if (is === 'project') mustHaveRepository(what)
    if (is === 'role' && what.model && ('model' in said || 'maker' in said)) await conversations.mustHaveModel(what.maker, what.model)
  }

  /** Has the conversation somebody is in go by what holds for them. The next words may not go on in it, and until then its agent can
   *  still go into something by itself: what they are kept from now, it is kept from too, and what they are let do is not for it. */
  async function hold(somebody: Seat): Promise<void> {
    const { session, choice } = somebody
    if (!session) return
    const { model, permissions } = roleOf(kernel, somebody)
    const permission = (choice?.permissions ?? permissions) as PermissionMode | undefined
    if (keepsSession(kernel, somebody)) await conversations.setOptions(session.id, { model: choice?.model ?? model, effort: choice?.effort, permission })
    else await conversations.holdTo(session.id, permission)
  }

  const add = <Is extends keyof Defined>(is: Is) => async (what: Defined[Is]) => {
    await check(is, what, what)
    return { id: characters.add(is, what) }
  }
  const change = <Is extends keyof Defined>(is: Is) => async ({ id, ...wanted }: Changes<Defined[Is]>) => {
    const changes = given<Kinds[Is]>(wanted)
    await check(is, { ...characters.list(is).find((one) => one.id === id), ...changes }, changes)
    characters.change(is, id, changes)
    if (is === 'role') await Promise.all(kernel.find({ is: 'seat', role: id }).map((one) => hold(seat(one.id))))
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
        rooms: characters.list('room').map(inList)
      }),
      'room.open'(room: Room & { seats?: (Partial<Usual> & { choice?: Choice })[] }) {
        const id = characters.openRoom(room)
        changed(id)
        return { id, seats: seats(id) }
      },
      'room.change'({ id, ...changes }: Changes<Room>) {
        characters.change('room', id, given(changes))
        changed(id)
      },
      async 'room.bring'({ room, ...who }: Partial<Usual> & { room: number }) {
        const brought = characters.bring(room, who)
        changed(room)
        await hold(seat(brought))
        return { seat: brought }
      },
      /** All that is chosen for one of them here from now on. It goes on in the conversation it has, unless with another maker. */
      async 'room.choose'({ seat: id, ...choice }: Choice & { seat: number }) {
        const chosen = { ...seat(id), choice }
        if (choice.model) await conversations.mustHaveModel(roleOf(kernel, chosen).maker, choice.model)
        await hold(chosen)
        characters.change('seat', id, { choice })
        changed(chosen.room)
      },
      'room.read': ({ room }: { room: number }) => ({
        seats: seats(room),
        said: kernel.messages(room).filter(({ kind, refused }) => kind === 'said' && !refused).map(line),
        asked: asked(room)
      }),
      /** With `later`, once those it is for are done with what they are at. */
      'room.say'({ room, text, to, files, later }: { room: number; text: string; to?: number[]; files?: string[]; later?: boolean }) {
        if (!later) return { seq: characters.say(room, text, to, files).seq }
        characters.sayLater(room, { text, to, files })
        changed(room)
        return {}
      },
      'room.takeBack'({ room, id }: { room: number; id: string }): { was?: Later | undefined } {
        const was = characters.takeBack(room, id)
        changed(room)
        return { was }
      },
      'room.sayNow'({ room, id }: { room: number; id: string }) {
        characters.sayNow(room, id)
        changed(room)
      },
      'room.stop': ({ seat }: { seat: number }) => characters.stop(seat),
      'person.waiting': () => ({ waiting: characters.waiting() }),
      'person.answer': ({ question, ...answer }: { question: number } & Answer) => characters.answer(question, answer),
      'memory.history': async (owner: Owner) => ({ memories: await memory.history(owner) })
    },
    /** Before the conversations close, so that a turn is left to be taken up again and not told as failed. */
    async close() {
      closing.abort()
      own.close()
      unwatch()
      await told
      await characters.close()
      tools.close()
      memory.close()
    }
  }
}
