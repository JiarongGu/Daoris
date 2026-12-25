// An agent asks the person to choose, and gets back what was chosen.
import assert from 'node:assert/strict'
import { describe, test } from 'node:test'
import { lines, openHost, place, until, type Item } from './host.ts'

const QUESTIONS = [
  { question: 'Which colour?', options: ['red', 'blue'] },
  { question: 'Which size?', options: ['small', 'large'] }
]

/** Codex's come one a row; the others' come together in \`questions\`. */
const asked = ({ body }: Item): any[] => body.questions ?? [{ id: 'q1', question: body.question, options: body.options }]

describe('a question with choices is shown, and the choice goes back', { concurrency: true, timeout: 60_000 }, () => {
  for (const agent of ['grok', 'codex', 'claude']) test(agent, async (t) => {
    const at = place(`question-${agent}`)
    const host = await openHost(t, at, { STAND_IN_REPORT: at('report.json'), STAND_IN_QUESTIONS: JSON.stringify(QUESTIONS) })
    // Full access answers for the person what may be done, never what they would choose.
    const { sessionId } = await host.call('agentSession.create', { agent, workspace: at('workspace'), permission: 'full-access' })
    await host.call('agentSession.subscribe', { sessionId })
    await host.call('agentSession.send', { sessionId, text: 'hello' })

    const pending = () => [...host.items.values()].filter(({ body }) => body.kind === 'question' && body.resolution.state === 'pending')
    await until('both questions', () => pending().flatMap(asked).length === 2)
    assert.deepEqual(
      pending().flatMap(asked).map(({ question, options }) => ({ question, options: options.map(({ label }: any) => label) })),
      QUESTIONS
    )
    for (const item of pending()) {
      await host.call('agentSession.respondToQuestion', {
        sessionId,
        itemId: item.itemId,
        expectedRevision: item.revision,
        answers: asked(item).map(({ id, options }) => ({ questionId: id, optionIds: [options[1].id] }))
      })
    }
    const { answer } = await until('the agent to be answered', () => lines(at('report.json')).find(({ answer }) => answer))
    assert.deepEqual(answer, { 'Which colour?': 'blue', 'Which size?': 'large' })
    await host.close()
  })
})
