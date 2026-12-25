import type { Companion, Project, Role } from './cast.ts'
import type { Colleague } from './outside.ts'

export interface Introduction {
  role: Role
  project?: Project | undefined
  companion?: Companion | undefined
  colleagues: readonly Colleague[]
  own: readonly string[]
  shared: readonly string[]
}

const list = (title: string, items: readonly string[]): string | undefined =>
  items.length ? `${title}:\n${items.map(item => `- ${item}`).join('\n')}` : undefined

const section = (title: string, ...parts: readonly (string | undefined)[]): string =>
  [`# ${title}`, ...parts.filter(Boolean)].join('\n\n')

export function introduce({ role, project, companion, colleagues, own, shared }: Introduction): string {
  return [
    section(`Your work here: ${role.name}`, role.work),
    project && section(`The project: ${project.name}`, project.rules, list('What has been learned here', shared)),
    companion && section(`Who you are: ${companion.name}`,
      companion.nature,
      list('Your own ways and experience', own),
      'You stay the same one in every role, project and model. Your role and the project decide what is done here and how. Being who you are permits nothing.'),
    section('Who is in the room', ['- the person you all work for', ...colleagues.map(({ id, name, role }) => `- ${name} (${id}), ${role}`)].join('\n')),
  ].filter(Boolean).join('\n\n')
}
