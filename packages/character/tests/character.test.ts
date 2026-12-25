import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { after, test } from 'node:test'
import { never, notebook, said, stage, theShop, until } from './stage.ts'

const scratch = resolve(import.meta.dirname, '../../../_fixtures/character-tests')
mkdirSync(scratch, { recursive: true })
const folder = mkdtempSync(join(scratch, 'run-'))
after(() => rmSync(folder, { recursive: true }))
let files = 0
const newFile = (): string => join(folder, `${++files}.db`)

const send = { text: 'Send the notice?', options: [{ id: 'yes', label: 'Send' }, { id: 'no', label: 'Do not' }], detail: { command: 'send notice.md' } }

test('one works, asks another maker\'s agent halfway, and goes on with the answer', async () => {
  const { characters, turns } = stage(newFile(), {
    async anthropic({ colleagues }, hands) {
      const { text } = await hands.ask(colleagues.find(({ name }) => name === 'Kai')!.id, 'Is 12 right?')
      return { text: `Announced. Kai says: ${text}` }
    },
    openai: ({ question }) => ({ text: `${question!.from} asked "${question!.text}". It adds up.` }),
  })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  characters.say(room, 'Announce the new price.', [seatOf(room, wren)])

  await until(() => said(characters, room).length === 2)
  assert.equal(said(characters, room)[1], 'Announced. Kai says: Wren asked "Is 12 right?". It adds up.')
  assert.deepEqual(turns.map(({ maker, permissions }) => [maker, permissions]), [['anthropic', { edit: true }], ['openai', { edit: false }]])
  assert.match(turns[1]!.instructions, /Doubts every number/)
  assert.doesNotMatch(turns[1]!.instructions, /Listens first/)
  await characters.close()
})

test('what the outside asks reaches the person, and the answer goes back and stays on record', async () => {
  const { characters } = stage(newFile(), {
    async anthropic(_, hands) {
      const { choice } = await hands.raise(send)
      return { text: `chosen: ${choice}` }
    },
  })
  const { shop, wren } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  characters.say(room, 'Announce it.')

  const waiting = await until(() => characters.waiting()[0])
  assert.deepEqual([waiting.name, waiting.text, waiting.detail], ['Wren', send.text, send.detail])
  assert.throws(() => characters.answer(waiting.seq, { choice: 'maybe' }), /not offered/)
  characters.answer(waiting.seq, { choice: 'yes' })
  await until(() => said(characters, room).includes('chosen: yes'))
  const { message, ending } = characters.kernel.question(waiting.seq)
  assert.deepEqual([message.body, ending!.from, ending!.body], [send, characters.person.id, { choice: 'yes' }])
  assert.deepEqual(characters.waiting(), [])
  await characters.close()
})

test('where the role says to ask somebody first, they decide or hand it to the person with a word', async () => {
  const verdicts = [{ text: 'Harmless.', choice: 'yes' }, { text: 'This goes to every customer.' }]
  const { characters } = stage(newFile(), {
    async anthropic(_, hands) {
      const { choice } = await hands.raise(send)
      return { text: `chosen: ${choice}` }
    },
    openai: () => verdicts.shift()!,
  })
  const { shop, wren, kai, writer, seatOf } = theShop(characters)
  characters.change('role', writer, { askFirst: kai })
  const room = characters.openRoom({ project: shop })
  const to = [seatOf(room, wren)]

  characters.say(room, 'Announce it.', to)
  await until(() => said(characters, room).includes('chosen: yes'))
  assert.equal(characters.kernel.questions()[0]!.ending!.from, seatOf(room, kai))

  characters.say(room, 'Again.', to)
  const waiting = await until(() => characters.waiting()[0])
  assert.deepEqual(waiting.notes, [{ name: 'Kai', text: 'This goes to every customer.' }])
  characters.answer(waiting.seq, { choice: 'no' })
  await until(() => said(characters, room).includes('chosen: no'))
  await characters.close()
})

test('a companion in another project, role and maker is still the same one, and may do what the new role may', async () => {
  const memory = notebook()
  const { characters, turns } = stage(newFile(), {
    async anthropic(_, hands) {
      await hands.remember('Reads the end of a letter first.')
      await hands.remember('The shop closes on Mondays.', 'project')
      return { text: 'done' }
    },
    openai: () => ({ text: 'done too' }),
  }, memory)
  const { shop, wren, kai, checker } = theShop(characters)
  const first = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  characters.say(first, 'Announce it.')
  await until(() => said(characters, first).includes('done'))

  const books = characters.add('project', { name: 'books', rules: 'Every sum is checked twice.', roles: [checker] })
  const second = characters.openRoom({ project: books, seats: [{ companion: wren }, { companion: kai }] })
  characters.say(second, 'Check these.')
  await until(() => said(characters, second).length === 3)

  const at = (name: string) => turns.find(({ maker, instructions }) => maker === 'openai' && instructions.includes(`Who you are: ${name}`))!
  assert.deepEqual(at('Wren').permissions, { edit: false })
  for (const kept of ['Listens first', 'Reads the end of a letter first.', 'Every sum is checked twice.']) assert.ok(at('Wren').instructions.includes(kept))
  for (const left of ['Prices are in yuan', 'closes on Mondays']) assert.ok(!at('Wren').instructions.includes(left))
  assert.ok(!at('Kai').instructions.includes('Reads the end of a letter first.'))
  await characters.close()
})

