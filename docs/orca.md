# Orca 索引：要做的事，它在哪儿做过

Orca（`stablyai/orca`，Electron 加 TypeScript，MIT）是一个管编程 agent 的桌面，道衍要碰的机制它多数都碰过。动手修东西或加东西之前，先在这里找到那件事，读它的文件，能直接引用就引用。

路径从 Orca 仓库的根算起，在道衍里就是 `refs/orca`。哪些系统定了用它的、哪些已经接上，见[对照表](../packages/refs/systems.md)。索引是 2026 年 12 月上旬读 `94436098b37` 写的，“活儿在哪里跑”和“换一个 agent 接手”两节读的是 `3e8ba6e3bf3`。每条路径都在 `d86394e7f5`（12 月 25 日）里核对过还在。文件里做了什么没有逐行重读，对照表里没标“在用”的也没有运行过，用之前自己看一眼。

## 各家的程序怎么接

- **Claude（stream-json）**：`src/main/claude/claude-stream-json-connection.ts`、`src/main/claude/child-process/claude-agent-sdk-process-spawn.ts`、`src/main/claude/structured/journal/claude-usage-limits.ts`。Agent SDK 启动 `claude`，身份、用量、限额（`rate_limit_event`）、权限询问（`can_use_tool`）和工具（`mcp_message`）都走它的标准输入输出。
- **Codex（`codex app-server`）**：`src/main/codex/app-server/codex-app-server-handshake.ts`、`src/main/codex/app-server/codex-app-server-notification-schema.ts`、`src/main/codex/structured/prompts/codex-server-request-disposition.ts`、`src/main/codex/structured/catalog/codex-usage-limits.ts`。标准输入输出上的 JSON-RPC，限额是有类型的（`codexErrorInfo`），不用从文字里猜。
- **其余 agent 共用一个 ACP 客户端，各带一份差异**：`src/main/acp/acp-dialects/acp-dialect.ts`、`src/main/acp/acp-dialects/devin-rate-limit.ts`、`src/main/acp/registry/`。名单来自官方的 ACP 登记处，取不到就用上次的，下载的程序核对哈希。
- **装程序，以及用谁装的那个**：`src/main/managed-agent-cli/managed-agent-cli-registry.ts`、`src/main/claude/managed-runtime/claude-managed-runtime.ts`、`src/main/codex/managed-runtime/codex-managed-runtime.ts`、`src/main/agent-cli-update/agent-cli-own-install.ts`、`src/main/agent-cli-update/agent-cli-update-service.ts`。人自己装的优先，没有才下载一份，按厂家清单核对大小和 sha256，还要答得出版本号。
- **启动前先查**：`src/main/agent-launch/preflight/`、`src/main/environment-doctor/`。程序没装或太旧就不启动，并说该怎么办。
- **对话搬到另一个 agent**：`src/shared/native-chat/transcript/agent-session-handoff-context.ts`、`src/main/native-chat/conversation-adoption/`。有篇幅上限的摘要，说的话和工具结果分开算，最早的要求和最近的来往都留着。
- **终端那条路**：`src/main/pty/`、`src/main/daemon/`、`src/main/agent-hooks/`。

## 进程的启动、看管和结束

- **先好好结束，再强行结束**：`src/main/codex/app-server/codex-app-server-process-tree-kill.ts`、`src/main/claude/child-process/claude-child-exit-proof-ladder.ts`、`src/main/claude/child-process/claude-child-tree-snapshot.ts`、`src/main/provider-process/provider-process-supervisor.ts`、`src/main/provider-process/provider-process-teardown.ts`、`src/main/provider-process/provider-group-orphan-guard.ts`。关掉标准输入，等一段有限的时间，Windows 上再用 `taskkill /pid N /t /f`，最后逐级确认真的退了。
- **只有一个启动入口**：`src/packages/process-host/`、`src/main/provider-process/provider-process-spawn.ts`、`src/main/provider-process/provider-stderr-tail.ts`。
- **登录用的程序也要结束**：`src/main/claude-accounts/sign-in/claude-login-process-termination.ts`。
- **脚本到时限就连它启动的一起结束**：`src/main/workspace-hooks/hooks.ts`、`src/main/automations/dispatch/precheck-runner.ts`。
- **同时跑几个 git**：`src/shared/git/admission/`，按处理器个数定。

