// Companions at work in a room, on agents of different makers, as a window would have them: over the host's own input and output.
import assert from 'node:assert/strict'
import { rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, test, type TestContext } from 'node:test'
import { addAccount, limit, lines, openHost, place, saved, until, type Limits } from './host.ts'

const env = (at: (...path: string[]) => string) => ({
  STAND_IN_SCRIPT: join(import.meta.dirname, 'notice.mjs'),
  STAND_IN_LOG: at('log.jsonl'),
  STAND_IN_BROKEN: at('broken'),
  STAND_IN_PERSON: at('person.txt'),
  STAND_IN_LIMITS: at('limits.json'),
  STAND_IN_GO: at('go')
})

/** Wren and Kai, a role for each maker, and a dinner: a project with no folder. */
async function house(t: TestContext, name: string) {
  const at = place(`rooms-${name}`)
  limit(at, {})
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
  const isFollowed = ({ method, params }: { method: string; params: any }) => method === 'room.changed' && params.seats.some(({ session, since }: any) => session && since)
  assert.ok(host.notices.some(isFollowed), 'a window can follow the work while it is under way')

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

test('an agent that did not start knows who it is once it does, and all that was said', { timeout: 60_000 }, async (t) => {
  const { at, host, wren, role, log } = await house(t, 'broken')
  writeFileSync(at('broken'), '')
  const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('codex') }] })
  await host.call('room.say', { room, text: 'Write a notice for the dinner.' })
  await until('the failure', () => host.notices.find(({ params }) => params.message?.failed))
  rmSync(at('broken'))
  await host.call('room.say', { room, text: 'It is installed now.' })
  await said(host, room, /Dinner on Saturday/)
  assert.match(log()[0].heard, /Who you are: Wren[^]*Write a notice for the dinner\.[^]*It is installed now\.$/)
  await host.close()
})

test('one of a room that the person speaks to first after a restart has the room\'s tools', { timeout: 60_000 }, async (t) => {
  const { open, host: first, wren, role, log } = await house(t, 'spoken-to')
  const { id: room } = await first.call('room.open', { seats: [{ companion: wren, role: await role('codex') }] })
  await first.call('room.say', { room, text: 'Write a notice for the dinner.' })
  await said(first, room, /Dinner on Saturday/)
  await first.close()

  const second = await open()
  const { seats } = await second.call('room.read', { room })
  await second.call('agentSession.send', { sessionId: seats[0].session, text: 'What day is the dinner?' })
  await until('it to hear that', () => log().length === 2)
  assert.deepEqual(log()[1].tools, ['daoris'])
  await second.call('room.say', { room, text: 'I like dates in full.' })
  await said(second, room, /I will/)
  await second.close()
})

test('a role names its model, and with another one everything is told to a new conversation', { timeout: 60_000 }, async (t) => {
  const { host, wren, role, log } = await house(t, 'model')
  const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('codex', { model: 'mini' }) }] })
  const session = async () => (await host.call('room.read', { room })).seats[0].session
  await host.call('room.say', { room, text: 'Write a notice for the dinner.' })
  await said(host, room, /Dinner on Saturday/)
  const before = await session()

  const [{ id }] = (await host.call('cast.list')).roles
  await assert.rejects(host.call('role.change', { id, model: 'minni' }), /codex has no model "minni", only stand-in, mini/)
  await host.call('role.change', { id, model: 'stand-in' })
  await host.call('room.say', { room, text: 'Check it.' })
  await said(host, room, /Checked/)
  assert.notEqual(await session(), before)
  assert.deepEqual(log().map(({ model }) => model), ['mini', 'stand-in'])
  assert.match(log()[1].heard, /Who you are: Wren[^]*Write a notice for the dinner\.[^]*Dinner on Saturday the 3rd\.[^]*Check it\.$/)
  await host.close()
})

