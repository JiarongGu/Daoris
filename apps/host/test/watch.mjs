// Loaded into the host, its workers and the stand-ins it starts, all of which Node itself keeps from the network and
// from writing outside the test's folder (see ./host.ts). Writes down what Node refused, what was started, and keeps
// programs to this Node, git and Windows's own, so a test never reaches the agents installed here, signed in as the person.
import childProcess, { ChildProcess } from 'node:child_process'
import { subscribe } from 'node:diagnostics_channel'
import fs, { appendFileSync } from 'node:fs'
import { syncBuiltinESMExports } from 'node:module'
import { Socket } from 'node:net'
import { dirname, resolve, sep } from 'node:path'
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
  // A sign-in gets a console window of its own. Not in a test, while a person works at this computer.
  const at = options.args?.indexOf('start') ?? -1
  if (at > 0 && options.args[at + 2] === '/wait') options.args.splice(at + 2, 0, '/b')
  return start.call(this, options)
}
for (const name of ['spawnSync', 'execFileSync', 'execSync']) {
  const original = childProcess[name]
  childProcess[name] = (file, ...rest) => {
    admit(name === 'execSync' ? 'cmd' : file, rest[0])
    return original(file, ...rest)
  }
}

// The accounts of one maker share their conversations through links between folders, and Node, kept as it is here, makes
// none at all. Windows makes them, within the test's folder.
const within = (path) => resolve(path).toLowerCase().startsWith(dirname(process.env.WATCH).toLowerCase() + sep)
function link(original, target, path, type) {
  if (type !== 'junction' || !within(target) || !within(path)) return original(target, path, type)
  childProcess.execFileSync('cmd', ['/d', '/c', 'mklink', '/J', path, target], { stdio: 'ignore', windowsHide: true })
}
const { symlinkSync } = fs
const { symlink } = fs.promises
fs.symlinkSync = (...about) => link(symlinkSync, ...about)
fs.promises.symlink = async (...about) => link(symlink, ...about)
// It has no fsync either, and Orca wants one before it takes a copied conversation for written.
const file = await fs.promises.open(process.env.WATCH, 'a')
Object.getPrototypeOf(file).sync = async () => {}
await file.close()
syncBuiltinESMExports()
