import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { after, test } from 'node:test'
import { SILENCE, Stopped, type Reply, type Turn } from '@daoris/character'
import { never, notebook, said, stage, theShop, until, type Script } from './stage.ts'

const scratch = resolve(import.meta.dirname, '../../../_fixtures/character-tests')
mkdirSync(scratch, { recursive: true })
const folder = mkdtempSync(join(scratch, 'run-'))
after(() => rmSync(folder, { recursive: true }))
let files = 0
const newFile = (): string => join(folder, `${++files}.db`)

const texts = ({ lines }: Pick<Turn, 'lines'>): string[] => lines.map(({ text }) => text)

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
  const { shop, wren, kai, writer, checker, seatOf } = theShop(characters)
  // Whoever is there as that, and then one companion.
  characters.change('role', writer, { askFirst: checker })
  const room = characters.openRoom({ project: shop })
  const to = [seatOf(room, wren)]

  characters.say(room, 'Announce it.', to)
  await until(() => said(characters, room).includes('chosen: yes'))
  assert.equal(characters.kernel.questions()[0]!.ending!.from, seatOf(room, kai))
  characters.change('role', writer, { askFirst: kai })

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
      await hands.remember({ text: 'Reads the end of a letter first.', whose: 'mine' })
      await hands.remember({ text: 'The shop closes on Mondays.', whose: 'project' })
      return { text: 'done' }
    },
    openai: () => ({ text: 'done too' }),
  }, { memory })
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
  for (const kept of ['Listens first', 'Every sum is checked twice.']) assert.ok(at('Wren').instructions.includes(kept))
  assert.ok(!at('Wren').instructions.includes('Prices are in yuan'))
  assert.deepEqual(at('Wren').remembered.map(({ text }) => text), ['Reads the end of a letter first.'])
  assert.deepEqual(at('Kai').remembered, [])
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
      const { choice } = await hands.raise({ text: send.text, options: send.options })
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
  assert.equal(said(again, room)[2], 'yes, after: the person: Wren, go ahead. / '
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

test('what is learned at a project is kept by Daoris, nowhere, or in its own documents, as the project says', async () => {
  const learned: string[] = []
  const { characters, turns } = stage(newFile(), {
    async anthropic(_, hands) {
      learned.push(await hands.remember({ text: 'Closed on Mondays.', whose: 'project' }).then(() => 'kept', (error: Error) => error.message))
      return { text: 'done' }
    },
  })
  const { shop, wren } = theShop(characters)
  assert.throws(() => characters.change('project', shop, { memory: 'documents' }), /without a folder/)
  for (const changes of [{}, { memory: 'none' as const }, { memory: 'documents' as const, folder: 'shop' }]) {
    characters.change('project', shop, changes)
    const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
    characters.say(room, 'Announce it.')
    await until(() => said(characters, room).includes('done'))
  }
  assert.deepEqual(learned.map(text => /kept|keeps no memories|AGENTS\.md/.exec(text)?.[0]), ['kept', 'keeps no memories', 'AGENTS.md'])
  assert.deepEqual(turns.map(({ remembered }) => remembered.length), [0, 0, 0])
  assert.deepEqual(turns.map(({ instructions }) => instructions.includes('AGENTS.md')), [false, false, true])
  await characters.close()
})

test('the person\'s words reach somebody at work once and in order, however quickly they come, and what is refused is told again', async () => {
  const sends: { lines: string[]; end: (error?: Error) => void }[] = []
  let finish = (_: Reply): void => {}
  const { characters, turns } = stage(newFile(), {
    anthropic: (_, hands) => new Promise(resolve => {
      finish = resolve
      hands.session('native-1')
      hands.listen(lines => new Promise((done, refuse) => sends.push({ lines: texts({ lines }), end: error => error ? refuse(error) : done() })))
    }),
  })
  const { shop, wren } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  const say = (...words: string[]) => words.forEach(text => characters.say(room, text))
  say('Announce it.', 'In blue.')
  await until(() => turns.length)
  say('A')
  await until(() => sends.length)
  say('B', 'C')
  await new Promise(resolve => setTimeout(resolve, 20))
  assert.equal(sends.length, 1)
  sends[0]!.end()
  await until(() => sends.length === 2)
  sends[1]!.end(new Error('not now'))
  say('D')
  finish({ text: 'done' })
  await until(() => turns.length === 2)
  assert.deepEqual(sends.map(({ lines }) => lines), [['A'], ['B', 'C']])
  assert.deepEqual(turns.map(texts), [['Announce it.', 'In blue.'], ['B', 'C', 'D']])

  finish({ text: '' })
  const { body } = await until(() => characters.kernel.messages(room)[7])
  assert.deepEqual(body, { text: '' }, 'who has nothing to say is still seen to have finished')
  await characters.close()
})

test('what the person says to somebody who is answering a colleague gets its own answer, and the colleague theirs', async () => {
  let go = false
  const { characters, turns } = stage(newFile(), {
    anthropic: async ({ colleagues: [kai] }, hands) => ({ text: `Kai says: ${(await hands.ask(kai!.id, 'Is 12 right?')).text}` }),
    async openai({ question, lines }, hands) {
      hands.session('native-1')
      let heard = question?.text ?? lines.at(-1)!.text
      hands.listen(async ([line]) => { heard = line!.text })
      if (question) await until(() => go)
      return { text: `(${heard}) Yes.` }
    },
  })
  const { shop, wren, kai, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  characters.say(room, 'Announce it.', [seatOf(room, wren)])
  await until(() => turns.length === 2)
  characters.say(room, 'In blue, Kai?', [seatOf(room, kai)])
  await new Promise(resolve => setTimeout(resolve, 20))
  go = true
  await until(() => said(characters, room).length === 4)
  assert.deepEqual(said(characters, room).slice(2).sort(), ['(In blue, Kai?) Yes.', 'Kai says: (Is 12 right?) Yes.'])
  await characters.close()
})

test('words an agent did not get are told again: in a new session with who it is, and later in the one it has', async () => {
  let starts = false
  const { characters, turns } = stage(newFile(), {
    anthropic(_, hands) {
      if (!starts) throw new Error('cannot start')
      hands.session('native-1')
      return { text: 'done' }
    },
  })
  const { shop, wren } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  const say = async (text: string) => {
    characters.say(room, text)
    const { length } = said(characters, room)
    await until(() => said(characters, room).length > length)
    starts = !starts
  }
  for (const text of ['Announce it.', 'It is installed now.', 'In blue.', 'Go on.']) await say(text)
  const persons = turns.map(({ session, lines }) => [session, lines.filter(({ from }) => from === 'the person').map(({ text }) => text)])
  assert.deepEqual([persons[1], persons[3]], [[undefined, ['Announce it.', 'It is installed now.']], ['native-1', ['In blue.', 'Go on.']]])
  await characters.close()
})

test('an answer that is whole is in the room, and only what came after it is gone on with at the next start', async () => {
  const file = newFile()
  const before = stage(file, {
    anthropic(turn, hands) {
      hands.session('native-1')
      hands.listen(async () => hands.answered('The first is done.'))
      return never(turn)
    },
  })
  const { shop, wren } = theShop(before.characters)
  const room = before.characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  before.characters.say(room, 'First.')
  await until(() => before.turns.length)
  before.characters.say(room, 'Second.')
  await until(() => said(before.characters, room).length === 3)
  await before.characters.close()

  const { characters, turns } = stage(file, { anthropic: () => ({ text: 'The second is done.' }) })
  await until(() => said(characters, room).length === 4)
  assert.deepEqual(said(characters, room), ['First.', 'Second.', 'The first is done.', 'The second is done.'])
  assert.deepEqual(turns.map(({ session, resumed, lines }) => [session, resumed, texts({ lines })]), [['native-1', true, ['Second.']]])
  await characters.close()
})

test('the person stops one of them and the others go on, and what the stopped one had not got it is told with the next words', async () => {
  let go = false
  const { characters, turns } = stage(newFile(), {
    anthropic: ({ signal }, hands) => new Promise(resolve => {
      hands.session('native-1')
      hands.listen(() => new Promise((_, refuse) => signal.addEventListener('abort', () => refuse(signal.reason))))
      signal.addEventListener('abort', () => resolve({ text: 'As far as' }))
    }),
    openai: async () => (await until(() => go), { text: 'done' }),
  })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  const to = [seatOf(room, wren)]
  characters.say(room, 'Both of you.')
  await until(() => turns.length === 2)
  const { seq } = characters.say(room, 'Also call Ada.', to)
  characters.stop(to[0]!)
  const { body } = await until(() => characters.kernel.messages(room)[2])
  assert.deepEqual(body, { text: 'As far as', stopped: true, unheard: [seq] })
  go = true
  await until(() => said(characters, room).includes('done'))
  assert.equal(turns.length, 2, 'a stop is a stop')
  characters.say(room, 'And now?', to)
  await until(() => turns.length === 3)
  assert.deepEqual(texts(turns[2]!), ['Also call Ada.', 'As far as (stopped by the person)', 'done', 'And now?'])
  await characters.close()
})

test('an agent that goes to work by itself is at work as any other: it is spoken into and stopped, is taken up again after a restart, and is not heard of where nothing came of it', async () => {
  const file = newFile()
  let finish = (_: Reply): void => {}
  const waits: Script = async (turn, hands) => {
    hands.session('one')
    hands.listen(async lines => { hands.answered('Woken.'); finish({ text: `heard: ${lines.map(({ text }) => text).join()}` }) })
    if (turn.begun === undefined && !turn.resumed) return { text: 'done' }
    return await Promise.race([new Promise<Reply>(resolve => { finish = resolve }), never(turn).catch(why => why instanceof Stopped ? { text: 'as far as it got' } : Promise.reject(why))])
  }
  const { characters, turns } = stage(file, { anthropic: waits })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] }), seat = seatOf(room, wren)
  characters.say(room, 'Begin.')
  await until(() => said(characters, room).length === 2)

  characters.begins(seat, 'one', 'first')
  await until(() => turns.length === 2)
  assert.deepEqual([turns[1]!.begun, turns[1]!.session, turns[1]!.lines, turns[1]!.resumed], ['first', 'one', [], false])
  finish({})
  characters.begins(seat, 'one', 'second')
  await until(() => turns.length === 3)
  characters.say(room, 'And the price?')
  await until(() => said(characters, room).length === 5)
  assert.deepEqual(said(characters, room).slice(2), ['And the price?', 'Woken.', 'heard: And the price?'])
  characters.begins(seat, 'one', 'third')
  await until(() => turns.length === 4)
  characters.stop(seat)
  await until(() => said(characters, room).at(-1) === 'as far as it got')
  characters.begins(seat, 'one', 'fourth')
  await until(() => turns.length === 5)
  await characters.close()

  const again = stage(file, { anthropic: waits })
  await until(() => again.turns.length === 1)
  assert.deepEqual([again.turns[0]!.begun, again.turns[0]!.resumed], ['fourth', true])
  finish({ text: 'All there.' })
  await until(() => said(again.characters, room).at(-1) === 'All there.')
  await again.characters.close()
  assert.equal(again.turns.length, 1)
})