for (const maker of ['claude', 'codex']) test(`what the person chooses for one room holds there from ${maker}'s next turn, in the same conversation, and a picture is shown to it`, { timeout: 60_000 }, async (t) => {
  const { host, wren, role, log } = await house(t, `choice-${maker}`)
  const does = await role(maker)
  const { id: room, seats: [{ id: seat }] } = await host.call('room.open', { seats: [{ companion: wren, role: does, choice: { effort: 'low' } }] })
  const now = async () => (await host.call('cast.list')).rooms[0]
  await host.call('room.say', { room, text: 'Write a notice for the dinner.' })
  await said(host, room, /Dinner on Saturday/)
  const { seats: [{ session }] } = await now()
  await until('the title', () => host.notices.some(({ method, params }) => method === 'room.changed' && params.title === 'About Write a notice'))

  await assert.rejects(host.call('room.choose', { seat, model: 'minni' }), /has no model "minni"/)
  await host.call('room.choose', { seat, model: 'mini', effort: 'high', permissions: 'full-access' })
  const files = [(await host.call('file.keep', { name: 'table.png', base64: Buffer.from('not much of a picture').toString('base64') })).path, (await host.call('file.keep', { name: 'guests.txt', base64: '' })).path]
  await host.call('room.say', { room, text: 'Check it.', files })
  assert.deepEqual((await said(host, room, /Check it/)).files, files)
  await said(host, room, /Checked/)
  assert.deepEqual(log().map(({ model, effort, pictures }) => [model, effort, pictures]), [['stand-in', 'low', 0], ['mini', 'high', 1]])
  assert.ok(log()[1].heard.endsWith(`Check it.\n[Shown with this: table.png]\n[A file that came with this: ${files[1]}]`))
  const { seats: [after] } = await now()
  assert.deepEqual([after.session, after.choice], [session, { model: 'mini', effort: 'high', permissions: 'full-access' }])
  const { model, effort, permission } = await host.call('agentSession.options', { sessionId: session })
  assert.deepEqual([model, effort, permission], ['mini', 'high', 'full-access'])

  // Given to another maker, and back to this one with no word on it: neither is left with what was allowed before.
  const may = async () => (await host.call('agentSession.options', { sessionId: session })).permission
  await host.call('room.choose', { seat, maker: maker === 'claude' ? 'codex' : 'claude' })
  assert.equal(await may(), 'ask')
  for (const choice of [{ permissions: 'full-access' }, { model: 'mini' }]) await host.call('room.choose', { seat, ...choice })
  assert.equal(await may(), 'ask')
  await host.close()
})

test('words that are to wait are said once the agent is done, and what it left running is told of until it is stopped', { timeout: 60_000 }, async (t) => {
  const { host, wren, role, log } = await house(t, 'later')
  const { id: room, seats: [{ id: seat }] } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
  const changed = () => host.notices.findLast(({ method }) => method === 'room.changed')?.params
  await host.call('room.say', { room, text: 'Take your time.' })
  await until('the agent to be at it', () => log().length === 1)
  for (const text of ['In blue.', 'Keep the oven on.']) await host.call('room.say', { room, text, later: true })
  const [{ id }] = changed().queue
  assert.equal((await host.call('room.takeBack', { room, id })).was.text, 'In blue.')
  await host.call('room.stop', { seat })
  await until('it to have stopped', () => host.notices.find(({ params }) => params.message?.stopped))
  assert.deepEqual([changed().queue.length, log().length], [1, 1])

  const { session } = changed().seats[0]
  await host.call('agentSession.subscribe', { sessionId: session })
  await host.call('room.sayNow', { room, id: changed().queue[0].id })
  await said(host, room, /It is on/)
  assert.deepEqual(changed().queue, [])
  const beside = () => host.beside.get(session)?.children?.map(({ kind, description, state, stoppable }: any) => ({ kind, description, state, stoppable }))
  await until('the command to be told of', () => beside()?.length)
  assert.deepEqual(beside(), [{ kind: 'command', description: 'oven --watch', state: 'working', stoppable: true }])
  await host.call('agentSession.stopTask', { sessionId: session, taskId: host.beside.get(session).children[0].providerId })
  await until('the command to be gone', () => !beside()?.length)
  await host.close()
})