## 只开一个，谁占着这份资料

- **一份资料只开一个窗口**：`src/main/startup/profile-startup/single-instance-lock.ts`。先定资料目录再上锁，开发版和正式版互不挡。
- **开发版给自己起不同的名字**：`src/main/startup/profile-startup/dev-instance-identity.ts`。
- **桌面和后台抢同一份资料时用锁文件分开**：`src/main/startup/profile-startup/desktop-profile-instance-lock.ts`、`src/main/orcad/instance-lock/orcad-instance-lock.ts`。

## 账号、登录、限额和切换

- **一个账号一个目录，历史共用**：`src/main/claude-accounts/profiles/setup/claude-profile-history.ts`、`src/main/claude-accounts/profiles/setup/claude-profile-sharing.ts`、`src/main/codex-accounts/managed-homes/codex-config-mirror.ts`。Claude 的历史目录用联接指到同一处，任何账号都能接着任何一段对话。
- **系统默认账号和自己管的账号，选好后怎么传到启动**：`src/main/claude-accounts/profiles/claude-profile-paths.ts`、`src/main/claude-accounts/profiles/routing/claude-profile-router.ts`、`src/shared/agent-accounts/claude/claude-profile-routing.ts`。
- **到了限额换下一个**：`src/main/providers/accounts/automatic-account-switch.ts`、`src/shared/agent-accounts/next-account-in-order.ts`。按排好的顺序走，跳过没登录和用完的，恢复之前不来回跳。
- **限额恢复后接着做**：`src/main/native-chat/agent-session-wire/recovery/structured-agent-session-usage-limit-continue.ts`、`src/renderer/src/components/native-chat/usage/`。
- **登录**：`src/main/claude-accounts/sign-in/claude-login-session.ts`、`src/main/codex-accounts/login/codex-login-session.ts`。Claude 用 `auth login` 并接住网址，Codex 用 `codex login` 并看着 `auth.json`。
- **读用量**：`src/main/rate-limits/`、`src/main/rate-limits/providers/codex/codex-rpc-rate-limit-mapper.ts`。窗口在前面时约 15 分钟一次，别的账号打开切换时才读。
- **用量统计**：`src/main/claude-usage/scanner.ts`、`src/main/claude-usage/claude-model-pricing.ts`、`src/main/claude-usage/worktree-attribution.ts`、`src/renderer/src/components/stats/`。扫各家程序的对话文件，花费是估的。

## 权限和询问

- **谁能批准，先答的算数**：`src/main/runtime/orchestration/workers/approvals/worker-approval.ts`、`src/main/runtime/rpc/methods/orchestration/access/worker-approval-access.ts`、`src/main/runtime/orchestration/workers/turn-stops/worker-approval-text.ts`。人允许了，统筹的 agent 才能代批，而且只批这一次。
- **标了“只有人能答”的，agent 批不了**：`src/main/claude/structured/permissions/claude-permission-presentation.ts`、`src/main/runtime/orchestration/workers/approvals/chat-worker-approval-prompt.ts`。后一个文件还用 `expectedRevision` 保证答的就是眼前这一问。
- **崩溃后清掉没主的询问**：`src/main/runtime/orchestration/workers/approvals/terminal-approval-orphans.ts`、`src/main/runtime/orchestration/workers/approvals/chat-worker-approval-watch.ts`。
- **权限档位带下去，只会变紧**：`src/shared/agent-launch/permissions/agent-chat-permission-mode.ts`、`src/main/runtime/rpc/methods/orchestration/worker/start/worker-chat-permission.ts`、`src/main/runtime/rpc/methods/orchestration/worker/start/placement/worker-placement-topology.ts`。agent 没有那一档就落到“先问”，并说出来。
- **这一串活最早是替谁做的**：`src/shared/bots/access/bot-acts-for.ts`、`src/main/runtime/orchestration/db/dispatch-row-writer.ts`。
- **说清一项权限够得着什么**：`src/shared/bots/access/bot-access-reach.ts`。
- **外来的文字框起来，标明不是指令**：`src/shared/quoted-text-fence.ts`、`src/main/automations/automation-event-prompt.ts`。
- **只读靠允许名单，不靠叮嘱模型**：`src/main/bots/bot-look-around-policy.ts`。
- **安静运行时仍然弹出权限询问**：`src/shared/bots/work/bot-spawned-agent-mute.ts`。

