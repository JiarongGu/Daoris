// When a tool call is a command. A window reads this too.
import type { ChildWork, Item } from '@daoris/refs/orca'
import { isCommandToolName } from '@daoris/refs/orca-tools'

/** What can stand beside a command and leaves it nothing but one. */
const BESIDE = new Set(['command', 'cmd', 'cwd', 'workdir', 'working_directory', 'timeout', 'timeout_ms', 'description', 'explanation', 'run_in_background', 'is_background'])

/** Some makers give a call a title for its name, so what it was given has to tell. Another server's tool can have something it calls a
 *  command among more, and that is none. */
export const isCommand = (name: string, input: unknown): boolean =>
  isCommandToolName(name) || (typeof input === 'object' && input !== null && ('command' in input || 'cmd' in input) && !name.startsWith('mcp__') && Object.keys(input).every((key) => BESIDE.has(key)))

/** The command that goes on beside a turn, as the call that began it has it, and not as its agent calls it. */
export const commandOf = ({ kind }: ChildWork, begunBy: Item | undefined): string | undefined =>
  (kind === 'command' || kind === 'monitor') && begunBy?.body.kind === 'tool-call' ? (begunBy.body.input as { command?: string } | undefined)?.command : undefined
/** That, or else what its agent calls it. */
export const nameOf = (child: ChildWork, begunBy: Item | undefined): string => commandOf(child, begunBy) ?? child.description ?? child.name ?? child.agentType ?? child.kind
/** The call that began it. */
export const callOf = ({ invocation }: ChildWork, rows: readonly Item[]): Item | undefined => rows.find(({ body }) => body.kind === 'tool-call' && body.callId === invocation.invocationId)
