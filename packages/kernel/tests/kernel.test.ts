import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { DatabaseSync } from 'node:sqlite'
import { after, test } from 'node:test'
import { openKernel, PUBLIC, RefusedError, type Clock, type Gate, type Kernel } from '@daoris/kernel'

const scratch = resolve(import.meta.dirname, '../../../_fixtures/kernel-tests')
mkdirSync(scratch, { recursive: true })
const folder = mkdtempSync(join(scratch, 'run-'))
after(() => rmSync(folder, { recursive: true }))

const open: Gate = { mayRead: () => true, maySend: () => true, whoAnswers: () => undefined }
let files = 0
const newFile = (): string => join(folder, `${++files}.db`)
const start = (gate: Partial<Gate> = {}, file = newFile(), clock?: Clock): Kernel => openKernel({ file, gate: { ...open, ...gate }, clock })

const waiting = Symbol('waiting')
const soon = <T>(promise: Promise<T>): Promise<T | typeof waiting> =>
  Promise.race([promise, new Promise<typeof waiting>(resolve => setTimeout(resolve, 20, waiting))])

test('what is about somebody they alone read, and what is public whoever subscribes reads', async () => {
  const kernel = start()
  const [a, b, patrol] = [kernel.register({}), kernel.register({}), kernel.register({})]
  patrol.subscribe(PUBLIC)
  const toB = a.publish({ kind: 'word', about: b.id, body: 'for b' })
  const toAll = a.publish({ kind: 'news', body: 'for anyone' })

  assert.equal((await b.next()).seq, toB.seq)
  assert.equal((await patrol.next()).seq, toAll.seq)
  assert.equal(await soon(b.next()), waiting)
  assert.equal(await soon(patrol.next()), waiting)
  kernel.close()
})

test('a reader that waits is woken by what comes, and not by what it said itself', async () => {
  const kernel = start()
  const [a, b, place] = [kernel.register({}), kernel.register({}), kernel.register({})]
  a.subscribe(place.id)
  b.subscribe(place.id)
  const heard = a.next()
  a.publish({ kind: 'word', about: place.id, body: 'my own' })
  assert.equal(await soon(heard), waiting)
  b.publish({ kind: 'word', about: place.id, body: 'yours' })
  assert.equal((await heard).body, 'yours')
  assert.deepEqual(kernel.readersOf(place.id).map(one => one.id), [a.id, b.id, place.id])
  kernel.close()
})

test('after a restart a reader goes on from its last commit', async () => {
  const file = newFile()
  const before = start({}, file)
  const [a, b] = [before.register({ name: 'a' }), before.register({ name: 'b' })]
  for (const body of ['dealt with', 'only read', 'unread']) a.publish({ kind: 'word', about: b.id, body })
  const [first, second] = [await b.next(), await b.next()]
  assert.deepEqual([first.body, second.body], ['dealt with', 'only read'])
  b.commit(first)
  assert.throws(() => start({}, file), /locked/)
  before.close()

  const kernel = start({}, file)
  const again = kernel.consumer(kernel.find({ name: 'b' })[0]!.id)
  assert.deepEqual([(await again.next()).body, (await again.next()).body], ['only read', 'unread'])
  assert.equal(await soon(again.next()), waiting)
  kernel.close()
})

test('the gate says who answers, a question can be passed on, and it ends once', async () => {
  const kernel = start({ whoAnswers: (_, __, asked) => [2, 3].find(id => !asked.includes(id)), mayRead: reader => reader.id === 3 })
  const [asker, first, second, other] = [kernel.register({}), kernel.register({}), kernel.register({}), kernel.register({})]
  const question = asker.ask({ kind: 'may I', body: 'delete it' })
  const answer = asker.ended(question.seq)

  assert.equal((await first.next()).asks, question.seq)
  assert.equal(await soon(second.next()), waiting)
  assert.throws(() => other.answer(question.seq, 'yes'), RefusedError)
  first.pass(question.seq, 'not mine to say')
  assert.deepEqual(kernel.questions({ to: second.id, open: true }).map(one => one.put.at(-1)!.body), ['not mine to say'])
  assert.throws(() => first.pass(question.seq), /nobody else/)

  second.answer(question.seq, 'yes')
  assert.equal((await answer).body, 'yes')
  assert.throws(() => first.answer(question.seq, 'no'), /has ended/)
  assert.deepEqual(kernel.questions({ open: true }), [])
  kernel.close()
})

