// Going back to before a turn, and deleting a conversation, with each maker's agent.
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { describe, test } from 'node:test'
import { AGENTS, alive, lines, openHost, place, textOf, until } from './host.ts'

describe('going back to before a turn, and then deleting it all', { concurrency: true, timeout: 90_000 }, () => {
  for (const agent of AGENTS) test(agent, async (t) => {
    const at = place(`rewind-${agent}`)
    // A folder inside a repository, as one package of many is.
    const workspace = at('workspace', 'part')
    mkdirSync(workspace)
    const file = (name: string) => at('workspace', 'part', name)
    const read = (name: string) => existsSync(file(name)) && readFileSync(file(name), 'utf8')
    const git = (...args: string[]) => execFileSync('git', args, { cwd: workspace, encoding: 'utf8' })
    writeFileSync(file('notes.txt'), 'the person wrote this')
    const host = await openHost(t, at, { STAND_IN_REPORT: at('report.json') })
    const { sessionId } = await host.call('agentSession.create', { agent, workspace })
    await host.call('agentSession.subscribe', { sessionId })

    const said = () => [...host.items.values()].filter(({ body }) => body.kind === 'message' && body.role === 'user')
    /** Has the agent write these files, and says which message that was. */
    async function turn(writes: Record<string, string>): Promise<string> {
      const text = JSON.stringify({ writes })
      await host.call('agentSession.send', { sessionId, text })
      const { itemId } = await until('the message', () => said().find((item) => textOf(item) === text))
      await until('the files', () => Object.entries(writes).every(([name, content]) => read(name) === content))
      await until('the turn to end', () => host.statuses.at(-1).status === 'idle')
      return itemId
    }
    await turn({ 'a.txt': 'one' })
    const second = await turn({ 'a.txt': 'two', 'b.txt': 'new' })
    writeFileSync(file('notes.txt'), 'the person went on')
    writeFileSync(at('workspace', 'elsewhere.txt'), 'and here')

    const before = await host.call('agentSession.rewindCheckpoint', { sessionId, itemId: second })
    assert.deepEqual(before.files, [
      { path: 'a.txt', change: 'overwritten' },
      { path: 'b.txt', change: 'deleted' },
      { path: 'notes.txt', change: 'overwritten' }
    ])
    writeFileSync(file('notes.txt'), 'the person went on and on')
    await assert.rejects(host.call('agentSession.rewind', { sessionId, itemId: second, restoreFiles: true, seen: before.seen }), /not as they were/)
    assert.equal(read('notes.txt'), 'the person went on and on')

    const { seen } = await host.call('agentSession.rewindCheckpoint', { sessionId, itemId: second })
    assert.equal((await host.call('agentSession.rewind', { sessionId, itemId: second, restoreFiles: true, seen })).filesRestored, true)
    assert.deepEqual([read('a.txt'), read('b.txt'), read('notes.txt')], ['one', false, 'the person wrote this'])
    await until('the later messages to be gone', () => said().length === 1)
    const points = () => git('for-each-ref', '--format=%(refname)', 'refs/orca').split('\n').filter(Boolean)
    const last = points().find((ref) => ref.endsWith('/now'))
    assert.equal(existsSync(at('workspace', 'elsewhere.txt')), true, 'what is outside the workspace stays')
    assert.equal(git('show', `${last}:./notes.txt`), 'the person went on and on', 'what was replaced can still be had')

    const third = await turn({ 'a.txt': 'three' })
    const { knows, heard } = lines(at('report.json')).at(-1)
    const known = JSON.stringify([knows, heard.at(-1)])
    assert.ok(known.includes('one') && !known.includes('b.txt'), `the agent goes on from there: ${known}`)
    await host.call('agentSession.rewind', { sessionId, itemId: third, restoreFiles: false })
    await until('the last message to be gone', () => said().length === 1)
    assert.equal(read('a.txt'), 'three', 'the files stay when only the conversation goes back')

    await host.call('agentSession.delete', { sessionId })
    assert.deepEqual(await host.call('agentSession.list'), [])
    await until('its points to be gone', () => points().length === 0)
    assert.deepEqual(lines(at('report.json')).filter(({ pid }) => alive(pid)), [])
    await host.close()
  })
})
