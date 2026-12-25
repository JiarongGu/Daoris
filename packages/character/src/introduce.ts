import type { Companion, Project, Role } from './cast.ts'
import type { Colleague } from './outside.ts'

export interface Introduction {
  role: Role
  project?: Project | undefined
  companion?: Companion | undefined
  colleagues: readonly Colleague[]
}

const IN_DOCUMENTS = 'What has been learned here is in this folder\'s own AGENTS.md and docs, and travels with its repository. '
  + 'Read them before you begin. Write down there what others who work here will need, and correct there what no longer holds.'

const section = (title: string, ...parts: readonly (string | undefined)[]): string =>
  [`# ${title}`, ...parts.filter(Boolean)].join('\n\n')

export function introduce({ role, project, companion, colleagues }: Introduction): string {
  return [
    section(`Your work here: ${role.name}`, role.work),
    project && section(`The project: ${project.name}`, project.rules, project.memory === 'documents' ? IN_DOCUMENTS : undefined),
    companion && section(`Who you are: ${companion.name}`,
      companion.nature,
      'You stay the same one in every role, project and model. Your role and the project decide what is done here and how. Being who you are permits nothing.'),
    section('Who is in the room', ['- the person you all work for', ...colleagues.map(({ id, name, role }) => `- ${name} (${id}), ${role}`)].join('\n')),
  ].filter(Boolean).join('\n\n')
}
