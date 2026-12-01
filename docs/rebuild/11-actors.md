# Wave 4a, slice: actors (D380)

Purpose: one way to say who acted. Every actor (the owner, an agent's session, the product's own job) is minted by the core
and known by the channel the core opened to it; every act carries that identity; no press, tool call, argument or word
selects it. The slice deletes Work's `Door` and its lineage-by-caller, the Host's agents' pipe, its stdio connector
(`daoris-host connect`, `McpServer`) and every per-door refusal. Kernel, Host and Work production lines do not rise net;
if the actors module needs a special case per kind beyond how each kind is admitted, the design is retired.

## Step 0, measured before any code (recorded like 10-real's shapes)

Both adapters declare MCP over ACP (`agentCapabilities.mcpCapabilities.acp`): a server of `{ type: "acp", name, serverId }`
in `session/new`'s `mcpServers` is served by the client, and the agent sends each MCP request to it as an ACP request
`mcp/message` (MCP revision 2026-07-28; the envelope names the server and the inner MCP message; an inner MCP error rides a
successful ACP response). Record, with the real set (claude-agent-acp and codex-acp at the toolchain's versions): the
`initialize` capability, one `tools/list` and one `tools/call` as each adapter sends them, and what each does when the
client answers an MCP error. Scrub the recording as 10-real does. If either adapter does not serve an `acp` server to its
model, stop and say so in the hand-back: the fallback is decided then, one way for both, never one per adapter.

### Recorded (claude-agent-acp 0.113.0, codex-acp 2.12.1, scrubbed; both serve an `acp` server to their model)

- `initialize` answers `agentCapabilities.mcpCapabilities`: Claude `{http:true, sse:true, acp:true}`, Codex `{acp:true, http:true, sse:false}`.
- `session/new` takes `mcpServers: [{ type: "acp", name, serverId }]`. The agent then sends, as an ACP request, `mcp/message`
  with flat params `{ serverId, requestId, method, params, sessionId?, toolCallId? }` (Claude names the session and the tool call
  on a `tools/call`; Codex puts its call id in `params._meta`). The inner `params._meta` carries the protocol version `2026-07-28`,
  the client info and capabilities. Neither adapter sends `initialize`: the first request is `server/discover`, then `tools/list`,
  then `tools/call` with `params: { name, arguments, _meta }`. The client's ACP response carries the inner outcome directly,
  `{ result }` or `{ error: { code, message } }`; an inner error rides a successful ACP response.
- What each demands of the answer to `server/discover`: Claude accepts `{ supportedVersions, capabilities, serverInfo }`. Codex fails
  the server's start ("expect initialized result") for that, and for an `InitializeResult` shape (a `protocolVersion`) in any
  version; it takes `{ supportedVersions: ["2026-07-28"], resultType: "complete", ttlMs: 0, cacheScope: "private", capabilities: { tools: {} }, serverInfo: { name, version } }`
  (no `protocolVersion`). One answer serves both. `tools/list` is `{ tools: [{ name, description, inputSchema }] }`, `tools/call`
  is `{ content: [{ type: "text", text }], isError: false }`.
- A tool's result reaches the model in both (Claude: `tool_call_update` `completed` with the text; Codex: `rawOutput.result.content`).
  An inner MCP error: Claude shows the message as the failed call's output, Codex as `Mcp error: -32000: <message>`; both turns end
  normally and the model repeats the error. No `session/request_permission` arrived for the tool in either run (Codex's own
  auto-review approved it); permission asks stay as they are.

## Kernel: Actors

- `ActorId` (opaque, minted, never reused); `ActorKind` `Owner | Agent | Job | Anonymous`; an `Actor` record: id, kind,
  started-by (the actor whose act started it; none for the owner's seat), family, scope (role, line, repository; given at
  mint, never changed by the actor), epoch, ended (when, why).
- `IActors`: `Mint(kind, startedBy, family: Inherit | Fresh, scope)`, `End(id, why)`, `Get(id)`, `SameFamily(a, b)`. Kept as
  facts in one `FactLog` under the home (`actors/`). `Anonymous` is one well-known actor, never minted per caller.
- A new epoch at each host start ends every actor of the previous epoch `interrupted`.

## Agents: tools ride the agent's own connection

- `StartRequest.Connectors` (stdio programs) is replaced by `Tools`: a named tool set the caller serves (each tool: name,
  description, input schema, a handler `(arguments, ct) -> text`). `AcpDoor` declares it in `session/new` as one
  `{ type: "acp" }` server and answers `mcp/message` for it on that run's connection: MCP `initialize` (if sent),
  `tools/list`, `tools/call`; anything else an MCP method-not-found inside a successful response.
- A permission ask (`session/request_permission`) on the connection is already that run's: unchanged.
- The stub agent learns to call an `acp` server's tool (a prompt `stub:ask <role> <words>` and `stub:say <words>`), so the
  tests drive the path without a real agent.
- The HTTP-API kind, when built, implements the same interface: its loop calls `Tools` handlers directly.

## Lines and Work

- A line's builder is minted (`Agent`, started-by the job that started the line, `Fresh` family, scope line + role
  `build`); a part after a restart or a refused resume is minted `Inherit` from the previous part. The tools a line serves
  are `ask { role, words }` and `say { words }`: no line, session or sender field; an extra field is refused by the schema.
- Work's `Channel(Door, Who, Lineage, Tier)` becomes the `Actor` plus the tier its session reports. `IsOwner` is
  `actor.Kind == Owner`. The own-work refusal becomes the one predicate: not counted when the answerer shares a family with
  the asker or with a producer of the work judged. Holders are minted `Agent`, `Fresh`, scope their role.
- Looks, recovery and landing each run as a `Job` actor started by the act that caused them.

## Host: one entry

- The owner's seat: the console that runs `daoris-host serve` takes the verbs on its standard input, one line each, and
  answers on its output. A press there is the owner's.
- The pipe stays only for `daoris-host <verb>` from any other process, which is `Anonymous`: `rows` and `none`-class acts;
  an owner-class verb is refused saying it is the seat's. The agents' pipe, `connect` and `McpServer` are deleted.
- Every verb goes through one dispatcher with the actor; `Verbs` no longer builds a channel of its own.

## Behaviours to prove (tests first, through the executable and the stub agent)

1. A verb typed at the seat is the owner's; the same verb through `daoris-host <verb>` from another process is anonymous,
   and `answer` / `policy accept` are refused there.
2. A builder's `ask` reaches its own line's question with the builder as asker; its tools take no line, and a call that
   carries one is refused.
3. A helper of the builder's family answering the builder's question is recorded and not counted; a holder commissioned
   fresh is counted.
4. A part continued after a restart is the same family as the part before it, and its answer to the earlier part's
   question is not counted.
5. A host restart ends the previous epoch's actors as interrupted, and the resumed line goes on.
6. A look and a landing are each recorded with a `Job` actor.

## Not in this slice

The window seat (M2), a living process re-attached across a restart, richer scope rules, and approvals bound to an exact
revision for every question (Delivery's witness already does it for landing).
