// One conversation, start to finish, with each maker's agent: the line everything else hangs on.
import assert from 'node:assert/strict'
import { writeFileSync } from 'node:fs'
import { describe, test } from 'node:test'
import { lines, openHost, place, textOf, until } from './host.ts'

/** What each stand-in writes down, in one shape. */
type Told = { heard: unknown; resumed: boolean; answer: unknown; stopped: boolean }
const acp = (report: any): Told => ({
  heard: report.prompts,
  resumed: report.methods.includes('session/load') && !report.methods.includes('session/new'),
  answer: report.permissionResponses[0]?.outcome?.optionId,
  stopped: report.methods.includes('session/cancel')
})
const AGENTS: Record<string, { allow: string; read(report: any): Told }> = {
  // ACP, in two of its dialects.
  grok: { allow: 'allow', read: acp },
  opencode: { allow: 'once', read: acp },
  codex: {
    allow: 'accept',
    read: (report) => ({
      heard: report.turnInputs,
      resumed: report.methods.includes('thread/resume') && !report.methods.includes('thread/start'),
      answer: report.approvalResponses[0]?.decision,
      stopped: report.methods.includes('turn/interrupt')
    })
  },
  claude: {
    allow: 'allow',
    read: (report) => ({
      heard: report.prompts,
      resumed: report.resumed,
      answer: report.answers[0]?.behavior,
      stopped: report.stops > 0
    })
  }
}

describe('a conversation answers as it writes, asks, stops, and goes on after a restart', { concurrency: true, timeout: 60_000 }, () => {
  for (const [agent, { allow, read }] of Object.entries(AGENTS)) test(agent, async (t) => {
    const at = place(`conversation-${agent}`)
    const env = (run: string) => ({
      ORCA_ACP_CONTRACT_REPORT_PATH: at(`${run}.json`),
      ORCA_ACP_CONTRACT_ACK_PATH: at('go'),
      ORCA_CODEX_CONTRACT_REPORT_PATH: at(`${run}.json`),
      ORCA_CODEX_CONTRACT_ACK_PATH: at('go'),
      STAND_IN_REPORT: at(`${run}.json`),
      STAND_IN_ACK: at('go'),
      // OpenCode's account is wherever its data is; for this test, here.
      XDG_DATA_HOME: at('data', 'accounts', 'opencode')
    })
    /** Waits for the stand-in to have written down what `check` looks for. */
    const told = (run: string, what: string, check: (told: Told) => unknown) =>
      until(what, () => lines(at(`${run}.json`)).map(read).find(check))

    const first = await openHost(t, at, env('first'))
    const { sessionId } = await first.call('agentSession.create', { agent, workspace: at('workspace'), permission: 'ask' })
    await first.call('agentSession.subscribe', { sessionId })
    await first.call('agentSession.send', { sessionId, text: 'hello' })

    // The first words are shown while the agent is still waiting to write the rest.
    await until('the first words', () => first.streamed.length > 0)
    assert.equal(first.streamed.at(-1)?.trim(), `Guest ${agent}`)
    writeFileSync(at('go'), '')
    await until('the whole answer', () => first.streamed.at(-1) === `Guest ${agent} reply.`)

    const question = await until('its question', () => first.find('approval', (item) => item.body.resolution.state === 'pending'))
    const option = question.body.options.find(({ intent }: any) => intent === 'allow_once')
    await first.call('agentSession.respondToApproval', {
      sessionId,
      itemId: question.itemId,
      expectedRevision: question.revision,
      optionId: option.id
    })
    assert.equal((await told('first', 'the agent to be answered', ({ answer }) => answer)).answer, allow)

    await first.call('agentSession.cancel', { sessionId })
    await told('first', 'the agent to be stopped', ({ stopped }) => stopped)
    await until('the turn to end', () => first.find('turn', (item) => item.body.state !== 'running'))
    await first.close()

    const second = await openHost(t, at, env('second'))
    assert.deepEqual(await second.call('agentSession.list'), [{ sessionId, agent, workspace: at('workspace') }])
    const { items } = await second.call('agentSession.history', { sessionId })
    const said = items.filter((item: any) => item.body.kind === 'message').map(textOf)
    assert.deepEqual(said, ['hello', `Guest ${agent} reply.`])

    await second.call('agentSession.send', { sessionId, text: 'and then?' })
    const { resumed } = await told('second', 'the agent to hear more', ({ heard }) => JSON.stringify(heard).includes('and then?'))
    assert.equal(resumed, true, 'the agent takes up the same conversation, not a new one')
    await second.close()

    assert.deepEqual(lines(at('network.jsonl')), [], 'nothing tried to reach the network')
    const refused = lines(at('programs.jsonl')).filter(({ allowed }) => !allowed)
    assert.deepEqual(refused, [], 'no program but the stand-in was looked for')
  })
})