test('what the gate refuses reaches nobody and stays on record', async () => {
  const kernel = start({ maySend: (_, draft) => draft.kind !== 'order', mayRead: (reader, topic) => reader.id === topic?.id })
  const [a, b] = [kernel.register({}), kernel.register({})]
  assert.throws(() => a.publish({ kind: 'order', about: b.id, body: 'do it' }), RefusedError)
  assert.throws(() => a.subscribe(b.id), RefusedError)
  assert.equal(await soon(b.next()), waiting)
  assert.deepEqual(kernel.messages(b.id).map(({ kind, refused }) => [kind, refused]),
    [['order', '1 may not send order about 2'], ['subscribe', '1 may not read 2']])
  kernel.close()
})

test('a result and the end of the work it came from are written together or not at all', async () => {
  const file = newFile()
  const before = start({}, file)
  const [a, b] = [before.register({}), before.register({})]
  a.publish({ kind: 'work', about: b.id })
  const work = await b.next()
  assert.throws(() => before.atomically(() => {
    b.publish({ kind: 'result', about: a.id })
    b.commit(work)
    throw new Error('the power went')
  }), /power/)
  assert.throws(() => before.atomically(() => {
    b.subscribe(before.register({}).id)
    throw new Error('the power went')
  }), /power/)
  const place = before.register({ is: 'place' })
  b.subscribe(place.id)
  before.close()

  const kernel = start({}, file)
  assert.equal((await kernel.consumer(b.id).next()).seq, work.seq)
  assert.deepEqual(kernel.messages(a.id), [])
  assert.deepEqual(kernel.readersOf(place.id).map(one => one.id), [b.id, place.id])
  assert.ok(kernel.register({}).id > place.id)
  kernel.close()
})

test('the same key from the same sender is one message, also after a restart', () => {
  const file = newFile()
  const before = start({}, file)
  const [a, b] = [before.register({}), before.register({})]
  const first = a.publish({ kind: 'word', about: b.id, key: 'k' })
  assert.equal(a.publish({ kind: 'word', about: b.id, key: 'k' }).seq, first.seq)
  assert.notEqual(b.publish({ kind: 'word', about: a.id, key: 'k' }).seq, first.seq)
  before.close()
  const kernel = start({}, file)
  assert.equal(kernel.consumer(a.id).publish({ kind: 'word', about: b.id, key: 'k' }).seq, first.seq)
  kernel.close()
})

test('a timer rings when it is due, also when it fell due while the kernel was closed', async () => {
  let now = 1000
  const rings = new Set<() => void>()
  const clock: Clock = { now: () => now, wake: (_, ring) => (rings.add(ring), () => rings.delete(ring)) }
  const ringAll = (): void => [...rings].forEach(ring => { rings.delete(ring); ring() })

  const file = newFile()
  const before = start({}, file, clock)
  const a = before.register({})
  a.later(2000, { kind: 'reminder', about: a.id, body: 'first' })
  a.later(3000, { kind: 'reminder', about: a.id, body: 'second' })
  ringAll()
  assert.equal(await soon(a.next()), waiting)
  now = 2000
  before.close()

  const kernel = start({}, file, clock)
  ringAll()
  const rung = await kernel.consumer(a.id).next()
  assert.deepEqual([rung.body, rung.at], ['first', 2000])
  assert.equal(kernel.messages(a.id).length, 1)
  kernel.close()
})

test('an identity is told by what it is, and the record keeps what it was', () => {
  const file = newFile()
  const kernel = start({}, file)
  const { id } = kernel.register({ is: 'thing', name: 'old' })
  kernel.describe(id, { name: 'new' })
  assert.deepEqual(kernel.find({ is: 'thing' }), [{ id, attributes: { is: 'thing', name: 'new' } }])
  kernel.close()

  const record = new DatabaseSync(file)
  assert.deepEqual(record.prepare('SELECT attributes FROM identities').all().map(row => JSON.parse(row.attributes as string).name), ['old', 'new'])
  assert.throws(() => record.exec('DELETE FROM identities'), /append-only/)
  record.close()
})
