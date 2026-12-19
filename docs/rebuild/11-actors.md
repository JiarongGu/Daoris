# Wave 4a, slice: actors (D5)

> **History (2026-12-19).** The old actors slice (D5) over units whose code is not in the solution. Current truth: [note 36](36-microkernel.md).

Purpose: one way to say who acted. Every actor (root, an agent's session, a role's holder) is minted by the core and known
by the channel the core opened to it; no press, tool call, argument or word selects it. Work's `Door` and its lineage-by-caller,
the Host's agents' pipe, its stdio connector and every per-door refusal are gone. The production lines of kernel, agents, lines,
work and host fell from 6,480 to about 6,450 with it.

## Step 0: MCP over ACP, measured on both real adapters before any code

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

### Served tools over `dynamicTools` (D17, 2026-12-06: Codex is driven over `codex app-server`, not codex-acp)

Codex's connection is its own, so the run's tools are declared on it: `thread/start.dynamicTools` takes `{type: "function", name, description, inputSchema}` for each (`ServedTools.Listed`), and a call is the server request
`item/tool/call {threadId, turnId, callId, tool, namespace?, arguments}`, answered `{contentItems: [{type: "inputText", text}], success}` (`ServedTools.HandleAsync`, the same handler as for `mcp/message`; a call it refuses is
`success: false` with the reason as text). The connection is still the identity, and no endpoint is opened. No `session/request_permission` or approval request is sent for a dynamic tool's call: the door allows it as it does ACP's
own. `thread/resume` has no `dynamicTools` field, so a resumed thread has the tools it was started with (not measured on a real Codex: the frames are the schema's and a stub's).

## Kernel: Actors

- `Actor`: an opaque id never reused, its kind (`Root`, `Agent`, `Job`, `Anonymous`, `Plugin`: one per start of a plugin, `15-bus.md`), the actor that started it (where one did),
  its session (the Daoris session it serves: the `SessionId` of the scope it was minted with, else its own id; `InSession` is whether it differs), its scope (role, session, repository; given at mint, never changed by the actor), the agent kind behind it (absent for a plugin or job), the host's epoch, and why it ended.
- `IActors`: `Mint(kind, startedBy, scope)`, `End`, `Get`, and the epoch's `Root`. `Separation.Allows(checker, session)` is the one predicate of who may check or review what others made: never from a session that made it (a check is of a result: a gate, a reader, a holder reading a change; a review is of a request: Access's Review effect). The session is one Daoris session with its context behind one interface that may be handed over to another agent, so a hand-over part, and any helper a part starts, is minted with its session's id in the scope; a checker or holder is minted with none and is its own. The records are
  facts in one `FactLog` under the home (`actors/`); the Host opens the one instance and hands it to Work and Lines. `Anonymous` is one
  well-known actor, never minted per caller.
- `Describe(id)` words an actor by what the core knows of it, as catalogue keys with arguments (Kernel `Words.json`): `actor.root`, `actor.anonymous`, `actor.job.<unit>` (one key a unit: work, delivery, lines, bus; `actor.job` with the role for any other), `actor.holder` and `actor.agent` (role and the agent behind it; a holder works for no session, as the Daoris assistant, the `assistant` role cast at the machine), `actor.unnamed` (an agent with no role), `actor.plugin` (a plugin's process, named by its id) and `actor.unknown`; the actors are read from an in-memory fold kept as they are appended, never the log. A role is a part of these words (`Wording.Role`: `role.<id>` for a role Daoris names, the name as written for one a workspace configured), as a place is said by `Wording.Place` (`place.machine`, else `place.named` with its path past the machine, never called a repository, since a workspace's place reads the same), so no row shows a role's or a place's id. `Actors.Worded(kind, role, inSession, agent)` is the one wording: `Describe` calls it for an id, and a unit that words an actor it holds no id for (a gate's run by the delivery job, a reader as the reader role's holder, a line's story's speaker) calls it too. Every row and story entry that says who acted uses it, as a part of its words (`Words.Parts`), so no row shows an actor id. `ActorScope` carries the agent.
- Opening the record starts a new epoch: every actor still live from an earlier one is ended `interrupted`, and root is minted.

