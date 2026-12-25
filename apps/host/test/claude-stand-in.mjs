// Stands in for the `claude` program. Orca's own stand-in plays a fixed script, which cannot repeat the session and
// message ids a real conversation is given; this one does, and otherwise acts like Orca's for the other makers:
// one streamed reply that waits for the test, a question about a command, then a wait to be stopped.
import { appendFileSync, existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { randomUUID } from 'node:crypto'
import { join } from 'node:path'
import { createInterface } from 'node:readline'
import { setTimeout as delay } from 'node:timers/promises'

if (process.argv.includes('--version')) {
  process.stdout.write('2.1.300 (Claude Code)\n')
  process.exit(0)
}
const option = (name) => {
  const at = process.argv.findIndex((argument) => argument === name || argument.startsWith(`${name}=`))
  return at < 0 ? undefined : (process.argv[at].split('=')[1] ?? process.argv[at + 1])
}
const resumed = option('--resume')
const session = resumed ?? option('--session-id') ?? randomUUID()
const model = 'stand-in'
const permissionMode = process.argv.includes('--dangerously-skip-permissions') ? 'bypassPermissions' : (option('--permission-mode') ?? 'default')
const command = process.env.STAND_IN_COMMAND ?? 'pwd'
const report = { resumed: resumed !== undefined, argv: process.argv.slice(2), prompts: [], answers: [], stops: 0 }
const write = () => {
  // A listing of models or commands runs without a conversation.
  if (process.env.STAND_IN_REPORT && process.env.ORCA_AGENT_SESSION_ID) writeFileSync(process.env.STAND_IN_REPORT, JSON.stringify(report))
}

// Claude keeps a transcript in the account's folder, and Orca looks for it before it resumes.
const transcripts = join(process.env.CLAUDE_CONFIG_DIR, 'projects', process.cwd().replace(/[^a-zA-Z0-9]/g, '-'))
const remember = (frame) => {
  mkdirSync(transcripts, { recursive: true })
  appendFileSync(join(transcripts, `${session}.jsonl`), `${JSON.stringify({ ...frame, sessionId: session })}\n`)
}

const send = (frame) => process.stdout.write(`${JSON.stringify(frame)}\n`)
const say = (frame) => send({ session_id: session, uuid: randomUUID(), parent_tool_use_id: null, ...frame })
const usage = { input_tokens: 1, output_tokens: 1 }
const message = (content) => ({ id: `msg_${randomUUID()}`, type: 'message', role: 'assistant', model, content, stop_reason: null, usage })
const answers = new Map()
let stopped = () => {}

async function turn() {
  const stop = new Promise((resolve) => (stopped = resolve))
  const reply = message([{ type: 'text', text: 'Guest claude reply.' }])
  const event = (value) => say({ type: 'stream_event', event: value })
  event({ type: 'message_start', message: { ...reply, content: [] } })
  event({ type: 'content_block_start', index: 0, content_block: { type: 'text', text: '' } })
  event({ type: 'content_block_delta', index: 0, delta: { type: 'text_delta', text: 'Guest claude ' } })
  while (process.env.STAND_IN_ACK && !existsSync(process.env.STAND_IN_ACK)) await delay(10)
  event({ type: 'content_block_delta', index: 0, delta: { type: 'text_delta', text: 'reply.' } })
  event({ type: 'content_block_stop', index: 0 })
  say({ type: 'assistant', message: reply })
  remember({ type: 'assistant', uuid: randomUUID(), message: reply })

  const id = `toolu_${randomUUID()}`
  say({ type: 'assistant', message: message([{ type: 'tool_use', id, name: 'Bash', input: { command } }]) })
  const request_id = randomUUID()
  const answered = new Promise((resolve) => answers.set(request_id, resolve))
  send({
    type: 'control_request',
    request_id,
    request: { subtype: 'can_use_tool', tool_name: 'Bash', input: { command }, tool_use_id: id }
  })
  report.answers.push(await answered)
  write()
  await stop
  say({ type: 'result', subtype: 'error_during_execution', is_error: false, duration_ms: 1, duration_api_ms: 1, num_turns: 1, total_cost_usd: 0, usage, modelUsage: {}, permission_denials: [] })
}

createInterface({ input: process.stdin })
  .on('line', (line) => {
    const frame = JSON.parse(line)
    if (frame.type === 'control_request') {
      const { subtype } = frame.request
      const response = subtype === 'get_settings' ? { model, permissionMode } : { commands: [], models: [], capabilities: ['msg_lifecycle_v1'] }
      send({ type: 'control_response', response: { subtype: 'success', request_id: frame.request_id, response } })
      if (subtype === 'initialize') say({ type: 'system', subtype: 'init', model, cwd: process.cwd(), tools: ['Bash'], permissionMode })
      if (subtype === 'interrupt') {
        report.stops += 1
        write()
        stopped()
      }
    } else if (frame.type === 'control_response') {
      answers.get(frame.response.request_id)?.(frame.response.response)
    } else if (frame.type === 'user') {
      report.prompts.push(frame.message.content)
      write()
      remember({ ...frame, uuid: frame.uuid ?? randomUUID() })
      send({ ...frame, session_id: session })
      void turn()
    }
  })
  .on('close', () => process.exit(0))
