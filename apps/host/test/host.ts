// Drives the built host as a window would: a separate process, JSON-RPC over its standard input and output.
import assert from 'node:assert/strict'
import { execFileSync, spawn } from 'node:child_process'
import { existsSync, lstatSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { delimiter, dirname, join } from 'node:path'
import { createInterface } from 'node:readline'
import type { TestContext } from 'node:test'
import { pathToFileURL } from 'node:url'

const ROOT = join(import.meta.dirname, '..', '..', '..')
const HOST = join(import.meta.dirname, '..', 'dist', 'main.js')

/** Each played by ./stand-in.mjs. Grok and OpenCode speak ACP, in two of its dialects. */
export const AGENTS = ['grok', 'opencode', 'codex', 'claude']

export type Item = { sessionId: string; itemId: string; revision: number; body: Record<string, any> & { kind: string } }

type At = (...path: string[]) => string

/** What a person who works with Claude and Codex has of their own, in the home folder and in the folders below. */
const OWN = {
  '.claude.json': '{"oauthAccount":{"emailAddress":"person@example.invalid"}}',
  '.claude/.credentials.json': '{}', '.claude/settings.json': '{"model":"own"}', '.claude/CLAUDE.md': 'own', '.claude/history.jsonl': '{"display":"own"}\n',
  '.claude/skills/own/SKILL.md': 'own', '.claude/projects/own/own.jsonl': '{}\n',
  '.codex/auth.json': '{}', '.codex/config.toml': 'model = "own"\n', '.codex/AGENTS.md': 'own', '.codex/skills/own/SKILL.md': 'own', '.codex/sessions/own.jsonl': '{}\n'
}
/** The variables of one who keeps it all elsewhere. */
export const elsewhere = (at: At) => ({
  CLAUDE_CONFIG_DIR: at('person', 'elsewhere', '.claude'), CLAUDE_SECURESTORAGE_CONFIG_DIR: at('person', 'elsewhere', '.claude'),
  CODEX_HOME: at('person', 'elsewhere', '.codex'), CODEX_SQLITE_HOME: at('person', 'elsewhere', '.codex')
})
/** All of that as it is now, with how many names each file has: a second one is a way to write into it. */
const theirs = (at: At) =>
  readdirSync(at('person'), { recursive: true, encoding: 'utf8' })
    .filter((path) => /^(\.claude|\.codex|elsewhere)/.test(path))
    .map((path) => [path, lstatSync(at('person', path)).nlink, lstatSync(at('person', path)).isFile() && readFileSync(at('person', path), 'utf8')])
const before = new WeakMap<At, ReturnType<typeof theirs>>()

/** An empty folder for one test, with a workspace, the host's data and the person's home in it. */
export function place(name: string): At {
  const dir = join(ROOT, '_fixtures', 'host-tests', name)
  rmSync(dir, { recursive: true, force: true })
  const at = (...path: string[]) => join(dir, ...path)
  // Without the last one PowerShell keeps its cache in whatever folder it is started in.
  for (const folder of ['workspace', 'data', 'person/AppData/Local']) mkdirSync(at(folder), { recursive: true })
  for (const [path, text] of Object.entries(OWN).flatMap(([path, text]) => [[at('person', path), text], [at('person', 'elsewhere', path), text]] as const)) {
    mkdirSync(dirname(path), { recursive: true })
    writeFileSync(path, text)
  }
  before.set(at, theirs(at))
  // A repository of its own: Orca saves a point to go back to before each turn, in the repository it finds.
  const git = (...args: string[]) =>
    execFileSync('git', ['-c', 'user.name=test', '-c', 'user.email=test@example.invalid', ...args], { cwd: at('workspace') })
  git('init', '--quiet')
  git('commit', '--quiet', '--allow-empty', '--message', 'start')
  const standIn = join(import.meta.dirname, 'stand-in.mjs')
  const commands = Object.fromEntries(AGENTS.map((agent) => [agent, `"${process.execPath}" "${standIn}" ${agent}`]))
  writeFileSync(at('data', 'host.json'), JSON.stringify({ commands }))
  // Signing in and reading limits use the program that is installed. PowerShell starts it, so ./watch.mjs would not see.
  mkdirSync(at('programs'))
  for (const agent of AGENTS) writeFileSync(at('programs', `${agent}.cmd`), `@${commands[agent]} %*\r\n`)
  return at
}
/** Git's own folder and Windows's: enough to work with, and no agent in them. */
const GIT = join(execFileSync('git', ['--exec-path'], { encoding: 'utf8' }).trim(), '..', '..', 'bin')
const WINDOWS = process.env.SystemRoot ?? 'C:\\Windows'
const PROGRAMS = [GIT, join(WINDOWS, 'System32'), join(WINDOWS, 'System32', 'WindowsPowerShell', 'v1.0')]

/** Says until when each account is used up, or that its maker does not know it any more. */
export type Limits = Record<string, number | 'signed out'>
export const limit = (at: (...path: string[]) => string, until: Limits) => writeFileSync(at('limits.json'), JSON.stringify(until))
/** Orca saves within a second who is used up. Killed before that, it tries them once more, and then waits two minutes for
 *  Claude's limits, which no test can read. */
export const saved = () => new Promise((next) => setTimeout(next, 2_000))
/** Signs the person in as `email`, as they would in the window that opens. */
export async function addAccount(host: Awaited<ReturnType<typeof openHost>>, at: (...path: string[]) => string, agent: string, email: string): Promise<string> {
  writeFileSync(at('person.txt'), email)
  return (await host.call('accounts.add', { agent })).accountId
}

export async function until<T>(what: string, read: () => T | undefined | false | null, ms = 15_000): Promise<T> {
  for (const deadline = Date.now() + ms; ; await new Promise((next) => setTimeout(next, 20))) {
    const found = read()
    if (found) return found
    if (Date.now() > deadline) throw new Error(`waited ${ms} ms for ${what}`)
  }
}

/** Whatever a test does, nothing that is the person's own may be changed by it once the host is gone. `test` stops the host if
 *  the test ends without closing it. `more` it may do than the others: `--allow-net`, which
 *  ./watch.mjs keeps to this machine. */
export async function openHost(test: TestContext, at: (...path: string[]) => string, env: Record<string, string> = {}, ...more: string[]) {
  // No network, and no writing but in the test's folder. Its workers, and the programs it starts with Node, inherit this.
  const limits = ['--permission', '--allow-fs-read=*', `--allow-fs-write=${at('*')}`]
  const allowed = ['--allow-child-process', '--allow-worker', '--allow-addons']
  const watch = `--import=${pathToFileURL(join(import.meta.dirname, 'watch.mjs')).href}`
  // Whoever runs the tests may have agents of their own on PATH, or be one, signed in.
  const kept = Object.fromEntries(Object.entries(process.env).filter(([name]) => !/^(PATH$|CLAUDE|ANTHROPIC|CODEX|OPENAI)/i.test(name)))
  const child = spawn(process.execPath, [...limits, ...allowed, ...more, HOST, '--data', at('data')], {
    // The person's home folder is one made up here, so that no test reads the real one.
    env: {
      ...kept, PATH: [at('programs'), ...PROGRAMS].join(delimiter), USERPROFILE: at('person'), HOME: at('person'), APPDATA: at('person'), LOCALAPPDATA: at('person'),
      ...env, GIT_CEILING_DIRECTORIES: at(), NODE_OPTIONS: watch, WATCH: at('watch.jsonl')
    },
    stdio: 'pipe',
    windowsHide: true
  })
  test.after(() => child.kill())
  let log = ''
  child.stderr.on('data', (chunk) => (log += chunk))
  const exited = new Promise<number | null>((resolve) => child.on('exit', resolve))
  const untouched = () => assert.deepEqual(theirs(at), before.get(at), "the person's own Claude and Codex")
  const waiting = new Map<number, (frame: any) => void>()
  const items = new Map<string, Item>()
  const streamed: string[] = []
  const asking = new Map<string, { mayChange: string[]; commands: Record<string, string> }>()
  const beside = new Map<string, any>()
  const notices: { method: string; params: any }[] = []
  const statuses: any[] = []
  const accounts: any[] = []
  let ready = false
  createInterface({ input: child.stdout }).on('line', (line) => {
    const frame = JSON.parse(line)
    if (frame.method === 'ready') ready = true
    else if (frame.method === 'agentSession.status') statuses.push(frame.params)
    else if (frame.method === 'accounts.event') accounts.push(frame.params.makers)
    else if (frame.method === 'agentSession.event') {
      const { sessionId, event, mayChange, commands } = frame.params
      asking.set(sessionId, { mayChange, commands })
      if (event.backgroundTasks !== undefined) beside.set(sessionId, event.backgroundTasks)
      if (event.page) for (const [itemId, item] of items) if (item.sessionId === sessionId) items.delete(itemId)
      for (const gone of event.batch?.removedItemIds ?? []) items.delete(gone)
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
    /** What it last said each conversation's agent has going beside its turn. */
    beside,
    /** What it said of its own accord about rooms and the person, in order. */
    notices,
    /** Every state a conversation was said to be in, in order. */
    statuses,
    /** Every state the accounts were said to be in, in order. */
    accounts,
    log: () => log,
    find: (kind: string, which: (item: Item) => boolean = () => true) =>
      [...items.values()].findLast((item) => item.body.kind === kind && which(item)),
    /** As ending it in the Task Manager does: nothing in it gets to run. */
    async kill() {
      child.kill('SIGKILL')
      await exited
      untouched()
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
      untouched()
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