test('an agent that goes on by itself is at work as if called on: it is seen, asks for leave, is taken up again after the host was killed, and what it says is heard', { timeout: 60_000 }, async (t) => {
  const { open, host: first, wren, kai, role, log } = await house(t, 'wakes')
  const { id: room, seats } = await first.call('room.open', { seats: [{ companion: wren, role: await role('claude', { askFirst: kai }) }, { companion: kai, role: await role('codex') }] })
  await first.call('room.say', { room, text: 'Heat the oven.', to: [seatOf(seats, 'Wren')] })
  await said(first, room, /It is on/)
  const asked = () => first.notices.findLast(({ method, params }) => method === 'person.waiting' && params.waiting.length)?.params.waiting[0]
  const { seq, detail, notes } = await until('leave to be asked for', asked)
  assert.deepEqual([detail.command, notes.length], ['ring the-bell', 1])
  assert.ok((await first.call('room.read', { room })).seats[0].since, 'it is at work')
  await first.kill()

  const second = await open()
  const [{ options }] = (await second.call('person.waiting')).waiting
  await second.call('person.answer', { question: seq, choice: options.find(({ label }: any) => label === 'Allow').id })
  await said(second, room, /^It is hot\.$/)
  assert.deepEqual((await second.call('room.read', { room })).said.map(({ text }: any) => text), ['Heat the oven.', 'It is on.', 'It is hot.'])
  assert.match(log().at(-1).heard, /in the middle of what you were doing by yourself/)
  await second.call('room.say', { room, text: 'Check it.', to: [seatOf(seats, 'Kai')] })
  await said(second, room, /Checked/)
  assert.match(log().at(-1).heard, /Wren: It is hot\./)
  await second.close()
})

test('what the person says to an agent that has gone on by itself gets in, and both are answered once', { timeout: 60_000 }, async (t) => {
  const { host, wren, role } = await house(t, 'wakes-spoken')
  const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
  await host.call('room.say', { room, text: 'Heat the oven.' })
  const [{ seq, options }] = (await until('leave to be asked for', () => host.notices.find(({ method, params }) => method === 'person.waiting' && params.waiting.length))).params.waiting
  await host.call('room.say', { room, text: 'Check it.' })
  await host.call('person.answer', { question: seq, choice: options.find(({ label }: any) => label === 'Deny').id })
  await said(host, room, /Checked/)
  assert.deepEqual((await host.call('room.read', { room })).said.map(({ text }: any) => text), ['Heat the oven.', 'It is on.', 'Check it.', 'It is hot. I did not ring.', 'Checked: I have not seen it.'])
  await host.close()
})

