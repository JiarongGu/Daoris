// Companions at work in a room, on agents of different makers, as a window would have them: over the host's own input and output.
import assert from 'node:assert/strict'
import { join } from 'node:path'
import { describe, test, type TestContext } from 'node:test'
import { lines, openHost, place, until } from './host.ts'

const env = (at: (...path: string[]) => string) => ({
  STAND_IN_SCRIPT: join(import.meta.dirname, 'notice.mjs'),
  STAND_IN_LOG: at('log.jsonl')
})

/** Wren and Kai, a role for each maker, and a dinner: a project with no folder. */
async function house(t: TestContext, name: string) {
  const at = place(`rooms-${name}`)
  const open = () => openHost(t, at, env(at), '--allow-net')
  const host = await open()
  const add = async (is: string, what: object): Promise<number> => (await host.call(`${is}.add`, what)).id
  const wren = await add('companion', { name: 'Wren', nature: 'Few words.' })
  const kai = await add('companion', { name: 'Kai', nature: 'Counts twice.' })
  const role = (maker: string, more: object = {}) => add('role', { name: `writes with ${maker}`, work: 'Write what the house is told.', maker, ...more })
  const dinner = await add('project', { name: 'dinner', rules: 'It is for the whole house.' })
  return { at, open, host, wren, kai, role, dinner, log: () => lines(at('log.jsonl')) }
}

type Host = Awaited<ReturnType<typeof openHost>>
const seatOf = (seats: { id: number; name: string }[], name: string) => seats.find((seat) => seat.name === name)!.id
const said = async (host: Host, room: number, text: RegExp) => {
  for (;;) {
    const found = (await host.call('room.read', { room })).said.find((one: any) => text.test(one.text))
    if (found) return found
    await new Promise((next) => setTimeout(next, 50))
  }
}

test('two makers write and check a notice, a step is asked about, and a killed host takes it up again', { timeout: 60_000 }, async (t) => {
  const { open, host: first, wren, kai, role, dinner, log, at } = await house(t, 'notice')
  const checks = await role('codex')
  const writes = await role('claude', { askFirst: kai })
  const { id: room, seats } = await first.call('room.open', { project: dinner, seats: [{ companion: wren, role: writes }, { companion: kai, role: checks }] })
  await first.call('room.say', { room, text: 'Write a notice for the dinner. Put it up.', to: [seatOf(seats, 'Wren')] })

  const asked = () => first.notices.findLast(({ method, params }) => method === 'person.waiting' && params.waiting.length)?.params.waiting[0]
  const waiting = await until('the question to reach the person', asked)
  assert.deepEqual([waiting.name, waiting.detail.command, waiting.detail.mayChange], ['Wren', 'put-up notice.txt', true])
  assert.match(waiting.notes[0].text, /rather leave it to them/)
  assert.equal(log().find((one) => one.asked).asked, 'Yes, the 3rd.')
  await first.kill()

  const second = await open()
  const [still] = (await second.call('person.waiting')).waiting
  assert.equal(still.seq, waiting.seq)
  const deny = still.options.find(({ label }: any) => label === 'Deny').id
  await second.call('person.answer', { question: still.seq, choice: deny })
  assert.equal((await said(second, room, /not up/)).text, 'Dinner on Saturday the 3rd. It is not up.')
  await second.call('room.say', { room, text: 'Check it, Kai.', to: [seatOf(seats, 'Kai')] })
  assert.equal((await said(second, room, /Checked/)).text, 'Checked: the day is right.')

  assert.ok(!log().some((one) => one.ran), 'what was refused is not done')
  assert.equal(log().filter((one) => one.asked).length, 1, 'Kai is asked once')
  assert.deepEqual((await second.call('person.waiting')).waiting, [], 'and so is the person')
  assert.ok(second.notices.some(({ method, params }) => method === 'room.writing' && params.room === room))
  await second.close()
  assert.deepEqual(lines(at('watch.jsonl')).flatMap((line) => line.refused ?? []), [])
})

