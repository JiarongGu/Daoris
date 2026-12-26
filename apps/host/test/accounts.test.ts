// Several accounts with one maker: signing in, their order, and work that goes on when one of them is used up.
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, readdirSync, readFileSync, readlinkSync, statSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { describe, test, type TestContext } from 'node:test'
import { addAccount as add, AGENTS, limit, lines, openHost, place, saved, until } from './host.ts'

const MAKERS = ['claude', 'codex']
const ONE = 'one@example.invalid'
const TWO = 'two@example.invalid'
const HOUR = 3_600_000

type Host = Awaited<ReturnType<typeof openHost>>
type At = ReturnType<typeof place>

const env = (at: At) => ({ STAND_IN_PERSON: at('person.txt'), STAND_IN_LIMITS: at('limits.json'), STAND_IN_REPORT: at('report.json') })
const accountsOf = async (host: Host, agent: string) =>
  (await host.call('accounts.list')).find((maker: any) => maker.agent === agent).accounts.map(({ email, name, selected }: any) => [name ?? email, selected])

describe('accounts are signed in to, named, put in order and taken out', { concurrency: true, timeout: 90_000 }, () => {
  for (const agent of MAKERS) test(agent, async (t) => {
    const at = place(`accounts-${agent}`)
    limit(at, {})
    const first = await openHost(t, at, env(at))
    const one = await add(first, at, agent, ONE)
    const two = await add(first, at, agent, TWO)
    assert.deepEqual(await accountsOf(first, agent), [[ONE, true], [TWO, false]], 'a new one waits its turn')

    await first.call('accounts.rename', { agent, accountId: two, name: 'work' })
    await assert.rejects(first.call('accounts.order', { agent, accountIds: [two] }), /names every account/)
    await first.call('accounts.order', { agent, accountIds: [two, one] })
    await assert.rejects(first.call('accounts.select', { agent, accountId: null }), /was not told that it may use/)
    await first.close()

    const second = await openHost(t, at, env(at))
    assert.deepEqual(await accountsOf(second, agent), [['work', false], [ONE, true]])
    await second.call('accounts.remove', { agent, accountId: one })
    assert.deepEqual(await accountsOf(second, agent), [['work', true]])
    await second.close()

    const reached = lines(at('watch.jsonl')).flatMap(({ refused }) => refused?.resource ?? [])
    assert.deepEqual([...new Set(reached)], [{ claude: 'api.anthropic.com', codex: 'chatgpt.com' }[agent]], 'only the maker is asked, for its limits')
  })
})

// Claude's are read from its own server, which no test reaches.
test('what is left of each account of Codex, and when it has room again, is said', { timeout: 60_000 }, async (t) => {
  const at = place('limits')
  const until1 = Date.now() + HOUR
  limit(at, { [TWO]: until1 })
  const host = await openHost(t, at, env(at))
  await add(host, at, 'codex', ONE)
  await add(host, at, 'codex', TWO)
  await host.call('accounts.subscribe')
  const said = await until('both to be read', () => {
    const accounts = host.accounts.at(-1)?.find((maker: any) => maker.agent === 'codex').accounts
    return accounts?.every(({ limits }: any) => limits?.status === 'ok') && accounts
  })
  assert.deepEqual(said.map(({ email, usedUp, limits }: any) => [email, limits.session.usedPercent, usedUp?.until ?? null]), [
    [ONE, 20, null],
    [TWO, 100, Math.ceil(until1 / 1000) * 1000]
  ])
  await host.close()
})