describe('an agent that goes on by itself', { concurrency: true, timeout: 60_000 }, () => {
  const waiting = (host: Host) => until('leave to be asked for', () => host.notices.findLast(({ method, params }) => method === 'person.waiting' && params.waiting.length)?.params.waiting[0])
  const allow = async (host: Host, { seq, options }: any) => host.call('person.answer', { question: seq, choice: options.find(({ label }: any) => label === 'Allow').id })
  const texts = async (host: Host, room: number) => (await host.call('room.read', { room })).said.map(({ text }: any) => text)

  test('does so as who it was, though the seat is given to another maker, who takes over with the next words', async (t) => {
    const { host, wren, role, log } = await house(t, 'wakes-former')
    const { id: room, seats: [{ id: seat }] } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
    await host.call('room.say', { room, text: 'Heat the oven.' })
    await said(host, room, /It is on/)
    const { session } = (await host.call('room.read', { room })).seats[0]
    await host.call('room.choose', { seat, maker: 'codex', permissions: 'full-access' })
    const leave = await waiting(host)
    assert.equal((await host.call('agentSession.options', { sessionId: session })).permission, 'ask', 'what the next is let do is not for it')
    await host.call('room.say', { room, text: 'Check it.' })
    await allow(host, leave)
    await said(host, room, /Checked/)
    assert.deepEqual(await texts(host, room), ['Heat the oven.', 'It is on.', 'Check it.', 'It is hot.', 'Checked: I have not seen it.'])
    assert.equal(log().at(-1).agent, 'codex')
    assert.match(log().at(-1).heard, /Wren: It is hot\.\n\nthe person: Check it\.$/)
    await host.close()
  })

  test('is ended, with what it left running, as the person speaks to whoever has its seat by then, and the room is told', async (t) => {
    const { host, wren, role, log } = await house(t, 'wakes-ended')
    const { id: room, seats: [{ id: seat }] } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
    await host.call('room.say', { room, text: 'Keep the oven on.' })
    await said(host, room, /It is on/)
    const { session } = (await host.call('room.read', { room })).seats[0]
    await host.call('agentSession.subscribe', { sessionId: session })
    const going = () => (host.beside.get(session)?.children ?? []).filter(({ settledAt }: any) => settledAt === undefined).length
    await until('it to be seen running', going)
    await host.call('room.choose', { seat, maker: 'codex' })
    assert.equal(going(), 1, 'not before the person speaks')
    await host.call('room.say', { room, text: 'Check it.' })
    await said(host, room, /Checked/)
    assert.deepEqual((await host.call('room.read', { room })).said.map(({ text, ended }: any) => ended ?? text), ['Keep the oven on.', 'It is on.', 'Check it.', ['oven --watch'], 'Checked: I have not seen it.'])
    assert.equal(going(), 0)
    assert.match(log().at(-1).heard, /took over: oven --watch\)\n\nthe person: Check it\.$/)
    await host.close()
  })

  test('is heard to the end where it stops for a while in the middle of its words', async (t) => {
    const { host, wren, role } = await house(t, 'wakes-in-two')
    const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
    await host.call('room.say', { room, text: 'Drop the plate.' })
    await said(host, room, /is swept/)
    assert.deepEqual(await texts(host, room), ['Drop the plate.', 'It fell.', 'Half of it', 'is swept.'])
    await host.close()
  })

  test('after a turn that failed is at work all the same, and takes words again after that', async (t) => {
    const { host, wren, role } = await house(t, 'wakes-failed')
    const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
    await host.call('room.say', { room, text: 'Burn the pie.' })
    const leave = await waiting(host)
    await host.call('room.say', { room, text: 'Check it.' })
    await allow(host, leave)
    await said(host, room, /Checked/)
    assert.deepEqual(await texts(host, room), ['Burn the pie.', 'The oven is out of reach.', 'Check it.', 'It is hot.', 'Checked: I have not seen it.'])
    await host.close()
  })

  test('tells the room of it, and a colleague who asks before it has said a word only what they asked', async (t) => {
    const { at, host, wren, kai, role } = await house(t, 'wakes-asked')
    const { id: room, seats } = await host.call('room.open', { seats: [{ companion: wren, role: await role('codex') }, { companion: kai, role: await role('claude') }] })
    await host.call('room.say', { room, text: 'Warm the oven.', to: [seatOf(seats, 'Kai')] })
    await said(host, room, /It is on/)
    const kais = () => host.notices.findLast(({ method }) => method === 'room.changed')!.params.seats.find(({ name }: any) => name === 'Kai')
    await until('it to be seen at work again', () => kais().since)
    await host.call('room.say', { room, text: 'Who brings a dish?', to: [seatOf(seats, 'Wren')] })
    while (!(await host.call('room.read', { room })).asked.length) await new Promise((next) => setTimeout(next, 50))
    writeFileSync(at('go'), '')
    await said(host, room, /At six/)
    assert.deepEqual(await texts(host, room), ['Warm the oven.', 'It is on.', 'Who brings a dish?', 'It is warm.', 'At six. Everybody brings a dish.'])
    await host.close()
  })
})

