---
name: orca-index
when: you design a fix, a mechanism or a window surface (a provider door, a process and its shutdown, an instance or profile lock, accounts and limits, permissions and asks, an agent feed, settings), or meet a problem another desktop for coding agents must have met
---
# Orca, indexed: where another desktop for coding agents already solved it

Orca (the `stablyai/orca` repository, Electron and TypeScript) is a desktop for coding agents, and it has met most
mechanisms Daoris meets. This index was read from a clone of the Orca repository at commit `94436098b37` (4 December
2026). Orca is MIT: take its designs and checklists, and never paste its code into this C# product without its notice.
The owner's split: Claude Desktop is the window's design philosophy (the session is the unit); Orca is the reference for
mechanisms, permission carry and agent compatibility, not for its workspace model (worktree cards, tabs, panes).

Start a fix, a brief, an audit or a review by finding the job below and reading the Orca files named, then say in the
change what was taken and what was not. Paths are relative to the Orca repository's root and were checked in the clone;
`not verified` marks a claim that was not. Nothing of Orca was run. The digests behind this index were read at that
commit and may lag Orca's main. *Taken* names the Daoris unit or note; *to take* names the open work that
carries it, by topic; *rejected* gives the reason. Notes like `05-lines.md` are in `docs/rebuild/`.

## Providers and doors

- **Claude over stream-json.** `src/main/claude/claude-stream-json-connection.ts`,
  `src/main/claude/child-process/claude-agent-sdk-process-spawn.ts`, `src/main/claude/structured/journal/claude-usage-limits.ts`.
  The Agent SDK spawns the `claude` CLI; identity, usage, limits as data (`rate_limit_event`), permission asks
  (`can_use_tool`) and served tools (`mcp_message`) ride its stdio. Daoris: to take (the Claude transport over
  stream-json, after the Codex transport; then the Claude sign-in and install).
- **Codex over `codex app-server`.** `src/main/codex/app-server/codex-app-server-handshake.ts`,
  `src/main/codex/app-server/codex-app-server-notification-schema.ts`, `src/main/codex/structured/prompts/codex-server-request-disposition.ts`,
  `src/main/codex/structured/catalog/codex-usage-limits.ts`. JSON-RPC over stdio; typed limits (`codexErrorInfo`),
  approval requests, thread status. Daoris: taken (`CodexTransport` in Drivers, D17); `account/read` already reads
  the account (`Adapters.cs`, `UsageReads.cs`).
- **Every other agent through one ACP client, a dialect each.** `src/main/acp/acp-dialects/acp-dialect.ts`,
  `src/main/acp/acp-dialects/devin-rate-limit.ts`, `src/main/acp/registry/`. A small dialect per agent for models,
  efforts, subagents and quota words; the provider list from the official ACP Registry (hourly, last known on failure,
  host build picked, hash checked). Daoris: taken in part (`AcpTransport` in Drivers stays for the long tail); the registry
  and dialect rows are to take when a third agent ships.
- **Install, and whose CLI wins.** `src/main/managed-agent-cli/managed-agent-cli-registry.ts`,
  `src/main/claude/managed-runtime/claude-managed-runtime.ts`, `src/main/codex/managed-runtime/codex-managed-runtime.ts`,
  `src/main/agent-cli-update/agent-cli-own-install.ts`, `src/main/agent-cli-update/agent-cli-update-service.ts`.
  The user's own install wins; a managed copy exists only for hosts without one; a native binary is checked by the
  maker's manifest size and sha256 and must answer its version. Daoris: taken in part (the toolchain,
  `ToolchainUpdater`, with a handshake and `previous` kept); to take: native install with checksum and an
  offered "CLI already on this computer".
- **Launch preflight.** `src/main/agent-launch/preflight/`, `src/main/environment-doctor/`. Refuse a launch whose CLI is
  missing or too old and say what to do. Daoris: to take, feeds the *Get started* step.
- **Moving a conversation to another agent.** `src/shared/native-chat/transcript/agent-session-handoff-context.ts`,
  `src/main/native-chat/conversation-adoption/`. A budgeted recap (prose and tool evidence budgeted apart, first request
  kept beside the latest exchange). Daoris: taken as its own (a briefed move, `05-lines.md`); port the budgeter only if
  the brief's recap needs one.
- **Rejected:** the terminal path (`src/main/pty/`, `src/main/daemon/`, `src/main/agent-hooks/`, transcript tailing):
  the doors give Daoris the state itself.

## Processes, supervision and shutdown