test('what an agent goes into by itself it does as who it was, and whoever the seat is by now begins with the next words, hears of it, and is alone from then on', async () => {
  let finish = (_: Reply): void => {}
  const { characters, turns } = stage(newFile(), {
    anthropic(turn, hands) {
      hands.session('one')
      if (turn.begun === undefined) return { text: 'done' }
      hands.listen(async () => assert.fail('these are not for it'))
      return new Promise<Reply>(resolve => { finish = resolve })
    },
    openai(_, hands) { hands.session('two'); return { text: 'done too' } },
  }, { endSession: async session => (ended.push(session), { text: 'Nearly.', ended: ['npm run watch'] }) })
  const ended: string[] = []
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] }), seat = seatOf(room, wren)
  characters.say(room, 'Begin.')
  await until(() => said(characters, room).length === 2)
  characters.change('seat', seat, { choice: { maker: 'openai', permissions: { edit: 'all' } } })
  characters.begins(seat, 'one', 'first')
  await until(() => turns.length === 2)
  assert.deepEqual([turns[1]!.maker, turns[1]!.session, turns[1]!.permissions], ['anthropic', 'one', { edit: true }])
  characters.say(room, 'And the price?')
  assert.deepEqual(ended, [], 'not before it is done')
  finish({ text: 'Woken.' })
  await until(() => said(characters, room).length === 6)
  assert.deepEqual([turns[2]!.maker, turns[2]!.session, ended], ['openai', undefined, ['one']])
  assert.deepEqual(texts(turns[2]!), ['Begin.', 'done', 'Woken.', 'Nearly. (cut short when somebody else took over: npm run watch)', 'And the price?'])
  characters.begins(seat, 'one', 'late')
  characters.say(room, 'Thanks.')
  await until(() => said(characters, room).length === 8)
  assert.deepEqual([texts(turns[3]!), turns.length], [['Thanks.'], 4])
  await characters.close()
})

