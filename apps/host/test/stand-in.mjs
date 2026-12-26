// Stands in for an agent's program: `node stand-in.mjs <grok|opencode|codex|claude> <its arguments>`. A real process
// speaking the maker's real protocol, doing the same thing whichever it is: it writes two pieces of an answer, waiting
// between them for the file STAND_IN_GO, asks to run a command, and then waits to be stopped. It runs nothing. A message
// can say in JSON what to ask: { command }, { title, command } for a maker whose question shows a title, with { also }
// for a command it has running beside, or { reads: path }.
// With STAND_IN_QUESTIONS, a list of { question, options }, it asks those instead. With STAND_IN_STAYS it starts
// a program of its own and leaves neither when its input closes nor of itself. What it was told goes to STAND_IN_REPORT.
// With STAND_IN_SCRIPT, a module, it works through that instead and ends its turn: see ./notice.mjs. While the file
// STAND_IN_BROKEN names is there, it does not start.
import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { appendFileSync, existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { createInterface } from 'node:readline'
import { setTimeout as delay } from 'node:timers/promises'
import { pathToFileURL } from 'node:url'

const [, , agent, ...args] = process.argv
const VERSIONS = { grok: '0.1.0', opencode: '1.18.31', codex: 'codex-cli 0.158.0', claude: '2.1.300 (Claude Code)' }
if (args.includes('--version')) {
  console.log(VERSIONS[agent])
  process.exit(0)
}
if (process.env.STAND_IN_BROKEN && existsSync(process.env.STAND_IN_BROKEN)) process.exit(1)
if (agent === 'opencode' && args[0] === 'models') {
  console.log('stand/in\n{\n  "name": "Stand-in"\n}')
  process.exit(0)
}

/** What a message says to ask about. */
function order(heard) {
  const text = typeof heard === 'string' ? heard : heard.map((part) => part.text ?? '').join('')
  return { command: 'pwd', ...(text.startsWith('{') ? JSON.parse(text) : {}) }
}
/** The folder it was given for its account. */
const account = process.env[{ grok: 'GROK_HOME', opencode: 'XDG_DATA_HOME', codex: 'CODEX_HOME', claude: 'CLAUDE_CONFIG_DIR' }[agent]]
const questions = JSON.parse(process.env.STAND_IN_QUESTIONS ?? 'null')
const report = { pid: process.pid, account, resumed: false, heard: [], answer: null, stopped: false }
function told(what) {
  Object.assign(report, what)
  // Orca also starts an agent to list its models or commands; that one is in no conversation.
  if (process.env.STAND_IN_REPORT && process.env.ORCA_AGENT_SESSION_ID) writeFileSync(process.env.STAND_IN_REPORT, JSON.stringify(report))
}

const send = (frame) => process.stdout.write(`${JSON.stringify(frame)}\n`)
const waiting = new Map()
/** Sends a request of the agent's own and waits for the reply. */
const ask = (id, frame) =>
  new Promise((resolve) => {
    waiting.set(id, resolve)
    send(frame)
  })
let stop = () => {}

const script = process.env.STAND_IN_SCRIPT && (await import(pathToFileURL(process.env.STAND_IN_SCRIPT).href)).default
/** The MCP servers it was started with, by name: each an address and what to send along. */
let servers = {}
async function callTool(name, input) {
  const { url, headers } = servers.daoris
  const token = Object.entries(headers).map(([key, value]) => [key, value.replace(/\$\{(\w+)\}/g, (_, variable) => process.env[variable])])
  const response = await fetch(url, {
    method: 'POST',
    headers: { ...Object.fromEntries(token), 'content-type': 'application/json', accept: 'application/json, text/event-stream' },
    body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name, arguments: input } })
  })
  return (await response.json()).result.content[0].text
}