- **A provider's process tree ends gracefully, then by force.**
  `src/main/codex/app-server/codex-app-server-process-tree-kill.ts`, `src/main/claude/child-process/claude-child-exit-proof-ladder.ts`,
  `src/main/claude/child-process/claude-child-tree-snapshot.ts`, `src/main/provider-process/provider-process-supervisor.ts`,
  `src/main/provider-process/provider-process-teardown.ts`, `src/main/provider-process/provider-group-orphan-guard.ts`.
  Close stdin and wait a bounded time, then `taskkill /pid N /t /f` on Windows with a direct kill as the fallback,
  through a gate that admits a tree kill per site and a ladder that proves the exit. Daoris: to take (a stub or adapter
  can still outlive its parent after a test or a crash): read these before fixing ours; a job object per child is the C#
  counterpart.
- **One spawn path.** `src/packages/process-host/` (the gate is `process-tree-kill-gate` in it, imported by the Codex
  file above; its own file not read), `src/main/provider-process/provider-process-spawn.ts`,
  `src/main/provider-process/provider-stderr-tail.ts`. Daoris: partly taken (Agents spawn through one place); not
  verified that nothing else spawns directly.
- **Sign-in processes end too.** `src/main/claude-accounts/sign-in/claude-login-process-termination.ts`.
  Daoris drains the sign-in program's Hal group on cancel, deadline or quit.
- **A script under a deadline kills its tree.** `src/main/workspace-hooks/hooks.ts`,
  `src/main/automations/dispatch/precheck-runner.ts`. Daoris: taken (bounded, no shell) for the toolchain; to take for
  standing work's precheck (standing work, not built yet).
- **Rejected:** fixed git slots by CPU count (`src/shared/git/admission/`) and a cap of four coordinators: Daoris admits
  by measured load (`30-scheduler.md`).

## Instance and profile locks

- **One instance per profile.** `src/main/startup/profile-startup/single-instance-lock.ts`. Taken after the dev profile
  override, so dev and packaged instances lock distinct profiles; bypass switches exist for diagnostics and disposable
  test profiles. Daoris took the per-profile scope after resolving `DAORIS_HOME`. Shenora's gate,
  web view data and window state use that home even in tests. There is no bypass.
- **A dev instance names itself apart.** `src/main/startup/profile-startup/dev-instance-identity.ts`. App name and
  AppUserModelId hashed from the worktree or branch. Daoris: to take with the lock above.