describe('nothing signs an agent in but what was chosen', { concurrency: true, timeout: 90_000 }, () => {
  const plant = (...names: string[]) => Object.fromEntries(names.map((name) => [name, 'planted']))
  const KEYS = plant('ANTHROPIC_API_KEY', 'OPENAI_API_KEY', 'XAI_API_KEY')
  /** Says something in a conversation and returns what the agent was then started as. */
  async function startedAs(host: Host, at: At, sessionId: string) {
    const before = lines(at('report.json')).length
    await host.call('agentSession.send', { sessionId, text: JSON.stringify({ writes: {} }) })
    const { email, account, planted, resumed } = await until('the agent to be told', () => lines(at('report.json')).slice(before).find(({ heard }) => heard.length))
    await until('the turn to end', () => host.statuses.at(-1).status === 'idle')
    return { email, account, planted, resumed }
  }
  /** Signs the person in on the computer itself, without Daoris. */
  const signInOnComputer = (at: At, agent: string) => {
    const folder = at('person', `.${agent}`)
    mkdirSync(folder)
    writeFileSync(at('person.txt'), 'computer@example.invalid')
    const { CLAUDE_CONFIG_DIR: _, ...others } = process.env
    execFileSync('cmd', ['/d', '/c', at('programs', `${agent}.cmd`), 'login'], { env: { ...others, ...env(at), USERPROFILE: at('person'), CODEX_HOME: folder } })
    return folder
  }

  /** What of the host's own folders leads to the person's, and which files of theirs have a second name somewhere. */
  function ways(at: At, folder: string): string[] {
    const inside = (dir: string) => readdirSync(dir, { recursive: true, withFileTypes: true }).map((entry) => ({ entry, path: join(entry.parentPath, entry.name) }))
    const links = inside(at('data')).filter(({ entry, path }) => entry.isSymbolicLink() && readlinkSync(path).startsWith(at('person')))
    const shared = inside(folder).filter(({ entry, path }) => entry.isFile() && statSync(path).nlink > 1)
    return [...links, ...shared].map(({ path }) => path)
  }

  test('nothing in the environment signs an agent in, has it pay another way or sends it to another folder', async (t) => {
    const at = place('keys')
    const more = plant('CLAUDE_CODE_USE_FOUNDRY', 'CLAUDE_SECURESTORAGE_CONFIG_DIR', 'OPENAI_FEDERATION_RULE_ID', 'CODEX_SQLITE_HOME')
    const host = await openHost(t, at, { ...env(at), ...KEYS, ...more, STAND_IN_LIMITS: '' })
    for (const agent of MAKERS) await add(host, at, agent, ONE)
    assert.deepEqual(lines(at('report.json')).map(({ planted }) => planted), [[], []], 'nor a sign-in')
    for (const agent of AGENTS) {
      const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace') })
      const { planted, account } = await startedAs(host, at, sessionId)
      assert.deepEqual(planted, [], agent)
      assert.ok(account.startsWith(at('data')), `${account} is not the host's own`)
    }
    // A maker of one account gets the person's folder and keys the same way.
    for (const agent of ['grok', 'opencode']) await host.call('accounts.useComputer', { agent, use: true })
    await host.close()
    const second = await openHost(t, at, { ...env(at), ...KEYS, STAND_IN_LIMITS: '' })
    const { sessionId } = await second.call('agentSession.create', { agent: 'grok', workspace: at('workspace') })
    const { planted, account } = await startedAs(second, at, sessionId)
    assert.deepEqual([planted.sort(), account], [Object.keys(KEYS), at('person', '.grok')])
    await second.close()
  })

  for (const agent of MAKERS) test(`${agent}: the sign-in the computer has is used while the person says so, and nothing of theirs before or after`, async (t) => {
    const at = place(`computer-${agent}`)
    const folder = signInOnComputer(at, agent)
    const own = readdirSync(folder)
    limit(at, {})
    const first = await openHost(t, at, { ...env(at), ...KEYS })
    await add(first, at, agent, ONE)
    const { sessionId } = await first.call('agentSession.create', { agent, workspace: at('workspace') })
    assert.equal((await startedAs(first, at, sessionId)).email, ONE)
    assert.deepEqual(readdirSync(folder), own, 'until then nothing is written there')
    assert.deepEqual(await first.call('accounts.useComputer', { agent, use: true }), { restart: true })
    await first.close()

    const second = await openHost(t, at, { ...env(at), ...KEYS })
    const { computer } = (await second.call('accounts.list')).find((maker: any) => maker.agent === agent)
    assert.equal(computer.email, 'computer@example.invalid')
    await second.call('accounts.select', { agent, accountId: null })
    const key = { claude: 'ANTHROPIC_API_KEY', codex: 'OPENAI_API_KEY' }[agent]
    const { account, ...how } = await startedAs(second, at, sessionId)
    assert.deepEqual(how, { email: 'computer@example.invalid', planted: [key], resumed: true })
    assert.ok(account === folder || (agent === 'claude' && account === undefined), `${account} is not the person's own`)
    const two = await add(second, at, agent, TWO)
    assert.deepEqual(await accountsOf(second, agent), [[ONE, false], [TWO, false]], 'the computer stays the one in use')
    await second.call('accounts.select', { agent, accountId: two })
    await startedAs(second, at, sessionId)
    assert.notDeepEqual(ways(at, folder), [])
    await second.call('accounts.useComputer', { agent, use: false })
    await second.close()

    const theirs = () => readdirSync(folder, { recursive: true, withFileTypes: true }).filter((entry) => entry.isFile()).map(({ parentPath, name }) => [name, readFileSync(join(parentPath, name), 'utf8')])
    const left = theirs()
    const third = await openHost(t, at, { ...env(at), ...KEYS })
    assert.deepEqual(ways(at, folder), [])
    if (agent === 'codex') for (const home of readdirSync(at('data', 'state', 'codex-accounts'))) assert.ok(!readFileSync(at('data', 'state', 'codex-accounts', home, 'home', 'config.toml'), 'utf8').includes('person'), 'nor the databases')
    const later = await third.call('agentSession.create', { agent, workspace: at('workspace') })
    assert.equal((await startedAs(third, at, later.sessionId)).email, TWO)
    assert.deepEqual(ways(at, folder), [])
    assert.deepEqual(theirs(), left)
    await third.call('accounts.useComputer', { agent, use: true })
    await third.close()

    const fourth = await openHost(t, at, { ...env(at), ...KEYS })
    assert.equal((await startedAs(fourth, at, sessionId)).resumed, true)
    if (agent === 'claude') assert.ok(lines(at('report.json')).at(-1).knows.length > 1, 'it finds what was said before')
    await fourth.close()
  })

  test('what host.json says and nobody knows is not passed over in silence', async (t) => {
    const at = place('misspelt')
    const say = (settings: object) => writeFileSync(at('data', 'host.json'), JSON.stringify(settings))
    say({ commands: { clade: 'claude' } })
    await assert.rejects(openHost(t, at), /host\.json says, the host cannot start: no agent is called clade/)
    say({ command: { claude: 'claude' } })
    await assert.rejects(openHost(t, at), /host\.json says command, which the host does not know/)
  })
})