test('words that are to wait are said one after another once somebody is done, not after a stop, and can be taken back', async () => {
  const file = newFile()
  let finish = (_: Reply): void => {}
  const { characters, turns } = stage(file, {
    anthropic: ({ signal }, hands) => new Promise(resolve => {
      hands.session('native-1')
      finish = resolve
      signal.addEventListener('abort', () => resolve({ text: 'As far as' }))
    }),
  })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  const waiting = () => characters.list('room')[0]!.queue?.map(({ text }) => text)
  characters.sayLater(room, { text: 'Announce it.', files: ['price.png'] })
  assert.equal(waiting(), undefined, 'nobody is at anything yet')
  await until(() => turns.length === 1)
  assert.deepEqual(turns[0]!.lines, [{ from: 'the person', text: 'Announce it.', files: ['price.png'] }])

  for (const text of ['In blue.', 'In red.', 'Call Ada.', 'Go home.']) characters.sayLater(room, { text })
  assert.equal(characters.takeBack(room, characters.list('room')[0]!.queue![1]!.id)!.text, 'In red.')
  assert.deepEqual([waiting(), said(characters, room)], [['In blue.', 'Call Ada.', 'Go home.'], ['Announce it.']])
  finish({ text: 'done' })
  await until(() => turns.length === 2)
  assert.deepEqual([texts(turns[1]!), waiting()], [['In blue.'], ['Call Ada.', 'Go home.']])

  characters.stop(seatOf(room, wren))
  await until(() => said(characters, room).includes('As far as'))
  await new Promise(resolve => setTimeout(resolve, 20))
  assert.deepEqual([turns.length, waiting()], [2, ['Call Ada.', 'Go home.']], 'a stop is a stop')
  characters.begins(seatOf(room, wren), 'native-1', 'woken')
  await until(() => turns.length === 3)
  finish({ text: 'Woken.' })
  await until(() => said(characters, room).includes('Woken.'))
  await new Promise(resolve => setTimeout(resolve, 20))
  assert.deepEqual([turns.length, waiting()], [3, ['Call Ada.', 'Go home.']], 'also when it goes to work by itself after that')
  await characters.close()

  const again = stage(file, { anthropic: () => ({ text: 'done too' }) })
  again.characters.say(room, 'Go on.')
  await until(() => again.turns.length === 3)
  assert.deepEqual(again.turns.map(turn => texts(turn).at(-1)), ['Go on.', 'Call Ada.', 'Go home.'])
  await again.characters.close()
})

