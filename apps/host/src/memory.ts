// What companions and projects remember, in one lyntai file. Each has a task of its own there, and nothing is read across two.
import type { Memory, Owner } from '@daoris/character'
import { openMemory as openLyntai } from 'lyntai'

/** As much as is worth reading before a turn, beside what is always told. */
const PAGE = { limit: 20, charBudget: 6000 }
/** The most that is always told. It comes with every turn, so more is refused when it is to be kept, and nothing that was
 *  kept is ever left out. */
const ALWAYS = { entries: 200, characters: 8000 }

const SCOPE = 'kept'
const taskOf = (owner: Owner) => ('companion' in owner ? `companion/${owner.companion}` : `project/${owner.project}`)

export function openMemory(file: string) {
  const lyntai = openLyntai(file)
  /** Up to half of what lyntai returns is what is always told, so for all of that it is asked for twice as much. */
  async function recall(taskKey: string, query?: string) {
    const { authoritative } = await lyntai.count(taskKey)
    const { items } = await lyntai.recall({ taskKey, query, detail: 'full', ...PAGE, limit: Math.max(PAGE.limit, 2 * authoritative), lens: query === undefined ? 'lookup' : undefined })
    return items.map(({ id, content, headline, grade }) => ({ id, text: content ?? headline, always: grade === 'authoritative' }))
  }
  const memory: Memory = {
    find: async (owner, about) => (await recall(taskOf(owner), about)).map(({ id, text }) => ({ id, text })),
    async keep({ owner, text, always, by, heardFrom, source, replaces }) {
      const entry = { taskKey: taskOf(owner), scope: SCOPE, content: text }
      if (replaces === undefined) {
        const updates = await lyntai.findUpdates(entry, 5)
        if (updates.length) return { mayReplace: updates.map(({ item }) => ({ id: item.id, text: item.content ?? item.headline })) }
      }
      if (always) {
        const others = (await recall(entry.taskKey)).filter((one) => one.always && one.text !== text && !replaces?.includes(one.id))
        if (others.length >= ALWAYS.entries || others.reduce((sum, one) => sum + one.text.length, text.length) > ALWAYS.characters) {
          throw new Error(`Not kept: there is no room left for what is told every time. Tell the person so. ${others.length} hold already. Put several into one and name them in \`replaces\`, or keep this one without \`always\`.`)
        }
      }
      const { id } = await lyntai.remember({
        ...entry,
        grade: always ? 'authoritative' : 'associative',
        metadata: { by, heardFrom, message: String(source) },
        ...(replaces?.length ? { supersedes: [...replaces] } : {})
      })
      return { kept: id }
    }
  }
  return {
    ...memory,
    /** All of it, what no longer holds included: who said each, since when, and what took its place. */
    async history(owner: Owner) {
      const { items } = await lyntai.recall({ taskKey: taskOf(owner), validity: 'history', lens: 'lookup', detail: 'full', limit: 1000 })
      return items
        .sort((one, other) => one.id - other.id)
        .map(({ id, content, grade, metadata, validity }) => ({
          id,
          text: content,
          always: grade === 'authoritative',
          ...(metadata as { by: string; heardFrom: string; message: string }),
          since: validity?.from,
          until: validity?.end,
          replacedBy: validity?.supersededBy
        }))
    },
    close: () => lyntai.close()
  }
}