test('a convention told to one maker\'s agent is used by the next one\'s, and after a correction only the new one is', { timeout: 60_000 }, async (t) => {
  const { host, wren, role, dinner, log } = await house(t, 'convention')
  const matter = async (maker: string) => (await host.call('room.open', { project: dinner, seats: [{ companion: wren, role: await role(maker) }] })).id
  const first = await matter('claude')
  await host.call('room.say', { room: first, text: 'From now on, dates in full.' })
  await said(host, first, /I will/)

  const second = await matter('grok')
  await host.call('room.say', { room: second, text: 'Write a notice for the dinner.' })
  await said(host, second, /Dinner on Saturday, 3 January 2026/)
  await host.call('room.say', { room: second, text: 'No, dates short after all.' })
  await said(host, second, /I will/)
  assert.match(log().filter((one) => one.remember)[1].remember, /Not kept yet.*\n\[\d+\] Write dates in full/)

  const third = await matter('codex')
  await host.call('room.say', { room: third, text: 'Write a notice for the dinner.' })
  await said(host, third, /Dinner on Sat 3 Jan/)

  const { memories } = await host.call('memory.history', { project: dinner })
  const [before, now] = memories
  assert.deepEqual([before.text, before.heardFrom, before.by, before.replacedBy], ['Write dates in full.', 'the person', 'Wren', now.id])
  assert.deepEqual([now.text, now.until], ['Write dates short.', undefined])
  await host.close()
})

describe('in the middle of a turn', { concurrency: true, timeout: 60_000 }, () => {
  for (const killed of [false, true]) test(`words said while an agent waits for leave are answered besides${killed ? ', also by a host killed before they reached it' : ''}`, async (t) => {
    const { open, host: first, wren, kai, role, log } = await house(t, `besides-${killed}`)
    const writes = await role('claude')
    const { id: room, seats } = await first.call('room.open', { seats: [{ companion: wren, role: writes }, { companion: kai, role: writes }] })
    const to = [seatOf(seats, 'Wren')]
    await first.call('room.say', { room, text: 'Write a notice for the dinner. Put it up.', to })
    await until('the question', () => first.notices.some(({ method }) => method === 'person.waiting'))
    await first.call('room.say', { room, text: 'Check it.', to })
    const { seats: now } = await first.call('room.read', { room })
    for (let waits; !waits?.length; ) waits = (await first.call('agentSession.history', { sessionId: now[0].session })).queuedMessages
    if (killed) await first.kill()
    const host = killed ? await open() : first
    const [{ seq: question, options }] = (await host.call('person.waiting')).waiting
    await host.call('person.answer', { question, choice: options.find(({ label }: any) => label === 'Deny').id })
    assert.equal((await said(host, room, /Checked/)).text, 'Dinner on Saturday the 3rd. It is not up.\n\nChecked: I have not seen it.')
    assert.equal(log().filter(({ heard }) => heard?.endsWith('Check it.')).length, 1)
    await host.close()
  })

  for (const agent of ['grok', 'opencode', 'codex', 'claude']) test(`${agent}: the person's words get in, and stopping it stops nobody else`, async (t) => {
    const { host, wren, kai, role, log } = await house(t, `middle-${agent}`)
    const own = await role(agent)
    const { id: room, seats } = await host.call('room.open', { seats: [{ companion: wren, role: own }, { companion: kai, role: own }] })
    await host.call('room.say', { room, text: 'Take your time.' })
    await until('both to be at it', () => log().length === 2)
    await host.call('room.say', { room, text: 'Check it.', to: [seatOf(seats, 'Wren')] })
    await until('Wren to hear more', () => log().length === 3)
    assert.match(log()[2].heard, /^the person \(to Wren\): Check it\.$/)
    const told = () => host.notices.filter(({ method }) => method === 'room.said').map(({ params }) => params.message)
    assert.ok(!told().some(({ text }) => text === 'Thinking'), 'its turn was not over yet')
    // A window that looks on hears of it, and the room goes on hearing.
    const { seats: now } = await host.call('room.read', { room })
    await host.call('agentSession.subscribe', { sessionId: now.find((seat: any) => seat.name === 'Kai').session })
    await until('the window to see it', () => host.streamed.includes('Thinking'))
    await host.call('room.stop', { seat: seatOf(seats, 'Kai') })
    const { from, text } = await until('Kai to have stopped', () => told().find(({ stopped }) => stopped))
    assert.deepEqual([from, text], [seatOf(seats, 'Kai'), 'Thinking'])
    await host.close()
    assert.equal(told().filter(({ stopped, failed }) => stopped || failed).length, 1)
  })
})
