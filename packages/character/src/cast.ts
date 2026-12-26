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
  model?: string | undefined
  permissions?: unknown
  /** The companion, or whoever is there in the role, who decides before the person is asked. */
  askFirst?: Id | undefined
}

export interface Project {
  name: string
  rules?: string | undefined
  folder?: string | undefined
  roles?: readonly Id[] | undefined
  companions?: readonly Usual[] | undefined
  /** Where what is learned here is kept: by Daoris on this machine, nowhere, or by the agents in the folder's own
   *  AGENTS.md and docs. Left out, by Daoris. */
  memory?: 'daoris' | 'none' | 'documents' | undefined
}

export interface Usual {
  companion: Id
  role: Id
}

export interface Room {
  name?: string | undefined
  project?: Id | undefined
  /** Where the person keeps it in their list, and the last message in it they have seen, by its number. */
  pinned?: boolean | undefined
  archived?: boolean | undefined
  read?: number | undefined
}

/** Somebody at work in a room: a role, and usually a companion in it. */
export interface Seat {
  room: Id
  role: Id
  companion?: Id | undefined
  /** The maker's session, the role it was opened for, and the last of the room's messages its agent has. */
  session?: { id: string; role: Role; told: number }
  /** The message its latest turn answers. */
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

export const isPerson = (kernel: Kernel, id: Id): boolean => kernel.identity(id).attributes.is === 'person'

export function nameOf(kernel: Kernel, id: Id): string {
  if (isPerson(kernel, id)) return 'the person'
  const { companion, role } = get(kernel, 'seat', id)
  return companion === undefined ? get(kernel, 'role', role).name : get(kernel, 'companion', companion).name
}

export function seatsIn(kernel: Kernel, room: Id): Colleague[] {
  return kernel.find({ is: 'seat', room })
    .map(({ id }) => ({ id, name: nameOf(kernel, id), role: get(kernel, 'role', get(kernel, 'seat', id).role).name }))
}

/** Whether somebody can only go on once the other has answered, directly or through others. */
export function waitsFor(kernel: Kernel, somebody: Id, other: Id): boolean {
  return kernel.questions({ from: somebody, open: true }).some(({ put }) => {
    const asked = put.at(-1)!.about
    return asked === other || waitsFor(kernel, asked, other)
  })
}