describe('work goes on when an account is used up', { concurrency: true, timeout: 120_000 }, () => {
  /** A host with both accounts, and a conversation in it that was given a job. */
  async function begin(t: TestContext, name: string, agent: string, limits: () => Record<string, number>) {
    const at = place(`${name}-${agent}`)
    limit(at, {})
    const host = await openHost(t, at, env(at))
    const one = await add(host, at, agent, ONE)
    const two = await add(host, at, agent, TWO)
    const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace') })
    limit(at, limits())
    await host.call('agentSession.send', { sessionId, text: JSON.stringify({ job: 'report' }) })
    return { at, host, one, two, sessionId }
  }
  const job = (at: At) => existsSync(at('workspace', 'job.txt')) && readFileSync(at('workspace', 'job.txt'), 'utf8')
  const DONE = 'began report\nfinished report\n'
  /** What the agent that finished the job was started as and told. */
  function finishedBy(at: At) {
    const { email, resumed, heard } = lines(at('report.json')).findLast(({ heard }) => heard.length)
    assert.equal(resumed, true, 'the same conversation is taken up')
    assert.ok(!JSON.stringify(heard).includes('report'), 'it is not told again what to do')
    return email
  }

  for (const agent of MAKERS) test(`${agent}: on the next one, in the same conversation`, async (t) => {
    const { at, host, two, sessionId } = await begin(t, 'next-account', agent, () => ({ [ONE]: Date.now() + HOUR }))
    await until('the job to be finished', () => job(at) === DONE, 60_000)
    assert.equal(finishedBy(at), TWO)
    await until('it to be said who goes on', () => host.statuses.some((status) => status.sessionId === sessionId && status.accountId === two))
    assert.deepEqual(await accountsOf(host, agent), [[ONE, false], [TWO, true]])
    await host.close()
  })

  for (const agent of MAKERS) test(`${agent}: on a new one, once the person signs in to it`, async (t) => {
    const at = place(`new-account-${agent}`)
    limit(at, {})
    const host = await openHost(t, at, env(at))
    await add(host, at, agent, ONE)
    const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace') })
    limit(at, { [ONE]: Date.now() + HOUR })
    await host.call('agentSession.send', { sessionId, text: JSON.stringify({ job: 'report' }) })
    await until('it to wait', () => host.statuses.findLast(({ usageLimitContinue }) => usageLimitContinue), 30_000)
    await add(host, at, agent, TWO)
    await until('the job to be finished', () => job(at) === DONE, 40_000)
    assert.equal(finishedBy(at), TWO)
    await host.close()
  })

  for (const agent of MAKERS) test(`${agent}: on the one the person chooses`, async (t) => {
    const { at, host, one } = await begin(t, 'chosen-account', agent, () => ({ [ONE]: Date.now() + HOUR, [TWO]: Date.now() + HOUR }))
    await until('both to be used up', () => lines(at('report.json')).some(({ email }) => email === TWO) && host.statuses.at(-1).usageLimitContinue, 30_000)
    // They bought more on the first, which nobody told Daoris.
    limit(at, { [TWO]: Date.now() + HOUR })
    await host.call('accounts.select', { agent, accountId: one })
    await until('the job to be finished', () => job(at) === DONE, 40_000)
    assert.equal(finishedBy(at), ONE)
    await host.close()
  })

  for (const agent of MAKERS) test(`${agent}: when one has room again, though the host was killed meanwhile`, async (t) => {
    let free = 0
    const { at, host, sessionId } = await begin(t, 'no-account', agent, () => ({ [ONE]: (free = Date.now() + 30_000), [TWO]: free + HOUR }))
    const waits = await until('it to be said what is waited for', () => host.statuses.findLast(({ usageLimitContinue }) => usageLimitContinue)?.usageLimitContinue, 30_000)
    assert.equal(waits.state, 'scheduled')
    await saved()
    await host.kill()
    assert.equal(job(at), 'began report\n')

    const second = await openHost(t, at, env(at))
    await second.call('agentSession.subscribe', { sessionId })
    const state = (wanted: string) =>
      until(`it to be ${wanted}`, () => {
        const now = second.statuses.findLast((status) => status.sessionId === sessionId)?.usageLimitContinue
        return now?.state === wanted && now
      })
    const { turnItemId, resetsAt } = await state('scheduled')
    await second.call('agentSession.keepWaiting', { sessionId, turnItemId, resetsAt, on: false })
    await state('cancelled')
    await second.call('agentSession.keepWaiting', { sessionId, turnItemId, resetsAt, on: true })
    await state('scheduled')
    await until('the job to be finished', () => job(at) === DONE, 60_000)
    assert.ok(Date.now() >= free, 'not before there is room')
    finishedBy(at)
    await second.close()
  })
})