test('killed while a question waits, it goes on at the next start with nothing lost and nothing done twice', async () => {
  const file = newFile()
  const child = spawn(process.execPath, [join(import.meta.dirname, 'killed.ts'), file], { stdio: ['ignore', 'pipe', 'inherit'] })
  await once(child.stdout, 'data')
  child.kill('SIGKILL')
  await once(child, 'exit')

  const { characters, turns } = stage(file, {
    async anthropic({ lines }, hands) {
      const { choice } = await hands.raise({ ...send, key: 'send' })
      return { text: `${choice}, after: ${lines.map(({ from, text }) => `${from}: ${text}`).join(' / ')}` }
    },
    openai: () => assert.fail('Kai has answered already'),
  })
  characters.answer(characters.waiting()[0]!.seq, { choice: 'yes' })
  const room = characters.kernel.find({ is: 'room' })[0]!.id
  await until(() => said(characters, room).length === 3)
  await characters.close()

  assert.deepEqual(turns.map(({ session, resumed }) => [session, resumed]), [['native-1', true]])
  const again = stage(file, {}).characters
  assert.equal(said(again, room)[2], 'yes, after: the person: Announce the new price. / the person: Wren, go ahead. / '
    + 'Wren: Is 12 right? / Kai: 12 is right. / Wren: Send the notice? / the person: Send')
  assert.equal(again.kernel.questions().length, 2)
  await again.close()
})

test('several talk with the person without a project: each answers alone and hears the others when next called on', async () => {
  const { characters, turns } = stage(newFile(), {
    anthropic(_, hands) { hands.session('w'); return { text: 'I say blue.' } },
    openai(_, hands) { hands.session('k'); return { text: 'I say green.' } },
  })
  const { wren, kai, writer, checker, seatOf } = theShop(characters)
  const room = characters.openRoom({ seats: [{ companion: wren, role: writer }, { companion: kai, role: checker }] })
  characters.say(room, 'Which colour?')
  await until(() => said(characters, room).length === 3)
  assert.deepEqual(turns.map(({ lines }) => lines.map(({ text }) => text)), [['Which colour?'], ['Which colour?']])

  characters.say(room, 'Why, Kai?', [seatOf(room, kai)])
  await until(() => said(characters, room).length === 5)
  assert.equal(turns.length, 3)
  assert.deepEqual(turns[2]!.lines, [{ from: 'Wren', text: 'I say blue.' }, { from: 'the person', text: 'Why, Kai?', to: ['Kai'] }])
  await characters.close()
})

test('given to another maker in the same room, somebody knows what was said there', async () => {
  const { characters, turns } = stage(newFile(), {
    anthropic(_, hands) { hands.session('native-1'); return { text: 'It is 12.' } },
    openai: () => ({ text: 'Still 12.' }),
  })
  const { wren, shop, checker } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  characters.say(room, 'What is the price?')
  await until(() => said(characters, room).length === 2)
  const seat = characters.bring(room, { companion: wren, role: checker })
  characters.say(room, 'Sure?')
  await until(() => said(characters, room).length === 4)
  assert.deepEqual([turns[1]!.seat, turns[1]!.session, turns[1]!.permissions], [seat, undefined, { edit: false }])
  assert.deepEqual(turns[1]!.lines.map(({ from, text }) => `${from}: ${text}`), ['the person: What is the price?', 'Wren: It is 12.', 'the person: Sure?'])
  await characters.close()
})

test('nobody waits in silence: a failed turn is told, a failed answer goes to the person, and two never wait for each other', async () => {
  const refusals: string[] = []
  const { characters } = stage(newFile(), {
    async anthropic({ colleagues: [kai], lines }, hands) {
      if (lines.at(-1)!.text === 'Break.') throw new Error('out of credit')
      return { text: `heard: ${(await hands.ask(kai!.id, 'Your view?')).text}` }
    },
    async openai({ colleagues: [wren] }, hands) {
      await hands.ask(wren!.id, 'What do you mean?').catch((error: Error) => refusals.push(error.message))
      throw new Error('out of credit too')
    },
  })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  const to = [seatOf(room, wren)]
  characters.say(room, 'Break.', to)
  await until(() => said(characters, room).includes('out of credit'))

  characters.say(room, 'Go on.', to)
  const waiting = await until(() => characters.waiting()[0])
  assert.deepEqual(refusals, ['Wren is waiting for your answer'])
  assert.deepEqual([waiting.text, waiting.notes], ['Your view?', [{ name: 'Kai', text: 'out of credit too' }]])
  characters.answer(waiting.seq, { text: 'Mine will do.' })
  await until(() => said(characters, room).includes('heard: Mine will do.'))
  await characters.close()
})

test('closed in the middle of a turn, it is resumed and nothing is told as failed', async () => {
  const file = newFile()
  const before = stage(file, { anthropic: never })
  const { shop, wren } = theShop(before.characters)
  const room = before.characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  before.characters.say(room, 'Announce it.')
  await until(() => before.turns.length)
  await before.characters.close()

  const { characters, turns } = stage(file, { anthropic: () => ({ text: 'done' }) })
  await until(() => said(characters, room).length === 2)
  assert.deepEqual([said(characters, room), turns[0]!.resumed], [['Announce it.', 'done'], true])
  await characters.close()
})
