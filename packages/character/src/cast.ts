import type { Id, Kernel } from '@daoris/kernel'
import type { Colleague } from './outside.ts'

/** Who does the work, the same one in every role, project and model. */
export interface Companion {
  name: string
  nature: string
}

/** What the work is, whose agent does it and what it may do. */
export interface Role {
  name: string
  work: string
  maker: string
  model?: string
  permissions?: unknown
  /** The companion who decides, where they are in the room, before the person is asked. */
  askFirst?: Id
}

export interface Project {
  name: string
  rules?: string
  roles?: readonly Id[]
  companions?: readonly Usual[]
}

export interface Usual {
  companion: Id
  role: Id
}

export interface Room {
  name?: string | undefined
  project?: Id | undefined
}

/** Somebody at work in a room: a role, and usually a companion in it. */
export interface Seat {
  room: Id
  role: Id
  companion?: Id | undefined
  session?: { maker: string; id: string }
  /** The message its latest turn began with. */
  turn?: number
}

export interface Kinds {
  companion: Companion
  role: Role
  project: Project
  room: Room
  seat: Seat
}

export function get<K extends keyof Kinds>(kernel: Kernel, is: K, id: Id): Kinds[K] {
  const { attributes } = kernel.identity(id)
  if (attributes.is !== is) throw new Error(`${id} is no ${is}`)
  return attributes as unknown as Kinds[K]
}

export function nameOf(kernel: Kernel, id: Id): string {
  if (kernel.identity(id).attributes.is === 'person') return 'the person'
  const { companion, role } = get(kernel, 'seat', id)
  return companion === undefined ? get(kernel, 'role', role).name : get(kernel, 'companion', companion).name
}

export function colleaguesOf(kernel: Kernel, seat: Id): Colleague[] {
  return kernel.find({ is: 'seat', room: get(kernel, 'seat', seat).room }).filter(({ id }) => id !== seat)
    .map(({ id }) => ({ id, name: nameOf(kernel, id), role: get(kernel, 'role', get(kernel, 'seat', id).role).name }))
}

/** Whether somebody can only go on once the other has answered, directly or through others. */
export function waitsFor(kernel: Kernel, somebody: Id, other: Id): boolean {
  return kernel.questions({ from: somebody, open: true }).some(({ put }) => {
    const asked = put.at(-1)!.about
    return asked === other || waitsFor(kernel, asked, other)
  })
}
