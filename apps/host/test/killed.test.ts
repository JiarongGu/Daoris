// The host ended without warning, and one folder never served by two.
import assert from 'node:assert/strict'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { describe, test } from 'node:test'
import { setTimeout as delay } from 'node:timers/promises'
import { AGENTS, alive, lines, openHost, place, textOf, until } from './host.ts'

describe('a host killed while an agent waits for an answer', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of AGENTS) test(`${agent}: leaves no program, and says where it stopped without doing it again`, async (t) => {
    const at = place(`killed-${agent}`)
    const env = (run: string) => ({ STAND_IN_REPORT: at(`${run}.json`), STAND_IN_STAYS: 'yes' })

    const first = await openHost(t, at, env('first'))
    const { sessionId } = await first.call('agentSession.create', { agent, workspace: at('workspace'), permission: 'ask' })
    await first.call('agentSession.subscribe', { sessionId })
    await first.call('agentSession.send', { sessionId, text: 'hello' })
    await until('its question', () => first.find('approval'))
    const { pid, started } = lines(at('first.json')).at(-1)
    t.after(() => [pid, started].filter(alive).forEach((left) => process.kill(left)))
    assert.deepEqual([pid, started].map(alive), [true, true])
    await first.kill()
    await until('the agent and what it started to be gone', () => ![pid, started].some(alive), 5_000)

    const second = await openHost(t, at, env('second'))
    await second.call('agentSession.subscribe', { sessionId })
    const { items } = await second.call('agentSession.history', { sessionId })
    const bodies = (kind: string) => items.filter((item: any) => item.body.kind === kind).map((item: any) => item.body)
    assert.deepEqual(items.filter((item: any) => item.body.kind === 'message').map(textOf), ['hello', 'First words and the rest.'])
    assert.deepEqual(bodies('turn').map(({ state }: any) => state), ['interrupted'])
    assert.deepEqual(bodies('approval').map(({ resolution }: any) => resolution.state), ['cancelled'])
    assert.match(bodies('status').at(-1).text, /stopped while this response was in progress/)

    await delay(3_000)
    assert.equal(existsSync(at('second.json')), false, 'nothing is started for it until the person says something')
    await second.call('agentSession.send', { sessionId, text: 'go on' })
    const { resumed, heard } = await until('the agent to hear more', () => lines(at('second.json')).find(({ heard }) => heard.length))
    assert.equal(resumed, true)
    assert.ok(!JSON.stringify(heard).includes('hello'), 'what was said before is not sent again')
    await second.close()
  })
})

test('a window that no longer listens ends the host as closing it does', { timeout: 60_000 }, async (t) => {
  const at = place('deaf')
  const first = await openHost(t, at, { STAND_IN_REPORT: at('report.json') })
  const { sessionId } = await first.call('agentSession.create', { agent: 'claude', workspace: at('workspace') })
  await first.call('agentSession.subscribe', { sessionId })
  await first.call('agentSession.send', { sessionId, text: 'hello' })
  await until('its question', () => first.find('approval'))
  const exited = first.deafen()
  // Its answer is the first thing the host cannot write.
  first.call('agentSession.list').catch(() => {})
  assert.equal(await exited, 0, first.log())
  assert.equal(alive(lines(at('report.json'))[0].pid), false)

  const second = await openHost(t, at)
  const { items } = await second.call('agentSession.history', { sessionId })
  assert.ok(items.some(({ body }: any) => body.kind === 'status' && /stopped/.test(body.text)), 'it says where it stopped')
  await second.close()
})

test('a program that neither answers nor ends does not keep the host', { timeout: 60_000 }, async (t) => {
  const at = place('never-ends')
  const host = await openHost(t, at, { STAND_IN_PERSON: at('person.txt') })
  writeFileSync(at('person.txt'), 'one@example.invalid')
  await host.call('accounts.add', { agent: 'codex' })
  const code = `require('fs').writeFileSync('${at('pid.txt').replaceAll('\\', '/')}', String(process.pid)); setInterval(() => {}, 1000)`
  writeFileSync(at('programs', 'codex.cmd'), `@"${process.execPath}" -e "${code}"\r\n`)
  host.call('accounts.refresh').catch(() => {})
  const pid = await until('the limits to be asked for', () => existsSync(at('pid.txt')) && Number(readFileSync(at('pid.txt'), 'utf8')))
  t.after(() => alive(pid) && process.kill(pid))
  const closed = host.close().then(() => 'closed', () => 'closed')
  assert.equal(await Promise.race([closed, delay(8_000, 'still there')]), 'closed')
  assert.equal(alive(pid), false)
})

test('a folder is served by one host: a second is refused, and a killed one gives way', { timeout: 60_000 }, async (t) => {
  const at = place('one-host')
  const first = await openHost(t, at)
  await assert.rejects(openHost(t, at), new RegExp(`the host exited with 3\\n[^]*another Daoris host is using this folder[^]*pid ${first.pid}`))
  assert.deepEqual(await first.call('agentSession.list'), [], 'the first goes on')
  await first.kill()
  const third = await openHost(t, at)
  await third.close()
  await (await openHost(t, at)).close()
})