/** The one thing it does; `say` puts each step into the maker's words. */
async function turn(heard, say) {
  if (script) {
    const stopped = new Promise((resolve) => (stop = () => resolve(false)))
    const text = heard.map((part) => part.text).join('')
    // It asks leave for each, as its maker does where nothing says that it need not.
    const tool = (name, input, server = 'daoris') => say.use({ server, name, input }, () => (server === 'daoris' ? callTool(name, input) : 'looked up'))
    const words = { agent, heard: text, tools: Object.keys(servers), write: say.write, mayRun: async (what) => (await say.ask({ command: what })) === 'allow', tool }
    const how = await Promise.race([stopped, script(words).then((said) => (said?.failed ? said : true))])
    return how.failed ? say.fail(how.failed) : say.end(how)
  }
  // As an agent leaves a server running.
  const own = process.env.STAND_IN_STAYS && spawn(process.execPath, ['-e', 'setInterval(() => {}, 1000)'], { detached: true, stdio: 'ignore' })
  told({ heard: [...report.heard, heard], ...(own ? { started: own.pid } : {}) })
  const stopped = new Promise((resolve) => (stop = resolve))
  say.piece('First words')
  while (process.env.STAND_IN_GO && !existsSync(process.env.STAND_IN_GO)) await delay(10)
  say.piece(' and the rest.')
  say.whole?.('First words and the rest.')
  told({ answer: await (questions ? say.choose() : say.ask(order(heard))) })
  await stopped
  told({ stopped: true })
  say.end()
}

const acp = {
  handle({ id, method, params, result }) {
    if (method === undefined) return waiting.get(id)?.(result)
    const reply = (value) => send({ jsonrpc: '2.0', id, result: value })
    const models = { currentModelId: 'stand/in', availableModels: [{ modelId: 'stand/in', name: 'Stand-in' }] }
    if (method === 'initialize') {
      const agentCapabilities = { loadSession: true, promptCapabilities: { image: true } }
      return reply({ protocolVersion: 1, agentCapabilities, agentInfo: { name: agent, version: VERSIONS[agent] }, _meta: { modelState: models } })
    }
    if (params?.mcpServers) {
      servers = Object.fromEntries(params.mcpServers.map(({ name, url, headers }) => [name, { url, headers: Object.fromEntries(headers.map((one) => [one.name, one.value])) }]))
    }
    if (method === 'session/new') return reply({ sessionId: `ses_${randomUUID()}`, models })
    if (method === 'session/load') return told({ resumed: true }), reply({})
    if (method === 'session/cancel') return stop()
    if (method === 'session/prompt') {
      const { sessionId } = params
      const _meta = { promptId: params._meta?.promptId }
      const update = (value) => send({ jsonrpc: '2.0', method: 'session/update', params: { sessionId, update: value, _meta } })
      const messageId = `msg_${randomUUID()}`
      const toolCallId = `call_${randomUUID()}`
      const permitted = async (toolCall) => {
        const options = [
          { optionId: 'yes', name: 'Allow', kind: 'allow_once' },
          { optionId: 'no', name: 'Reject', kind: 'reject_once' }
        ]
        const request = { jsonrpc: '2.0', id: toolCall.toolCallId, method: 'session/request_permission', params: { sessionId, toolCall, options } }
        return { yes: 'allow', no: 'deny' }[(await ask(toolCall.toolCallId, request)).outcome.optionId]
      }
      return void turn(params.prompt, {
        piece: (text) => update({ sessionUpdate: 'agent_message_chunk', messageId, content: { type: 'text', text } }),
        write: (text) => update({ sessionUpdate: 'agent_message_chunk', messageId: `msg_${randomUUID()}`, content: { type: 'text', text } }),
        // As OpenCode does: a row for the call first, then the question, whose title is the command or the file.
        async ask({ command, title = command, reads, also }) {
          if (also) update({ sessionUpdate: 'tool_call', toolCallId: `${toolCallId}-also`, title: also, kind: 'execute', status: 'in_progress', rawInput: { command: also } })
          const call = reads ? { title: 'read', kind: 'read', rawInput: { filePath: reads } } : { title, kind: 'execute', rawInput: { command } }
          const toolCall = { toolCallId, status: 'pending', ...call, title: reads ?? title }
          update({ sessionUpdate: 'tool_call', toolCallId, status: 'pending', ...call })
          return permitted(toolCall)
        },
        // Grok calls every server's tools through one of its own; OpenCode puts the server and the tool in one name.
        async use({ server, name, input }, call) {
          const toolCallId = `call_${randomUUID()}`
          const through = { title: 'use_tool', rawInput: { tool_name: `${server}__${name}`, arguments: input }, _meta: { 'x.ai/tool': { name: 'use_tool' } } }
          const toolCall = { toolCallId, kind: 'other', status: 'pending', ...(agent === 'grok' ? through : { title: `${server}_${name}`, rawInput: input }) }
          update({ sessionUpdate: 'tool_call', ...toolCall })
          const said = (await permitted(toolCall)) === 'allow' ? await call() : 'refused'
          update({ sessionUpdate: 'tool_call_update', toolCallId, status: 'completed' })
          return said
        },
        // Grok's own request. Orca keeps OpenCode 1.x from asking, since it could not take the answer.
        async choose() {
          const asked = questions.map(({ question, options }) => ({ question, options: options.map((label) => ({ label })) }))
          const request = { jsonrpc: '2.0', id: toolCallId, method: '_x.ai/ask_user_question', params: { sessionId, toolCallId, questions: asked } }
          return (await ask(toolCallId, request)).answers
        },
        fail: (message) => send({ jsonrpc: '2.0', id, error: { code: -32000, message } }),
        end: (finished) => reply({ stopReason: finished ? 'end_turn' : 'cancelled' })
      })
    }
    if (id !== undefined) send({ jsonrpc: '2.0', id, error: { code: -32601, message: 'Method not found' } })
  }
}