## 对话、列表和窗口

- **上下文用了多少**：`src/main/claude/context-usage/claude-context-usage.ts`、`src/main/codex/structured/journal/codex-context-usage.ts`、`src/main/acp/timeline/acp-context-usage.ts`。
- **agent 列表**：`src/renderer/src/components/activity/thread-list/activity-thread-row.tsx`、`src/renderer/src/components/activity/thread-list/activity-thread-grouping.ts`、`src/shared/agent-status/presentation/agents-view-thread-filters.ts`。
- **什么时候提醒人**：`src/renderer/src/attention/agent-attention-policy.ts`、`src/renderer/src/attention/agent-attention-contract.ts`。未读有原因，看见了自动算读过，帮手做完只告诉叫它的那个。
- **状态从各个 agent 汇总，没有证据的结束写成“未确认”**：`src/shared/worktree/row-display/worktree-status-rollup.ts`、`src/shared/agent-status/contracts/agent-status-types.ts`。
- **一串工具调用说成一句话，一轮的改动合在一起**：`src/shared/native-chat/tools/native-chat-tool-run-sentence.ts`、`src/renderer/src/components/native-chat/conversation/turns/NativeChatWorkingStatus.tsx`、`src/renderer/src/components/native-chat/tools/diffs/NativeChatTurnDiffRollup.tsx`。
- **等人答复时占住输入框，答完留一行**：`src/renderer/src/components/native-chat/prompts/NativeChatApprovalCard.tsx`、`src/renderer/src/components/native-chat/prompts/NativeChatResolutionReceipt.tsx`。
- **输入框的工具条、排队的话和中途插话**：`src/renderer/src/components/native-chat/composer/controls/NativeChatComposerToolbar.tsx`、`src/renderer/src/components/native-chat/queue/`。
- **选 agent、模型和力度**：`src/renderer/src/components/agent/AgentLaunchPicker.tsx`、`src/renderer/src/components/agent/agent-picker-search-rows.tsx`、`src/renderer/src/components/agent/AgentPickerAgentRail.tsx`、`src/renderer/src/components/agent/AgentLaunchEffortColumn.tsx`。
- **长对话边上的跳转刻度**：`src/renderer/src/components/native-chat/viewport/rail/`。
- **工作副本的建立、删除和清理**：`src/main/workspaces/removal/worktree-trash.ts`、`src/main/git/worktrees/removal/worktree-at-risk-local-files.ts`、`src/main/workspaces/creation/preparation/worktree-create-preparation-pool.ts`、`src/shared/workspace-cleanup/workspace-cleanup-policy.ts`。先改名挪开再在后台删，崩溃后接着删，删前列出只在这里有的文件。
- **把对某几行的意见、失败的检查交给 agent**：`src/shared/file-review/diff-comments-format.ts`、`src/shared/source-control/checks/pr-checks-fix-prompt.ts`。

## 定时、事件和多 agent 协作

- **定时的活，先查一下，错过了宽限多久**：`src/shared/automations/automation-definition.ts`、`src/main/automations/automation-due-runs.ts`、`src/main/automations/dispatch/precheck-runner.ts`、`src/shared/automations/scheduling/`。
- **由事件开始的活**：`src/shared/automation-event-triggers.ts`、`src/main/automations/automation-event-prompt.ts`，云端中转在 `src/main/connector-cloud/`。
- **没什么可说就不发**：`src/shared/bot-quiet-result.ts`。
- **bot 的模板和打包**：`src/shared/bots/create/bot-templates.ts`、`src/main/bots/bot-template-create.ts`、`src/shared/bots/sharing/bot-package.ts`、`src/renderer/src/components/bots/templates/BotTemplateDetail.tsx`。
- **bot 的做事方式写在开头**：`src/main/bots/turns/bot-preamble.ts`。
- **谁能找 bot、混着来的要求按谁算**：`src/shared/bots/access/bot-access-request.ts`、`src/main/bots/access/bot-access-host.ts`、`src/main/bots/access/bot-request-askers-of.ts`。
- **编排：一轮活、任务、派发、来信、嵌套几层**：`src/main/runtime/orchestration/`、`src/cli/orchestration/`、`src/shared/orchestration/workers/nested-worker-depth.ts`。