test('words that wait for somebody who was stopped are not said because the colleague they had asked came to rest later', async () => {
  const { characters, turns } = stage(newFile(), {
    anthropic: ({ colleagues: [kai], signal }, hands) => new Promise(resolve => {
      hands.ask(kai!.id, 'Is 12 right?').catch(() => {})
      signal.addEventListener('abort', () => resolve({ text: 'As far as' }))
    }),
    openai: ({ signal }) => new Promise(resolve => signal.addEventListener('abort', () => setTimeout(() => resolve({ text: '' }), 20))),
  })
  const { shop, wren, kai, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  const to = [seatOf(room, wren)]
  characters.say(room, 'Announce it.', to)
  await until(() => turns.length === 2)
  characters.sayLater(room, { text: 'Throw the old one away.', to })
  for (const seat of [...to, seatOf(room, kai)]) characters.stop(seat)
  await until(() => said(characters, room).includes('As far as'))
  await new Promise(resolve => setTimeout(resolve, 60))
  assert.deepEqual([turns.length, characters.list('room')[0]!.queue?.map(({ text }) => text)], [2, ['Throw the old one away.']])
  await characters.close()
})

test('what the person chose for somebody in one room wins over the role there, and with another maker everything is told again', async () => {
  const { characters, turns } = stage(newFile(), {
    anthropic(_, hands) { hands.session('native-1'); return { text: 'done' } },
    openai: () => ({ text: 'done too' }),
  })
  const { shop, wren, writer, seatOf } = theShop(characters)
  characters.change('role', writer, { model: 'small' })
  const room = characters.openRoom({ project: shop, seats: [{ companion: wren, choice: { effort: 'low' } }] })
  const seat = seatOf(room, wren)
  for (const choice of [undefined, { model: 'large', effort: 'high' }, { maker: 'openai' }]) {
    if (choice) characters.change('seat', seat, { choice })
    const { length } = said(characters, room)
    characters.say(room, 'Go on.')
    await until(() => said(characters, room).length === length + 2)
  }
  assert.deepEqual(turns.map(({ maker, model, effort, permissions, session }) => [maker, model, effort, permissions, session]), [
    ['anthropic', 'small', 'low', { edit: true }, undefined], ['anthropic', 'large', 'high', { edit: true }, 'native-1'], ['openai', undefined, undefined, undefined, undefined],
  ])
  assert.equal(turns[2]!.lines.length, 5)
  await characters.close()
})

test('a colleague that gives no sign of life loses the question to the person, and one that writes or runs a command does not', async () => {
  let now = 0
  const rings = new Set<() => void>()
  const clock = { now: () => now, wake: (_: number, ring: () => void) => (rings.add(ring), () => rings.delete(ring)) }
  const pass = async (time: number) => {
    now += time
    for (const ring of [...rings]) { rings.delete(ring); ring() }
    await new Promise(resolve => setTimeout(resolve, 20))
  }
  let sign = (_: boolean): void => {}
  const { characters, turns } = stage(newFile(), {
    anthropic: async ({ colleagues: [kai] }, hands) => ({ text: `heard: ${(await hands.ask(kai!.id, 'Is 12 right?')).text}` }),
    openai(turn, hands) { sign = hands.sign; return never(turn) },
  }, { clock })
  const { shop, wren, seatOf } = theShop(characters)
  const room = characters.openRoom({ project: shop })
  characters.say(room, 'Announce it.', [seatOf(room, wren)])
  await until(() => turns.length === 2)

  await pass(SILENCE - 1)
  sign(false)
  await pass(SILENCE - 1)
  sign(true)
  await pass(SILENCE * 3)
  assert.deepEqual(characters.waiting(), [])
  sign(false)
  await pass(SILENCE)
  const [waiting] = characters.waiting()
  assert.deepEqual([waiting!.name, waiting!.text, waiting!.notes[0]!.name], ['Wren', 'Is 12 right?', 'Kai'])
  characters.answer(waiting!.seq, { text: 'It is.' })
  await until(() => said(characters, room).includes('heard: It is.'))
  assert.deepEqual([...new Set(characters.kernel.messages().map(({ kind }) => kind))], ['said', 'question', 'answer'], 'to wait leaves nothing on record')
  await characters.close()
  assert.equal(rings.size, 0)
})

test('a colleague allows a thing once, and only the person allows it for good', async () => {
  const always = { id: 'always', label: 'Always', lasting: true as const }
  const { characters } = stage(newFile(), {
    anthropic: async (_, hands) => ({ text: `chosen: ${(await hands.raise({ ...send, options: [...send.options, always] })).choice}` }),
    openai: () => ({ text: 'Always, I say.', choice: 'always' }),
  })
  const { shop, wren, kai, writer, seatOf } = theShop(characters)
  characters.change('role', writer, { askFirst: kai })
  const room = characters.openRoom({ project: shop })
  characters.say(room, 'Announce it.', [seatOf(room, wren)])
  const waiting = await until(() => characters.waiting()[0])
  assert.equal(waiting.notes[0]!.text, 'Always, I say.')
  characters.answer(waiting.seq, { choice: 'always' })
  await until(() => said(characters, room).includes('chosen: always'))
  await characters.close()
})

test('closed in the middle of a turn, it is resumed and nothing is told as failed', async () => {
  const file = newFile()
  const before = stage(file, { anthropic: (turn, hands) => (hands.session('native-1'), never(turn)) })
  const { shop, wren } = theShop(before.characters)
  const room = before.characters.openRoom({ project: shop, seats: [{ companion: wren }] })
  before.characters.say(room, 'Announce it.')
  await until(() => before.turns.length)
  before.characters.say(room, 'In blue.')
  await before.characters.close()

  const { characters, turns } = stage(file, { anthropic: () => ({ text: 'done' }) })
  await until(() => said(characters, room).length === 3)
  assert.deepEqual([said(characters, room), turns[0]!.resumed], [['Announce it.', 'In blue.', 'done'], true])
  assert.deepEqual([texts(turns[0]!), texts({ lines: turns[0]!.unheard! })], [['Announce it.', 'In blue.'], ['In blue.']])
  await characters.close()
})
