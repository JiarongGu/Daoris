// Drives the built host as a window would: a separate process, JSON-RPC over its standard input and output.
import { execFileSync, spawn } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { createInterface } from 'node:readline'
import type { TestContext } from 'node:test'
import { pathToFileURL } from 'node:url'

const ROOT = join(import.meta.dirname, '..', '..', '..')
const HOST = join(import.meta.dirname, '..', 'dist', 'main.js')
const ORCA = join(ROOT, 'refs', 'orca', 'src', 'main')

/** Stands in for each maker's program: real processes that speak the real protocols, Orca's own but for Claude's. */
export const STAND_INS = {
  grok: join(ORCA, 'acp', '__fixtures__', 'grok-acp-scripted-cli.mjs'),
  opencode: join(ORCA, 'acp', '__fixtures__', 'opencode-acp-scripted-cli.mjs'),
  codex: join(ORCA, 'codex', '__fixtures__', 'codex-app-server-scripted-cli.mjs'),
  claude: join(import.meta.dirname, 'claude-stand-in.mjs')
}

export type Item = { itemId: string; revision: number; body: Record<string, any> & { kind: string } }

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
  const commands = Object.fromEntries(
    Object.entries(STAND_INS).map(([agent, file]) => [agent, `"${process.execPath}" "${file}"`])
  )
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

/** `test` stops the host if the test ends without closing it. */
export async function openHost(test: TestContext, at: (...path: string[]) => string, env: Record<string, string> = {}) {
  // No network, and no writing but in the test's folder. Its workers, and the programs it starts with Node, inherit this.
  const kept = ['--permission', '--allow-fs-read=*', `--allow-fs-write=${at('*')}`]
  const allowed = ['--allow-child-process', '--allow-worker', '--allow-addons']
  const watch = `--import=${pathToFileURL(join(import.meta.dirname, 'watch.mjs')).href}`
  const child = spawn(process.execPath, [...kept, ...allowed, HOST, '--data', at('data')], {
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
  const mayChange = new Set<string>()
  let ready = false
  createInterface({ input: child.stdout }).on('line', (line) => {
    const frame = JSON.parse(line)
    if (frame.method === 'ready') ready = true
    else if (frame.method === 'agentSession.event') {
      const { event } = frame.params
      for (const itemId of frame.params.mayChange) mayChange.add(itemId)
      for (const item of (event.page?.items ?? event.batch?.items ?? []) as Item[]) {
        items.set(item.itemId, item)
        if (item.body.kind === 'message' && item.body.role === 'assistant') streamed.push(textOf(item))
      }
    } else waiting.get(frame.id)?.(frame)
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
    /** The questions the host marked as being about a call that may change something. */
    mayChange,
    log: () => log,
    find: (kind: string, which: (item: Item) => boolean = () => true) =>
      [...items.values()].findLast((item) => item.body.kind === kind && which(item)),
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

/** What a stand-in or ./watch.mjs has written down so far: one value a line, the last perhaps half written. */
export const lines = (file: string): any[] =>
  (existsSync(file) ? readFileSync(file, 'utf8').split('\n') : []).flatMap((line) => {
    try {
      return [JSON.parse(line)]
    } catch {
      return []
    }
  })
