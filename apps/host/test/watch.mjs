// Loaded into the host, its workers and the stand-ins it starts. Writes down every address they try to reach and
// every program they start. No address is let through. Of programs, only this Node, git and Windows's own are, so a
// test can never reach the agents installed on this machine, signed in as the person.
import childProcess, { ChildProcess } from 'node:child_process'
import dns from 'node:dns'
import { appendFileSync } from 'node:fs'
import { syncBuiltinESMExports } from 'node:module'
import { Socket } from 'node:net'

const write = (file, what) => appendFileSync(file, `${JSON.stringify({ pid: process.pid, ...what })}\n`)
const refuse = (what) => {
  write(process.env.WATCH_NETWORK, { what })
  return new Error(`watch: ${what} was refused`)
}

const connect = Socket.prototype.connect
Socket.prototype.connect = function (...args) {
  const [options] = Array.isArray(args[0]) ? args[0] : args
  // A pipe to a local process is not an address.
  if (typeof options === 'string' || options?.path) return connect.apply(this, args)
  const error = refuse(`connect ${options?.host ?? 'localhost'}:${options?.port ?? options}`)
  process.nextTick(() => this.destroy(error))
  return this
}
dns.lookup = (host, options, callback) => process.nextTick(callback ?? options, refuse(`lookup ${host}`))

const windows = (process.env.SystemRoot ?? 'C:\\Windows').toLowerCase()
function admit(file, args) {
  const program = String(file).toLowerCase()
  const allowed =
    program === process.execPath.toLowerCase() ||
    program.startsWith(`${windows}\\`) ||
    /(^|[\\/])(cmd|powershell|git)(\.exe)?$/.test(program)
  write(process.env.WATCH_PROGRAMS, { file, args, allowed })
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