## Agents: tools ride the agent's own connection

- `StartRequest.Tools`: the tools the caller serves (a name, a description, the fields, each text, a flag, a number or a list and required unless it says optional, and a handler that reads text as given and any other kind as its JSON).
  `ServedTools` (Agents; transport-neutral: a transport gives it a request's method and params and wraps the outcome, and names an ask through `Judged`) answers for the one server `daoris`; `AcpTransport` declares it in `session/new` as one `{ type: "acp" }` server and carries `mcp/message` on that run's connection:
  `server/discover` with the one answer both adapters take, `tools/list`, and `tools/call` taken only with every required field, none it does not name, each of its kind (the schema says each kind); anything else is an MCP method-not-found inside a successful response. A handler still waiting when the run is reaped
  is cancelled with it.
- A permission ask (`session/request_permission`) on the connection is that run's, as before.
- The stub agent calls a served tool on the cue `stub:tool <name> <json>`, so the tests drive the path without a real agent.
- The HTTP-API kind, when built, implements the same interface: its loop calls the handlers directly.

## Lines and Work

- Each part of a line is minted an `Agent` actor, scope role `builder`, its session's id and repository: every part of a line (the first, a resume, a part after a restart, a hand-over) serves that one session. Its tools and its permission asks are
  bound to that part's actor, so a late call on an older part's connection is that part's. The tools are `ask { role, words }`,
  `ask_part { repository, title, brief }` (its act `ask.part`, its actor that part's) and `say { words }`: no line, session or sender field.
- Work's `AskAsync`, `AnswerAsync` and `AcceptAsync` take the `Actor` (and the tier its session reports). Root is `Kind == Root`. An answer
  to a role's question is refused as `own-work` when the answerer shares a session with the asker or any maker of the work (a check, kind `change.check`, or a review alike); a maker
  id this home never minted refuses too, since it cannot be checked. A holder is minted `Agent` with a session of its own and is the
  only actor bound to answer its question.

## Host: one entry

- Root’s seat: the desktop's page through Views' IPC module (`13-window.md`; only the page the app loaded reaches it), or, for the headless
  `daoris-host serve` started with `--seat console` (off otherwise, D8), the console of whoever launched it; a press on either is root’s. The page
  is pinned to its own origin; development mode (devtools on) is not a seat boundary, and a release build runs without it.
- The pipe serves `daoris-host <verb>` from any other process as `Anonymous`: it reads `rows`; every other verb, `agent update` and
  `rollback` among them, is refused as the seat's, so a builder cannot change the agents it runs under.
- Every verb runs in one dispatcher (`Verbs`) with the actor of the channel it came through.

## Behaviours proved (through the executable and the stub agent)

1. A verb typed at the seat is root’s; the same verb through `daoris-host <verb>` is anonymous, and `answer`, `policy` and
   `agent update` are refused there.
2. A builder's `ask` reaches its own line's question with its part's actor as asker; a call with a field the tool does not have is
   refused.
3. The asker, a maker, a part handed over to and a helper of a maker's session are refused as `own-work`, a fresh session of the same model is not; the holder started for the question answers it.
4. A part continued after a restart, or handed over, is minted with the same session id.
5. A host restart ends the previous epoch's actors as interrupted, and the resumed line goes on.

## Not in this slice

The window seat (M2). The product's own work as `Job` actors whose acts carry them (a look, a recovery, a landing recorded by the job
that did it): today a run's and a line's acts write their facts with no actor; only the timers that wake them carry the unit's job. A living process re-attached across a restart, richer scope rules, a check of
`mcpCapabilities.acp` before an agent without it is added, and approvals bound to an exact revision for every question (Delivery's
witness already does it for landing).
