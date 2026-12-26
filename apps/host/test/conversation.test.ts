// One conversation, start to finish, with each maker's agent: the line everything else hangs on.
import assert from 'node:assert/strict'
import { writeFileSync } from 'node:fs'
import { describe, test } from 'node:test'
import { AGENTS, lines, openHost, place, textOf, until } from './host.ts'

describe('a conversation answers as it writes, asks, stops, and goes on after a restart', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of AGENTS) test(agent, async (t) => {
    const at = place(`conversation-${agent}`)
    const env = (run: string) => ({
      STAND_IN_REPORT: at(`${run}.json`),
      STAND_IN_GO: at('go'),
      // Where the person's own OpenCode would be. Nothing may be written there.
      XDG_DATA_HOME: at('..', 'elsewhere')
    })
    /** Waits for the agent to have been told what `check` looks for. */
    const told = (run: string, what: string, check: (told: any) => unknown) => until(what, () => lines(at(`${run}.json`)).find(check))

    const first = await openHost(t, at, env('first'))
    const model = ['codex', 'claude'].includes(agent) ? 'mini' : 'stand/mini'
    assert.ok((await first.call('agentSession.modelCatalog', { agent })).models.some(({ id }: any) => id === model))
    const { sessionId } = await first.call('agentSession.create', { agent, workspace: at('workspace'), model })
    await first.call('agentSession.subscribe', { sessionId })
    await first.call('agentSession.send', { sessionId, text: 'hello' })

    const { account, model: runs } = await told('first', 'the agent to be told something', ({ heard }) => heard.length)
    assert.ok(account.startsWith(at('data', 'accounts')), `${account} is not the host's own`)
    assert.equal(runs, model)

    // The first words are shown while the agent is still waiting to write the rest.
    await until('the first words', () => first.streamed.length > 0)
    assert.equal(first.streamed.at(-1), 'First words')
    writeFileSync(at('go'), '')
    await until('the whole answer', () => first.streamed.at(-1) === 'First words and the rest.')

    const question = await until('its question', () => first.find('approval', (item) => item.body.resolution.state === 'pending'))
    const option = question.body.options.find(({ intent }: any) => intent === 'allow_once')
    await first.call('agentSession.respondToApproval', {
      sessionId,
      itemId: question.itemId,
      expectedRevision: question.revision,
      optionId: option.id
    })
    assert.equal((await told('first', 'the agent to be answered', ({ answer }) => answer)).answer, 'allow')

    await first.call('agentSession.cancel', { sessionId })
    await told('first', 'the agent to be stopped', ({ stopped }) => stopped)
    await until('the turn to end', () => first.find('turn', (item) => item.body.state !== 'running'))
    await first.close()

    const second = await openHost(t, at, env('second'))
    assert.deepEqual(await second.call('agentSession.list'), [{ sessionId, agent, workspace: at('workspace') }])
    const { items } = await second.call('agentSession.history', { sessionId })
    const said = items.filter((item: any) => item.body.kind === 'message').map(textOf)
    assert.deepEqual(said, ['hello', 'First words and the rest.'])

    await second.call('agentSession.subscribe', { sessionId })
    await second.call('agentSession.send', { sessionId, text: 'and then?' })
    await until('a second question', () => second.find('approval', (item) => item.body.resolution.state === 'pending'))
    const { resumed, heard } = await told('second', 'the agent to hear more', ({ heard }) => heard.length)
    assert.match(JSON.stringify(heard), /and then\?/)
    assert.equal(resumed, true, 'the agent takes up the same conversation, not a new one')
    await second.close()

    const refused = lines(at('watch.jsonl')).flatMap((line) => line.refused ?? [])
    assert.deepEqual(refused, [], 'it never reached for the network, for a folder not its own, or for another program')
  })
})