let threadId
const codex = {
  handle({ id, method, params, result }) {
    if (method === undefined) return waiting.get(id)?.(result)
    if (id === undefined) return
    const reply = (value) => send({ id, result: value })
    const notify = (name, value) => send({ method: name, params: { threadId, ...value } })
    const LISTS = {
      'model/list': { data: [{ model: 'stand-in', displayName: 'Stand-in', isDefault: true, supportedReasoningEfforts: [] }], nextCursor: null },
      'config/read': { config: {} },
      'account/read': { account: null, requiresOpenaiAuth: false },
      'skills/list': { data: [] },
      'thread/backgroundTerminals/list': { data: [], nextCursor: null },
      'thread/turns/list': { data: [], nextCursor: null },
      initialize: {},
      'skills/extraRoots/set': {}
    }
    if (method in LISTS) return reply(LISTS[method])
    if (method === 'thread/start' || method === 'thread/resume') {
      threadId = params.threadId ?? randomUUID()
      if (method === 'thread/resume') told({ resumed: true })
      const { 'mcp_servers.daoris.url': url, 'mcp_servers.daoris.http_headers': headers } = params.config ?? {}
      if (url) servers = { daoris: { url, headers } }
      return reply({ thread: { id: threadId }, model: 'stand-in' })
    }
    if (method === 'turn/interrupt') return reply({}), stop()
    if (method === 'turn/start') {
      const turnId = randomUUID()
      const itemId = `reply-${turnId}`
      reply({ turn: { id: turnId, status: 'inProgress' } })
      notify('thread/status/changed', { status: { type: 'active' } })
      notify('turn/started', { turn: { id: turnId, status: 'inProgress' } })
      const echo = { type: 'userMessage', id: `user-${turnId}`, clientId: params.clientUserMessageId, content: [] }
      notify('item/started', { turnId, item: echo })
      notify('item/completed', { turnId, item: echo })
      notify('item/started', { turnId, item: { type: 'agentMessage', id: itemId, text: '' } })
      return void turn(params.input, {
        piece: (delta) => notify('item/agentMessage/delta', { turnId, itemId, delta }),
        whole: (text) => notify('item/completed', { turnId, item: { type: 'agentMessage', id: itemId, text } }),
        write(text) {
          const id = `reply-${randomUUID()}`
          notify('item/started', { turnId, item: { type: 'agentMessage', id, text: '' } })
          notify('item/completed', { turnId, item: { type: 'agentMessage', id, text } })
        },
        async ask({ command }) {
          const call = { type: 'commandExecution', id: `command-${turnId}`, command, cwd: process.cwd(), status: 'inProgress', commandActions: [] }
          notify('item/started', { turnId, item: call })
          const request = { threadId, turnId, itemId: call.id, command, availableDecisions: ['accept', 'decline', 'cancel'] }
          const { decision } = await ask(turnId, { id: turnId, method: 'item/commandExecution/requestApproval', params: request })
          return { accept: 'allow', decline: 'deny' }[decision]
        },
        async use({ server, name, input }, call) {
          const id = `tool-${randomUUID()}`
          const item = { type: 'mcpToolCall', id, server, tool: name, arguments: input }
          notify('item/started', { turnId, item: { ...item, status: 'inProgress' } })
          const _meta = { codex_approval_kind: 'mcp_tool_call', tool_params: input }
          const message = `Allow the ${server} MCP server to run tool "${name}"?`
          const request = { threadId, turnId, serverName: server, mode: 'form', message, requestedSchema: { type: 'object', properties: {} }, _meta }
          const { action } = await ask(id, { id, method: 'mcpServer/elicitation/request', params: request })
          const said = action === 'accept' ? await call() : 'refused'
          notify('item/completed', { turnId, item: { ...item, status: 'completed' } })
          return said
        },
        async choose() {
          const asked = questions.map(({ question, options }, at) => ({ id: `question-${at}`, header: question, question, options: options.map((label) => ({ label })) }))
          const request = { threadId, turnId, itemId: `question-${turnId}`, questions: asked }
          const { answers } = await ask(turnId, { id: turnId, method: 'item/tool/requestUserInput', params: request })
          return Object.fromEntries(asked.map(({ id, question }) => [question, answers[id].answers[0]]))
        },
        fail(message) {
          const error = { message, codexErrorInfo: null, additionalDetails: null }
          notify('error', { turnId, willRetry: false, error })
          notify('thread/status/changed', { status: { type: 'idle' } })
          notify('turn/completed', { turn: { id: turnId, status: 'failed', error } })
        },
        end(finished) {
          notify('thread/status/changed', { status: { type: 'idle' } })
          notify('turn/completed', { turn: { id: turnId, status: finished ? 'completed' : 'interrupted' } })
        }
      })
    }
    send({ id, error: { code: -32601, message: 'method not found' } })
  }
}