for (const [begin, note] of [['Keep the oven on.', ''], ['Light the oven.', 'It went out.\n\n']] as const) test(`words said just as an agent takes note by itself of what a restart cut off are answered in the room, once, ${note ? 'with what it says of it' : 'and the note is not heard of'}`, { timeout: 60_000 }, async (t) => {
  const { open, host: first, wren, role } = await house(t, `notes-${note.length}`)
  const { id: room, seats: [{ id: seat }] } = await first.call('room.open', { seats: [{ companion: wren, role: await role('claude') }] })
  await first.call('room.say', { room, text: begin })
  const { text: done } = await said(first, room, /^It is (on|lit)/)
  await first.close()

  const second = await open()
  await second.call('room.say', { room, text: 'What day is the dinner?' })
  await until('it to be done', () => second.notices.findLast(({ method }) => method === 'room.said')?.params.message.from === seat)
  await new Promise((next) => setTimeout(next, 500))
  assert.deepEqual((await second.call('room.read', { room })).said.map(({ text }: any) => text), [begin, done, 'What day is the dinner?', `${note}Dinner on Saturday the 3rd.`])
  await second.close()
})

describe('an account used up in the middle of a turn', { concurrency: true, timeout: 100_000 }, () => {
  const ONE = 'one@example.invalid'
  const TWO = 'two@example.invalid'
  const HOUR = 3_600_000
  /** Wren in a room, with these accounts of the maker's, told to write a notice. */
  async function begin(t: TestContext, name: string, agent: string, limits: () => Limits) {
    const rig = await house(t, `${name}-${agent}`)
    const until = limits()
    for (const email of Object.keys(until)) await addAccount(rig.host, rig.at, agent, email)
    limit(rig.at, limits())
    const role = await rig.role(agent)
    const { id: room, seats } = await rig.host.call('room.open', { seats: [{ companion: rig.wren, role }] })
    await rig.host.call('room.say', { room, text: 'Write a notice for the dinner.' })
    return { ...rig, wrens: role, room, seat: seats[0].id }
  }
  const waits = (host: Host) => host.notices.findLast(({ method }) => method === 'room.waits')?.params.waits
  const failures = (host: Host) => host.notices.filter(({ params }) => params.message?.failed)
  const seconds = (at: number) => Math.ceil(at / 1000) * 1000

  for (const agent of ['claude', 'codex']) test(`${agent}: the next one that is signed in goes on, and the room hears one answer`, async (t) => {
    const { host, room, log } = await begin(t, 'next', agent, () => ({ [ONE]: Date.now() + HOUR, [TWO]: 'signed out', 'three@example.invalid': 0 }))
    assert.equal((await said(host, room, /Dinner/)).text, 'Let me see.\n\nDinner on Saturday the 3rd.')
    assert.deepEqual(failures(host), [])
    assert.equal(log().filter(({ heard }) => /Write a notice/.test(heard)).length, 1)
    await host.close()
  })

  for (const agent of ['claude', 'codex']) test(`${agent}: with none that is signed in, the room says as whom to sign in, and goes on when told to`, async (t) => {
    const { at, host, room } = await begin(t, 'nobody', agent, () => ({ [ONE]: Date.now() + HOUR, [TWO]: 'signed out' }))
    const failed = await until('it to be said', () => failures(host)[0], 25_000)
    assert.match(failed.params.message.text, /^Sign in to two@example\.invalid again: The agent is not signed in/)
    limit(at, {})
    const { accounts } = (await host.call('accounts.list')).find((maker: any) => maker.agent === agent)
    writeFileSync(at('person.txt'), TWO)
    await host.call('accounts.signIn', { agent, accountId: accounts.find(({ email }: any) => email === TWO).accountId })
    await host.call('room.say', { room, text: 'Go on.' })
    await said(host, room, /Dinner on Saturday/)
    assert.equal(failures(host).length, 1)
    await host.close()
  })

  test('with another maker after a restart, the one before does not go on once there is room', async (t) => {
    const { open, host: first, room, wrens } = await begin(t, 'former', 'codex', () => ({ [ONE]: Date.now() + HOUR }))
    await until('it to wait', () => waits(first))
    const [{ session: former }] = (await first.call('room.read', { room })).seats
    await first.call('role.change', { id: wrens, maker: 'grok' })
    await first.close()

    const second = await open()
    await said(second, room, /Dinner on Saturday/)
    const state = () => second.statuses.findLast(({ sessionId }) => sessionId === former)?.usageLimitContinue?.state
    await until('Orca to let it be', () => state() === 'cancelled')
    await second.close()
  })

  // Orca does not go on with a turn once something was said after it. The words are on their way as the limit ends it. They reach the
  // agent on the account that ran out, or on the next, which may have gone on with the first thing by then.
  for (const agent of ['claude', 'codex']) test(`${agent}: used up just as the person speaks, it is not told as a failure`, async (t) => {
    const { at, host, wren, kai, role, dinner, log } = await house(t, `speaks-${agent}`)
    for (const email of [ONE, TWO]) await addAccount(host, at, agent, email)
    const { id: room, seats } = await host.call('room.open', { project: dinner, seats: [{ companion: wren, role: await role(agent) }, { companion: kai, role: await role('grok') }] })
    const say = (text: string) => host.call('room.say', { room, text, to: [seatOf(seats, 'Wren')] })
    const heard = (what: RegExp) => log().filter((one) => what.test(one.heard)).length
    await say('Ask Kai when we eat, and remember where.')
    await until('Kai to be asked', () => heard(/Wren asks you/))
    limit(at, { [ONE]: Date.now() + HOUR })
    await say('Everybody brings a dish.')
    // On the next it asks Kai again, who has kept it waiting until now.
    await until('it to be cut off', () => log().some(({ both }) => both))
    writeFileSync(at('go'), '')
    await until('it to hear them', () => heard(/brings a dish\.$/))
    await said(host, room, /Dinner on Saturday|At six\. Everybody brings a dish/)
    assert.deepEqual(failures(host), [])
    assert.deepEqual([heard(/brings a dish\.$/), heard(/Wren asks you/)], [1, 1])
    await host.close()
  })

  for (const agent of ['claude', 'codex']) test(`${agent}: the room sees until when it waits, also after the host was killed, and then hears the answer`, async (t) => {
    let free = 0
    const { open, host: first, room, log } = await begin(t, 'waits', agent, () => ({ [ONE]: (free = Date.now() + 20_000), [TWO]: free + HOUR }))
    const wanted = { maker: agent, until: seconds(free) }
    await until('it to be said', () => waits(first)?.until === wanted.until, 25_000)
    assert.deepEqual((await first.call('room.read', { room })).seats[0].waits, wanted)
    await saved()
    await first.kill()

    const second = await open()
    await until('it to be said again', () => waits(second)?.until === wanted.until)
    // Orca reads the limits once more before it goes on, up to half a minute after there is room.
    await said(second, room, /Dinner on Saturday/)
    assert.equal(log().filter(({ heard }) => /Write a notice/.test(heard)).length, 1, 'the agent is not told again')
    assert.ok(Date.now() >= free, 'not before there is room')
    assert.equal(waits(second), null)
    assert.deepEqual([...failures(first), ...failures(second)], [])
    await second.close()
  })

  for (const agent of ['claude', 'codex']) test(`${agent}: stopped while it waits, it does not go on by itself`, async (t) => {
    const { at, host, room, seat } = await begin(t, 'stopped', agent, () => ({ [ONE]: Date.now() + HOUR, [TWO]: Date.now() + HOUR }))
    await until('it to wait', () => waits(host))
    await host.call('room.stop', { seat })
    const { text } = (await until('it to have stopped', () => host.notices.find(({ params }) => params.message?.stopped), 5_000)).params.message
    assert.equal(text, 'Let me see.\n\nLet me see.', 'as far as it got, on either account')
    assert.equal(waits(host), null)
    await until('Orca to let it be', () => host.statuses.at(-1).usageLimitContinue?.state === 'cancelled')
    limit(at, {})
    await host.call('room.say', { room, text: 'What day is the dinner?' })
    await said(host, room, /Dinner on Saturday the 3rd\.$/)
    await host.close()
  })
})