## 设置和其余

- **设置一页，一个搜索框搜全部**：`src/renderer/src/components/settings/search/`、`src/renderer/src/components/settings/navigation/`。
- **agent 干活时不让电脑睡**：`src/renderer/src/components/settings/agents/behavior/AgentAwakeSetting.tsx`。
- **MCP 服务一份名单，按 agent 和地方选用**：`src/renderer/src/components/settings/mcp-servers/McpServersPane.tsx`、`src/renderer/src/components/settings/mcp-servers/McpServerWorkspacesGroup.tsx`。
- **每个 agent 的命令、参数和环境变量**：`src/renderer/src/components/settings/agents/launch/AgentCatalogRow.tsx`。
- **通知分类，窗口在前面时不响**：`src/renderer/src/components/settings/notifications/NotificationsPane.tsx`。
- **第一次使用的引导**：`src/renderer/src/components/setup-guide/`。
- **用假语言找漏翻和截断的字**：`src/shared/i18n/pseudo-localization.ts`。
- **内置浏览器**：`src/main/browser/`、`src/renderer/src/components/browser-pane/`。
- **颜色、字号和样式说明**：`src/renderer/src/assets/main.css`、`docs/STYLEGUIDE.md`。
- **仓库里套着的仓库、每份副本占多少盘**：`src/main/project-groups/`、`src/main/workspaces/space-analysis/`。Orca 不分析仓库之间的依赖。

## 活儿在哪里跑（Windows 和 WSL）

- **文件归谁，程序由谁启动**：`src/shared/execution-host/project-runtime-preference.ts`、`docs/site/content/docs/wsl-hosts.mdx`。一种是程序在 WSL 里跑、Windows 盘上的 git 仍由 Windows 做，另一种是全放进一个 WSL 2。
- **WSL 的命令行、登录外壳和路径**：`src/shared/shell/wsl/wsl-login-shell-command.ts`、`src/shared/file-access/wsl-paths.ts`、`src/main/claude-accounts/profiles/wsl/claude-profile-wsl-paths.ts`、`src/main/wsl/filesystem/wsl-guest-windows-drive-path.ts`。
- **受管的对话要在本地放置，走不通时建议什么**：`src/main/provider-process/supervised-provider-child-location.ts`、`src/main/agent-launch/agent-launch-wsl-host-recovery.ts`、`src/shared/wsl-move/wsl-move-rollout-stage.ts`、`src/main/wsl/orcad/wsl-orcad-stdio-bridge.ts`。
- **一个文件夹和一个 git 项目为什么区别对待**：`src/main/runtime/repositories/windows-drive-folder-exemption.ts`。
- **人在哪一处登录过**：`src/renderer/src/components/onboarding/AgentStep.tsx`。在终端里查得到，不等于别处也能用，要在启动的那个环境里查。
- **什么可以叫醒停着的 WSL**：`src/main/wsl/discovery/wsl-background-exec-gate.ts`、`src/main/wsl/host-lifecycle/wsl-host-launch-connect.ts`。启动时只连已经在跑的，停着的等人来叫。

## 换一个 agent 接手

- **哪些已经做过**：`src/main/external-conversations/external-conversation-delivery-receipts.ts` 认得出重复的送达，也说得出中断的那次结果不明。`src/main/runtime/orchestration/db/attempt-outcome-projection.ts` 把“没有证据”单列出来。
- **下一个打不打得开材料**：`src/main/native-chat/agent-session-wire/recovery/structured-agent-session-continuation-context.ts` 把对话文件的路径换成接手那边能用的。
- **还有谁在跑**：`src/main/ai-vault/scanners/opencode/reader-transport/session-scanner-opencode-sqlite-process-client.ts` 说明为什么过早结束启动器会留下没人管的程序，`src/main/provider-process/provider-group-orphan-guard.ts` 分得清“没有了”“结束了”和“查不出”。
