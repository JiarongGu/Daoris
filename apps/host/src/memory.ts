// What companions and projects remember, in one lyntai file. Each has a task of its own there, and nothing is read across two.
import type { Memory, Owner } from '@daoris/character'
import { openMemory as openLyntai } from 'lyntai'

/** As much as is worth reading before a turn. What is always told comes first, then what bears on the words. */
const PAGE = { limit: 20, charBudget: 6000 }

const SCOPE = 'kept'
const taskOf = (owner: Owner) => ('companion' in owner ? `companion/${owner.companion}` : `project/${owner.project}`)

export function openMemory(file: string) {
  const lyntai = openLyntai(file)
  const memory: Memory = {
    async find(owner, about) {
      const { items } = await lyntai.recall({ taskKey: taskOf(owner), query: about, detail: 'full', ...PAGE })
      return items.map(({ id, content, headline }) => ({ id, text: content ?? headline }))
    },
    async keep({ owner, text, always, by, heardFrom, source, replaces }) {
      const entry = { taskKey: taskOf(owner), scope: SCOPE, content: text }
      if (replaces === undefined) {
        const updates = await lyntai.findUpdates(entry, 5)
        if (updates.length) return { mayReplace: updates.map(({ item }) => ({ id: item.id, text: item.content ?? item.headline })) }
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
          ...metadata,
          since: validity?.from,
          until: validity?.end,
          replacedBy: validity?.supersededBy
        }))
    },
    close: () => lyntai.close()
  }
}