function claudeStandIn() {
  const option = (name) => {
    const at = args.findIndex((argument) => argument === name || argument.startsWith(`${name}=`))
    return at < 0 ? undefined : (args[at].split('=')[1] ?? args[at + 1])
  }
  const resumed = option('--resume')
  const session = resumed ?? option('--session-id') ?? randomUUID()
  if (resumed) report.resumed = true
  servers = JSON.parse(option('--mcp-config') ?? '{}').mcpServers ?? {}
  const permissionMode = args.includes('--dangerously-skip-permissions') ? 'bypassPermissions' : (option('--permission-mode') ?? 'default')
  const model = 'stand-in'
  const usage = { input_tokens: 1, output_tokens: 1 }
  const message = (content) => ({ id: `msg_${randomUUID()}`, type: 'message', role: 'assistant', model, content, stop_reason: null, usage })
  const say = (frame) => send({ session_id: session, uuid: randomUUID(), parent_tool_use_id: null, ...frame })
  // Claude keeps a transcript in the account's folder, and Orca looks for it before it resumes.
  const remember = (frame) => {
    const folder = join(process.env.CLAUDE_CONFIG_DIR, 'projects', process.cwd().replace(/[^a-zA-Z0-9]/g, '-'))
    mkdirSync(folder, { recursive: true })
    appendFileSync(join(folder, `${session}.jsonl`), `${JSON.stringify({ uuid: randomUUID(), ...frame, sessionId: session })}\n`)
  }
  const mayUse = (name, input) => {
    const id = `toolu_${randomUUID()}`
    say({ type: 'assistant', message: message([{ type: 'tool_use', id, name, input }]) })
    return ask(id, { type: 'control_request', request_id: id, request: { subtype: 'can_use_tool', tool_name: name, input, tool_use_id: id } })
  }
  return {
    handle(frame) {
      if (frame.type === 'control_response') return waiting.get(frame.response.request_id)?.(frame.response.response)
      if (frame.type === 'control_request') {
        const { subtype } = frame.request
        const response =
          subtype === 'get_settings' ? { model, permissionMode } : { commands: [], models: [], capabilities: ['msg_lifecycle_v1'] }
        send({ type: 'control_response', response: { subtype: 'success', request_id: frame.request_id, response } })
        if (subtype === 'initialize') say({ type: 'system', subtype: 'init', model, cwd: process.cwd(), tools: ['Bash'], permissionMode })
        if (subtype === 'interrupt') stop()
        return
      }
      if (frame.type !== 'user') return
      remember(frame)
      send({ ...frame, session_id: session })
      const event = (value) => say({ type: 'stream_event', event: value })
      const reply = message([])
      event({ type: 'message_start', message: reply })
      event({ type: 'content_block_start', index: 0, content_block: { type: 'text', text: '' } })
      void turn(frame.message.content, {
        piece: (text) => event({ type: 'content_block_delta', index: 0, delta: { type: 'text_delta', text } }),
        whole(text) {
          event({ type: 'content_block_stop', index: 0 })
          const whole = { type: 'assistant', message: { ...reply, content: [{ type: 'text', text }] } }
          say(whole)
          remember(whole)
        },
        write(text) {
          const whole = { type: 'assistant', message: message([{ type: 'text', text }]) }
          say(whole)
          remember(whole)
        },
        use: async ({ server, name, input }, call) => ((await mayUse(`mcp__${server}__${name}`, input)).behavior === 'allow' ? call() : 'refused'),
        ask: async ({ command, reads }) => (await (reads ? mayUse('Read', { file_path: reads }) : mayUse('Bash', { command }))).behavior,
        async choose() {
          const asked = questions.map(({ question, options }) => ({ header: question, question, multiSelect: false, options: options.map((label) => ({ label, description: label })) }))
          return (await mayUse('AskUserQuestion', { questions: asked })).updatedInput.answers
        },
        fail(text) {
          say({ type: 'assistant', error: 'rate_limit', message: { ...message([{ type: 'text', text }]), model: '<synthetic>' } })
          say({ type: 'result', subtype: 'success', is_error: true, result: text, duration_ms: 1, duration_api_ms: 1, num_turns: 1, total_cost_usd: 0, usage, modelUsage: {}, permission_denials: [] })
        },
        end: (finished) =>
          say({ type: 'result', subtype: finished ? 'success' : 'error_during_execution', is_error: false, duration_ms: 1, duration_api_ms: 1, num_turns: 1, total_cost_usd: 0, usage, modelUsage: {}, permission_denials: [] })
      })
    }
  }
}

const { handle } = { grok: acp, opencode: acp, codex, claude: agent === 'claude' && claudeStandIn() }[agent]
createInterface({ input: process.stdin })
  .on('line', (line) => handle(JSON.parse(line)))
  .on('close', () => (process.env.STAND_IN_STAYS ? setInterval(() => {}, 1000) : process.exit(0)))
