// Drives the built host as a window would: a separate process, JSON-RPC over its standard input and output.
import { execFileSync, spawn } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { createInterface } from 'node:readline'
import type { TestContext } from 'node:test'
import { pathToFileURL } from 'node:url'

const ROOT = join(import.meta.dirname, '..', '..', '..')
const HOST = join(import.meta.dirname, '..', 'dist', 'main.js')

/** Each played by ./stand-in.mjs. Grok and OpenCode speak ACP, in two of its dialects. */
export const AGENTS = ['grok', 'opencode', 'codex', 'claude']

export type Item = { sessionId: string; itemId: string; revision: number; body: Record<string, any> & { kind: string } }

/** An empty folder for one test, with a workspace and the host's data in it. */
export function place(name: string) {
  const dir = join(ROOT, '_fixtures', 'host-tests', name)
  rmSync(dir, { recursive: true, force: true })
  const at = (...path: string[]) => join(dir, ...path)
  for (const folder of ['workspace', 'data']) mkdirSync(at(folder), { recursive: true })
  // A repository of its own: Orca saves a point to go back to before each turn, in the repository it finds.
  const git = (...args: string[]) =>
    execFileSync('git', ['-c', 'user.name=test', '-c', 'user.email=test@example.invalid', ...args], { cwd: at('workspace') })
  git('init', '--quiet')
  git('commit', '--quiet', '--allow-empty', '--message', 'start')
  const standIn = join(import.meta.dirname, 'stand-in.mjs')
  const commands = Object.fromEntries(AGENTS.map((agent) => [agent, `"${process.execPath}" "${standIn}" ${agent}`]))
  writeFileSync(at('data', 'host.json'), JSON.stringify({ commands }))
  return at
}

export async function until<T>(what: string, read: () => T | undefined | false | null, ms = 15_000): Promise<T> {
  for (const deadline = Date.now() + ms; ; await new Promise((next) => setTimeout(next, 20))) {
    const found = read()
    if (found) return found
    if (Date.now() > deadline) throw new Error(`waited ${ms} ms for ${what}`)
  }
}

/** `test` stops the host if the test ends without closing it. `more` it may do than the others: `--allow-net`, which
 *  ./watch.mjs keeps to this machine. */
export async function openHost(test: TestContext, at: (...path: string[]) => string, env: Record<string, string> = {}, ...more: string[]) {
  // No network, and no writing but in the test's folder. Its workers, and the programs it starts with Node, inherit this.
  const kept = ['--permission', '--allow-fs-read=*', `--allow-fs-write=${at('*')}`]
  const allowed = ['--allow-child-process', '--allow-worker', '--allow-addons']
  const watch = `--import=${pathToFileURL(join(import.meta.dirname, 'watch.mjs')).href}`
  const child = spawn(process.execPath, [...kept, ...allowed, ...more, HOST, '--data', at('data')], {
    env: { ...process.env, ...env, GIT_CEILING_DIRECTORIES: at(), NODE_OPTIONS: watch, WATCH: at('watch.jsonl') },
    stdio: 'pipe',
    windowsHide: true
  })
  test.after(() => child.kill())
  let log = ''
  child.stderr.on('data', (chunk) => (log += chunk))
  const exited = new Promise<number | null>((resolve) => child.on('exit', resolve))
  const waiting = new Map<number, (frame: any) => void>()
  const items = new Map<string, Item>()
  const streamed: string[] = []
  const asking = new Map<string, { mayChange: string[]; commands: Record<string, string> }>()
  const notices: { method: string; params: any }[] = []
  let ready = false
  createInterface({ input: child.stdout }).on('line', (line) => {
    const frame = JSON.parse(line)
    if (frame.method === 'ready') ready = true
    else if (frame.method === 'agentSession.event') {
      const { sessionId, event, mayChange, commands } = frame.params
      asking.set(sessionId, { mayChange, commands })
      for (const row of event.page?.items ?? event.batch?.items ?? []) {
        const item: Item = { ...row, sessionId }
        items.set(item.itemId, item)
        if (item.body.kind === 'message' && item.body.role === 'assistant') streamed.push(textOf(item))
      }
    } else if (frame.method) notices.push(frame)
    else waiting.get(frame.id)?.(frame)
  })
  let id = 0
  const call = async (method: string, params: object = {}): Promise<any> => {
    const frame = await new Promise<any>((resolve, reject) => {
      waiting.set(++id, resolve)
      void exited.then((code) => reject(new Error(`the host exited with ${code}\n${log}`)))
      child.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id, method, params })}\n`)
    })
    if (frame.error) throw new Error(`${method}: ${frame.error.message}\n${log}`)
    return frame.result
  }
  await until('the host to be ready', () => {
    if (child.exitCode !== null) throw new Error(`the host exited with ${child.exitCode}\n${log}`)
    return ready
  })
  return {
    pid: child.pid!,
    call,
    items,
    /** Every state an answer was shown in, in order. */
    streamed,
    /** What the host last said of each conversation's open questions. */
    asking,
    /** What it said of its own accord about rooms and the person, in order. */
    notices,
    log: () => log,
    find: (kind: string, which: (item: Item) => boolean = () => true) =>
      [...items.values()].findLast((item) => item.body.kind === kind && which(item)),
    /** As ending it in the Task Manager does: nothing in it gets to run. */
    async kill() {
      child.kill('SIGKILL')
      await exited
    },
    /** As a window does that is there and no longer listens. Says what the host exits with. */
    async deafen() {
      child.stdout.destroy()
      return exited
    },
    /** As the window closing does. */
    async close() {
      child.stdin.end()
      const code = await exited
      if (code !== 0) throw new Error(`the host closed with ${code}\n${log}`)
    }
  }
}

export const textOf = (item: Item): string =>
  (item.body.blocks ?? []).map((block: { text?: string }) => block.text ?? '').join('')

export function alive(pid: number): boolean {
  try {
    return process.kill(pid, 0)
  } catch {
    return false
  }
}

/** What a stand-in or ./watch.mjs has written down so far: one value a line, the last perhaps half written. */
export const lines = (file: string): any[] =>
  (existsSync(file) ? readFileSync(file, 'utf8').split('\n') : []).flatMap((line) => {
    try {
      return [JSON.parse(line)]
    } catch {
      return []
    }
  })