describe('leave for a tool', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of ['grok', 'opencode', 'codex', 'claude']) test(`${agent}: the person is not asked about the room's own, and is about another server's of the same name`, async (t) => {
    const { host, wren, role } = await house(t, `tools-${agent}`)
    const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role(agent) }] })
    const asked = () => host.notices.filter(({ method, params }) => method === 'person.waiting' && params.waiting.length)
    await host.call('room.say', { room, text: 'I like dates in full.' })
    await said(host, room, /I will/)
    assert.deepEqual(asked(), [])
    await host.call('room.say', { room, text: 'Look it up.' })
    const [{ seq, options }] = (await until('the person to be asked', () => asked()[0])).params.waiting
    await host.call('person.answer', { question: seq, choice: options.find(({ label }: any) => /Deny|Reject/.test(label)).id })
    await said(host, room, /^refused$/)
    await host.close()
  })
})

describe('leave to write a file', { concurrency: true, timeout: 60_000 }, () => {
  // 300 lines are more than Claude puts into its question, and 1200 more than a colleague is given to read.
  for (const [agent, count] of [['grok', 300], ['opencode', 300], ['codex', 300], ['claude', 300], ['claude', 1200]] as const) test(`${agent}, ${count} lines: the colleague and the person see which file and what goes into it`, async (t) => {
    const { at, host, wren, kai, role, log } = await house(t, `writes-${agent}-${count}`)
    const { id: room, seats } = await host.call('room.open', { seats: [{ companion: wren, role: await role(agent, { askFirst: kai }) }, { companion: kai, role: await role('codex') }] })
    await host.call('room.say', { room, text: `Write ${count} lines.`, to: [seatOf(seats, 'Wren')] })
    const [{ text, detail, notes }] = (await until('the person to be asked', () => host.notices.find(({ method, params }) => method === 'person.waiting' && params.waiting.length))).params.waiting

    const [file, whole] = [at('data', 'rooms', String(room), 'notice.txt'), 'Dinner for everybody.\n'.repeat(count)].map((one) => JSON.stringify(one)) as [string, string]
    const { heard } = log().find((one) => /yours to decide/.test(one.heard))
    assert.ok(heard.includes(file))
    assert.ok(heard.includes(count === 300 ? whole : '\\n[Cut here, after 20000 of 26400 characters. The person is shown all of it'))
    assert.match(notes[0].text, /leave it to them/)
    // Grok's question has a title of its own making, and that alone proves nothing.
    assert.deepEqual([detail.calls.length, detail.certain], [1, agent !== 'grok'])
    for (const part of [file, whole]) assert.ok(JSON.stringify(detail.calls[0].input).includes(part))
    if (agent === 'claude') assert.deepEqual([text, detail.tool], ['Allow Write? notice.txt', 'Write'])
    await host.close()
  })

  // Its question has the file for a title and nothing else, and of so long a text Orca keeps only the beginning.
  test('opencode: a question is not taken for one about another call on the same file', async (t) => {
    const { host, wren, role } = await house(t, 'writes-beside')
    const { id: room } = await host.call('room.open', { seats: [{ companion: wren, role: await role('opencode') }] })
    await host.call('room.say', { room, text: 'Write 1200 lines beside a read.' })
    const [{ detail }] = (await until('the person to be asked', () => host.notices.find(({ method, params }) => method === 'person.waiting' && params.waiting.length))).params.waiting
    assert.deepEqual([detail.certain, detail.mayChange, detail.calls.map(({ name }: any) => name)], [false, true, ['read', 'write']])
    await host.close()
  })
})

