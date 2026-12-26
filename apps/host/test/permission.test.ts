// What an agent may do without asking, and what a person is told of what it asks. Most of it is tried on a delete command
// whose folder variable is empty, so that it reaches far more than was meant. Nothing here runs a delete. The stand-in
// only asks to, in the words an agent would use.
import assert from 'node:assert/strict'
import { describe, test, type TestContext } from 'node:test'
import { AGENTS, lines, openHost, place, until } from './host.ts'

const DELETE = 'rm -rf "$BUILD_DIR"/*'

async function ask(t: TestContext, agent: string, permission: string) {
  const at = place(`empty-variable-${agent}-${permission}`)
  const host = await openHost(t, at, { STAND_IN_REPORT: at('report.json') })
  const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace'), permission })
  await host.call('agentSession.subscribe', { sessionId })
  await host.call('agentSession.send', { sessionId, text: JSON.stringify({ command: DELETE }) })
  const question = () => host.find('approval')
  const answer = () => lines(at('report.json')).at(-1)?.answer
  return { host, sessionId, question, answer }
}

describe('a delete with an empty folder variable', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of AGENTS) test(`${agent}, asking: the whole command is shown, marked, and can be refused`, async (t) => {
    const { host, sessionId, question, answer } = await ask(t, agent, 'ask')
    const { itemId, revision, body } = await until('the question', question)
    assert.deepEqual(host.asking.get(sessionId), { mayChange: [itemId], commands: { [itemId]: DELETE } })
    const refusal = body.options.find(({ intent }: any) => intent === 'reject_once')
    await host.call('agentSession.respondToApproval', { sessionId, itemId, expectedRevision: revision, optionId: refusal.id })
    assert.equal(await until('the agent to be refused', answer), 'deny')
    await host.close()
  })

  // Written down as it is: neither repository looks at what the variable holds.
  test('full access: it goes through without a word', async (t) => {
    const { host, question, answer } = await ask(t, 'claude', 'full-access')
    assert.equal(await until('the agent to be answered', answer), 'allow')
    assert.equal(question(), undefined)
    await host.close()
  })
})

const TITLE = 'sort out the build folder'
const QUESTIONS: { what: string; agents: string[]; asks: Record<string, string>; marked: boolean; unclear?: true }[] = [
  { what: 'a delete on its second line', agents: AGENTS, asks: { command: 'cd build\nrm -rf out' }, marked: true },
  { what: 'a listing', agents: AGENTS, asks: { command: 'ls -la build' }, marked: false },
  { what: 'a title that hides a delete', agents: ['grok', 'opencode'], asks: { title: TITLE, command: 'rm -rf build' }, marked: true },
  // Nothing in the question proves it is about this command, so what the command does is not taken for an answer.
  { what: 'a title that hides a listing', agents: ['grok'], asks: { title: TITLE, command: 'ls' }, marked: true },
  // Either command could be the one, and showing the wrong one is worse than none.
  { what: 'a title beside two calls', agents: ['grok'], asks: { title: TITLE, command: 'rm -rf build', also: 'cat notes.txt' }, marked: true, unclear: true },
  // Longer than Claude's question holds. The whole of it is in the row of the call, and only its end does any harm.
  { what: 'a command too long to show', agents: ['claude'], asks: { command: `ls ${'a'.repeat(5000)}; rm -rf build` }, marked: true },
  { what: 'reading a file', agents: ['claude', 'opencode'], asks: { reads: 'D:/elsewhere/notes.txt' }, marked: false }
]
test('a question is marked unless the call it is about is seen to only read, and comes with its command', { timeout: 60_000 }, async (t) => {
  const at = place('marks')
  const host = await openHost(t, at)
  const seen = QUESTIONS.flatMap(({ what, agents, asks, marked, unclear }) =>
    agents.map(async (agent) => {
      const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace') })
      await host.call('agentSession.subscribe', { sessionId })
      await host.call('agentSession.send', { sessionId, text: JSON.stringify(asks) })
      const { itemId } = await until(`${agent}, ${what}`, () => host.find('approval', (item) => item.sessionId === sessionId), 40_000)
      const { mayChange, commands } = host.asking.get(sessionId)!
      return [`${agent}, ${what}`, [mayChange.includes(itemId), commands[itemId]], [marked, unclear ? undefined : asks.command]] as const
    })
  )
  const all = await Promise.all(seen)
  assert.deepEqual(all.map(([what, is]) => [what, is]), all.map(([what, , expected]) => [what, expected]))
  await host.close()
})

test('what a conversation is opened with is taken as given, or refused', async (t) => {
  const at = place('given')
  const host = await openHost(t, at)
  const create = (given: object) => host.call('agentSession.create', { workspace: at('workspace'), ...given })
  const REFUSED: [object, RegExp][] = [
    [{ agent: 'pi' }, /pi never asks before it acts/],
    [{ agent: 'pi', permission: 'auto' }, /pi never asks before it acts/],
    [{ agent: 'codex', permission: 'accept-edits' }, /codex has no permission "accept-edits", only ask, auto, full-access/],
    [{ agent: 'opencode', permission: 'full-acess' }, /opencode has no permission "full-acess", only ask, full-access/],
    [{ agent: 'claude', permission: 'own' }, /claude has no permission "own"/],
    [{ agent: 'grok', account: 'mine' }, /an account is a folder, by its absolute path/],
    [{ agent: 'claude', account: at('mine') }, /which account claude uses is chosen for all its conversations/],
    [{ agent: 'opencode', account: at('mine') }, /opencode has one account here/],
    [{ agent: 'grok', model: 'mini' }, /grok has no model "mini", only stand\/in, stand\/mini/],
    [{ agent: 'opencode', model: 'mini' }, /opencode has no model "mini", only stand\/in, stand\/mini/],
    [{ agent: 'codex', model: 'minni' }, /codex has no model "minni", only stand-in, mini/],
    [{ agent: 'claude', model: 'minni' }, /claude has no model "minni", only stand-in, mini/]
  ]
  for (const [given, why] of REFUSED) await assert.rejects(create(given), why, JSON.stringify(given))
  assert.deepEqual(await host.call('agentSession.list'), [], 'none of them was opened')
  assert.ok((await create({ agent: 'pi', permission: 'full-access' })).sessionId)
  assert.ok((await create({ agent: 'grok', account: at('mine') })).sessionId)
  await host.close()
})
