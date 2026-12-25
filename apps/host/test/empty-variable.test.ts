// A delete command whose folder variable is empty reaches far more than was meant. What becomes of one on its way here.
// Nothing here runs a delete. The stand-in only asks to, in the words an agent would use.
import assert from 'node:assert/strict'
import { describe, test, type TestContext } from 'node:test'
import { AGENTS, lines, openHost, place, until } from './host.ts'

const DELETE = 'rm -rf "$BUILD_DIR"/*'

async function ask(t: TestContext, agent: string, permission: string, command: string) {
  const at = place(`empty-variable-${agent}-${permission}-${command.split(' ')[0]}`)
  const env = { STAND_IN_REPORT: at('report.json'), STAND_IN_COMMAND: command, XDG_DATA_HOME: at('data', 'accounts', 'opencode') }
  const host = await openHost(t, at, env)
  const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace'), permission })
  await host.call('agentSession.subscribe', { sessionId })
  await host.call('agentSession.send', { sessionId, text: 'clean up' })
  const question = () => host.find('approval')
  const answer = () => lines(at('report.json')).at(-1)?.answer
  return { host, sessionId, question, answer }
}

describe('a delete with an empty folder variable', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of AGENTS) test(`${agent}, asking: the whole command is shown, marked, and can be refused`, async (t) => {
    const { host, sessionId, question, answer } = await ask(t, agent, 'ask', DELETE)
    const { itemId, revision, body } = await until('the question', question)
    const shown = agent === 'claude' ? JSON.parse(body.detail).command : (body.detail ?? body.title)
    assert.equal(shown, DELETE)
    assert.ok(host.mayChange.has(itemId))
    const refusal = body.options.find(({ intent }: any) => intent === 'reject_once')
    await host.call('agentSession.respondToApproval', { sessionId, itemId, expectedRevision: revision, optionId: refusal.id })
    assert.equal(await until('the agent to be refused', answer), 'deny')
    await host.close()
  })

  // Orca reads a command only as far as it is plain: with any variable in it, even a listing is marked.
  test('asking: a command that plainly only reads is not marked', async (t) => {
    const { host, question } = await ask(t, 'claude', 'ask', 'ls -la build')
    const { itemId } = await until('the question', question)
    assert.equal(host.mayChange.has(itemId), false)
    await host.close()
  })

  // Written down as it is: neither repository looks at what the variable holds.
  test('full access: it goes through without a word', async (t) => {
    const { host, question, answer } = await ask(t, 'claude', 'full-access', DELETE)
    assert.equal(await until('the agent to be answered', answer), 'allow')
    assert.equal(question(), undefined)
    await host.close()
  })
})