describe('in the middle of a turn', { concurrency: true, timeout: 60_000 }, () => {
  // Claude drops its work to hear them, and Codex hears them only once it comes to its next step.
  for (const agent of ['claude', 'codex']) test(`${agent}: the person is heard at once, and what it asks a colleague and remembers is not cut off by it`, async (t) => {
    const { at, host, wren, kai, role, dinner, log } = await house(t, `own-tools-${agent}`)
    const own = await role(agent)
    const { id: room, seats } = await host.call('room.open', { project: dinner, seats: [{ companion: wren, role: own }, { companion: kai, role: own }] })
    const say = (text: string) => host.call('room.say', { room, text, to: [seatOf(seats, 'Wren')] })
    const heard = (what: RegExp) => log().filter((one) => what.test(one.heard?.split('\n\n').at(-1)))
    await say('Ask Kai when we eat, and remember where.')
    await until('Kai to be asked', () => heard(/^Wren asks you/).length)
    await say('Everybody brings a dish.')
    await until('Wren to hear it', () => heard(/brings a dish/).length)
    const { both: [asked, kept] } = log().find((one) => one.both)
    assert.match(asked, /^Kai is still working on it\. Ask again in the same words/)
    assert.equal(kept, 'Kept as 1.')
    writeFileSync(at('go'), '')
    await said(host, room, /^At six\. Everybody brings a dish\.$/)
    assert.equal(heard(/^Wren asks you/).length, 1)
    await host.close()
  })

  // What an agent cannot take yet waits in Orca's queue. It reaches the agent once, whatever comes first.
  for (const [agent, fate] of [['codex', 'answered'], ['grok', 'killed'], ['claude', 'stopped'], ['codex', 'failed'], ['grok', 'failed'], ['claude', 'cancelled']] as const) test(`words said while ${agent} waits for leave, and is then ${fate}`, async (t) => {
    const { open, host: first, wren, kai, role, log } = await house(t, `waits-${fate}-${agent}`)
    const writes = await role(agent)
    const { id: room, seats } = await first.call('room.open', { seats: [{ companion: wren, role: writes }, { companion: kai, role: writes }] })
    const say = async (host: Host, text: string) => (await host.call('room.say', { room, text, to: [seatOf(seats, 'Wren')] })).seq
    await say(first, fate === 'failed' ? 'Fail it.' : 'Write a notice for the dinner. Put it up.')
    await until('the question', () => first.notices.some(({ method }) => method === 'person.waiting'))
    const seq = await say(first, 'Check it.')
    const { seats: now } = await first.call('room.read', { room })
    for (let waits; !waits?.length; ) waits = (await first.call('agentSession.history', { sessionId: now[0].session })).queuedMessages
    if (fate === 'killed') await first.kill()
    const host = fate === 'killed' ? await open() : first
    if (fate === 'stopped') {
      await host.call('room.stop', { seat: seatOf(seats, 'Wren') })
      const { unheard } = (await until('it to have stopped', () => host.notices.find(({ params }) => params.message?.stopped))).params.message
      assert.deepEqual(unheard, [seq])
      await say(host, 'What day is the dinner?')
      await said(host, room, /Dinner on Saturday the 3rd\.$/)
    } else {
      const [{ seq: question, options }] = (await host.call('person.waiting')).waiting
      if (fate === 'cancelled') await host.call('agentSession.cancel', { sessionId: now[0].session })
      else await host.call('person.answer', { question, choice: options.find(({ label }: any) => /Deny|Reject/.test(label)).id })
      if (fate === 'failed') await until('the failure', () => host.notices.find(({ params }) => params.message?.failed))
      else if (fate !== 'cancelled') await said(host, room, /^Dinner on Saturday the 3rd\. It is not up\.$/)
      if (fate !== 'killed') assert.equal((await said(host, room, /^Checked: /)).re, seq)
    }
    assert.equal(log().filter(({ heard }) => heard?.includes('Check it.')).length, 1)
    assert.deepEqual((await host.call('agentSession.history', { sessionId: now[0].session })).queuedMessages ?? [], [])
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