- **A lock file fences writers of one profile, desktop and daemon alike.**
  `src/main/startup/profile-startup/desktop-profile-instance-lock.ts`, `src/main/orcad/instance-lock/orcad-instance-lock.ts`.
  Daoris: taken (the home's `host.lock`, `08-host.md`).

## Accounts, sign-in, limits and switching

- **One home per account; history shared across homes.** `src/main/claude-accounts/profiles/setup/claude-profile-history.ts`,
  `src/main/claude-accounts/profiles/setup/claude-profile-sharing.ts`, `src/main/codex-accounts/managed-homes/codex-config-mirror.ts`.
  Claude's history folders (not `sessions`) are linked by junction to one store so any account resumes any
  conversation. Daoris: taken for the homes (`CLAUDE_CONFIG_DIR`, `CODEX_HOME`, `02-agents.md`); the junction is to take
  later (`05-lines.md` leaves it to a later Agents member). Rejected: mirroring the owner's Codex config into homes.
- **System default versus managed account, and how a choice reaches a launch.**
  `src/main/claude-accounts/profiles/claude-profile-paths.ts`, `src/main/claude-accounts/profiles/routing/claude-profile-router.ts`,
  `src/shared/agent-accounts/claude/claude-profile-routing.ts`. Daoris: taken (the home is set at each start; no
  pointer file).
- **Same login added twice.** `src/main/claude-accounts/` (a `claude-duplicate-account.ts` was named in the digest; its
  path is not verified). Daoris: to take (the accounts page): say a duplicate shares one allowance and is no destination.
- **Next account at a limit.** `src/main/providers/accounts/automatic-account-switch.ts`, `src/shared/agent-accounts/next-account-in-order.ts`.
  Walks the configured order, skips signed-out and spent accounts and holds against bounce until reset.
  Daoris follows [the role's limit steps](../rebuild/44-limits.md). Choose the eligible account with the
  fewest live sessions and break ties by the order shown in Accounts.
- **"Continue" at the reset.** `src/main/native-chat/agent-session-wire/recovery/structured-agent-session-usage-limit-continue.ts`,
  `src/renderer/src/components/native-chat/usage/`. A paced sweep; the limit card's words (limit hit, back at, auto at;
  *Continue*, *Hand off*). Daoris: taken (parking); to take: show "Auto at {time}" and a per-session *Don't continue*.
- **Sign-in.** `src/main/claude-accounts/sign-in/claude-login-session.ts`, `src/main/codex-accounts/login/codex-login-session.ts`.
  Claude `auth login` with the link caught; Codex `codex login` with `auth.json` watched. Daoris: taken as the card
  that shows the address and code; the Codex app-server login replaces polling.
- **Usage reads.** `src/main/rate-limits/` (cadence and staleness in `service/service-types.ts`),
  `src/main/rate-limits/providers/codex/codex-rpc-rate-limit-mapper.ts`. About every 15 minutes while focused; other
  accounts only when the switcher opens. Daoris shows the last check and each reading's age.
  Check unread accounts on opening Accounts, Roles or the menu. Follow sessions and offer Refresh.
  Rejected: a fixed 15-minute poll with no page open.
- **Usage statistics.** `src/main/claude-usage/scanner.ts`, `src/main/claude-usage/claude-model-pricing.ts`,
  `src/main/claude-usage/worktree-attribution.ts`, `src/renderer/src/components/stats/`. A scan of the CLIs' transcript
  files with checkpoints and an estimated price. Daoris groups final turn facts by UTC day,
  repository, provider, account, model and role. [Costs and limits](../rebuild/51-surface.md#commands-machine-and-usage-slice-8)
  keeps the amounts the drivers report. Token counts supply no price.
- **Account location (Windows or WSL).** `src/main/claude-accounts/profiles/wsl/claude-profile-wsl-paths.ts`,
  `src/shared/execution-host/project-runtime-preference.ts`, `src/shared/file-access/wsl-paths.ts`. Daoris: later, only
  when a repository or an agent CLI lives in WSL; the first slice would be a lane on the account.

## Permissions, asks and approvals

- **Approval answered by a person, or by a coordinator only if the owner allowed it; the first answer wins.**
  `src/main/runtime/orchestration/workers/approvals/worker-approval.ts`, `src/main/runtime/rpc/methods/orchestration/access/worker-approval-access.ts`,
  `src/main/runtime/orchestration/workers/turn-stops/worker-approval-text.ts`. Allow once or reject once only, never a
  standing rule; a person is proven by transport. Daoris: taken in a stronger form (the gate and its rules,
  `21-gate.md`, `25-grants.md`, `11-actors.md`).
- **A prompt the agent marks "person only" refuses an agent's allow.** `src/main/claude/structured/permissions/claude-permission-presentation.ts`,
  `src/main/runtime/orchestration/workers/approvals/chat-worker-approval-prompt.ts`. Daoris: to take: such an ask always
  reaches root, and no rule hands it to a role.
- **Bind an answer to the exact ask shown.** `chat-worker-approval-prompt.ts` (an `expectedRevision` fence), same
  folder as above. Daoris: to take (a card's answer names the ask id and a digest of its words).
- **Orphan sweep after a crash.** `src/main/runtime/orchestration/workers/approvals/terminal-approval-orphans.ts`,
  `src/main/runtime/orchestration/workers/approvals/chat-worker-approval-watch.ts`. Open approvals whose agent is gone
  are closed. Daoris: to take, after reading what `Questions.cs` does on restart.
- **Mode carried, never widened.** `src/shared/agent-launch/permissions/agent-chat-permission-mode.ts`,
  `src/main/runtime/rpc/methods/orchestration/worker/start/worker-chat-permission.ts`,
  `src/main/runtime/rpc/methods/orchestration/worker/start/placement/worker-placement-topology.ts`. A mode the agent
  lacks falls to Ask and says so. Daoris: rejected for inheritance (nothing passes down; each session holds its role's
  level, the seat, `22-seat.md`); to take: a mode an agent cannot keep says so and is refused.
- **Who began a chain (the acts-for stamp), only narrowed.** `src/shared/bots/bot-acts-for.ts`,
  `src/main/runtime/orchestration/db/dispatch-row-writer.ts`. Daoris: to take, small, with standing work.
- **Say what a grant reaches, red when wide.** `src/shared/bots/bot-access-reach.ts`. Daoris: to take (the roles and reach page).
- **Outside words fenced and labelled, never obeyed.** `src/shared/quoted-text-fence.ts`,
  `src/main/automations/automation-event-prompt.ts`. Daoris: to take with events that start standing work.
- **A read-only run by allow-list, never by asking the model.** `src/main/bots/bot-look-around-policy.ts`. Daoris: taken
  (Read mode runs read-only and is never asked).
- **A quiet run still shows permission prompts.** `src/shared/bots/bot-spawned-agent-mute.ts`. Daoris: to take with
  hand-backs.
- **Rejected:** who-can-ask lists and request links (`src/shared/bots/bot-access-request.ts`,
  `src/main/bots/bot-access-host.ts`): one owner; mixed askers held to the least trusted
  (`src/main/bots/bot-request-askers-of.ts`); an owner-set "coordinators approve" switch (a rule that hands a class to a
  role is the finer form).

## Sessions, feeds and in-chat switching

- **Agents feed.** `src/renderer/src/components/activity/thread-list/activity-thread-row.tsx`,
  `src/renderer/src/components/activity/thread-list/activity-thread-grouping.ts`,
  `src/shared/agent-status/presentation/agents-view-thread-filters.ts`. Rows with the last message, a meta line, hover
  actions, grouping by status, project or agent. Daoris took the title, latest words, metadata,
  keyboard selection and status grouping for the session row. [Note 51](../rebuild/51-surface.md#session-navigation-slice-1)
  adds a visible options button, pins, other groupings and search.
- **Attention policy.** `src/renderer/src/attention/agent-attention-policy.ts`, `src/renderer/src/attention/agent-attention-contract.ts`.
  Typed unread reasons, auto-acknowledge on screen, mute a workspace, a worker's finish goes to its asker.
  Daoris folds completion and read positions in Views. Mute is per session. Reading leaves asks open.
- **Status rolled up from agents; an unproven end reads unconfirmed.** `src/shared/worktree/row-display/worktree-status-rollup.ts`,
  `src/shared/agent-status/contracts/agent-status-types.ts`. Daoris: taken as its own states (Lines facts).
- **A tool run as one sentence; a turn's line; a changed-files roll-up.**
  `src/shared/native-chat/tools/native-chat-tool-run-sentence.ts`, `src/renderer/src/components/native-chat/conversation/turns/NativeChatWorkingStatus.tsx`,
  `src/renderer/src/components/native-chat/tools/diffs/NativeChatTurnDiffRollup.tsx`. Daoris took the compact
  status and expandable evidence for individual actions and turns. The [session pane](../rebuild/51-surface.md#session-inspection-slice-7)
  groups reported outputs by turn and reads changed files from Copies.
- **The wait takes the composer's place, then a receipt.** `src/renderer/src/components/native-chat/prompts/NativeChatApprovalCard.tsx`,
  `src/renderer/src/components/native-chat/prompts/NativeChatResolutionReceipt.tsx`. Daoris: to take (the session transcript).
- **Composer controls by priority; queued messages and Steer.** `src/renderer/src/components/native-chat/composer/controls/NativeChatComposerToolbar.tsx`,
  `src/renderer/src/components/native-chat/queue/`. Daoris: to take; Codex's `turn/steer` and `thread/queue/*` make the
  queue native there.
- **Ticks to jump in a long chat.** `src/renderer/src/components/native-chat/viewport/rail/`. Daoris: to take (the session transcript).
- **An error boundary per region, with retry.** `RecoverableRenderErrorBoundary` (a component name; its file is not
  verified). Daoris: to take, so the transcript stays drawn when the rail fails.
- **Copies: creation, removal, cleanup.** `src/main/workspaces/removal/worktree-trash.ts`,
  `src/main/git/worktrees/removal/worktree-at-risk-local-files.ts`, `src/main/workspaces/creation/preparation/worktree-create-preparation-pool.ts`,
  `src/shared/workspace-cleanup/workspace-cleanup-policy.ts`. Rename aside, delete in the background, resume after a
  crash and list ignored files the checkout lacks before returning a copy. Daoris took the at-risk comparison,
  identity check (`worktree-removal-path-identity.ts`) and move aside in [Copies](../rebuild/49-layer-5.md#copies).
  Measure creation before considering a pool. Automatic cleanup policies wait for a use.
- **Notes on diff lines sent to the agent; failed checks with log tails.** `src/shared/file-review/diff-comments-format.ts`,
  `src/shared/source-control/checks/pr-checks-fix-prompt.ts`. Daoris sends selected diff lines with the
  path through the composer command. Delivery shows check output alongside findings.
- **Rejected:** worktree cards and their template language, tabs and splits, the forge-centred PR page, model-drafted
  PR text and branch names, creature names: Daoris lands locally and names a line by its ask.

## Bots, automations and the orchestrator

- **Automations: a schedule, a precheck, a missed-run grace.** `src/shared/automations/automation-definition.ts`,
  `src/main/automations/automation-due-runs.ts`, `src/main/automations/dispatch/precheck-runner.ts`,
  `src/shared/automations/scheduling/`. Daoris: to take as standing work (standing work, not built yet): bus timers, admitted by
  measured load, each entry off until root switches it on.
- **Events that start work.** `src/shared/automation-event-triggers.ts`, `src/main/automations/automation-event-prompt.ts`.
  Daoris: to take, local events only. Rejected: Orca Cloud as relay (`src/main/connector-cloud/`) and webhook hosting.
- **A quiet result posts nothing.** `src/shared/bot-quiet-result.ts`. Daoris: to take with standing work.
- **Bot templates and packages.** `src/shared/bots/bot-templates.ts`, `src/main/bots/bot-template-create.ts`,
  `src/shared/bots/bot-package.ts`, `src/renderer/src/components/bots/templates/BotTemplateDetail.tsx`. Copied once,
  schedules made off, a setup note offered. Daoris: to take as role templates with blanks.
- **The preamble as a bot's way of working.** `src/main/bots/bot-preamble.ts`. Daoris: taken as role briefs and
  doctrine entries.
- **Orchestration: runs, tasks, dispatch, mail, depth cap.** `src/main/runtime/orchestration/`, `src/cli/orchestration/`,
  `src/shared/orchestration/workers/nested-worker-depth.ts`. Daoris: taken (lines, parts, asks); to take: a hand-back
  names its attempt so a late word is ignored (hand-backs), and a nesting cap if a part may ever start sessions.
- **Rejected:** a bot as an identity (soul, mascot, memory tidy, items, groups, who-can-ask) and connectors to Slack,
  Linear, Gmail and Composio: roles hold no identity, and local operation needs no remote.

## Settings, stats, browser, CLI selection, WSL and the rest

- **A settings page with one search over every row.** `src/renderer/src/components/settings/search/`,
  `src/renderer/src/components/settings/navigation/`. The [scoped editor](../rebuild/51-surface.md#scoped-settings-slice-2)
  and Ctrl+K share one search, including both native names for *Language*.
- **Keep the computer awake while agents work.** `src/renderer/src/components/settings/agents/behavior/AgentAwakeSetting.tsx`.
  Daoris: to take (the scheduler holds the machine, with a tray); timed work dies on sleep.
- **MCP servers: one list, chosen per agent and place.** `src/renderer/src/components/settings/mcp-servers/McpServersPane.tsx`,
  `src/renderer/src/components/settings/mcp-servers/McpServerWorkspacesGroup.tsx`. Daoris: to take as columns of the cast
  table (the roles and reach page).
- **Per-agent command, args and env overrides.** `src/renderer/src/components/settings/agents/launch/AgentCatalogRow.tsx`.
  Daoris: later, in `daoris.json` per workspace, not a window row.
- **Notification categories, suppress while focused.** `src/renderer/src/components/settings/notifications/NotificationsPane.tsx`.
  Daoris: to take.
- **A first-run guide that measures itself.** `src/renderer/src/components/setup-guide/`. Daoris: to take (*Get started*).
- **A pseudo-locale for missed or clipped strings.** `src/shared/i18n/pseudo-localization.ts`. Daoris: to take as a
  doctrine check.
- **Built-in browser.** `src/main/browser/`, `src/renderer/src/components/browser-pane/`. Daoris: rejected as a pane for
  now; open-link and preview-link first (the session links), later a gated browser tool for a role.
- **WSL.** See account location above. Daoris: later, on a condition.
- **Design tokens and type scale.** `src/renderer/src/assets/main.css`, `docs/STYLEGUIDE.md`. Daoris: rejected as a
  look (Daoris keeps its own tokens); layout and behaviour only.
- **Rejected whole:** mobile, SSH, remote servers, cloud VMs, Monaco, the terminal's own settings, telemetry, managed
  configuration, the experimental page.

## Repository and code dependency analysis

- **None in Orca.** Its nearest pieces: nested-repository discovery (`src/main/project-groups/`), disk space per
  worktree (`src/main/workspaces/space-analysis/`), a dependency-upgrade bot skill
  (`src/main/bots/bot-template-skills/dependency-upgrade.ts`) and the orchestration task graph. Daoris: its own to
  build (evidence-backed edges between repositories, a code map for briefs); look elsewhere for prior art.

## Not verified

Every path above was checked to exist in the clone, except where a row says otherwise. What a file does was read in
earlier sessions and spot-checked here, not re-traced line by line. Orca's lock on the single-use Claude refresh token was
not found.
