// What is told every time is told every time, however much of it there is.
import assert from 'node:assert/strict'
import { mkdirSync, rmSync } from 'node:fs'
import { join } from 'node:path'
import { test } from 'node:test'
import { openMemory } from '../src/memory.ts'

test('every convention is told each time, and one there is no room for is refused aloud', async () => {
  const dir = join(import.meta.dirname, '..', '..', '..', '_fixtures', 'host-tests', 'memory')
  rmSync(dir, { recursive: true, force: true })
  mkdirSync(dir, { recursive: true })
  const memory = openMemory(join(dir, 'memory.db'))
  const owner = { project: 1 }
  const keep = (text: string, always: boolean, replaces: number[] = []) => memory.keep({ owner, text, always, replaces, by: 'Wren', heardFrom: 'the person', source: 1 })
  const conventions = Array.from({ length: 82 }, (_, n) => `Convention ${n}: ${'say it plainly, '.repeat(5)}`)
  for (let week = 0; week < 30; week++) await keep(`The notice of week ${week} was about dinner.`, false)
  const ids: number[] = []
  for (const text of conventions) ids.push(((await keep(text, true)) as { kept: number }).kept)
  const told = (await memory.find(owner, 'Write a notice about dinner')).map(({ text }) => text)
  assert.deepEqual(conventions.filter((text) => !told.includes(text)), [])
  assert.ok(told.some((text) => /about dinner/.test(text)))

  const long = `One more: ${'say it plainly, '.repeat(20)}`
  await assert.rejects(keep(long, true), /no room left/)
  assert.ok('kept' in (await keep(long, true, ids.slice(0, 5))), 'it may take the place of others')
  memory.close()
})
