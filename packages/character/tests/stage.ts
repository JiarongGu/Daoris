import { setTimeout as sleep } from 'node:timers/promises'
import { openCharacters, type Characters, type CharactersOptions, type Hands, type Memory, type Owner, type Reply, type Turn } from '@daoris/character'

export type Script = (turn: Turn, hands: Hands) => Promise<Reply> | Reply

/** Agents that follow a script, one for each maker. */
export function stage(file: string, scripts: Record<string, Script>, more: Partial<CharactersOptions> = {}) {
  const turns: Turn[] = []
  const characters = openCharacters({
    file,
    endSession: async () => ({}),
    memory: notebook(),
    ...more,
    async run(turn, hands) {
      turns.push(turn)
      return await scripts[turn.maker]!(turn, hands)
    },
  })
  return { characters, turns }
}

export function notebook(): Memory {
  const kept: { owner: string; text: string }[] = []
  const key = (owner: Owner): string => JSON.stringify(owner)
  return {
    keep: async ({ owner, text }) => ({ kept: kept.push({ owner: key(owner), text }) }),
    find: async owner => kept.flatMap((one, id) => one.owner === key(owner) ? { id, text: one.text } : []),
  }
}

export function theShop(characters: Characters) {
  const wren = characters.add('companion', { name: 'Wren', nature: 'Listens first and answers in a few plain words.' })
  const kai = characters.add('companion', { name: 'Kai', nature: 'Doubts every number until it adds up.' })
  const writer = characters.add('role', { name: 'writer', work: 'Write what the shop tells its customers.', maker: 'anthropic', permissions: { edit: true } })
  const checker = characters.add('role', { name: 'checker', work: 'Check figures.', maker: 'openai', permissions: { edit: false } })
  const shop = characters.add('project', {
    name: 'shop', rules: 'Prices are in yuan.', roles: [writer, checker], companions: [{ companion: wren, role: writer }, { companion: kai, role: checker }],
  })
  const seatOf = (room: number, companion: number): number => characters.kernel.find({ is: 'seat', room, companion })[0]!.id
  return { wren, kai, writer, checker, shop, seatOf }
}

export const said = (characters: Characters, room: number): string[] =>
  characters.kernel.messages(room).map(({ body }) => (body as { text: string }).text)

export async function until<T>(found: () => T | undefined | false): Promise<T> {
  for (let tries = 0; tries < 500; tries++) {
    const value = found()
    if (value) return value
    await sleep(10)
  }
  throw new Error('it never came')
}

export const never = ({ signal }: Turn): Promise<never> =>
  new Promise((_, reject) => signal.addEventListener('abort', () => reject(signal.reason), { once: true }))
