// The two tools an agent in a room has of the room's own, and how a call is known to be of one. A window reads this too.
export const NAME = 'daoris'

export const TOOLS = [
  {
    name: 'ask_colleague',
    description:
      'Ask somebody in the room for their view, or for help with something you cannot do. They work with another model and other experience than yours. Comes back with their answer. Asked again in the same words before your turn is over, it goes on waiting for it, also when it was cut off, and does not ask them twice.',
    inputSchema: {
      type: 'object' as const,
      properties: {
        colleague: { type: 'string', description: 'Their name, or their number where two share a name.' },
        question: { type: 'string', description: 'The whole question. They see what was said in the room, and nothing of your work.' }
      },
      required: ['colleague', 'question']
    },
    annotations: { readOnlyHint: true, destructiveHint: false, openWorldHint: false }
  },
  {
    name: 'remember',
    description:
      'Keep something in mind for later work: a convention you were told, or what you learned. Say it in one sentence that can be understood alone.',
    inputSchema: {
      type: 'object' as const,
      properties: {
        text: { type: 'string' },
        whose: {
          type: 'string',
          enum: ['mine', 'project'],
          description: 'mine: your own way of working, which goes with you to every project. project: what everybody who works on this project should know.'
        },
        always: { type: 'boolean', description: 'True for what holds every time, such as a convention. Otherwise it is found when it comes up.' },
        replaces: {
          type: 'array',
          items: { type: 'integer' },
          description: 'The numbers of what this takes the place of, or an empty list where it stands beside what you were shown.'
        }
      },
      required: ['text', 'whose']
    },
    annotations: { readOnlyHint: false, destructiveHint: false, openWorldHint: false }
  }
]

const record = (value: unknown) => (typeof value === 'object' && value !== null ? value : {}) as Record<string, unknown>

/** Which of these a call goes by the name of. A maker writes the server and the tool as one name, each in its own way, and Grok
 *  calls every server's tools through one of its own. */
export function ownTool(name: string, input?: unknown): string | undefined {
  const through = name === 'use_tool' ? record(input) : undefined
  return TOOLS.find(({ name: tool }) => (through ? [`${NAME}__${tool}`] : [`mcp__${NAME}__${tool}`, `${NAME}/${tool}`, `${NAME}_${tool}`]).includes(String(through ? through.tool_name : name)))?.name
}

/** Whether a call is of one of these for certain. Some makers let the agent put a title for the name, so the input has to fit as well. */
export function isOwnCall(name: string, input: unknown): boolean {
  const own = TOOLS.find((tool) => tool.name === ownTool(name, input))
  const given = Object.keys(record(name === 'use_tool' ? record(input).arguments : input))
  return own !== undefined && given.every((key) => key in own.inputSchema.properties) && own.inputSchema.required.every((key) => given.includes(key))
}
