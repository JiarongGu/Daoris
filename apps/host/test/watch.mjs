// Loaded into the host, its workers and the stand-ins it starts, all of which Node itself keeps from the network and
// from writing outside the test's folder (see ./host.ts). Writes down what Node refused, what was started, and keeps
// programs to this Node, git and Windows's own, so a test never reaches the agents installed here, signed in as the person.
import childProcess, { ChildProcess } from 'node:child_process'
import { subscribe } from 'node:diagnostics_channel'
import { appendFileSync } from 'node:fs'
import { syncBuiltinESMExports } from 'node:module'
import { Socket } from 'node:net'
import { isMainThread } from 'node:worker_threads'

// Asked before anything is written down: Node counts the question as a try.
const online = process.permission?.has('net')
const write = (what) => appendFileSync(process.env.WATCH, `${JSON.stringify({ pid: process.pid, ...what })}\n`)
for (const kind of ['fs', 'net']) subscribe(`node:permission-model:${kind}`, (refused) => write({ refused }))
if (!isMainThread) write({ thread: process.argv[1] })

// Where a test lets it on the network, that is the loopback address, where the host serves its tools.
if (online) {
  const connect = Socket.prototype.connect
  Socket.prototype.connect = function (...args) {
    const { host, path } = args.flat()[0] ?? {}
    if (path === undefined && host !== '127.0.0.1') {
      write({ refused: { permission: 'Net', resource: host } })
      throw Object.assign(new Error(`watch: connecting to ${host} was refused`), { code: 'ECONNREFUSED' })
    }
    return connect.apply(this, args)
  }
}

const windows = (process.env.SystemRoot ?? 'C:\\Windows').toLowerCase()
function admit(file, args) {
  const program = String(file).toLowerCase()
  const allowed =
    program === process.execPath.toLowerCase() ||
    program.startsWith(`${windows}\\`) ||
    /(^|[\\/])(cmd|powershell|git)(\.exe)?$/.test(program)
  write(allowed ? { started: file, args } : { refused: { permission: 'Program', resource: file } })
  if (!allowed) throw Object.assign(new Error(`watch: starting ${file} was refused`), { code: 'ENOENT' })
}
const start = ChildProcess.prototype.spawn
ChildProcess.prototype.spawn = function (options) {
  admit(options.file, options.args)
  return start.call(this, options)
}
for (const name of ['spawnSync', 'execFileSync', 'execSync']) {
  const original = childProcess[name]
  childProcess[name] = (file, ...rest) => {
    admit(name === 'execSync' ? 'cmd' : file, rest[0])
    return original(file, ...rest)
  }
}
syncBuiltinESMExports()
